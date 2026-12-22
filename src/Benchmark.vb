Option Strict On
Option Infer On
Imports System.IO
Imports System.Text
Imports System.Threading
Imports System.Threading.Tasks

''' <summary>The AI benchmark (1.17): builds 8 known games from their rulebooks (Samples\bench) with this PC's AI and scores
''' every step against the right answers — the kind of game, the number of players, the card numbers, whether the test games
''' end, how many rule tests it wrote, and how long it took. Shows where the AI goes wrong; meant to run overnight.</summary>
Public NotInheritable Class Benchmark
    Private Sub New()
    End Sub

    Public Class Result
        Public Id, Name As String
        Public Checks As New List(Of Tuple(Of String, Boolean, String)) ' what, passed, detail
        Public Minutes As Double
        Public Err As String = ""
        Public ReadOnly Property Score As Integer
            Get
                Return Checks.Where(Function(c) c.Item2).Count()
            End Get
        End Property
    End Class

    Public Shared Function BenchDir() As String
        Return Path.Combine(AppSettings.AppDir, "Samples", "bench")
    End Function

    Public Shared Function GameIds() As List(Of String)
        Dim f = Path.Combine(BenchDir(), "bench.json")
        If Not File.Exists(f) Then Return New List(Of String)
        Return If(Json.Arr(Json.GetV(Json.Obj(Json.Parse(File.ReadAllText(f))), "games")), New List(Of Object)).Select(Function(o) Json.Str(Json.Obj(o), "id")).ToList()
    End Function

    ''' <summary>Runs the benchmark; returns the report file. only = the game ids to build (Nothing = all).</summary>
    Public Shared Async Function RunAsync(s As AppSettings, engine As AiEngine, rulesEngine As AiEngine, only As IEnumerable(Of String), log As Action(Of String),
                                          ct As CancellationToken) As Task(Of String)
        Dim spec = Json.Obj(Json.Parse(File.ReadAllText(Path.Combine(BenchDir(), "bench.json"))))
        ' the Studio's benchmark games, then the designer's reference games (games they approved)
        Dim games = If(Json.Arr(Json.GetV(spec, "games")), New List(Of Object)).Select(Function(o) Json.Obj(o)).Concat(References.BenchEntries()).
            Where(Function(g) only Is Nothing OrElse only.Contains(Json.Str(g, "id"))).ToList()
        Dim root = Path.Combine(AppSettings.DataDir, "benchmark")
        Directory.CreateDirectory(root)
        Dim results As New List(Of Result)
        Dim k = 0
        For Each g In games
            ct.ThrowIfCancellationRequested()
            k += 1
            Dim r As New Result With {.Id = Json.Str(g, "id"), .Name = Json.Str(g, "name")}
            log?.Invoke("━━━━ Benchmark " & k & " of " & games.Count & ": " & r.Name)
            Dim dir = Path.Combine(root, r.Id)
            Try
                If Directory.Exists(dir) Then Directory.Delete(dir, True)
                Dim p = GameProject.Create(dir, r.Name)
                Directory.CreateDirectory(Path.Combine(dir, "sources"))
                File.Copy(Path.Combine(If(Json.Str(g, "dir") <> "", Json.Str(g, "dir"), BenchDir()), Json.Str(g, "file")), Path.Combine(dir, "sources", Json.Str(g, "file")))
                Dim gameLog As New StringBuilder()
                Dim ab As New AutoBuilder(s, p) With {.Engine = engine, .RulesEngine = rulesEngine, .MakeApp = False, .FixRounds = 3,
                                                      .Log = Sub(m)
                                                                 gameLog.AppendLine(m)
                                                                 log?.Invoke("  " & m)
                                                             End Sub}
                Dim t0 = Date.Now
                Try
                    Await ab.RunAsync(0, ct)
                Catch ex As Exception When Not TypeOf ex Is OperationCanceledException
                    r.Err = ex.Message
                End Try
                r.Minutes = (Date.Now - t0).TotalMinutes
                File.WriteAllText(Path.Combine(dir, "benchmark-log.txt"), gameLog.ToString())
                Score(g, p, r, log)
            Catch ex As Exception When Not TypeOf ex Is OperationCanceledException
                r.Err = ex.Message
            End Try
            results.Add(r)
            log?.Invoke("  → " & r.Score & " of " & r.Checks.Count & " checks" & If(r.Err <> "", " (stopped: " & r.Err & ")", ""))
        Next
        Return WriteReport(root, results, engine, rulesEngine)
    End Function

    ''' <summary>The checks of one built game against its right answers.</summary>
    Private Shared Sub Score(g As Dictionary(Of String, Object), p As GameProject, r As Result, log As Action(Of String))
        Dim work = Path.Combine(p.Folder, "autobuild")
        Dim aFile = Path.Combine(work, "analysis.json")
        Dim fam = If(File.Exists(aFile), Json.Str(Json.Obj(Json.Parse(File.ReadAllText(aFile))), "family"), "")
        Dim want = If(Json.Arr(Json.GetV(g, "families")), New List(Of Object)).Select(Function(x) CStr(x)).ToList()
        If want.Count > 0 Then r.Checks.Add(Tuple.Create("kind of game", want.Contains(fam), "AI: " & If(fam = "", "?", fam) & ", right: " & String.Join(" or ", want)))
        If Not File.Exists(p.GameFile) Then
            r.Checks.Add(Tuple.Create("rules written", False, "no rules"))
            Return
        End If
        Dim game = Json.Obj(Json.Parse(File.ReadAllText(p.GameFile)))
        Dim pl = Json.Obj(Json.GetV(game, "players"))
        Dim wp = If(Json.Arr(Json.GetV(g, "players")), New List(Of Object)).Select(Function(x) CInt(CDbl(x))).ToList()
        Dim mn = CInt(Json.Num(pl, "min")), mx = CInt(Json.Num(pl, "max"))
        r.Checks.Add(Tuple.Create("number of players", wp.Count = 2 AndAlso mn = wp(0) AndAlso mx = wp(1), "game: " & mn & "–" & mx & ", right: " & String.Join("–", wp)))
        Dim tests = LoadTests(Path.Combine(work, "rule-tests.json"))
        r.Checks.Add(Tuple.Create("rule tests written", tests >= 3, tests & " usable"))
        ' the right answers as rule tests, in the test games (they also show whether the games end)
        Dim rt = Path.Combine(AppSettings.AppDir, "Runtime", "www")
        Dim server As PlaytestServer = Nothing
        For port = s_port To s_port + 30
            Try
                server = New PlaytestServer(rt, p.GameDir, port) : server.Start() : Exit For
            Catch
                server = Nothing
            End Try
        Next
        If server Is Nothing Then r.Checks.Add(Tuple.Create("test games", False, "no free port")) : Return
        Try
            Dim job = Json.Stringify(Json.NewObj("tests", Json.GetV(g, "tests")), False)
            Dim rep = HeadlessTest.Run(server, 4, "easy", 180, log, "", job)
            Dim probs = HeadlessTest.Problems(rep).Split({vbLf}, StringSplitOptions.RemoveEmptyEntries).Where(Function(l) Not l.StartsWith("Rule test failed")).ToList()
            r.Checks.Add(Tuple.Create("test games end without errors", rep IsNot Nothing AndAlso probs.Count = 0, If(probs.Count = 0, "ok", String.Join(" / ", probs.Take(3)))))
            For Each t In HeadlessTest.TestResults(rep)
                r.Checks.Add(Tuple.Create(t.Rule, t.Broken = "" AndAlso t.Fails = 0 AndAlso (t.Kind <> "end" OrElse t.Games > 0),
                                          If(t.Broken <> "", t.Broken, If(t.Fails > 0, "false in " & t.Fails & " of " & t.Games & " games", "ok"))))
            Next
        Finally
            server.Stop()
        End Try
    End Sub
    Private Const s_port As Integer = 8930

    Private Shared Function LoadTests(f As String) As Integer
        Try
            If File.Exists(f) Then Return If(Json.Arr(Json.GetV(Json.Obj(Json.Parse(File.ReadAllText(f))), "tests")), New List(Of Object)).Count
        Catch
        End Try
        Return 0
    End Function

    Private Shared Function WriteReport(root As String, results As List(Of Result), engine As AiEngine, rulesEngine As AiEngine) As String
        Dim sb As New StringBuilder()
        Dim total = results.Sum(Function(r) r.Score), max = results.Sum(Function(r) r.Checks.Count)
        sb.AppendLine("AI benchmark — " & Date.Now.ToString("yyyy-MM-dd HH:mm") & " — Board Game Studio " & Updater.CurrentVersion.ToString(3))
        sb.AppendLine("AI: " & If(engine?.Name, "?") & If(rulesEngine IsNot Nothing, "; rules: " & rulesEngine.Name, ""))
        sb.AppendLine("Score: " & total & " of " & max & " checks (" & If(max = 0, 0, CInt(100.0 * total / max)) & "%), " & results.Sum(Function(r) r.Minutes).ToString("0") & " minutes")
        sb.AppendLine()
        For Each r In results
            sb.AppendLine(r.Name & ": " & r.Score & " of " & r.Checks.Count & ", " & r.Minutes.ToString("0") & " min" & If(r.Err <> "", " — stopped: " & r.Err, ""))
            For Each c In r.Checks
                sb.AppendLine("   " & If(c.Item2, "✔ ", "✖ ") & c.Item1 & " — " & c.Item3)
            Next
            sb.AppendLine()
        Next
        sb.AppendLine("Each game's own log: " & root & "\<game>\benchmark-log.txt")
        Dim f = Path.Combine(root, "report-" & Date.Now.ToString("yyyyMMdd-HHmm") & ".txt")
        File.WriteAllText(f, sb.ToString())
        ' one line per run, to compare models and versions
        File.AppendAllText(Path.Combine(root, "history.csv"), Date.Now.ToString("s") & ";" & Updater.CurrentVersion.ToString(3) & ";" & If(engine?.Name, "") & ";" &
                           If(rulesEngine?.Name, "") & ";" & total & ";" & max & ";" & results.Sum(Function(r) r.Minutes).ToString("0") & vbLf)
        Return f
    End Function
End Class
