Option Strict On
Option Infer On
Imports System.IO
Imports System.Windows.Forms

Public Module Program
    ''' <summary>Starts the Studio. Command line (for scripts):
    '''   BoardGameStudio --check  "C:\Games\mygame"     check the rules
    '''   BoardGameStudio --build  "C:\Games\mygame"     build the APK
    '''   BoardGameStudio --new    "C:\Games\mygame" "My Game"
    '''   BoardGameStudio --autobuild "C:\Games\mygame" [settings | ollama:MODEL | gguf:MODEL.gguf] [fromStep 1-6] [noapk]
    '''   BoardGameStudio --change "C:\Games\mygame" "what to change" [same AI choice]
    '''   BoardGameStudio --blueprint KIND [settings.json | example] game.json
    '''   BoardGameStudio --tools [repair]                download the tools into the tools folder
    '''   BoardGameStudio --ai-selftest cpu|gpu MODEL.gguf  load the built-in AI and ask one question</summary>
    ''' <summary>What the last run was doing when it closed by itself (Nothing = it ended normally).</summary>
    Friend LastRunDied As String

    <STAThread>
    Public Function Main(args As String()) As Integer
        If args.Length >= 1 AndAlso args(0).StartsWith("--") Then Return Cli(args)
        ErrorLog.Start()
        LastRunDied = Crash.Begin()
        AddHandler Application.ApplicationExit, Sub(o, e) Crash.EndOk()
        ' every unexpected error is written to data\logs and shown in plain words instead of closing the Studio
        Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException)
        AddHandler Application.ThreadException, Sub(o, e) ShowProblem("the window", e.Exception)
        AddHandler AppDomain.CurrentDomain.UnhandledException, Sub(o, e) ErrorLog.Problem("background", TryCast(e.ExceptionObject, Exception))
        AddHandler Threading.Tasks.TaskScheduler.UnobservedTaskException, Sub(o, e)
                                                                              ErrorLog.Problem("background task", e.Exception)
                                                                              e.SetObserved()
                                                                          End Sub
        Application.EnableVisualStyles()
        Application.SetCompatibleTextRenderingDefault(False)
#If NETCOREAPP Then
        Application.SetHighDpiMode(HighDpiMode.SystemAware)
