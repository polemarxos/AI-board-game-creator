Option Strict On
Option Infer On
Imports System.IO

    Module TestProgram
        ' dotnet run [outDir] [variations]
        Function Main(args As String()) As Integer
            Dim outDir = If(args.Length > 0, args(0), Path.Combine(AppContext.BaseDirectory, "out"))
            Dim n = If(args.Length > 1, CInt(args(1)), 30)
            Directory.CreateDirectory(outDir)
            For Each f In Directory.GetFiles(outDir, "*.json") : File.Delete(f) : Next
            Dim fails = 0, total = 0
            Dim rnd As New Random(2026)
            For Each kind In Blueprints.Kinds
                ' the description and the schema must be usable
                If Blueprints.Describe(kind).Length < 200 Then Console.WriteLine("FAIL describe " & kind) : fails += 1
                Json.Parse(Blueprints.Schema(kind))
                Dim ex = Blueprints.Example(kind)
                Dim pr = Blueprints.Problems(kind, ex)
                If pr.Count > 0 Then Console.WriteLine("FAIL example problems " & kind & ": " & String.Join(" | ", pr)) : fails += 1
                For v = 0 To n
                    Dim p = If(v = 0, ex, Mutate(ex, rnd, v))
                    total += 1
                    Try
                        Dim g = Blueprints.Generate(kind, p, kind & v, Nothing)
                        Dim text = Json.Stringify(g)
                        Dim errs = RulesValidator.Check(text, Nothing).Where(Function(i) i.IsError OrElse i.Text.StartsWith("unknown ")).ToList()
                        If errs.Count > 0 Then
                            fails += 1
                            Console.WriteLine("FAIL validator " & kind & " #" & v & ": " & String.Join(" | ", errs.Take(5).Select(Function(e) e.ToString())))
                        End If
                        File.WriteAllText(Path.Combine(outDir, kind & If(v = 0, "", "-" & v.ToString("00")) & ".json"), text)
                    Catch e As Exception
                        fails += 1
                        If fails < 3 OrElse v = 0 Then Console.WriteLine("FAIL generate " & kind & " #" & v & ": " & e.ToString().Split(ChrW(10)).Take(3).Aggregate(Function(a, b) a & " / " & b))
                    End Try
                Next
            Next
            Console.WriteLine("generated " & total & ", failures " & fails)
            Return If(fails = 0, 0, 1)
        End Function

        ' random changes the AI could plausibly make: drop keys, odd numbers, strings for numbers, junk values, shortened lists
        Function Mutate(src As Dictionary(Of String, Object), rnd As Random, seed As Integer) As Dictionary(Of String, Object)
            Dim p = Json.Obj(Json.Parse(Json.Stringify(src, False)))
            Dim keys = p.Keys.ToList()
            For i = 1 To 1 + rnd.Next(5)
                Dim k = keys(rnd.Next(keys.Count))
                Select Case rnd.Next(8)
                    Case 0 : p.Remove(k)
                    Case 1 : If TypeOf p.GetValueOrDefault(k) Is Double Then p(k) = CDbl(p(k)) * (rnd.Next(5) - 1) + rnd.Next(3)
                    Case 2 : If TypeOf p.GetValueOrDefault(k) Is Double Then p(k) = CDbl(p(k)).ToString()
                    Case 3 : p(k) = "nonsense"
                    Case 4
                        Dim a = Json.Arr(p.GetValueOrDefault(k))
                        If a IsNot Nothing AndAlso a.Count > 1 Then a.RemoveRange(0, rnd.Next(a.Count))
                    Case 5
                        Dim a = Json.Arr(p.GetValueOrDefault(k))
                        If a IsNot Nothing AndAlso a.Count > 0 Then
                            Dim o = Json.Obj(a(rnd.Next(a.Count)))
                            If o IsNot Nothing AndAlso o.Count > 0 Then
                                Dim kk = o.Keys.ElementAt(rnd.Next(o.Count))
                                If rnd.Next(2) = 0 Then o.Remove(kk) Else o(kk) = If(TypeOf o(kk) Is Double, CObj(CDbl(o(kk)) * 3 + 1), CObj("zzz"))
                            End If
                        End If
                    Case 6 : p("minPlayers") = CDbl(rnd.Next(0, 9)) : p("maxPlayers") = CDbl(rnd.Next(0, 9))
                    Case 7 : If TypeOf p.GetValueOrDefault(k) Is Boolean Then p(k) = Not CBool(p(k))
                End Select
            Next
            Return p
        End Function
    End Module
