Option Strict On
Option Infer On
Imports System.IO
Imports System.Text.RegularExpressions

''' <summary>Reference games (1.20): games the designer approved ("⭐ Keep as a reference game"). Each one keeps its
''' rulebook text, its rules and the rule tests that passed. They are
'''  - benchmark games: every new Studio version must build them again so that those tests still pass,
'''  - examples: a new game whose cards are mostly the same as a reference game's gets that game as its example,
'''  - learned card rules (Patterns.Learn).
''' Kept in DataDir\references\&lt;slug&gt;\ (ref.json, rulebook.txt, game.json).</summary>
Public NotInheritable Class References
    Private Sub New()
    End Sub

    Public Shared Function Root() As String
        Return Path.Combine(AppSettings.DataDir, "references")
    End Function

    ''' <summary>The reference games as benchmark entries (like Samples/bench/bench.json, with "dir").</summary>
    Public Shared Function BenchEntries() As List(Of Dictionary(Of String, Object))
        Dim L As New List(Of Dictionary(Of String, Object))
        If Not Directory.Exists(Root()) Then Return L
        For Each d In Directory.GetDirectories(Root())
            Try
                Dim f = Path.Combine(d, "ref.json")
                If Not File.Exists(f) OrElse Not File.Exists(Path.Combine(d, "rulebook.txt")) Then Continue For
                Dim r = Json.Obj(Json.Parse(File.ReadAllText(f)))
                If r Is Nothing Then Continue For
                r("dir") = d
                r("file") = "rulebook.txt"
                L.Add(r)
            Catch
            End Try
        Next
        Return L
    End Function

    ''' <summary>Saves the open game as a reference. Returns what was kept, in words.</summary>
    Public Shared Function Keep(p As GameProject) As String
        If Not File.Exists(p.GameFile) Then Throw New InvalidOperationException("The game has no rules yet.")
        Dim work = Path.Combine(p.Folder, "autobuild")
        Dim manual = Path.Combine(work, "manual.txt")
        If Not File.Exists(manual) Then Throw New InvalidOperationException("The rulebook text is missing: build the game from its rulebook first.")
        Dim slug = GameProject.Slug(p.Name)
        Dim dir = Path.Combine(Root(), slug)
        Directory.CreateDirectory(dir)
        File.Copy(manual, Path.Combine(dir, "rulebook.txt"), True)
        File.Copy(p.GameFile, Path.Combine(dir, "game.json"), True)
        For Each extra In {"design.json", "blueprint.json"}
            If File.Exists(Path.Combine(p.Folder, extra)) Then File.Copy(Path.Combine(p.Folder, extra), Path.Combine(dir, extra), True)
        Next
        For Each extra In {"rule-ledger.json", "game-sheet.json"}
            If File.Exists(Path.Combine(work, extra)) Then File.Copy(Path.Combine(work, extra), Path.Combine(dir, extra), True)
        Next
        Dim g = Json.Obj(Json.Parse(File.ReadAllText(p.GameFile)))
        Dim pl = Json.Obj(Json.GetV(g, "players"))
        ' the rule tests that passed in the last test games (a failing or broken test is not a right answer)
        Dim tests As New List(Of Object)
        Try
            Dim tf = Path.Combine(work, "rule-tests.json")
            Dim lt = Path.Combine(work, "last-test.json")
            If File.Exists(tf) AndAlso File.Exists(lt) Then
                Dim res = HeadlessTest.TestResults(File.ReadAllText(lt))
                For Each o In If(Json.Arr(Json.GetV(Json.Obj(Json.Parse(File.ReadAllText(tf))), "tests")), New List(Of Object))
                    Dim t = Json.Obj(o)
                    Dim r = res.FirstOrDefault(Function(x) x.Id = Json.Str(t, "id"))
                    If r IsNot Nothing AndAlso r.Broken = "" AndAlso r.Fails = 0 AndAlso r.Games > 0 AndAlso Json.Str(t, "kind") <> "scenario" Then tests.Add(t)
                Next
            End If
        Catch
        End Try
        ' the deck size for each number of players is always a right answer
        Dim cards = If(Json.Arr(Json.GetV(g, "cards")), New List(Of Object)).Select(Function(o) Json.Obj(o)).Where(Function(c) c IsNot Nothing).ToList()
        Dim mn = CInt(Json.Num(pl, "min", 2)), mx = CInt(Json.Num(pl, "max", mn))
        If cards.Count > 0 Then
            For np = mn To mx
                Dim tot = 0
                For Each c In cards
                    Dim cnt = Json.GetV(c, "count")
                    If TypeOf cnt Is Double Then
                        tot += CInt(CDbl(cnt))
                    Else
                        Dim m = Json.Obj(cnt)
                        If m IsNot Nothing Then tot += CInt(If(TypeOf Json.GetV(m, np.ToString()) Is Double, CDbl(Json.GetV(m, np.ToString())), Json.Num(m, "default", 0)))
                    End If
                Next
                tests.Add(Json.NewObj("id", "ref-cards-" & np, "rule", tot & " cards with " & np & " players", "kind", "setup", "players", np.ToString(), "expect", "cardCount == " & tot))
            Next
        End If
        Dim fam = ""
        Try
            Dim af = Path.Combine(work, "analysis.json")
            If File.Exists(af) Then fam = Json.Str(Json.Obj(Json.Parse(File.ReadAllText(af))), "family")
        Catch
        End Try
        Dim refJ = Json.NewObj("id", "ref-" & slug, "name", p.Name, "families", If(fam = "", New List(Of Object), New List(Of Object) From {fam}),
                               "players", New List(Of Object) From {CDbl(mn), CDbl(mx)}, "tests", tests,
                               "cardNames", cards.Select(Function(c) CObj(AutoBuilder.RulesText0(Json.GetV(c, "name")))).ToList(), "kept", Date.Now.ToString("s"))
        File.WriteAllText(Path.Combine(dir, "ref.json"), Json.Stringify(refJ))
        Return tests.Count & " right answer(s) (rule tests that passed, and the deck size for every number of players)"
    End Function

    ''' <summary>A reference game whose cards are mostly named in this rulebook: its rules are the best example. (Nothing, Nothing) when none fits.</summary>
    Public Shared Function Closest(rulebook As String) As (File As String, Title As String)
        If Not Directory.Exists(Root()) Then Return (Nothing, Nothing)
        Dim t = If(rulebook, "").ToLowerInvariant()
        Dim best As (File As String, Title As String) = (Nothing, Nothing)
        Dim bestShare = 0.0
        For Each r In BenchEntries()
            Dim names = If(Json.Arr(Json.GetV(r, "cardNames")), New List(Of Object)).Select(Function(x) CStr(x).ToLowerInvariant().Trim()).Where(Function(x) x.Length >= 3).Distinct().ToList()
            If names.Count < 3 Then Continue For
            Dim found = names.Where(Function(n) Regex.IsMatch(t, "\b" & Regex.Escape(n) & "\b")).Count()
            Dim share = found / names.Count
            If share >= 0.6 AndAlso share > bestShare Then
                bestShare = share
                best = (Path.Combine(Json.Str(r, "dir"), "game.json"), Json.Str(r, "name") & " (your reference game)")
            End If
        Next
        Return best
    End Function
End Class