#End If
        Application.Run(New MainForm())
        Crash.EndOk()
        Return 0
    End Function

    Private Function Cli(args As String()) As Integer
        Try
            Dim s = AppSettings.Load()
            LocalAi.Log = Sub(m) Console.WriteLine(m)
            AddHandler OnlineEngine.Waiting, Sub(m) Console.WriteLine(m)
            Select Case args(0)
                Case "--new"
                    Dim p = GameProject.Create(args(1), If(args.Length > 2, args(2), Path.GetFileName(args(1))))
                    Console.WriteLine("Created " & p.Folder)
                Case "--ask"
                    ' --ask <ai> "question" [picture]: one question to an AI (tests the online services)
                    Dim eng = CliEngine(s, args(1))
                    Dim ans = eng.AskAsync("You answer briefly.", args(2), "{}", If(args.Length > 3, args(3), Nothing), Nothing, Threading.CancellationToken.None).GetAwaiter().GetResult()
                    Console.WriteLine("ENGINE: " & eng.Name)
                    Console.WriteLine("ANSWER: " & ans)
                    Return 0
                Case "--check"
                    Dim p = GameProject.Load(args(1))
                    Dim L = RulesValidator.Check(File.ReadAllText(p.GameFile), p.GameDir)
                    For Each i In L : Console.WriteLine(i.ToString()) : Next
                    Console.WriteLine(L.Where(Function(x) x.IsError).Count() & " error(s), " & L.Where(Function(x) Not x.IsError).Count() & " warning(s)")
                    Return If(L.Any(Function(x) x.IsError), 1, 0)
                Case "--autobuild", "--change"
                    Dim p = GameProject.Load(args(1))
                    Dim aiArg = If(args(0) = "--change", If(args.Length > 3, args(3), "settings"), If(args.Length > 2, args(2), "settings"))
                    Dim eng = CliEngine(s, aiArg)
                    Dim ab As New AutoBuilder(s, p) With {.Engine = eng,
                        .Log = Sub(m) Console.WriteLine(m), .StageChanged = Sub(i, st) Console.WriteLine("[stage " & (i + 1) & " " & st & "]"), .MakeApp = Not args.Contains("noapk"),
                        .Progress = Sub(f, w) Console.WriteLine("[progress " & CInt(f * 100) & "% " & w & "]")}
                    ' BGS_ASKFIX: the answer a designer would give when a rule keeps failing (tests the question without a window)
                    Dim askAns = Environment.GetEnvironmentVariable("BGS_ASKFIX")
                    If askAns IsNot Nothing Then
                        ab.AskFix = Function(q)
                                        Console.WriteLine("❓ ASKED: " & q.Problem & " | AI found: " & q.Explanation & " | options: " & String.Join(" / ", q.Options))
                                        Return Threading.Tasks.Task.FromResult(If(askAns = "ignore", AutoBuilder.IgnoreAnswer, askAns))
                                    End Function
                    End If
                    If Environment.GetEnvironmentVariable("BGS_TESTS_ONLY") = "1" Then
                        ' only the rule tests of the game as it is (checks the test writing without a whole build)
                        ab.WriteTestsOnlyAsync(Threading.CancellationToken.None).GetAwaiter().GetResult()
                        Ai.Unload()
                        Return 0
                    End If
                    If args(0) = "--change" Then
                        ab.FixRounds = 3
                        ab.ChangeAsync(args(2), Threading.CancellationToken.None).GetAwaiter().GetResult()
                    Else
                        Dim from = If(args.Length > 3 AndAlso Integer.TryParse(args(3), Nothing), CInt(args(3)) - 1, 0)
                        ab.RunAsync(from, Threading.CancellationToken.None).GetAwaiter().GetResult()
                    End If
                    Console.WriteLine(If(ab.Success, "RESULT: OK", "RESULT: problems remain") & If(String.IsNullOrEmpty(ab.ApkPath), "", " · APK " & ab.ApkPath))
                    Ai.Unload()
                    Return If(ab.Success, 0, 2)
                Case "--merge-design"
                    ' design.json + a changes-only answer → merged design (what a design change does without the AI)
                    Dim cur = GameDesign.Load(args(1)).ToJson()
                    Dim notes As New List(Of String)
                    Dim n = AutoBuilder.MergeDesignChanges(cur, Json.Obj(Json.Parse(File.ReadAllText(args(2)))), notes)
                    Dim d = GameDesign.FromJson(cur)
                    d.Save(args(3))
                    Console.WriteLine(n & " change(s): " & String.Join(", ", notes))
                    Console.WriteLine(d.Describe())
                    Return 0
                Case "--autofix"
                    ' the quick fixes without the AI: game.json → fixed game.json (problems from the rules check)
                    Dim txt = File.ReadAllText(args(1))
                    Dim probs = String.Join(vbLf, RulesValidator.Check(txt, Path.GetDirectoryName(args(1))).Select(Function(i) i.ToString()))
                    Dim done As New List(Of String)
                    Dim fixedTxt = RulesAutoFix.TryFix(txt, probs, done)
                    If fixedTxt IsNot Nothing Then File.WriteAllText(args(2), fixedTxt)
                    Console.WriteLine(If(done.Count = 0, "nothing fixed", String.Join(vbLf, done)))
                    Return 0
                Case "--testcheck"
                    ' game.json + rule-tests.json: which tests can work with these rules
                    Dim g = Json.Obj(Json.Parse(File.ReadAllText(args(1))))
                    For Each o In If(Json.Arr(Json.GetV(Json.Obj(Json.Parse(File.ReadAllText(args(2)))), "tests")), New List(Of Object))
                        Dim why = AutoBuilder.TestProblem(Json.Obj(o), g)
                        Console.WriteLine(If(why = "", "ok   ", "out  ") & Json.Str(Json.Obj(o), "id") & If(why = "", "", " — " & why))
                    Next
                    Return 0
                Case "--benchmark"
                    ' --benchmark <ai> [id,id…]: builds the benchmark games with that AI and scores them
                    Dim eng = CliEngine(s, args(1))
                    Dim only = If(args.Length > 2, args(2).Split(","c).Select(Function(x) x.Trim()).ToList(), Nothing)
                    Dim rep = Benchmark.RunAsync(s, eng, Nothing, only, Sub(m) Console.WriteLine(m), Threading.CancellationToken.None).GetAwaiter().GetResult()
                    Console.WriteLine(File.ReadAllText(rep))
                    Return 0
                Case "--closest"
                    ' which sample game the AI gets as an extra example for a rulebook text file
                    Dim k = AutoBuilder.ClosestSample(File.ReadAllText(args(1)))
                    Console.WriteLine(If(k.File, "(none)") & If(k.Title Is Nothing, "", " — " & k.Title))
                    Dim fw = AutoBuilder.FamilyByWords(File.ReadAllText(args(1)))
                    Console.WriteLine("game type by its words: " & If(fw = "", "(none clear)", fw))
                    Return 0
                Case "--blueprint"
                    Dim kind = args(1)
                    Dim prm = If(args.Length > 3 AndAlso File.Exists(args(2)), Json.Obj(Json.Parse(File.ReadAllText(args(2)))), Blueprints.Example(kind))
                    For Each pr In Blueprints.Problems(kind, prm) : Console.WriteLine("problem: " & pr) : Next
                    Dim g = Blueprints.Generate(kind, Blueprints.Normalize(kind, prm), kind, Json.NewObj("en", kind, "el", kind))
                    Dim outF = args(args.Length - 1)
                    File.WriteAllText(outF, Json.Stringify(g))
                    Dim L = RulesValidator.Check(File.ReadAllText(outF))
                    For Each i In L : Console.WriteLine(i.ToString()) : Next
                    Return If(L.Any(Function(x) x.IsError), 1, 0)
                Case "--ai-selftest"
                    ' --ai-selftest cpu|gpu MODEL.gguf : loads the built-in AI exactly as the Studio does and asks for JSON
                    Dim gpu = args.Length > 1 AndAlso args(1) = "gpu"
                    Console.WriteLine("AI runs on: " & LocalAiEngine.ChooseBackend(gpu))
                    Dim mf = args(2)
                    Dim mm = Directory.GetFiles(Path.GetDirectoryName(Path.GetFullPath(mf)), "mmproj*.gguf").FirstOrDefault()
                    Using ai1 As New LocalAi(mf, mm, If(args.Contains("compress"), 8192, 4096), If(gpu, -1, 0), args.Contains("experts"), args.Contains("compress"), If(args.Contains("compress"), 4096, 0))
                        Console.WriteLine("Memory: " & ai1.ContextTokens & " tokens" & If(ai1.Compressed, " (compressed)", "") & " · " & Gguf.KvBytesPerToken(mf, True).ToString("0") & " bytes per token")
                        Dim a = ai1.AskAsync("You answer with JSON.", "Name two board games.", JsonGrammar.AnyObject, Nothing, 400, Nothing, Threading.CancellationToken.None).GetAwaiter().GetResult()
                        Console.WriteLine("Answer: " & a)
                        Json.Parse(a)
                        Console.WriteLine("Reads pictures: " & ai1.CanSee)
                        ' the kept start (prompt cache): the second question with the same long start reads only the new part
                        Dim book = "You answer with JSON." & vbLf & "=== RULEBOOK ===" & vbLf & String.Join(" ", Enumerable.Repeat("Each player draws a card, then plays one card and does what it says.", 40))
                        Dim sw = Diagnostics.Stopwatch.StartNew()
                        Dim a1 = ai1.AskAsync(book, "How many cards does a player draw? Reply {""draw"": number}.", JsonGrammar.AnyObject, Nothing, 60, Nothing, Threading.CancellationToken.None).GetAwaiter().GetResult()
                        Dim t1 = sw.ElapsedMilliseconds : sw.Restart()
                        Dim a2 = ai1.AskAsync(book, "How many cards does a player play? Reply {""play"": number}.", JsonGrammar.AnyObject, Nothing, 60, Nothing, Threading.CancellationToken.None).GetAwaiter().GetResult()
                        Dim t2 = sw.ElapsedMilliseconds
                        Json.Parse(a1) : Json.Parse(a2)
                        If args.Contains("bench2") Then
                            ' copying task (like the real build questions): list the cards of the rulebook as JSON
                            Dim rb = File.ReadAllText(args(Array.IndexOf(args, "bench2") + 1))
                            For Each tries In {1, 2}
                                sw.Restart()
                                Dim n2 = 0
                                Dim g0 = ai1.GuessedRight, t0 = ai1.GuessedTotal
                                Dim ans = ai1.AskAsync("You read board game rulebooks. Answer only with JSON." & vbLf & "=== RULEBOOK ===" & vbLf & rb,
                                                       "List every card of the rulebook with its exact text. Reply {""cards"": [{""name"": ""…"", ""count"": n, ""text"": ""…""}]}.",
                                                       JsonGrammar.AnyObject, Nothing, 900, Sub(t) n2 += 1, Threading.CancellationToken.None).GetAwaiter().GetResult()
                                Json.Parse(ans)
                                Console.WriteLine("Bench2: " & n2 & " pieces in " & sw.ElapsedMilliseconds & " ms · guesses right " & (ai1.GuessedRight - g0) & " of " & (ai1.GuessedTotal - t0))
                            Next
                        End If
                        If args.Contains("bench") Then
                            For Each tries In {1, 2}
                                sw.Restart()
                                Dim n = 0
                                ai1.AskAsync(book, "Write a long story about this game.", Nothing, Nothing, 300, Sub(t) n += 1, Threading.CancellationToken.None).GetAwaiter().GetResult()
                                Console.WriteLine("Bench: " & n & " pieces in " & sw.ElapsedMilliseconds & " ms")
                            Next
                        End If
                        Console.WriteLine("Cache: " & a1 & " (" & t1 & " ms) / " & a2 & " (" & t2 & " ms, reused " & ai1.LastReused & " tokens)")
                        If ai1.LastReused = 0 Then Throw New Exception("the kept start was not reused")
                        ' Stop: a long answer stopped after 1 s must end at once, and the AI must answer the next question
                        Using cts As New Threading.CancellationTokenSource(1000)
                            sw.Restart()
                            Dim stoppedOk = False
                            Try
                                ai1.AskAsync(book & " " & book, "Write a long story about this game.", Nothing, Nothing, 3000, Nothing, cts.Token).GetAwaiter().GetResult()
                            Catch ex As OperationCanceledException
                                stoppedOk = True
                            End Try
                            Console.WriteLine("Stop: " & If(stoppedOk, "stopped after " & sw.ElapsedMilliseconds & " ms", "NOT stopped"))
                            If Not stoppedOk OrElse sw.ElapsedMilliseconds > 4000 Then Throw New Exception("Stop did not stop the AI in time")
                        End Using
                        Dim aStop = ai1.AskAsync("You answer with JSON.", "Name one board game.", JsonGrammar.AnyObject, Nothing, 100, Nothing, Threading.CancellationToken.None).GetAwaiter().GetResult()
                        Json.Parse(aStop)
                        Console.WriteLine("After Stop: " & aStop)
                        If ai1.CanSee Then
                            Dim pic = Path.Combine(Path.GetTempPath(), "bgs-selftest.png")
                            Using b As New Drawing.Bitmap(64, 64)
                                Using g = Drawing.Graphics.FromImage(b) : g.Clear(Drawing.Color.Red) : End Using
                                b.Save(pic)
                            End Using
                            Dim a3 = ai1.AskAsync("You answer with JSON.", "What colour is this picture? Reply {""colour"": text}.", JsonGrammar.AnyObject, pic, 60, Nothing, Threading.CancellationToken.None).GetAwaiter().GetResult()
                            Dim a4 = ai1.AskAsync(book, "How many cards does a player draw? Reply {""draw"": number}.", JsonGrammar.AnyObject, Nothing, 60, Nothing, Threading.CancellationToken.None).GetAwaiter().GetResult()
                            Json.Parse(a3) : Json.Parse(a4)
                            Console.WriteLine("Picture: " & a3 & " · after it: " & a4)
                        End If
                    End Using
                    Console.WriteLine("AI SELFTEST OK")
                Case "--tools"
                    Dim st As New ToolSetup()
                    AddHandler st.Progress, Sub(m) Console.WriteLine(m)
                    st.InstallOrRepair(s, args.Contains("repair"), Threading.CancellationToken.None).GetAwaiter().GetResult()
                Case "--build"
                    Dim p = GameProject.Load(args(1))
                    Dim b As New AndroidBuilder(s, p) With {.Log = Sub(m) Console.WriteLine(m)}
                    Console.WriteLine("APK: " & b.Build())
                Case "--export"
                    ' --export GAMEFOLDER FILE.bgsgame [key]
                    Console.WriteLine("Exported " & GameArchive.Export(args(1), args(2), args.Contains("key")) & " files")
                Case "--import"
                    Console.WriteLine("Imported to " & GameArchive.Import(args(1), AppSettings.GamesDir))
                Case "--compile"
                    ' Game Maker design (design.json or an example name) -> game.json
                    Dim d = If(File.Exists(args(1)), GameDesign.Load(args(1)), GameDesign.Example(args(1)))
                    If args.Length > 3 AndAlso File.Exists(args(3)) Then ' --compile design.json game.json game-sheet.json: copies from the sheet
                        For Each ch In AutoBuilder.ApplySheetCounts(d, AutoBuilder.GameSheet.FromJson(Json.Obj(Json.Parse(File.ReadAllText(args(3))))))
                            Console.WriteLine("sheet: " & ch)
                        Next
                    End If
                    Dim gj = d.Compile(GameProject.Slug(Path.GetFileNameWithoutExtension(args(1))), Json.NewObj("en", args(1), "el", args(1)), Nothing)
                    For Each pr In d.Problems() : Console.WriteLine("problem: " & pr) : Next
                    File.WriteAllText(args(2), Json.Stringify(gj))
                    Dim L = RulesValidator.Check(File.ReadAllText(args(2)))
                    For Each i In L : Console.WriteLine(i.ToString()) : Next
                    Return If(L.Any(Function(x) x.IsError), 1, 0)
#If MONOCHECK Then
                Case "--print"
                    ' --print GAMEFOLDER OUT.pdf [el]
                    Console.WriteLine("Pages: " & New PrintAndPlay(GameProject.Load(args(1)), If(args.Contains("el"), "el", "en")).Make(args(2)))
                Case "--health"
                    ' --health GAMEFOLDER [games]
                    Dim hb As New AutoBuilder(s, GameProject.Load(args(1))) With {.Log = Sub(m) Console.WriteLine(m)}
                    For Each hi In hb.HealthCheckAsync(args.Contains("games"), Threading.CancellationToken.None).GetAwaiter().GetResult()
                        Console.WriteLine(hi.Level.ToUpperInvariant() & ": " & hi.Text)
                    Next
                Case "--webfiles"
                        Dim wp As New WebPublisher(s, GameProject.Load(args(1))) With {.Log = Sub(m) Console.WriteLine(m)}
                    For Each wf In wp.Files() : Console.WriteLine(wf.Item1 & "  " & New FileInfo(wf.Item2).Length) : Next
                    wp.Cleanup()
                Case "--findpage"
                    Dim rp As New RulebookPages(GameProject.Load(args(1)))
                    Dim pg = rp.Find(args(2))
                    Console.WriteLine(rp.Pages.Count & " page(s); found: " & If(pg Is Nothing, "(none)", pg.Label & " → " & pg.Image))
                Case "--qr"
                    Using b = QrCode.Encode(args(1)).ToBitmap(8) : b.Save(args(2)) : End Using
                Case "--random-designs"
                    Dim rnd As New Random(CInt(args(3)))
                    For k = 1 To CInt(args(2))
                        Dim d As New GameDesign()
                        d.Style = {"drawplay", "shed", "refill"}(rnd.Next(3))
                        d.MinPlayers = 2 : d.MaxPlayers = 2 + rnd.Next(4)
                        d.HandSize = 1 + rnd.Next(5) : d.DrawPerTurn = rnd.Next(3) : d.SetAside = rnd.Next(2)
                        d.MatchBy = {"colour", "value", "either"}(rnd.Next(3))
                        d.EndDeckEmpty = rnd.Next(2) = 0 : d.EndOneLeft = rnd.Next(2) = 0 : d.EndEmptyHand = rnd.Next(2) = 0 : d.EndPoints = If(rnd.Next(3) = 0, 10, 0)
                        d.Winner = GameDesign.Winners(rnd.Next(GameDesign.Winners.Length))(0)
                        d.Rounds = rnd.Next(3) = 0 : d.TokensToWin = 2
                        For c = 1 To 4 + rnd.Next(6)
                            d.Cards.Add(New DesignCard With {.NameEn = "Card " & c, .Count = 1 + rnd.Next(5), .Value = rnd.Next(10), .Colour = {"red", "blue", ""}(rnd.Next(3)),
                                        .Effect = GameDesign.Effects(rnd.Next(GameDesign.Effects.Length)).Id, .N = 1 + rnd.Next(3)})
                        Next
                        d.Save(Path.Combine(args(1), "d" & k & ".design.json"))
                        File.WriteAllText(Path.Combine(args(1), "d" & k & ".json"), Json.Stringify(d.Compile("rnd" & k, Json.NewObj("en", "R" & k), Nothing)))
                    Next
#End If
                Case "--extract"
                    Dim pt As New PdfTools(s) With {.Log = Sub(m) Console.WriteLine(m)}
                    Console.WriteLine(PdfTools.CleanText(pt.ExtractText(args(1), Path.ChangeExtension(args(1), ".txt"))).Length & " characters")
                Case "--detect"
                    Using b = ImageTools.Load(args(1))
                        Dim found = ImageTools.DetectCards(b, If(args.Length > 2, Integer.Parse(args(2)), 60))
                        If found.Count < 2 Then
                            Dim grid = ImageTools.DetectGrid(b)
                            If grid.Count >= 2 Then found = grid : Console.WriteLine("(cards side by side: " & grid.Count & " in a grid)")
                        End If
                        For Each r In found
                            Console.WriteLine(r.Name & ": " & String.Join(" ", r.P.Select(Function(q) CInt(q.X) & "," & CInt(q.Y))))
                            If args.Length > 3 Then
                                Using o = ImageTools.Warp(b, r, 360, CInt(360 * r.Size.Height / r.Size.Width))
                                    ImageTools.Save(o, Path.Combine(args(3), r.Name & ".jpg"))
                                End Using
                            End If
                        Next
                    End Using
#If MONOCHECK Then
                Case "--snapshot"
                    ' diagnostics: opens the window with a project and saves a picture of every tab
                    Application.EnableVisualStyles()
                    Dim f As New MainForm()
                    Dim outDir = If(args.Length > 2, args(2), ".")
                    Directory.CreateDirectory(outDir)
                    AddHandler f.Shown, Sub()
                                            f.OpenProject(args(1))
                                            If Environment.GetEnvironmentVariable("BGS_SNAP_BUSY") = "1" Then f.DemoProgress()
                                            If Environment.GetEnvironmentVariable("BGS_SNAP_UNCLEAR") = "1" Then f.DemoUnclear()
                                            If Environment.GetEnvironmentVariable("BGS_SNAP_RULEQ") = "1" Then f.DemoRuleQuestion()
                                            If Environment.GetEnvironmentVariable("BGS_SNAP_SHEET") = "1" Then f.DemoSheet()
                                            If Environment.GetEnvironmentVariable("BGS_SNAP_REVIEW") = "1" Then f.BeginInvoke(New Action(Sub() f.HomeRulesReview()))
                                            If Environment.GetEnvironmentVariable("BGS_SNAP_CARDS") = "1" Then
                                                Dim cr As New CardReview(GameProject.Load(args(1)))
                                                cr.StartPosition = FormStartPosition.Manual : cr.Location = f.Location : cr.Size = f.Size
                                                cr.Show(f)
                                            End If
                                            Dim t As New Timer() With {.Interval = 1500}
                                            Dim k = 0
                                            AddHandler t.Tick, Sub()
                                                                   Dim tc = f.Controls.OfType(Of SplitContainer)().First().Panel1.Controls.OfType(Of TabControl)().First()
                                                                   If k > 0 Then
                                                                       Using bmp As New Drawing.Bitmap(f.Width, f.Height)
                                                                           Using g = Drawing.Graphics.FromImage(bmp) : g.CopyFromScreen(f.Location, Drawing.Point.Empty, f.Size) : End Using
                                                                           bmp.Save(Path.Combine(outDir, "tab" & (k - 1) & ".png"))
                                                                       End Using
                                                                       ' long pages: also pictures further down (tabN-1.png, tabN-2.png…)
                                                                       Dim sc = AllControls(tc.SelectedTab).Concat({CType(tc.SelectedTab, Control)}).OfType(Of ScrollableControl)().Where(Function(c) c.AutoScroll AndAlso c.VerticalScroll.Visible).OrderByDescending(Function(c) c.Height).FirstOrDefault()
                                                                       If sc IsNot Nothing Then
                                                                           For part = 1 To 4
                                                                               Dim before = sc.VerticalScroll.Value
                                                                               sc.AutoScrollPosition = New Drawing.Point(0, before + sc.ClientSize.Height - 60)
                                                                               Application.DoEvents()
                                                                               If sc.VerticalScroll.Value = before Then Exit For
                                                                               f.Refresh() : Application.DoEvents()
                                                                               Using bmp As New Drawing.Bitmap(f.Width, f.Height)
                                                                                   Using g = Drawing.Graphics.FromImage(bmp) : g.CopyFromScreen(f.Location, Drawing.Point.Empty, f.Size) : End Using
                                                                                   bmp.Save(Path.Combine(outDir, "tab" & (k - 1) & "-" & part & ".png"))
                                                                               End Using
                                                                           Next
                                                                           sc.AutoScrollPosition = Drawing.Point.Empty
                                                                       End If
                                                                   End If
                                                                   If k >= tc.TabCount Then t.Stop() : f.Close() : Return
                                                                   tc.SelectedIndex = k
                                                                   k += 1
                                                               End Sub
                                            t.Start()
                                        End Sub
                    Application.Run(f)
#End If
                Case Else
                    Console.WriteLine("Unknown option " & args(0)) : Return 2
            End Select
            Return 0
        Catch ex As Exception
            Console.Error.WriteLine("Error: " & ex.Message & If(Environment.GetEnvironmentVariable("BGS_DEBUG") = "1", vbLf & ex.ToString(), ""))
            Return 1
        End Try
    End Function

    ''' <summary>settings = the AI chosen in Settings; ollama:MODEL; gguf:PATH (a model file; mmproj-*.gguf next to it is used for pictures).</summary>
    Private Iterator Function AllControls(c As Control) As IEnumerable(Of Control)
        For Each x As Control In c.Controls
            Yield x
            For Each y In AllControls(x) : Yield y : Next
        Next
    End Function

    Private Function CliEngine(s As AppSettings, arg As String) As AiEngine
        If arg.StartsWith("ollama:") Then
            s.AiMode = "ollama" : s.OllamaModel = arg.Substring(7)
        ElseIf arg.StartsWith("online:") Then
            ' online:gemini|anthropic|openai — key in BGS_ONLINE_KEY, optional address in BGS_ONLINE_URL and model in BGS_ONLINE_MODEL
            s.AiMode = "online" : s.OnlineProvider = arg.Substring(7)
            s.OnlineUrl = If(Environment.GetEnvironmentVariable("BGS_ONLINE_URL"), "")
            s.OnlineModel = If(Environment.GetEnvironmentVariable("BGS_ONLINE_MODEL"), "")
            s.OnlineKey = If(Environment.GetEnvironmentVariable("BGS_ONLINE_KEY"), "")
        ElseIf arg.StartsWith("gguf:") Then
            Dim f = arg.Substring(5)
            Dim mm = Directory.GetFiles(Path.GetDirectoryName(Path.GetFullPath(f)), "mmproj*.gguf").FirstOrDefault()
            Dim m As New ModelInfo With {.Id = "custom", .Title = Path.GetFileNameWithoutExtension(f), .File = Path.GetFileName(f), .SizeGB = New FileInfo(f).Length / 1.0E9, .ContextTokens = 16384}
            Return New CliLocal(f, mm, m)
        End If
        Return Ai.Create(s)
    End Function

    Private Class CliLocal
        Inherits AiEngine
        Private ReadOnly ai1 As LocalAi
        Private ReadOnly m As ModelInfo
        Public Sub New(f As String, mm As String, mi As ModelInfo)
            m = mi
            ai1 = New LocalAi(f, mm, mi.ContextTokens, 0)
        End Sub
        Public Overrides ReadOnly Property Name As String
            Get
                Return m.Title
            End Get
        End Property
        Public Overrides Sub FreePictureMemory()
            ai1.FreePictureReader()
        End Sub
        Public Overrides ReadOnly Property CanSee As Boolean
            Get
                Return ai1.CanSee
            End Get
        End Property
        Public Overrides ReadOnly Property ContextChars As Integer
            Get
                Return m.ContextTokens * 3
            End Get
        End Property
        Public Overrides Function AskAsync(system As String, user As String, schemaJson As String, imageFile As String, onToken As Action(Of String), ct As Threading.CancellationToken) As Threading.Tasks.Task(Of String)
            Dim g As String = Nothing
            If schemaJson IsNot Nothing Then g = If(schemaJson.Trim().Length <= 2, JsonGrammar.AnyObject, JsonGrammar.FromSchema(schemaJson))
            Return ai1.AskAsync(system, user, g, imageFile, 6000, onToken, ct)
        End Function
    End Class

    Private Sub ShowProblem(where As String, ex As Exception)
        ErrorLog.Problem(where, ex)
        Try
            MessageBox.Show("Something went wrong: " & ex.Message & vbLf & vbLf &
                            "The details were saved in the log. If it happens again, use Help → Report a problem.",
                            "Board Game Studio", MessageBoxButtons.OK, MessageBoxIcon.Warning)
        Catch
        End Try
    End Sub
End Module
