Option Strict On
Option Infer On
Imports System.Drawing
Imports System.IO
Imports System.Text
Imports System.Text.RegularExpressions
Imports System.Threading
Imports System.Threading.Tasks

''' <summary>"Build it for me": from the manuals in sources\ to a tested game, using a local Ollama model for the parts that need
''' understanding (reading the rules, naming pictures, writing and fixing the rules). Every step saves its result, so the
''' work can stop and continue, and every result can still be changed by hand afterwards.</summary>
Partial Public Class AutoBuilder
    Public Shared ReadOnly StageNames As String() = {
        "Read the manuals", "Understand the game", "Prepare the pictures", "Write the rules", "Test with computer players and fix", "Make the app"}

    Private ReadOnly S As AppSettings
    Private ReadOnly P As GameProject
    ''' <summary>The AI to use (built-in, Ollama or online). Required.</summary>
    Public Engine As AiEngine
    ''' <summary>Optional: a (stronger, online) AI that writes and fixes the rules; Nothing = Engine does everything.</summary>
    Public RulesEngine As AiEngine
    ''' <summary>True while the rules are written or fixed (then RulesEngine answers, if there is one).</summary>
    Private rulesPhase As Boolean
    ''' <summary>Optional: the independent checker (rule-by-rule check, rule tests); Nothing = Engine.</summary>
    Public CheckEngine As AiEngine
    ''' <summary>True while the checker works (then CheckEngine answers, else Engine — never RulesEngine, which wrote the rules).</summary>
    Private checkPhase As Boolean
    ''' <summary>The AI that answers now.</summary>
    Private ReadOnly Property CurrentEngine As AiEngine
        Get
            If checkPhase Then Return If(CheckEngine, Engine)
            Return If(rulesPhase AndAlso RulesEngine IsNot Nothing, RulesEngine, Engine)
        End Get
    End Property
    Public FixRounds As Integer = 5
    Public TestGames As Integer = 12
    Public MakeApp As Boolean = True
    Public Log As Action(Of String) = Sub(m) Debug.WriteLine(m)
    Public StageChanged As Action(Of Integer, String) = Sub(i, st) Debug.WriteLine(i & " " & st)
    Public Token As Action(Of String)
    ''' <summary>Progress of this run: 0…1 and what is happening now (called often, from any thread).</summary>
    Public Progress As Action(Of Double, String)
    ''' <summary>Called with the finished rules text; the UI puts it in the editor and applies the theme.</summary>
    Public RulesReady As Action(Of String)
    Public ApkPath As String
    Public Success As Boolean
    ''' <summary>Rules that may still differ from the rulebook after the check (empty = all match or not checked).</summary>
    Public RuleDifferences As New List(Of String)
    ''' <summary>A rule the rulebook leaves unclear: the question, the answers to choose from and the AI's guess.</summary>
    Public Class UnclearRule
        Public Question As String = ""
        Public Options As New List(Of String)
        Public Guess As String = ""
    End Class
    ''' <summary>Asks the person about unclear rules (returns one answer per question). Nothing = the AI decides.</summary>
    Public AskUser As Func(Of List(Of UnclearRule), Task(Of List(Of String)))
    ''' <summary>Things the play-test report finds worth a look (see PlayReport).</summary>
    Public PlayWarnings As New List(Of String)

    Private ct As CancellationToken

    ' ---- progress: every stage has a weight (how long it usually takes); only the stages of this run count ----
    Private Shared ReadOnly StageWeight As Double() = {0.04, 0.08, 0.12, 0.4, 0.26, 0.1}
    Private runStages As New List(Of Integer)
    Private curStage As Integer = -1

    Private Sub BeginStages(stages As IEnumerable(Of Integer))
        runStages = stages.ToList()
        curStage = -1
    End Sub

    ''' <summary>Moves the bar: frac = how far the current stage is (0…1).</summary>
    Private Sub StepTo(frac As Double, what As String)
        If Progress Is Nothing OrElse curStage < 0 Then Return
        Dim total = runStages.Sum(Function(i) StageWeight(i))
        If total <= 0 Then Return
        Dim before = runStages.Where(Function(i) i < curStage).Sum(Function(i) StageWeight(i))
        Dim f = (before + StageWeight(curStage) * Math.Max(0, Math.Min(1, frac))) / total
        Progress(Math.Max(0, Math.Min(1, f)), StageNames(curStage) & If(String.IsNullOrEmpty(what), "", " — " & what))
    End Sub

    Private Sub StageStart(i As Integer)
        curStage = i
        StageChanged(i, "running")
        StepTo(0, "")
    End Sub

    Public Sub New(settings As AppSettings, project As GameProject)
        S = settings : P = project
    End Sub

    Private ReadOnly Property Work As String
        Get
            Dim d = Path.Combine(P.Folder, "autobuild")
            Directory.CreateDirectory(d)
            Return d
        End Get
    End Property
    Private Function WorkFile(name As String) As String
        Return Path.Combine(Work, name)
    End Function

    ''' <summary>Which step to start from when continuing (the first one whose result is missing).</summary>
    Public Function FirstMissingStage() As Integer
        If Not File.Exists(WorkFile("manual.txt")) Then Return 0
        If Not File.Exists(WorkFile("analysis.json")) Then Return 1
        If Not File.Exists(WorkFile("pictures.json")) Then Return 2
        If Not File.Exists(WorkFile("rules-written.txt")) Then Return 3
        If Not File.Exists(WorkFile("tested.txt")) Then Return 4
        Return 5
    End Function

    Public Async Function RunAsync(fromStage As Integer, token As CancellationToken) As Task
        ct = token
        If Engine Is Nothing Then Throw New InvalidOperationException("No AI chosen.")
        ' the reading steps keep the AI's answers: a step whose input did not change is not asked again
        Dim realEngine = Engine, realRules = RulesEngine, realCheck = CheckEngine
        If CheckEngine IsNot Nothing Then CheckEngine = New CachedAiEngine(CheckEngine, WorkFile("ai-answers-check"))
        Dim saved = TryCast(Engine, CachedAiEngine)
        If saved Is Nothing Then saved = New CachedAiEngine(Engine, WorkFile("ai-answers")) : Engine = saved
        Dim savedRules As CachedAiEngine = Nothing
        If RulesEngine IsNot Nothing Then
            savedRules = New CachedAiEngine(RulesEngine, WorkFile("ai-answers-rules")) : RulesEngine = savedRules
            Say("The rules are written and fixed by the online AI; the rest by " & If(TypeOf realEngine Is LocalAiEngine, "the built-in AI", "the main AI") & ".")
        End If
        Try
            Await RunAllStages(fromStage, saved, savedRules)
        Finally
            Engine = realEngine : RulesEngine = realRules : CheckEngine = realCheck : rulesPhase = False : checkPhase = False
            If saved.Hits > 0 Then Say("⏩ " & saved.Hits & " AI answer(s) reused, because their input did not change (the button 'Forget the AI's answers' asks everything again).")
            SpeedTip(realEngine)
        End Try
    End Function

    ''' <summary>When the built-in AI wrote slowly, says once what would make it faster.</summary>
    Private Sub SpeedTip(eng As AiEngine)
        Dim le = TryCast(eng, LocalAiEngine)
        If le Is Nothing OrElse LocalAiEngine.LastSpeed <= 0 OrElse LocalAiEngine.LastSpeed >= 6 Then Return
        Dim sp = LocalAiEngine.LastSpeed.ToString("0.0")
        Dim tips As New List(Of String)
        Dim moe = ModelCatalog.ById("qwen3.5-35b-a3b")
        If moe IsNot Nothing AndAlso le.Model.Id <> moe.Id AndAlso Hardware.RamGB() >= 31 AndAlso le.Model.Id.Contains("27b") Then
            tips.Add("Settings → AI → " & moe.Title & ": several times faster on this PC (it keeps most of itself in the computer's memory), it reads rulebooks a little less well")
        End If
        If RulesEngine Is Nothing Then tips.Add("tick 'Write and fix the rules with the online AI' (Settings → AI): the slow parts go to the online AI")
        tips.Add("close programs that use the graphics card (games, browsers with videos) before a build")
        Say("🐢 The built-in AI wrote about " & sp & " words a second. Faster: " & String.Join("; or ", tips) & ".")
    End Sub

    ''' <summary>Deletes the saved AI answers of this game.</summary>
    Public Sub ForgetAiAnswers()
        CachedAiEngine.Forget(WorkFile("ai-answers"))
    End Sub

    Private Async Function RunAllStages(fromStage As Integer, saved As CachedAiEngine, Optional savedRules As CachedAiEngine = Nothing) As Task
        Dim oldManual = If(File.Exists(WorkFile("manual.txt")), File.ReadAllText(WorkFile("manual.txt")), Nothing)
        If fromStage <= 0 Then File.Delete(WorkFile("manual.txt"))
        Preflight(fromStage)
        BeginStages(Enumerable.Range(0, StageNames.Length).Where(Function(k) k >= fromStage AndAlso (k < 5 OrElse MakeApp)))
        For i = 0 To StageNames.Length - 1
            If i < fromStage Then StageChanged(i, "done") : Continue For
            If i = 5 AndAlso Not MakeApp Then StageChanged(i, "skipped") : Continue For
            ct.ThrowIfCancellationRequested()
            saved.Enabled = i <= 3
            If savedRules IsNot Nothing Then savedRules.Enabled = i <= 3
            rulesPhase = i = 3 OrElse i = 4
            StageStart(i)
            Say("━━ " & (i + 1) & ". " & StageNames(i))
            Try
                Select Case i
                    Case 0
                        Await Task.Run(Sub() ReadManuals(), ct)
                        Await ReadWithEyes()
                    Case 1
                        ' a different rulebook: the old decisions about unclear rules no longer apply
                        If oldManual IsNot Nothing AndAlso File.Exists(WorkFile("manual.txt")) AndAlso File.ReadAllText(WorkFile("manual.txt")) <> oldManual Then File.Delete(WorkFile("decisions.txt"))
                        RulebookFitCheck()
                        Await Understand()
                        Await FindUnclearRules()
                        Await MakeGameSheet()
                        Await MakeLedger()
                    Case 2 : Await Pictures()
                    Case 3 : Await WriteRules()
                    Case 4 : Await TestAndFix()
                    Case 5
                        ' an app was made before with other rules: this one gets a higher version, so phones install it as an update
                        If Directory.Exists(P.OutDir) Then
                            Dim prev = Directory.GetFiles(P.OutDir, "*.apk").OrderByDescending(Function(f) File.GetLastWriteTimeUtc(f)).FirstOrDefault()
                            If prev IsNot Nothing AndAlso (Not File.Exists(prev & ".rules") OrElse File.ReadAllText(prev & ".rules").Trim() <> AndroidBuilder.RulesHash(P)) Then
                                P.VersionCode += 1
                                Dim parts = P.VersionName.Split("."c)
                                Dim last As Integer
                                If parts.Length >= 2 AndAlso Integer.TryParse(parts(parts.Length - 1), last) Then parts(parts.Length - 1) = (last + 1).ToString() : P.VersionName = String.Join(".", parts)
                                P.Save()
                                Say("New app version " & P.VersionName & " (" & P.VersionCode & ").")
                            End If
                        End If
                        StepTo(0.05, "building the Android app")
                        Await Task.Run(Sub() ApkPath = New AndroidBuilder(S, P) With {.Log = Log}.Build(), ct)
                End Select
                If i = 0 OrElse i = 2 Then Engine.FreePictureMemory() ' the picture steps are over: give the memory back
                StepTo(1, "done")
                StageChanged(i, "done")
            Catch ex As OperationCanceledException
                StageChanged(i, "stopped") : Throw
            Catch ex As Exception
                StageChanged(i, "failed")
                Throw New Exception(StageNames(i) & ": " & ex.Message, ex)
            End Try
        Next
        ' when all is done: the bug and error check of the whole game (no new test games: they just ran)
        Try
            Health = Await HealthCheckAsync(False, ct)
            Dim bad = Health.Where(Function(h) h.Level = "bad").ToList(), warn = Health.Where(Function(h) h.Level = "warn").ToList()
            Say("🩺 Health check: " & If(bad.Count = 0 AndAlso warn.Count = 0, "everything is fine.", bad.Count & " problem(s), " & warn.Count & " thing(s) worth a look:" & vbLf &
                String.Join(vbLf, bad.Concat(warn).Select(Function(h) "  " & If(h.Level = "bad", "✖ ", "⚠ ") & h.Text))))
        Catch ex As Exception When Not TypeOf ex Is OperationCanceledException
            Say("  (the health check could not run: " & ex.Message & ")")
        End Try
    End Function

    ''' <summary>The health check made at the end of the last build (see HealthCheckAsync).</summary>
    Public Health As List(Of HealthItem)

    Private Sub Say(m As String)
        Log?.Invoke(m)
    End Sub

    ' ============================== 1. read ==============================
    Private Sub ReadManuals()
        Dim pt As New PdfTools(S) With {.Log = Sub(m) Debug.WriteLine(m)}
        Dim sb As New StringBuilder()
        Dim pageText As New Dictionary(Of String, Object)
        Dim srcs = P.Sources()
        Dim nSrc = 0
        For Each f In srcs
            ct.ThrowIfCancellationRequested()
            StepTo(nSrc / Math.Max(1, srcs.Count()), "reading " & Path.GetFileName(f))
            nSrc += 1
            Dim ext = Path.GetExtension(f).ToLowerInvariant()
            Dim baseName = Regex.Replace(Path.GetFileNameWithoutExtension(f), "[^\w\-]+", "_")
            Dim txt = ""
            Select Case ext
                Case ".pdf"
                    Say("Reading " & Path.GetFileName(f) & "…")
                    Dim raw = pt.ExtractText(f, Path.Combine(P.ExtractedDir, baseName & ".raw.txt"))
                    pageText(baseName) = raw.Split(ChrW(12)).Select(Function(x) CObj(CDbl(x.Trim().Length))).ToList()
                    txt = PdfTools.CleanText(raw)
                    Dim pagesDir = Path.Combine(P.ExtractedDir, baseName & "-pages")
                    If Not Directory.Exists(pagesDir) OrElse Directory.GetFiles(pagesDir, "page-*.png").Length = 0 Then pt.RenderPages(f, pagesDir, 150)
                    If txt.Replace("=== page ===", "").Trim().Length < 200 Then
                        If Engine IsNot Nothing AndAlso Engine.CanSee Then
                            ' the AI reads the scanned pages itself (better than OCR, also Greek) — see ReadWithEyes
                            Say("  The PDF has almost no text (scanned) — the AI will read its pages.")
                            scannedBooks.Add(baseName)
                            txt = ""
                        ElseIf S.TesseractPath <> "" AndAlso File.Exists(S.TesseractPath) Then
                            Say("  The PDF has almost no text (scanned) — reading it with OCR…")
                            Dim o As New StringBuilder()
                            For Each pg In Directory.GetFiles(pagesDir, "page-*.png").OrderBy(Function(x) x)
                                Dim pageTxt As String
                                Try
                                    pageTxt = pt.Ocr(pg, "eng+ell")
                                Catch
                                    pageTxt = pt.Ocr(pg, "eng") ' the Greek language pack is not installed
                                End Try
                                o.AppendLine(pageTxt).AppendLine("=== page ===")
                            Next
                            txt = PdfTools.CleanText(o.ToString())
                        Else
                            Say("  The PDF has almost no text (scanned). Install Tesseract OCR (Settings) to read scanned rulebooks.")
                        End If
                    End If
                    Try : pt.ExtractImages(f, Path.Combine(P.ExtractedDir, baseName & "-images")) : Catch ex As Exception : Say("  (no embedded pictures: " & ex.Message & ")") : End Try
                Case ".docx"
                    Say("Reading " & Path.GetFileName(f) & "…")
                    txt = DocxTools.ExtractText(f)
                    DocxTools.ExtractImages(f, Path.Combine(P.ExtractedDir, baseName & "-images"))
                Case ".txt", ".md"
                    txt = File.ReadAllText(f)
            End Select
            If txt.Trim() <> "" Then
                File.WriteAllText(Path.Combine(P.ExtractedDir, baseName & ".txt"), txt)
                sb.AppendLine("##### " & Path.GetFileName(f)).AppendLine(txt).AppendLine()
            End If
        Next
        File.WriteAllText(WorkFile("pagetext.json"), Json.Stringify(pageText, False))
        File.WriteAllText(WorkFile("manual.txt"), sb.ToString())
        Say("Rulebook text: " & sb.Length & " characters.")
    End Sub

    ''' <summary>Scanned PDFs whose pages the AI reads (set by ReadManuals).</summary>
    Private ReadOnly scannedBooks As New List(Of String)
    Private Shared ReadOnly PictureExts As String() = {".png", ".jpg", ".jpeg", ".bmp", ".webp", ".gif", ".tif", ".tiff"}
    Private Const PageSchema As String = "{""type"":""object"",""properties"":{""rules"":{""type"":""boolean""},""text"":{""type"":""string""}},""required"":[""rules"",""text""]}"

    ''' <summary>The AI reads rulebook pages from pictures: pages of scanned PDFs, and photos of rulebook pages among the
    ''' added pictures (card photos are left for the pictures step). Results are kept in autobuild\photo-pages.json.</summary>
    Private Async Function ReadWithEyes() As Task
        Dim cacheFile = WorkFile("photo-pages.json")
        Dim cache = If(File.Exists(cacheFile), Json.Obj(Json.Parse(File.ReadAllText(cacheFile))), New Dictionary(Of String, Object))
        Dim pageText = If(File.Exists(WorkFile("pagetext.json")), Json.Obj(Json.Parse(File.ReadAllText(WorkFile("pagetext.json")))), New Dictionary(Of String, Object))
        Dim todo As New List(Of Tuple(Of String, String)) ' picture, scanned book (or "" for a photo)
        For Each bn In scannedBooks
            Dim dir = Path.Combine(P.ExtractedDir, bn & "-pages")
            If Directory.Exists(dir) Then
                For Each pg In Directory.GetFiles(dir, "page-*.png").OrderBy(Function(x) x) : todo.Add(Tuple.Create(pg, bn)) : Next
            End If
        Next
        For Each f In P.Sources().Where(Function(x) PictureExts.Contains(Path.GetExtension(x).ToLowerInvariant()))
            todo.Add(Tuple.Create(f, ""))
        Next
        Dim sb As New StringBuilder()
        If todo.Count > 0 AndAlso Engine.CanSee Then
            Say("The AI looks for rulebook pages among " & todo.Count & " picture(s)…")
            Dim k = 0
            For Each t In todo
                ct.ThrowIfCancellationRequested()
                k += 1
                StepTo(0.2 + 0.75 * (k - 1) / todo.Count, "reading picture " & k & " of " & todo.Count)
                Dim key = Path.GetFileName(t.Item1) & "|" & New FileInfo(t.Item1).Length
                Dim entry = Json.Obj(Json.GetV(cache, key))
                If entry Is Nothing Then
                    Dim txt As String = "", said As Boolean
                    Try
                        ' JSON answer (forced by a grammar): free text from a small model can run away
                        Dim ans = Await Engine.AskAsync("You read pictures of board game rulebooks. Answer only with JSON.",
                            "Is this picture mainly a page of written game rules (paragraphs of text)? If yes, set ""rules"": true and write ALL of its text in ""text"", exactly as printed, " &
                            "in its own language, keeping headings and lists. If it is mainly cards, a board, components or artwork, set ""rules"": false and ""text"": """". " &
                            "Reply {""rules"": true|false, ""text"": ""…""}.",
                            PageSchema, ForAi(t.Item1, 1600), Token, ct)
                        Dim j = Json.Obj(Json.Parse(Ai.ExtractJson(ans)))
                        said = Json.GetV(j, "rules") IsNot Nothing AndAlso CBool(Json.GetV(j, "rules"))
                        txt = Regex.Replace(Json.Str(j, "text"), "[\x00-\x08\x0B\x0C\x0E-\x1F]", "").Trim()
                    Catch ex As Exception When Not TypeOf ex Is OperationCanceledException
                        Say("  could not read " & Path.GetFileName(t.Item1) & ": " & ex.Message) : Continue For
                    End Try
                    ' a rules page has real words on it
                    Dim isRules = said AndAlso txt.Count(Function(ch) Char.IsLetter(ch)) >= 60
                    entry = Json.NewObj("rules", isRules, "text", If(isRules, txt, ""), "book", t.Item2)
                    cache(key) = entry
                    File.WriteAllText(cacheFile, Json.Stringify(cache, False))
                End If
                If Json.GetV(entry, "rules") IsNot Nothing AndAlso CBool(Json.GetV(entry, "rules")) Then
                    sb.AppendLine("##### " & Path.GetFileName(t.Item1) & " (read from the picture)").AppendLine(Json.Str(entry, "text")).AppendLine()
                    ' a page full of rules text is not a card sheet (the pictures step skips it)
                    If t.Item2 <> "" AndAlso pageText.ContainsKey(t.Item2) Then
                        Dim counts = Json.Arr(pageText(t.Item2))
                        Dim n = CInt(Regex.Match(Path.GetFileNameWithoutExtension(t.Item1), "\d+").Value)
                        If counts IsNot Nothing AndAlso n - 1 < counts.Count Then counts(n - 1) = CDbl(Math.Max(1000, Json.Str(entry, "text").Length))
                    End If
                End If
            Next
            File.WriteAllText(WorkFile("pagetext.json"), Json.Stringify(pageText, False))
            If sb.Length > 0 Then Say("The AI read " & sb.ToString().Split(New String() {"##### "}, StringSplitOptions.RemoveEmptyEntries).Length & " rulebook page(s) from pictures.")
        ElseIf scannedBooks.Count > 0 Then
            Say("  The PDF is scanned and this AI cannot read pictures: choose a model that reads pictures, or install Tesseract OCR (Settings).")
        End If
        Dim manual = If(File.Exists(WorkFile("manual.txt")), File.ReadAllText(WorkFile("manual.txt")), "") & sb.ToString()
        If manual.Trim().Length < 100 Then Throw New Exception("No rulebook text was found. Add the rulebook (PDF, Word or text file, or photos of its pages) on step 2.")
        File.WriteAllText(WorkFile("manual.txt"), manual)
    End Function

    ''' <summary>A copy of the picture no larger than maxSide pixels for the AI to look at (fewer picture pieces to read:
    ''' much faster, and the AI sees the same). Small pictures are used as they are. Copies go to autobuild\ai-pics.</summary>
    Private Function ForAi(pic As String, maxSide As Integer) As String
        Try
            Dim dir = Path.Combine(Work, "ai-pics")
            Directory.CreateDirectory(dir)
            Dim key = Path.GetFileNameWithoutExtension(pic) & "-" & (New FileInfo(pic).Length Xor File.GetLastWriteTimeUtc(pic).Ticks).ToString("x") & "-" & maxSide & ".jpg"
            Dim small = Path.Combine(dir, key)
            If File.Exists(small) Then Return small
            Using b = ImageTools.Load(pic)
                If Math.Max(b.Width, b.Height) <= maxSide AndAlso Path.GetExtension(pic).ToLowerInvariant() <> ".webp" Then Return pic
                Using f = ImageTools.Fit(b, maxSide, maxSide)
                    ImageTools.Save(f, small, 90)
                End Using
            End Using
            Return small
        Catch
            Return pic
        End Try
    End Function

    ''' <summary>Pictures the AI found to be rulebook pages (not cards).</summary>
    Private Function RulebookPhotos() As List(Of String)
        Dim L As New List(Of String)
        Dim cacheFile = WorkFile("photo-pages.json")
        If Not File.Exists(cacheFile) Then Return L
        Dim cache = Json.Obj(Json.Parse(File.ReadAllText(cacheFile)))
        For Each f In P.Sources().Where(Function(x) PictureExts.Contains(Path.GetExtension(x).ToLowerInvariant()))
            Dim e = Json.Obj(Json.GetV(cache, Path.GetFileName(f) & "|" & New FileInfo(f).Length))
            If e IsNot Nothing AndAlso Json.GetV(e, "rules") IsNot Nothing AndAlso CBool(Json.GetV(e, "rules")) Then L.Add(f)
        Next
        Return L
    End Function

    ' ============================== checks before a long build ==============================
    ''' <summary>Things that would make a long build fail late are checked first: disk space and the browser the tests need.
    ''' (Graphics memory used by other programs is checked when the built-in AI starts.)</summary>
    Private Sub Preflight(fromStage As Integer)
        Dim warn As New List(Of String)
        Try
            Dim root = Path.GetPathRoot(Path.GetFullPath(P.Folder))
            Dim freeGB = New DriveInfo(root).AvailableFreeSpace / 1073741824.0
            If freeGB < 0.3 Then Throw New Exception("The disk " & root & " is full (" & freeGB.ToString("0.00") & " GB free). Free some space and press Continue.")
            If freeGB < 2 Then warn.Add("only " & freeGB.ToString("0.0") & " GB free on " & root & " — building an app needs about 1–2 GB")
        Catch ex As IOException
        Catch ex As UnauthorizedAccessException
        Catch ex As ArgumentException
        End Try
        If fromStage <= 4 AndAlso HeadlessTest.FindBrowser() Is Nothing Then warn.Add("Microsoft Edge or Google Chrome is needed for the test games (step 5)")
        If warn.Count > 0 Then Say("⚠ Before starting: " & String.Join("; ", warn) & ".")
    End Sub

    ''' <summary>Says early whether the rulebook fits the AI's memory whole, or will be summarised part by part.</summary>
    Private Sub RulebookFitCheck()
        If Not File.Exists(WorkFile("manual.txt")) Then Return
        Dim len = File.ReadAllText(WorkFile("manual.txt")).Length
        If len <= Budget Then
            Say("Rulebook: " & len.ToString("N0") & " characters — fits whole in the AI's memory (" & Budget.ToString("N0") & ").")
        Else
            Dim parts = CInt(Math.Ceiling(len / Math.Max(6000, Math.Min(20000, Budget \ 2))))
            Say("Rulebook: " & len.ToString("N0") & " characters — more than the AI's memory holds at once (" & Budget.ToString("N0") & "), so it is read in " & parts &
                " parts and summarised first (slower; small details can be lost). " &
                If(len > Budget * 3, "For a rulebook this long, a model with more memory or an online AI (Settings → AI, e.g. Gemini) gives better rules.", ""))
        End If
    End Sub

    ' ============================== 2. understand ==============================
    Private ReadOnly Property Budget As Integer
        Get
            ' the rulebook may use about half of what fits; the rest is instructions, examples and the answer
            Return Math.Max(8000, Engine.ContextChars \ 2 - 6000)
        End Get
    End Property

    ''' <summary>The rules text that fits the model: the whole manual, or a digest made part by part for long manuals.</summary>
    Private Async Function RulesText() As Task(Of String)
        book = Await RulesTextRaw()
        Return book
    End Function

    ''' <summary>The rulebook text of this run; questions that contain it get it moved to the start (see Ask).</summary>
    Private book As String = ""

    Private Async Function RulesTextRaw() As Task(Of String)
        Dim manual = File.ReadAllText(WorkFile("manual.txt"))
        If manual.Length <= Budget Then Return manual
        Dim dg = WorkFile("digest.txt")
        ' the summary belongs to one rulebook text: a changed rulebook (or a different size of AI memory) makes a new one
        Dim stamp = CachedAiEngine.KeyOf(Budget.ToString(), manual, "", Nothing, Nothing)
        If File.Exists(dg) AndAlso File.Exists(dg & ".key") AndAlso File.ReadAllText(dg & ".key").Trim() = stamp Then Return File.ReadAllText(dg)
        Say("The rulebook is long (" & manual.Length & " characters): summarising it part by part first…")
        Dim parts As New List(Of String)
        Dim size = Math.Max(6000, Math.Min(20000, Budget \ 2))
        Dim i = 0
        While i < manual.Length
            Dim len = Math.Min(size, manual.Length - i)
            Dim cut = manual.LastIndexOf(vbLf & vbLf, i + len - 1, Math.Min(len, 3000))
            If cut > i + len \ 2 AndAlso i + len < manual.Length Then len = cut - i
            parts.Add(manual.Substring(i, len))
            i += len
        End While
        Dim sb As New StringBuilder()
        For k = 0 To parts.Count - 1
            Say("  part " & (k + 1) & " of " & parts.Count)
            StepTo(0.8 * k / parts.Count, "summarising the long rulebook, part " & (k + 1) & " of " & parts.Count)
            Dim ans = Await Ask("You summarise board game rulebooks for a programmer. Keep every rule, exception, number, card and component. No story text.",
                                "Write all the game rules, components and numbers in this part of the rulebook as short bullet points:" & vbLf & vbLf & parts(k), False)
            sb.AppendLine(ans.Trim()).AppendLine()
        Next
        File.WriteAllText(dg, sb.ToString())
        File.WriteAllText(dg & ".key", stamp)
        Return sb.ToString()
    End Function

    ''' <summary>The newer game types whose rulebooks have tell-tale words: the type, or "" when no type is clear.</summary>
    Friend Shared Function CountWord(text As String, word As String, Optional cap As Integer = 6) As Integer
        ' whole words only ("route" is not in "throughout", "city" not in "CityState")
        Dim w = word.Trim()
        If w = "" Then Return 0
        Return Math.Min(cap, Regex.Matches(text, "(?<![\p{L}\d])" & Regex.Escape(w) & "(?![\p{L}\d])", RegexOptions.IgnoreCase).Count)
    End Function

    Friend Shared Function FamilyByWords(rules As String) As String
        Dim t = " " & If(rules, "").ToLowerInvariant() & " "
        Dim count = Function(words As String()) words.Sum(Function(w) CountWord(t, w, 4))
        Dim cards = count({" card", "cards"})
        Dim lines = count({"in a row", "in a line", "column", "diagonal", "horizontal", "vertical", "tic-tac", "grid"})
        Dim sheet = count({"score sheet", "scoresheet", "scorecard", "score card", "reroll", "re-roll", "roll again", "full house", "yahtzee", "kniffel", " box"})
        Dim draft = count({"pass the rest", "pass your hand", "pass the remaining", "draft", "to the left", "at the same time", "simultaneously"})
        Dim teams = count({"mission", " vote", "votes", " team", "spy", "spies", "traitor", "loyal", "leader", "approve", "reject"})
        If lines >= 4 AndAlso cards <= 2 Then Return "lines"
        If sheet >= 4 AndAlso cards <= 2 Then Return "dicesheet"
        If draft >= 3 AndAlso cards >= 2 Then Return "draft"
        If teams >= 8 Then Return "teams"
        Dim routes = count({"route", "routes", "ticket", "tickets", "train", "trains", "railway", "destination", "cities"})
        If routes >= 8 AndAlso cards >= 2 Then Return "routes"
        Return ""
    End Function

    Private Async Function Understand() As Task
        Dim rules = Await RulesText()
        Dim prompt = "Read this board game rulebook and describe the game as JSON." & vbLf &
            "family = the kind of game it is closest to:" & vbLf &
            "  drawplay: draw a card then play one card that has an effect (Love Letter)" & vbLf &
            "  shed: play a card matching the top of the discard pile or draw (UNO, Crazy Eights)" & vbLf &
            "  refill: play a card, then refill the hand (simple point or attack card games)" & vbLf &
            "  dice: push-your-luck dice game (Pig, Zombie Dice)" & vbLf &
            "  dungeon: heroes explore a map, fight monsters, find treasure (HeroQuest, Descent)" & vbLf &
            "  race: roll and move pieces along a track (Ludo, Snakes and Ladders, Goose)" & vbLf &
            "  trick: trick-taking card game (Hearts, Whist, Spades, Bridge)" & vbLf &
            "  sets: collect sets of cards for points from a market or by asking (Rummy, Go Fish)" & vbLf &
            "  draft: everyone picks a card at the same time and passes the rest of the hand (Sushi Go, 7 Wonders picking)" & vbLf &
            "  lines: put pieces on a grid to make a line (tic-tac-toe, Connect Four, Gomoku)" & vbLf &
            "  dicesheet: roll dice, keep some, reroll, fill a box of a score sheet (Yahtzee, Kniffel, Generala)" & vbLf &
            "  teams: secret teams, the leader picks a team for a mission, everyone votes (The Resistance, Avalon)" & vbLf &
            "  routes: claim routes between cities on a map with train cards, connect the cities on your tickets (Ticket to Ride)" & vbLf &
            "  deckbuild: buy cards from a market to improve your own deck (Dominion)" & vbLf &
            "  area: armies fight for areas of a map (Risk, Small World)" & vbLf &
            "  bluff: hidden roles, bluffing and claims of roles (Coup)" & vbLf &
            "  auction: bid money for items (For Sale, High Society, Modern Art)" & vbLf &
            "  workers: place workers on action spaces to get resources (Stone Age, Lords of Waterdeep)" & vbLf &
            "  coop: all players together against the game (Pandemic, Forbidden Island)" & vbLf &
            "  other: none of these" & vbLf &
            "simple = true when the game is small and its rules fit the family well." & vbLf &
            "components: every card / piece / die / board / token type with how many there are." & vbLf &
            "board.type: none, grid (squares), hex, or graph (named places joined by lines)." & vbLf &
            "setup, turn, end, winner: short plain sentences. hardParts: rules that will be hard for a computer version." & vbLf & vbLf &
            "=== RULEBOOK ===" & vbLf & rules
        StepTo(0.1, "the AI reads the rulebook")
        Dim a = Await AskJson("You are a board game expert. Answer only with JSON.", prompt, AnalysisSchema)
        ' a small model can miss the kind of game: when the rulebook clearly reads like one of the newer game types, use it
        Dim byWords = FamilyByWords(rules)
        If byWords <> "" AndAlso Json.Str(a, "family", "other") <> byWords Then
            Say("The AI said '" & Json.Str(a, "family", "other") & "', but the rulebook reads like a '" & byWords & "' game (" & Blueprints.Titles(byWords) & ") — using that.")
            a("family") = byWords
            a("simple") = False
        End If
        ' older fields used by the rest of the steps
        Dim fam = Json.Str(a, "family", "other")
        a("style") = If({"drawplay", "shed", "refill", "dice"}.Contains(fam), fam, "")
        If Json.Obj(Json.GetV(a, "players")) Is Nothing Then a("players") = Json.NewObj("min", 2.0, "max", 4.0)
        File.WriteAllText(WorkFile("analysis.json"), Json.Stringify(a))
        Say("Game: " & Json.Str(a, "title", P.Name) & " · " & Json.Str(a, "kind") & " · players " & Json.Num(Json.Obj(Json.GetV(a, "players")), "min") & "–" & Json.Num(Json.Obj(Json.GetV(a, "players")), "max") &
            " · family: " & Json.Str(a, "family", "other"))
        Dim comps = Json.Arr(Json.GetV(a, "components"))
        If comps IsNot Nothing Then Say("Components: " & String.Join(", ", comps.Take(25).Select(Function(c) Json.Str(Json.Obj(c), "name") & " ×" & Json.Num(Json.Obj(c), "count", 1))))
    End Function

    Private Const AnalysisSchema As String = "{""type"":""object"",""properties"":{" &
        """title"":{""type"":""object"",""properties"":{""en"":{""type"":""string""},""el"":{""type"":""string""}}}," &
        """players"":{""type"":""object"",""properties"":{""min"":{""type"":""integer""},""max"":{""type"":""integer""}}}," &
        """family"":{""enum"":[""drawplay"",""shed"",""refill"",""dice"",""dungeon"",""race"",""trick"",""sets"",""deckbuild"",""area"",""bluff"",""auction"",""workers"",""coop"",""draft"",""lines"",""dicesheet"",""teams"",""routes"",""other""]}," &
        """kind"":{""enum"":[""cards"",""dice"",""board"",""mixed""]},""simple"":{""type"":""boolean""}," &
        """components"":{""type"":""array"",""items"":{""type"":""object"",""properties"":{""name"":{""type"":""string""},""kind"":{""enum"":[""card"",""piece"",""tile"",""die"",""board"",""token""]},""count"":{""type"":""integer""},""notes"":{""type"":""string""}}}}," &
        """board"":{""type"":""object"",""properties"":{""type"":{""enum"":[""none"",""grid"",""hex"",""graph""]},""width"":{""type"":""integer""},""height"":{""type"":""integer""},""notes"":{""type"":""string""}}}," &
        """setup"":{""type"":""string""},""turn"":{""type"":""string""},""end"":{""type"":""string""},""winner"":{""type"":""string""}," &
        """hardParts"":{""type"":""array"",""items"":{""type"":""string""}}}}"

    ''' <summary>The game summary, or a minimal one when the reading steps never ran (a game made by hand or imported).</summary>
    Private Function AnalysisOrDefault() As Dictionary(Of String, Object)
        Return If(File.Exists(WorkFile("analysis.json")), Analysis(), Json.NewObj("title", Json.NewObj("en", P.Name, "el", P.Name)))
    End Function

    Private Function Analysis() As Dictionary(Of String, Object)
        Return Json.Obj(Json.Parse(File.ReadAllText(WorkFile("analysis.json"))))
    End Function

    ' ============================== 3. pictures ==============================
    Private Class Pic
        Public File As String
        Public Copies As Integer = 1
        Public Hash As ULong
        Public Colour As Integer()
        Public Name As String = ""
        Public Kind As String = "card"
        Public Text As String = ""
    End Class

    Private Async Function Pictures() As Task
        Dim pics As New List(Of Pic)
        Dim autoDir = Path.Combine(P.ImgDir, "auto")
        If Directory.Exists(autoDir) Then Directory.Delete(autoDir, True)
        Directory.CreateDirectory(autoDir)
        Dim exts = {".png", ".jpg", ".jpeg", ".bmp", ".webp", ".gif", ".tif", ".tiff"}
        Dim pageText = If(File.Exists(WorkFile("pagetext.json")), Json.Obj(Json.Parse(File.ReadAllText(WorkFile("pagetext.json")))), New Dictionary(Of String, Object))
        Dim candidates As New List(Of Tuple(Of String, String)) ' file, kind (photo/page/embedded)
        Dim rulePhotos = RulebookPhotos()
        For Each f In P.Sources().Where(Function(x) exts.Contains(Path.GetExtension(x).ToLowerInvariant()) AndAlso Not rulePhotos.Contains(x)) : candidates.Add(Tuple.Create(f, "photo")) : Next
        For Each kv In pageText
            Dim counts = Json.Arr(kv.Value)
            Dim dir = Path.Combine(P.ExtractedDir, kv.Key & "-pages")
            If counts Is Nothing OrElse Not Directory.Exists(dir) Then Continue For
            For Each pg In Directory.GetFiles(dir, "page-*.png").OrderBy(Function(x) x)
                Dim n = CInt(Regex.Match(Path.GetFileNameWithoutExtension(pg), "\d+").Value)
                ' pages with little text are card sheets or component pages; rulebook text pages are skipped
                If n - 1 < counts.Count AndAlso CDbl(counts(n - 1)) < 450 Then candidates.Add(Tuple.Create(pg, "page"))
            Next
        Next
        For Each d In Directory.GetDirectories(P.ExtractedDir, "*-images")
            For Each f In Directory.GetFiles(d).Where(Function(x) exts.Contains(Path.GetExtension(x).ToLowerInvariant())) : candidates.Add(Tuple.Create(f, "embedded")) : Next
        Next
        Say("Looking for cards and components in " & candidates.Count & " picture(s)…")
        Dim n0 = 0
        Await Task.Run(Sub()
            For Each c In candidates
                ct.ThrowIfCancellationRequested()
                If pics.Count >= 160 Then Exit For
                Try
                    Using b = ImageTools.Load(c.Item1)
                        If b.Width < 120 OrElse b.Height < 120 Then Continue For
                        Dim ar = Math.Max(b.Width, b.Height) / Math.Min(b.Width, b.Height)
                        If c.Item2 = "embedded" Then
                            ' a picture stored in the PDF: often one card's art on its own
                            If ar >= 1.2 AndAlso ar <= 1.9 AndAlso b.Width * b.Height < 6000000 Then AddPic(pics, b, CutRegion.FromRect(New RectangleF(0, 0, b.Width, b.Height)), autoDir, n0)
                            Continue For
                        End If
                        Dim found = ImageTools.DetectCards(b, 60, 0.5)
                        Dim good = found.Where(Function(r)
                                                   Dim sz = r.Size
                                                   Dim a2 = Math.Max(sz.Width, sz.Height) / Math.Max(1, Math.Min(sz.Width, sz.Height))
                                                   Return a2 >= 1.0 AndAlso a2 <= 2.0 AndAlso sz.Width * sz.Height > b.Width * b.Height * 0.005
                                               End Function).ToList()
                        If good.Count < 2 Then
                            ' cards lying side by side and touching (a photo of a laid-out set, a print sheet without gaps)
                            Dim grid = ImageTools.DetectGrid(b)
                            If grid.Count >= 2 Then good = grid
                        End If
                        If good.Count = 0 OrElse good.Count > 60 Then Continue For
                        If good.Count = 1 AndAlso c.Item2 = "page" AndAlso good(0).Size.Width * good(0).Size.Height > b.Width * b.Height * 0.6 Then Continue For ' a full-page frame
                        For Each r In good : AddPic(pics, b, r, autoDir, n0) : Next
                    End Using
                Catch ex As Exception When Not TypeOf ex Is OperationCanceledException
                    Say("  skipped " & Path.GetFileName(c.Item1) & ": " & ex.Message)
                End Try
            Next
                       End Sub, ct)
        Say(pics.Count & " different picture(s) cut out (" & pics.Sum(Function(x) x.Copies) & " including copies).")

        ' --- naming with a vision model ---
        Dim a = Analysis()
        Dim compNames = If(Json.Arr(Json.GetV(a, "components")), New List(Of Object)).Select(Function(x) Json.Str(Json.Obj(x), "name")).Where(Function(x) x <> "").ToList()
        If Engine.CanSee AndAlso pics.Count > 0 Then
            Say("Naming the pictures with " & Engine.Name & "…")
            Dim k = 0
            Dim nPics = pics.Count
            For Each pc In pics.ToList()
                ct.ThrowIfCancellationRequested()
                k += 1
                StepTo(0.3 + 0.65 * (k - 1) / Math.Max(1, nPics), "naming picture " & k & " of " & nPics)
                Try
                    Dim q = "This picture comes from the board game """ & Json.Str(a, "title", P.Name) & """. Known components: " & String.Join("; ", compNames.Take(60)) & "." & vbLf &
                            "What is it? Reply JSON {""name"": the component name (one of the known names if it matches, otherwise a short name), ""kind"": ""card""|""piece""|""tile""|""board""|""token""|""other"", ""text"": ALL the words printed on it, exactly as printed (name, number and its full rule text)}." & vbLf &
                            "Use ""other"" for photos of people, boxes, logos, decorations and rule diagrams."
                    Dim ans = Json.Obj(Json.Parse(Ai.ExtractJson(Await Engine.AskAsync("You look at pictures of board game parts and answer with JSON.", q, PicSchema, ForAi(pc.File, 896), Nothing, ct))))
                    pc.Name = Json.Str(ans, "name") : pc.Kind = Json.Str(ans, "kind", "card").ToLowerInvariant() : pc.Text = Json.Str(ans, "text")
                    If pc.Kind = "other" Then pics.Remove(pc) : File.Delete(pc.File)
                    If k Mod 10 = 0 Then Say("  " & k & " of " & pics.Count + (k - pics.Count))
                Catch ex As Exception When Not TypeOf ex Is OperationCanceledException
                    Say("  could not name " & Path.GetFileName(pc.File) & ": " & ex.Message)
                End Try
            Next
            ' give the files readable names
            Dim used As New HashSet(Of String)
            For Each pc In pics
                Dim nm = GameProject.Slug(If(pc.Name = "", "card", pc.Name))
                Dim fin = nm, i = 2
                While used.Contains(fin) : fin = nm & "_" & i : i += 1 : End While
                used.Add(fin)
                Dim dst = Path.Combine(autoDir, fin & ".jpg")
                If Not String.Equals(dst, pc.File, StringComparison.OrdinalIgnoreCase) Then
                    If File.Exists(dst) Then File.Delete(dst)
                    File.Move(pc.File, dst) : pc.File = dst
                End If
            Next
        ElseIf pics.Count > 0 Then
            Say("No vision model chosen: the pictures keep numbered names. (A vision model such as gemma3 or qwen2.5vl names them automatically.)")
        End If

        ' --- board picture ---
        If HasBoard(a) AndAlso Engine.CanSee Then
            Dim big = candidates.Select(Function(c) c.Item1).Distinct().Select(Function(f)
                                                                                   Try
                                                                                       Using b = ImageTools.Load(f) : Return Tuple.Create(f, b.Width * b.Height) : End Using
                                                                                   Catch
                                                                                       Return Tuple.Create(f, 0)
                                                                                   End Try
                                                                               End Function).OrderByDescending(Function(t) t.Item2).Take(6).ToList()
            For Each c In big
                Try
                    Dim ans = Json.Obj(Json.Parse(Ai.ExtractJson(Await Engine.AskAsync("You look at pictures and answer with JSON.", "Does this picture show the main game board of a board game (the whole board, seen from above)? Reply JSON {""board"": true or false}.", "{""type"":""object"",""properties"":{""board"":{""type"":""boolean""}}}", ForAi(c.Item1, 768), Nothing, ct))))
                    If TypeOf Json.GetV(ans, "board") Is Boolean AndAlso CBool(Json.GetV(ans, "board")) Then
                        Using b = ImageTools.Load(c.Item1), fit = ImageTools.Fit(b, 2000, 2000)
                            ImageTools.Save(fit, Path.Combine(P.ImgDir, "board.jpg"), 88)
                        End Using
                        Say("Board picture found: " & Path.GetFileName(c.Item1) & " → img/board.jpg")
                        Exit For
                    End If
                Catch ex As Exception When Not TypeOf ex Is OperationCanceledException
                End Try
            Next
        End If

        ' --- cover and in-app rulebook pages ---
        Dim firstPdf = P.Sources().FirstOrDefault(Function(f) Path.GetExtension(f).ToLowerInvariant() = ".pdf")
        If firstPdf IsNot Nothing OrElse rulePhotos.Count > 0 Then
            Dim pages As New List(Of String)
            If firstPdf IsNot Nothing Then
                Dim bn = Regex.Replace(Path.GetFileNameWithoutExtension(firstPdf), "[^\w\-]+", "_")
                Dim pagesDir = Path.Combine(P.ExtractedDir, bn & "-pages")
                If Directory.Exists(pagesDir) Then pages.AddRange(Directory.GetFiles(pagesDir, "page-*.png").OrderBy(Function(x) x))
            End If
            pages.AddRange(rulePhotos.OrderBy(Function(x) x)) ' photos of rulebook pages also go into the app's rulebook
            If pages.Count > 0 AndAlso Not File.Exists(Path.Combine(P.ImgDir, "cover.jpg")) Then
                Using b = ImageTools.Load(pages(0)), fit = ImageTools.Fit(b, 1200, 1600) : ImageTools.Save(fit, Path.Combine(P.ImgDir, "cover.jpg"), 85) : End Using
            End If
            Dim rulesDir = Path.Combine(P.GameDir, "rules")
            Directory.CreateDirectory(rulesDir)
            For Each old In Directory.GetFiles(rulesDir, "*.jpg") : File.Delete(old) : Next
            For i = 0 To Math.Min(pages.Count, 60) - 1
                Using b = ImageTools.Load(pages(i)), fit = ImageTools.Fit(b, 1400, 2200)
                    ImageTools.Save(fit, Path.Combine(rulesDir, "page-" & (i + 1).ToString("000") & ".jpg"), 80)
                End Using
            Next
        End If

        Dim list = pics.Select(Function(x) CObj(Json.NewObj("file", P.GameRel(x.File), "name", x.Name, "kind", x.Kind, "copies", CDbl(x.Copies), "text", x.Text))).ToList()
        File.WriteAllText(WorkFile("pictures.json"), Json.Stringify(list))
    End Function

    Private Sub AddPic(pics As List(Of Pic), b As Bitmap, r As CutRegion, dir As String, ByRef n As Integer)
        Dim sz = r.Size
        Dim w = 720, h = CInt(720 * sz.Height / Math.Max(1, sz.Width))
        If h > 1400 Then h = 1400
        Using o = ImageTools.Warp(b, r, w, Math.Max(64, h))
            Dim hs = AHash(o)
            Dim col = MeanColours(o)
            ' a copy has the same shape (hash) AND the same colours in every part of the card
            Dim same = pics.FirstOrDefault(Function(x) Hamming(x.Hash, hs) <= 6 AndAlso Enumerable.Range(0, col.Length).All(Function(i) Math.Abs(x.Colour(i) - col(i)) <= 18))
            If same IsNot Nothing Then same.Copies += 1 : Return
            n += 1
            Dim f = Path.Combine(dir, "pic" & n.ToString("000") & ".jpg")
            ImageTools.Save(o, f, 88)
            pics.Add(New Pic With {.File = f, .Hash = hs, .Colour = col})
        End Using
    End Sub

    ''' <summary>64-bit picture fingerprint (average hash) to find copies of the same card.</summary>
    Private Shared Function AHash(b As Bitmap) As ULong
        Using s = ImageTools.Resize(b, 8, 8)
            Dim v(63) As Integer, sum = 0
            For y = 0 To 7
                For x = 0 To 7
                    Dim c = s.GetPixel(x, y)
                    v(y * 8 + x) = (CInt(c.R) * 3 + CInt(c.G) * 6 + CInt(c.B)) \ 10 : sum += v(y * 8 + x)
                Next
            Next
            Dim avg = sum \ 64
            Dim h As ULong = 0
            For i = 0 To 63
                If v(i) > avg Then h = h Or (1UL << i)
            Next
            Return h
        End Using
    End Function
    ''' <summary>Average red, green and blue of a 4×4 grid of the picture (48 numbers).</summary>
    Private Shared Function MeanColours(b As Bitmap) As Integer()
        Using s = ImageTools.Resize(b, 4, 4)
            Dim v(47) As Integer
            For y = 0 To 3
                For x = 0 To 3
                    Dim c = s.GetPixel(x, y), k = (y * 4 + x) * 3
                    v(k) = c.R : v(k + 1) = c.G : v(k + 2) = c.B
                Next
            Next
            Return v
        End Using
    End Function
    Private Shared Function Hamming(a As ULong, b As ULong) As Integer
        Dim x = a Xor b, n = 0
        While x <> 0UL : x = x And (x - 1UL) : n += 1 : End While
        Return n
    End Function

    ' ============================== 4. rules ==============================
    Private Function PictureList() As String
        If Not File.Exists(WorkFile("pictures.json")) Then Return ""
        Dim L = Json.Arr(Json.Parse(File.ReadAllText(WorkFile("pictures.json"))))
        Dim sb As New StringBuilder()
        For Each o In L
            Dim d = Json.Obj(o)
            sb.AppendLine(Json.Str(d, "file") & If(Json.Str(d, "name") <> "", " = " & Json.Str(d, "name"), "") & If(Json.Num(d, "copies", 1) > 1, " (×" & Json.Num(d, "copies") & " copies found)", "") &
                          If(Json.Str(d, "text") <> "", " — text: " & Json.Str(d, "text"), ""))
        Next
        If File.Exists(Path.Combine(P.ImgDir, "board.jpg")) Then sb.AppendLine("img/board.jpg = the game board")
        Return sb.ToString()
    End Function

    ''' <summary>Card and dice games of the four Game Maker kinds go through the Game Maker (the most reliable way).</summary>
    Private Function IsSimple(a As Dictionary(Of String, Object)) As Boolean
        Return {"drawplay", "shed", "refill", "dice"}.Contains(Json.Str(a, "style")) AndAlso Not HasBoard(a)
    End Function

    ''' <summary>A real game board (small models sometimes invent one for card games, so the kind must agree).</summary>
    Private Shared Function HasBoard(a As Dictionary(Of String, Object)) As Boolean
        Dim bt = Json.Str(Json.Obj(Json.GetV(a, "board")), "type", "none")
        Return {"grid", "hex", "graph"}.Contains(bt) AndAlso Json.Str(a, "kind") <> "cards" AndAlso Json.Str(a, "kind") <> "dice" OrElse
               {"dungeon", "race", "area"}.Contains(Json.Str(a, "family"))
    End Function

    Private Async Function WriteRules() As Task
        Await PicturesVsBook()
        Dim a = Analysis()
        Dim rules = Await RulesText()
        Dim text As String = Nothing
        Dim fam = Json.Str(a, "family", "other")
        Dim source = ""
        StepTo(0.03, "the AI writes the rules")
        If IsSimple(a) Then
            Say("This game fits the Game Maker — writing a Game Maker design (more reliable).")
            text = Await WriteDesign(a, rules)
            If text IsNot Nothing Then source = "design"
        ElseIf Blueprints.Kinds.Contains(fam) Then
            Say("This is a '" & fam & "' game — filling in the ready-made " & fam & " game type (more reliable than writing rules).")
            text = Await WriteBlueprint(fam, a, rules)
            If text IsNot Nothing Then source = "blueprint"
        End If
        If text Is Nothing Then text = Await WriteFullRules(a, rules)
        ' only the file that made these rules stays; the others are kept aside as *.old.json
        For Each kv In {Tuple.Create("design", "design.json"), Tuple.Create("blueprint", "blueprint.json")}
            Dim f = Path.Combine(P.Folder, kv.Item2)
            If kv.Item1 <> source AndAlso File.Exists(f) Then File.Copy(f, Path.ChangeExtension(f, ".old.json"), True) : File.Delete(f)
        Next
        text = Finish(text, a)
        text = Await CheckAgainstBook(text, source, a, rules)
        File.WriteAllText(WorkFile("rules-written.txt"), Date.Now.ToString("s"))
        File.Delete(WorkFile("tested.txt"))
        ApplyRules(text)
        Await WriteRuleTests(text, rules)
    End Function

    ''' <summary>The AI fills in the settings of a ready-made game type (blueprint); the Studio makes the rules.</summary>
    Private Async Function WriteBlueprint(kind As String, a As Dictionary(Of String, Object), rules As String) As Task(Of String)
        Dim sb As New StringBuilder()
        sb.AppendLine("Fill in the settings of the ready-made '" & kind & "' game type so it plays like the game in the rulebook.")
        sb.AppendLine("Use the real names, numbers and cards from the rulebook. When the rulebook has something the settings cannot express, choose the closest setting.")
        sb.AppendLine().AppendLine("=== SETTINGS ===").AppendLine(Blueprints.Describe(kind))
        sb.AppendLine().AppendLine("=== EXAMPLE (a different game) ===").AppendLine(Json.Stringify(Blueprints.Example(kind)))
        If P.Notes.Trim() <> "" Then sb.AppendLine().AppendLine("Designer notes (follow them): " & P.Notes)
        sb.AppendLine().AppendLine("=== GAME SUMMARY ===").AppendLine(Json.Stringify(a))
        sb.AppendLine().AppendLine("=== PICTURES (use these file names for images) ===").AppendLine(PictureList())
        sb.AppendLine().AppendLine("=== RULEBOOK ===").AppendLine(rules)
        For attempt = 1 To 2
            Dim pj As Dictionary(Of String, Object)
            Try
                pj = Await AskJson("You turn board game rulebooks into game settings. Answer only with JSON.", sb.ToString(), Blueprints.Schema(kind))
            Catch ex As Exception When Not TypeOf ex Is OperationCanceledException
                Say("  " & ex.Message) : Continue For
            End Try
            Dim pr = Blueprints.Problems(kind, pj)
            If pr.Count > 0 AndAlso attempt = 1 Then
                Say("  the settings have problems, asking again: " & String.Join(" / ", pr.Take(6)))
                sb.AppendLine().AppendLine("Your previous settings had these problems — fix them: " & String.Join(" ", pr))
                Continue For
            End If
            Try
                Dim np = Blueprints.Normalize(kind, pj)
                Dim title = If(Json.Obj(Json.GetV(a, "title")), Json.NewObj("en", P.Name, "el", P.Name))
                Dim g = Blueprints.Generate(kind, np, GameProject.Slug(P.Name), title)
                File.WriteAllText(Path.Combine(P.Folder, "blueprint.json"), Json.Stringify(Json.NewObj("kind", kind, "settings", np)))
                Return Json.Stringify(g)
            Catch ex As Exception
                Say("  the settings could not be used: " & ex.Message)
            End Try
        Next
        Say("  falling back to writing the full rules.")
        Return Nothing
    End Function

    Private Async Function WriteDesign(a As Dictionary(Of String, Object), rules As String) As Task(Of String)
        Dim sb As New StringBuilder()
        sb.AppendLine("Describe this game for the Game Maker as JSON (copy the structure of the example exactly).")
        sb.Append(DesignHelp())
        sb.AppendLine(ReadCarefully)
        If P.Notes.Trim() <> "" Then sb.AppendLine("Designer notes (follow them): " & P.Notes)
        sb.AppendLine().AppendLine("=== EXAMPLE (Love Letter) ===").AppendLine(Json.Stringify(GameDesign.Example("loveletter").ToJson()))
        sb.AppendLine().AppendLine("=== GAME SUMMARY ===").AppendLine(Json.Stringify(a))
        sb.AppendLine().AppendLine("=== PICTURES ===").AppendLine(PictureList())
        sb.AppendLine().AppendLine("=== RULEBOOK ===").AppendLine(rules)
        For attempt = 1 To 2
            Dim dj = Await AskJson("You turn board game rulebooks into Game Maker designs. Answer only with JSON.", sb.ToString())
            Dim d As GameDesign
            Try
                d = GameDesign.FromJson(dj)
            Catch ex As Exception
                Say("  the design could not be read: " & ex.Message) : Continue For
            End Try
            Normalize(d)
            MatchPictures(d)
            Dim pr = d.Problems()
            If pr.Count > 0 AndAlso attempt = 1 Then
                Say("  the design has problems, asking again: " & String.Join(" / ", pr))
                sb.AppendLine().AppendLine("Your previous design had these problems — fix them: " & String.Join(" ", pr))
                Continue For
            End If
            Await WriteCustomCards(d, rules)
            UseSheetCounts(d)
            d.Save(Path.Combine(P.Folder, "design.json"))
            Dim title = Json.Obj(Json.GetV(a, "title"))
            Return Json.Stringify(d.Compile(GameProject.Slug(P.Name), If(title, Json.NewObj("en", P.Name, "el", P.Name)), Nothing))
        Next
        Say("  falling back to the full rules format.")
        Return Nothing
    End Function

    ''' <summary>Cards without a picture get the cut-out picture with the same name.</summary>
    Private Sub MatchPictures(d As GameDesign)
        If Not File.Exists(WorkFile("pictures.json")) Then Return
        Dim pics = Json.Arr(Json.Parse(File.ReadAllText(WorkFile("pictures.json")))).Select(Function(o) Json.Obj(o)).ToList()
        Dim norm = Function(x As String) Regex.Replace(If(x, "").ToLowerInvariant(), "[^a-z0-9α-ω]+", "")
        For Each c In d.Cards
            If c.Image <> "" AndAlso File.Exists(Path.Combine(P.GameDir, c.Image.Replace("/"c, Path.DirectorySeparatorChar))) Then Continue For
            Dim n = norm(c.NameEn)
            Dim hit = pics.FirstOrDefault(Function(pp) norm(Json.Str(pp, "name")) = n OrElse norm(Path.GetFileNameWithoutExtension(Json.Str(pp, "file"))) = n)
            If hit IsNot Nothing Then c.Image = Json.Str(hit, "file")
        Next
    End Sub

    Private Shared Sub Normalize(d As GameDesign)
        If Not {"drawplay", "shed", "refill", "dice"}.Contains(d.Style) Then d.Style = "drawplay"
        If Not GameDesign.Winners.Any(Function(w) w(0) = d.Winner) Then d.Winner = "highCard"
        If d.MinPlayers < 1 Then d.MinPlayers = 2
        If d.MaxPlayers < d.MinPlayers Then d.MaxPlayers = Math.Max(d.MinPlayers, 4)
        For Each c In d.Cards
            If Not GameDesign.Effects.Any(Function(e) e.Id = c.Effect) Then c.Effect = "none"
            If c.Count < 1 Then c.Count = 1
            If c.NameEn.Trim() = "" Then c.NameEn = "Card"
            If c.Effect = "custom" AndAlso c.CustomText.Trim() = "" Then c.CustomText = c.TextEn
        Next
        Dim names = d.Cards.Select(Function(c) c.NameEn.Trim().ToLowerInvariant()).ToList()
        For Each c In d.Cards
            Dim own = c.NameEn.Trim().ToLowerInvariant()
            c.MustPlayWith = c.MustPlayWith.Where(Function(n) names.Contains(n.Trim().ToLowerInvariant()) AndAlso n.Trim().ToLowerInvariant() <> own).ToList()
        Next
        For Each k In d.TokensByPlayers.Keys.ToList()
            If d.TokensByPlayers(k) < 1 Then d.TokensByPlayers.Remove(k)
        Next
        If d.FaceUpTwoPlayers < 0 OrElse d.MinPlayers > 2 Then d.FaceUpTwoPlayers = 0
    End Sub

    Private Const ReadCarefully As String =
        "Read the rulebook carefully and copy it exactly — do not simplify. Check each of these against the book:" & vbLf &
        "- how many players, and what changes with the number of players (cards removed or added, cards set aside face up, rounds to win);" & vbLf &
        "- every card: its count, its number and its full text. If the text is not exactly one of the effects, use effect ""custom"" and copy the card text into customText;" & vbLf &
        "- forced plays (""you must play/discard this card if…"") go in mustPlayWith;" & vbLf &
        "- how a round ends, who wins it, ties, and how many rounds win the game."

    ''' <summary>What the Game Maker design keys mean (for the AI).</summary>
    Private Shared Function DesignHelp() As String
        Dim sb As New StringBuilder()
        sb.AppendLine("Keys: style: drawplay | shed | refill | dice; minPlayers, maxPlayers; handSize (cards at start); drawPerTurn; setAside (cards removed face down at the start of each round);")
        sb.AppendLine("faceUpTwoPlayers (with exactly 2 players this many more cards are set aside face up; 0 = not used);")
        sb.AppendLine("matchBy: colour | value | either (for shed); end: {deckEmpty, oneLeft, emptyHand (true/false), points (number, 0 = not used)};")
        sb.AppendLine("winner: " & String.Join(" | ", GameDesign.Winners.Select(Function(w) w(0) & " (" & w(1) & ")")) & ";")
        sb.AppendLine("rounds (true/false), tokensToWin, tokensByPlayers (rounds to win by number of players, e.g. {""2"": 7, ""3"": 5}); dice: {count, sides, bust, goal} (only for dice);")
        sb.AppendLine("cards: one entry per KIND of card: {nameEn, nameEl (Greek), count (copies), countByPlayers (copies by number of players when it changes, e.g. {""5"": 2}), value (number on the card), colour,")
        sb.AppendLine("  fromPlayers (optional): the card is used only from this number of players on (e.g. 5 for a 5–8 player expansion card); then count = its copies in that bigger game.")
        sb.AppendLine("  Without fromPlayers: count = copies with the FEWEST players. Cards used only with more players (e.g. a 5–8 player expansion): count 0 and countByPlayers {""5"": copies} — never count 1 for them. When the number of copies changes with more players, give countByPlayers too. Check: the deck size for each number of players must be what the rulebook says.")
        sb.AppendLine("  A card that says ""name a number"" uses effect guessNumber; ""name a card"" uses guess.")
        sb.AppendLine("  endValue (optional): the value it counts as ONLY when hands are compared at the end of a round (e.g. 9.5 for a Princess that beats a 9 there); endBonus (optional): added to the hand value at the end of a round for each copy in front of its owner (e.g. 1 for the Count); trapFrom (effect trap only): names of the cards it answers.")
        sb.AppendLine("  image (from the picture list, or """"), effect, n, textEn, textEl, mustPlayWith (names of cards that force this card to be played when held together, e.g. [""King"", ""Prince""]), customText}.")
        sb.AppendLine("effect is one of:")
        For Each e In GameDesign.Effects
            sb.AppendLine("  " & e.Id & " — " & e.Title & If(e.UsesN, " (n = how many)", "") & If(e.TextEn <> "", ": " & e.TextEn.Replace("{n}", "n"), ""))
        Next
        sb.AppendLine("Prefer these ready, tested effects to ""custom"" whenever one does exactly what the card says (they handle protected players, players who are out and empty decks correctly).")
        sb.AppendLine("Use an effect only when it does EXACTLY what the card says. Otherwise use ""custom"" and put the card's full rule in customText (the Studio writes it).")
        sb.AppendLine("Write textEn/textEl (the card's real text) whenever it differs from the effect description.")
        Return sb.ToString()
    End Function

    ''' <summary>Removes what is not a step from AI-written ops: text lines (notes) and objects without "op", also inside
    ''' then / else / do / ifNone / default / cases and options. Returns the cleaned list.</summary>
    Friend Shared Function CleanOps(v As Object) As List(Of Object)
        Dim l = Json.Arr(v)
        If l Is Nothing Then Return Nothing
        Dim r As New List(Of Object)
        For Each x In l
            Dim d = Json.Obj(x)
            If d Is Nothing Then
                ' a list inside the list: its steps belong here
                Dim inner = CleanOps(x)
                If inner IsNot Nothing Then r.AddRange(inner)
                Continue For
            End If
            If Json.Str(d, "op") = "" Then Continue For
            For Each k In {"then", "else", "do", "ifNone", "default"}
                If d.ContainsKey(k) AndAlso Json.Arr(d(k)) IsNot Nothing Then d(k) = CleanOps(d(k))
            Next
            Dim cs = Json.Obj(Json.GetV(d, "cases"))
            If cs IsNot Nothing Then
                For Each ck In cs.Keys.ToList()
                    If Json.Arr(cs(ck)) IsNot Nothing Then cs(ck) = CleanOps(cs(ck))
                Next
            End If
            Dim opts = Json.Arr(Json.GetV(d, "options"))
            If opts IsNot Nothing Then
                For Each o In opts
                    Dim od = Json.Obj(o)
                    If od IsNot Nothing AndAlso Json.Arr(Json.GetV(od, "do")) IsNot Nothing Then od("do") = CleanOps(od("do"))
                Next
            End If
            r.Add(d)
        Next
        Return r
    End Function

    ''' <summary>Cards with effect "custom": the AI writes their ops in the rules format, checked one by one.</summary>
    Private Async Function WriteCustomCards(d As GameDesign, rules As String, Optional only As List(Of DesignCard) = Nothing, Optional notes As String = "") As Task
        Dim todo = If(only, d.Cards.Where(Function(c) c.Effect = "custom" AndAlso (c.Ops Is Nothing OrElse c.Ops.Count = 0)).ToList())
        If todo.Count = 0 Then Return
        Dim slug = GameProject.Slug(P.Name)
        Dim tt = Json.NewObj("en", P.Name, "el", P.Name)
        For Each c In todo : c.Ops = Nothing : Next
        Dim baseGame = d.Compile(slug, tt, Nothing)
        Dim gcards = Json.Arr(Json.GetV(baseGame, "cards")).Select(Function(o) Json.Obj(o)).ToList()
        Dim idOf = Function(c As DesignCard) Json.Str(gcards(d.Cards.IndexOf(c)), "id")
        ' examples: the ops the Studio made for the other cards
        Dim examples As New List(Of Object)
        For Each gc In gcards
            If gc.ContainsKey("onPlay") AndAlso examples.Count < 4 Then examples.Add(Json.NewObj("id", Json.GetV(gc, "id"), "onPlay", Json.GetV(gc, "onPlay")))
        Next
        Dim parts = Json.NewObj("zones", Json.GetV(baseGame, "zones"), "vars", Json.GetV(baseGame, "vars"), "playerVars", Json.GetV(baseGame, "playerVars"),
                                "procs", Json.GetV(baseGame, "procs"), "round", Json.GetV(baseGame, "round"),
                                "cardIds", gcards.Select(Function(gc) CObj(Json.Str(gc, "id") & " = " & Json.Str(Json.Obj(Json.GetV(gc, "name")), "en"))).ToList())
        Dim gameDir = P.GameDir
        Dim errorsFor = Function(test As GameDesign) As List(Of String)
                            Dim txt = Json.Stringify(test.Compile(slug, tt, Nothing))
                            Return RulesValidator.Check(txt, gameDir).Where(Function(i) i.IsError OrElse i.Text.StartsWith("unknown ")).Select(Function(i) i.ToString()).ToList()
                        End Function
        Dim baseErr = errorsFor(d).Count
        For i = 0 To todo.Count - 1 Step 4
            Dim batch = todo.Skip(i).Take(4).ToList()
            StepTo(0.4 + 0.25 * i / todo.Count, "special cards " & (i + 1) & "–" & (i + batch.Count) & " of " & todo.Count)
            Say("Writing the special rules of " & String.Join(", ", batch.Select(Function(c) c.NameEn)) & "…")
            Dim req As New StringBuilder()
            req.AppendLine("This game was made from the rulebook below. Some cards do something special: write each one's effect as ops for ""onPlay"" (me = the player who played it, card = the card).")
            req.AppendLine("Follow the card text and the rulebook EXACTLY. Use only the zones, variables and procs below (or add player variables in ""playerVars"").")
            req.AppendLine("If a card works at the end of the round (not when played), put those ops in ""roundEnd"": they run after the round winners are known (local ""ws"" = list of round winners; you may change it with set local ws).")
            req.AppendLine("A card that does nothing when played but counts later (e.g. ""if this card is in your discard pile…"", ""at the round's end…"") still needs ops: write them in ""roundEnd"" and mention its card id there (for example zone('discard', p) has a card of that type).")
            req.AppendLine("A card that works when ANOTHER player chooses its holder (e.g. ""if a player chooses you with a Guard…"") is a reaction: its ops run at that moment, while it is in the holder's hand. In them me = the holder, card = this card, chooser = the player who chose, by = the card they played (typeOf(by) == '<card id>'). End with {""op"": ""cancel""} to stop the rest of the chooser's card. Use chooser and by ONLY in such reaction cards.")
            req.AppendLine("Every step is a JSON object with ""op"" — no text lines or comments inside the lists.")
            req.AppendLine("A value saved with ""as"" or ""local"" exists only inside the ops where it was saved: roundEnd and other cards cannot read it. To remember something for later (e.g. the player a card chose), save it in a player variable (add it to ""playerVars"" and use set with player/var).")
            req.AppendLine("Reply JSON {""cards"": {""<card id>"": [ops]}, ""playerVars"": {}, ""roundEnd"": []}.")
            req.AppendLine().AppendLine("=== GAME PARTS ===").AppendLine(Json.Stringify(parts, False))
            req.AppendLine().AppendLine("=== HOW THE OTHER CARDS ARE WRITTEN ===").AppendLine(Json.Stringify(examples, False))
            req.AppendLine().AppendLine("=== CARDS TO WRITE ===")
            For Each c In batch
                req.AppendLine(idOf(c) & " (" & c.NameEn & ", value " & c.Value & "): " & If(c.CustomText.Trim() <> "", c.CustomText, c.TextEn))
            Next
            req.Append(Patterns.Block(String.Join(" ", batch.Select(Function(c) c.NameEn & " " & If(c.CustomText.Trim() <> "", c.CustomText, c.TextEn)))))
            If notes.Trim() <> "" Then req.AppendLine().AppendLine("=== WHAT WENT WRONG WITH THE LAST VERSION (fix it) ===").AppendLine(notes.Trim())
            req.AppendLine().AppendLine("=== RULEBOOK ===").AppendLine(rules)
            Dim extraNote = ""
            For attempt = 1 To 2
                Dim ans As Dictionary(Of String, Object)
                Try
                    ans = Await AskJson(RulesPrompt.SystemPrompt(False), req.ToString() & extraNote)
                Catch ex As Exception When Not TypeOf ex Is OperationCanceledException
                    Say("  " & ex.Message) : Exit For
                End Try
                Dim cardsAns = If(Json.Obj(Json.GetV(ans, "cards")), New Dictionary(Of String, Object))
                Dim pv = Json.Obj(Json.GetV(ans, "playerVars"))
                Dim re = CleanOps(Json.GetV(ans, "roundEnd"))
                ' player vars and round-end ops are kept only when they add no mistakes
                Dim keepPv = New Dictionary(Of String, Object)(d.ExtraPlayerVars)
                Dim keepRe = d.RoundEndOps
                If pv IsNot Nothing Then
                    For Each kv In pv
                        If Not d.ExtraPlayerVars.ContainsKey(kv.Key) Then d.ExtraPlayerVars(kv.Key) = kv.Value
                    Next
                End If
                If re IsNot Nothing AndAlso re.Count > 0 Then d.RoundEndOps = If(d.RoundEndOps, New List(Of Object)).Concat(re).ToList()
                If errorsFor(d).Count > baseErr Then d.ExtraPlayerVars = keepPv : d.RoundEndOps = keepRe
                Dim bad As New List(Of String)
                For Each c In batch
                    If c.Ops IsNot Nothing Then Continue For
                    Dim ops = CleanOps(Json.GetV(cardsAns, idOf(c)))
                    ' a card that works only at the round's end (or while in the discard pile) may have nothing to do when played
                    If (ops Is Nothing OrElse ops.Count = 0) AndAlso re IsNot Nothing AndAlso re.Count > 0 AndAlso Json.Stringify(re, False).Contains(idOf(c)) Then
                        ops = New List(Of Object) From {Json.NewObj("op", "log", "text", Json.NewObj("en", c.NameEn & " works at the end of the round.", "el", c.NameEl & ": ισχύει στο τέλος του γύρου."))}
                    End If
                    If ops Is Nothing OrElse ops.Count = 0 Then bad.Add(idOf(c) & ": no ops were written (if it works only at the round's end, use roundEnd and name the card id there)") : Continue For
                    c.Ops = ops
                    Dim errs = errorsFor(d)
                    If errs.Count > baseErr Then
                        bad.Add(idOf(c) & ": " & String.Join(" / ", errs.Take(5)))
                        c.Ops = Nothing
                    End If
                Next
                If bad.Count = 0 Then Exit For
                If attempt = 1 Then
                    Say("  some special rules have mistakes, asking again: " & String.Join(" | ", bad.Take(4)))
                    extraNote = vbLf & "Your previous answer had these mistakes — fix them: " & String.Join(" | ", bad)
                Else
                    Say("  ⚠ could not write: " & String.Join(" | ", bad))
                End If
            Next
        Next
    End Function

    ' ============================== check against the rulebook ==============================
    Private Const CheckSchema As String = "{""type"":""object"",""properties"":{""mismatches"":{""type"":""array"",""maxItems"":20,""items"":{""type"":""object"",""properties"":{""what"":{""type"":""string"",""maxLength"":60},""book"":{""type"":""string"",""maxLength"":220},""built"":{""type"":""string"",""maxLength"":220}},""required"":[""what"",""book"",""built""]}}},""required"":[""mismatches""]}"

    ''' <summary>The game as built, in plain words.</summary>
    Private Function DescribeBuilt(text As String, source As String) As String
        Dim dj = Path.Combine(P.Folder, "design.json")
        Dim bp = Path.Combine(P.Folder, "blueprint.json")
        If source = "design" AndAlso File.Exists(dj) Then Return GameDesign.Load(dj).Describe()
        If source = "blueprint" AndAlso File.Exists(bp) Then
            Dim b = Json.Obj(Json.Parse(File.ReadAllText(bp)))
            Return "Game type '" & Json.Str(b, "kind") & "'. What the settings mean:" & vbLf & Blueprints.Describe(Json.Str(b, "kind")) & vbLf & "Settings used:" & vbLf & Json.Stringify(Json.GetV(b, "settings"))
        End If
        Dim t = text
        If t.Length > 40000 Then t = t.Substring(0, 40000) & " …"
        Return "The game rules (JSON rules format):" & vbLf & t
    End Function

    Private Async Function FindDifferences(built As String, rules As String, Optional onlyRules As HashSet(Of String) = Nothing) As Task(Of List(Of String))
        ' with the numbered rule list, the rules are checked one by one (that covers the whole rulebook), so the whole-game
        ' check is not asked as well (on a slow PC it took 15 minutes); the deck sizes are checked by counting
        If LoadLedger().Count > 0 Then
            Dim LL As New List(Of String)
            Dim sh = LoadSheet()
            If sh IsNot Nothing AndAlso onlyRules Is Nothing Then
                ' copies come from the game sheet (the AI's fix could not change them), so this is for the designer
                Dim tw = sh.TotalsWarning(rules)
                If tw <> "" Then Say("⚠ Deck size: " & tw & " Fix the copies in the game sheet (delete autobuild\game-sheet.json and press Build my game: the sheet is made again and shown to you).")
            End If
            Dim wasCheck0 = checkPhase
            checkPhase = True
            Try
                For Each ln In Await CheckLedger(built, onlyRules)
                    If Not LL.Contains(ln) Then LL.Add(ln)
                Next
            Finally
                checkPhase = wasCheck0
            End Try
            Return LL
        End If
        Dim q As New StringBuilder()
        q.AppendLine("A phone version of a board game was made from the rulebook below. Compare THE GAME AS BUILT with the RULEBOOK and list every rule that differs.")
        q.AppendLine("Check: number of players; what changes with the number of players (cards, setup, rounds to win); setup; what a turn is; EVERY card (count, number, effect, ""must play"" rules);")
        q.AppendLine("how a round ends and who wins it, ties, how the game is won.")
        q.AppendLine("When the text printed on the card pictures is given (after the rulebook), also check every card against what is printed on it, and follow the decisions about unclear rules.")
        q.AppendLine("Ignore looks, pictures, Greek names, and things the phone does itself (shuffling, dealing, showing cards). Only list real differences you can point to in the rulebook; never list a rule the game already follows. An empty list means everything matches.")
        q.AppendLine("The same rule in other or shorter words is NOT a difference. List a rule only if a player would actually play differently in the app than with the real cards. The deck size for each number of players is listed — compare it with the rulebook.")
        q.AppendLine("Reply JSON {""mismatches"": [{""what"": ""the rule (e.g. Countess, setup, rounds to win)"", ""book"": ""what the rulebook says"", ""built"": ""what the game does""}]}.")
        q.AppendLine().AppendLine("=== THE GAME AS BUILT ===").AppendLine(built)
        q.AppendLine().AppendLine("=== RULEBOOK ===").AppendLine(rules)
        Dim ans = Await AskJson("You check board game apps against their rulebooks. Answer only with JSON.", q.ToString(), CheckSchema)
        Dim L As New List(Of String)
        For Each o In If(Json.Arr(Json.GetV(ans, "mismatches")), New List(Of Object))
            Dim m = Json.Obj(o)
            If m Is Nothing OrElse Json.Str(m, "book").Trim() = "" Then Continue For
            ' "the rulebook says R7": a small model copies a rule number instead of the rule; the numbered rules are checked one by one below
            If Regex.IsMatch(Json.Str(m, "book").Trim(), "^\(?R\d+\)?\.?$", RegexOptions.IgnoreCase) Then Continue For
            ' the same words on both sides is not a difference
            Dim key = Function(x As String) Regex.Replace(x.ToLowerInvariant().Replace("rulebook says", "").Replace("–", " to ").Replace("-", " to "), "[^\p{L}\p{N}]+", "")
            If key(Json.Str(m, "book")) = key(Json.Str(m, "built")) Then Continue For
            ' the AI sometimes lists a rule and then writes that it matches
            Dim builtSays = Json.Str(m, "built")
            If Regex.IsMatch(builtSays, "\((?:this |it )?match(?:es)?\b|\bactually a match\b|\bthis matches\b|\bmatches the (?:rule)?book\b", RegexOptions.IgnoreCase) Then Continue For
            Dim line = Json.Str(m, "what").Trim() & ": the rulebook says " & Json.Str(m, "book").Trim().TrimEnd("."c) & "; the game: " & Json.Str(m, "built").Trim().TrimEnd("."c) & "."
            If Not L.Contains(line) Then L.Add(line)
        Next
        Return L
    End Function

    ''' <summary>The AI compares the built game with the rulebook; one fix round for what differs; what is left is reported.</summary>
    Private Async Function CheckAgainstBook(text As String, source As String, a As Dictionary(Of String, Object), rules As String) As Task(Of String)
        RuleDifferences.Clear()
        Dim reportFile = WorkFile("rule-check.txt")
        If File.Exists(reportFile) Then File.Delete(reportFile)
        Say("Checking the rules against the rulebook…")
        StepTo(0.66, "checking against the rulebook")
        Dim diffs As List(Of String)
        Try
            diffs = Await FindDifferences(DescribeBuilt(text, source), rules)
        Catch ex As Exception When Not TypeOf ex Is OperationCanceledException
            Say("  the check could not run: " & ex.Message) : Return text
        End Try
        If diffs.Count = 0 Then
            Say("✔ The rules match the rulebook.")
            File.WriteAllText(reportFile, "All rules match the rulebook." & vbLf)
            Return text
        End If
        Say("Found " & diffs.Count & " difference(s) from the rulebook:" & vbLf & String.Join(vbLf, diffs.Select(Function(x) "  • " & x)))
        Say("Fixing them…")
        StepTo(0.76, "fixing " & diffs.Count & " difference(s)")
        Dim keep = SaveSources()
        Dim fixedText As String = Nothing
        Dim after As List(Of String) = Nothing
        Try
            fixedText = Finish(Await ChangeText("Make the game follow the rulebook exactly. These rules differ from the rulebook:" & vbLf &
                                                String.Join(vbLf, diffs.Select(Function(x) "- " & x)), a, rules), a)
            StepTo(0.9, "checking again")
            after = Await FindDifferences(DescribeBuilt(fixedText, source), rules, RuleIdsIn(String.Join(vbLf, diffs)))
        Catch ex As Exception When Not TypeOf ex Is OperationCanceledException
            Say("  the fix did not work: " & ex.Message)
        End Try
        If fixedText Is Nothing OrElse after Is Nothing OrElse after.Count > diffs.Count Then
            RestoreSources(keep)
            after = diffs
            fixedText = text
            Say("  keeping the first version.")
        End If
        RuleDifferences.AddRange(after)
        If after.Count = 0 Then
            Say("✔ Fixed: the rules now match the rulebook.")
            File.WriteAllText(reportFile, "All rules match the rulebook (after one fix)." & vbLf)
        Else
            Say("⚠ " & after.Count & " rule(s) may still differ from the rulebook:" & vbLf & String.Join(vbLf, after.Select(Function(x) "  • " & x)) & vbLf &
                "  You can fix them with 'Tell the AI what's wrong'.")
            File.WriteAllText(reportFile, String.Join(vbLf, after) & vbLf)
        End If
        Return fixedText
    End Function

    Private Function SaveSources() As Dictionary(Of String, String)
        Dim d As New Dictionary(Of String, String)
        For Each f In {"design.json", "blueprint.json"}
            Dim pth = Path.Combine(P.Folder, f)
            If File.Exists(pth) Then d(pth) = File.ReadAllText(pth)
        Next
        Return d
    End Function

    Private Shared Sub RestoreSources(d As Dictionary(Of String, String))
        For Each kv In d
            File.WriteAllText(kv.Key, kv.Value)
        Next
    End Sub

    ''' <summary>Sample games for kinds of game the Love Letter example does not show, with words in a rulebook that point to them.</summary>
    Private Shared ReadOnly KindSamples As (File As String, Title As String, Words As String())() = {
        ("uno-lite.json", "colour matching, Skip, Reverse, Draw Two, Wild", {"reverse", "skip", "wild", "draw two", "draw 2", "same colour", "same color", "matching colour", "matching color", "uno"}),
        ("court-assassin.json", "a reaction card that answers being chosen and cancels the effect", {"in response", "react", "interrupt", "when you are chosen", "when chosen", "targets you", "if you are targeted", "instead of", "cancel"}),
        ("connect-four.json", "lines of pieces on a grid, gravity", {"in a row", "in a line", "line of", "column", "diagonal", "drop", "tic-tac", "gomoku", "connect"}),
        ("dice-sheet.json", "keep and reroll dice, a score sheet with boxes", {"reroll", "re-roll", "keep any", "score sheet", "scoresheet", "scorecard", "score card", "box", "yahtzee", "full house", "straight"}),
        ("sushi-draft.json", "everyone picks at once and passes the rest (drafting)", {"draft", "pass the rest", "pass your hand", "pass the remaining", "simultaneously", "at the same time", "same time"}),
        ("train-routes.json", "a map of cities and routes, tickets you complete by connecting cities", {"route", "ticket", "railway", "train", "network", "connect", "destination", "city", "cities"}),
        ("gem-traders.json", "resources, a market to buy from, trading between players", {"resource", "trade", "trading", "market", "buy", "cost", "pay", "gems", "income", "exchange"}),
        ("hidden-roles.json", "secret roles and teams, votes, a leader picking a team", {"secret role", "hidden role", "traitor", "spy", "spies", "team", "vote", "mission", "werewolf", "loyal", "role card"}),
        ("hero-crawl.json", "a co-op adventure: heroes, monsters that move by themselves, combat dice", {"hero", "monster", "dungeon", "quest", "co-operative", "cooperative", "co-op", "adventure", "enemy", "enemies", "combat"})}

    ''' <summary>The sample game closest to this rulebook (by the words it uses), or Nothing when none fits well.</summary>
    Friend Shared Function ClosestSample(text As String) As (File As String, Title As String)
        Dim t = If(text, "").ToLowerInvariant()
        Dim bestFile As String = Nothing, bestTitle As String = Nothing, bestScore = 0
        For Each k In KindSamples
            Dim score = 0
            For Each w In k.Words
                score += CountWord(t, w, 6)
            Next
            If score > bestScore Then bestScore = score : bestFile = k.File : bestTitle = k.Title
        Next
        If bestScore < 3 Then Return (Nothing, Nothing)
        Return (bestFile, bestTitle)
    End Function

    ''' <summary>The closest sample game as a compact example for the prompt, if it fits in what the AI can read.</summary>
    Private Function KindExample(a As Dictionary(Of String, Object), rules As String, used As Integer, hasBoard As Boolean) As String
        ' a game the designer approved with mostly the same cards is the best example; else the closest sample game
        Dim k = References.Closest(rules)
        If k.File Is Nothing Then k = ClosestSample(Json.Stringify(a) & " " & rules)
        If k.File Is Nothing OrElse (hasBoard AndAlso k.File = "hero-crawl.json") Then Return ""
        Dim f = If(Path.IsPathRooted(k.File), k.File, Path.Combine(AppSettings.AppDir, "Samples", k.File))
        If Not File.Exists(f) Then Return ""
        Dim txt As String
        Try
            txt = Json.Stringify(Json.Parse(File.ReadAllText(f)), False)
        Catch
            Return ""
        End Try
        ' leave room for the answer (about a third of what fits)
        If CurrentEngine Is Nothing OrElse used + txt.Length > CurrentEngine.ContextChars * 2 \ 3 Then Return ""
        Say("  using " & If(Path.IsPathRooted(k.File), "a reference game", "the sample game " & k.File) & " as an example (" & k.Title & ")")
        Return vbLf & vbLf & "=== EXAMPLE OF A SIMILAR KIND OF GAME (" & k.Title & ") — copy its patterns where they fit, not its content ===" & vbLf & txt
    End Function

    Private Async Function WriteFullRules(a As Dictionary(Of String, Object), rules As String) As Task(Of String)
        Dim hasBoard = AutoBuilder.HasBoard(a)
        Dim sys = RulesPrompt.SystemPrompt()
        If hasBoard Then
            Dim f = Path.Combine(AppSettings.AppDir, "Samples", "dungeon-dash-board.json")
            If File.Exists(f) Then sys &= vbLf & vbLf & "=== COMPLETE BOARD EXAMPLE (move, reveal rooms, fight) ===" & vbLf & File.ReadAllText(f)
        End If
        sys &= KindExample(a, rules, sys.Length + rules.Length + 4000, hasBoard)
        sys &= Patterns.Block(Json.Stringify(a), 3, 4000)
        Dim user As New StringBuilder()
        user.AppendLine("Write the complete game definition (one JSON object) for this game.")
        user.AppendLine("Use the pictures listed below for the cards (""image"") and pieces when they match. Keep every card's effect in ""onPlay"" (or the right event).")
        If hasBoard Then user.AppendLine("The game has a board: model it with ""board"" (grid, hex or graph) and ""pieces"". Draw the map in ""cells"" if it is a grid. If img/board.jpg exists, set board.image only for a graph board.")
        user.AppendLine("Keep it playable on a phone; when a rule is unclear, choose the simplest reasonable version.")
        If P.Notes.Trim() <> "" Then user.AppendLine().AppendLine("Designer notes (follow them): " & P.Notes)
        user.AppendLine().AppendLine("=== GAME SUMMARY ===").AppendLine(Json.Stringify(a))
        user.AppendLine().AppendLine("=== PICTURES ===").AppendLine(PictureList())
        user.AppendLine().AppendLine("=== RULEBOOK ===").AppendLine(rules)
        Dim g = Await AskJson(sys, user.ToString())
        ' second pass: cards that have text but no effect yet
        Dim cards = Json.Arr(Json.GetV(g, "cards"))
        If cards IsNot Nothing Then
            Dim todo = cards.Select(Function(c) Json.Obj(c)).Where(Function(c) c IsNot Nothing AndAlso Not c.Keys.Any(Function(k) k.StartsWith("on")) AndAlso Json.Str(c, "text") <> "").ToList()
            If todo.Count > 0 AndAlso todo.Count <= 60 Then
                Say("Writing the effects of " & todo.Count & " card(s)…")
                Dim summary = Json.NewObj("zones", Json.GetV(g, "zones"), "vars", Json.GetV(g, "vars"), "playerVars", Json.GetV(g, "playerVars"), "procs", If(Json.Obj(Json.GetV(g, "procs")) Is Nothing, Nothing, CObj(Json.Obj(Json.GetV(g, "procs")).Keys.Cast(Of Object).ToList())))
                For i = 0 To todo.Count - 1 Step 6
                    Dim batch = todo.Skip(i).Take(6).ToList()
                    Dim req = "For each card below write its effect as a list of ops for ""onPlay"" (me = the player who played it, card = the card)." & vbLf &
                              "Reply JSON {""<card id>"": [ops], …}." & vbLf & "Game parts you can use: " & Json.Stringify(summary, False) & vbLf &
                              "Cards: " & Json.Stringify(batch.Select(Function(c) CObj(Json.NewObj("id", Json.GetV(c, "id"), "name", Json.GetV(c, "name"), "text", Json.GetV(c, "text"), "props", Json.GetV(c, "props")))).ToList(), False)
                    Try
                        Dim fx = Await AskJson(sys, req)
                        For Each c In batch
                            Dim ops = Json.Arr(Json.GetV(fx, Json.Str(c, "id")))
                            If ops IsNot Nothing Then c("onPlay") = ops
                        Next
                    Catch ex As Exception When Not TypeOf ex Is OperationCanceledException
                        Say("  " & ex.Message)
                    End Try
                Next
            End If
        End If
        Return Json.Stringify(g)
    End Function

    ''' <summary>Things the Studio sets itself: id, title, theme pictures, rulebook pages.</summary>
    Private Function Finish(text As String, a As Dictionary(Of String, Object)) As String
        Dim g = Json.Obj(Json.Parse(text))
        g("format") = "bgs-1"
        g("id") = GameProject.Slug(P.Name)
        Dim title = Json.Obj(Json.GetV(a, "title"))
        If title IsNot Nothing AndAlso Json.Str(title, "en") <> "" Then g("title") = title
        Dim th = Json.Obj(Json.GetV(g, "theme"))
        If th Is Nothing Then th = Json.NewObj("music", "calm", "bg", "#20263a", "accent", "#e3b04b", "cardRatio", 1.4) : g("theme") = th
        If File.Exists(Path.Combine(P.ImgDir, "cover.jpg")) AndAlso Json.Str(th, "cover") = "" Then th("cover") = "img/cover.jpg"
        Dim rulesDir = Path.Combine(P.GameDir, "rules")
        If Directory.Exists(rulesDir) Then
            Dim pages = Directory.GetFiles(rulesDir, "*.jpg").OrderBy(Function(x) x).Select(Function(x) CObj(P.GameRel(x))).ToList()
            If pages.Count > 0 Then g("rulebook") = pages
        End If
        If Json.GetV(g, "players") Is Nothing Then g("players") = Json.GetV(a, "players")
        Return Json.Stringify(g)
    End Function

    ''' <summary>Merges a changes-only answer into a design (as JSON): "set" = top-level settings that change,
    ''' "cards" = only the cards that change (just the changed keys) or new cards (complete), "remove" = names of cards to take out.
    ''' Returns how many things changed.</summary>
    Friend Shared Function MergeDesignChanges(cur As Dictionary(Of String, Object), ans As Dictionary(Of String, Object), notes As List(Of String)) As Integer
        Dim n = 0
        Dim sets = Json.Obj(Json.GetV(ans, "set"))
        If sets IsNot Nothing Then
            ' "cards" and "remove" put inside "set" by mistake still mean cards to change / take out
            For Each k In {"cards", "remove"}
                If sets.ContainsKey(k) AndAlso Json.GetV(ans, k) Is Nothing Then ans(k) = sets(k)
            Next
            For Each kv In sets
                If kv.Key = "cards" OrElse kv.Key = "remove" OrElse kv.Key = "format" Then Continue For
                Dim oldObj = Json.Obj(Json.GetV(cur, kv.Key)), newObj = Json.Obj(kv.Value)
                If oldObj IsNot Nothing AndAlso newObj IsNot Nothing AndAlso kv.Key <> "tokensByPlayers" Then
                    ' "end", "dice": change only the keys given
                    For Each x In newObj : oldObj(x.Key) = x.Value : Next
                Else
                    cur(kv.Key) = kv.Value
                End If
                notes.Add("setting " & kv.Key) : n += 1
            Next
        End If
        Dim cards = If(Json.Arr(Json.GetV(cur, "cards")), New List(Of Object))
        cur("cards") = cards
        Dim find = Function(nm As String) cards.Select(Function(o) Json.Obj(o)).FirstOrDefault(Function(o) o IsNot Nothing AndAlso String.Equals(Json.Str(o, "nameEn").Trim(), nm.Trim(), StringComparison.OrdinalIgnoreCase))
        For Each o In If(Json.Arr(Json.GetV(ans, "remove")), New List(Of Object))
            Dim old = find(If(TryCast(o, String), Json.Str(Json.Obj(o), "nameEn")))
            If old IsNot Nothing Then cards.Remove(old) : notes.Add("removed " & Json.Str(old, "nameEn")) : n += 1
        Next
        For Each o In If(Json.Arr(Json.GetV(ans, "cards")), New List(Of Object))
            Dim c = Json.Obj(o)
            If c Is Nothing OrElse Json.Str(c, "nameEn").Trim() = "" Then Continue For
            Dim old = find(Json.Str(c, "nameEn"))
            If old Is Nothing Then
                cards.Add(c) : notes.Add("new card " & Json.Str(c, "nameEn")) : n += 1
                Continue For
            End If
            ' "from N players" given again replaces the old copies by number of players
            If c.ContainsKey("fromPlayers") AndAlso Not c.ContainsKey("countByPlayers") Then old.Remove("countByPlayers")
            For Each kv In c
                If kv.Key = "ops" OrElse kv.Key = "nameEn" Then Continue For
                old(kv.Key) = kv.Value
            Next
            notes.Add("changed " & Json.Str(c, "nameEn")) : n += 1
        Next
        Return n
    End Function

    ''' <summary>The design as the AI sees it when changing it: the special cards' written ops are left out (they are kept unless the card's rule changes).</summary>
    Private Shared Function DesignForChange(d As GameDesign) As String
        Dim j = d.ToJson()
        For Each o In If(Json.Arr(Json.GetV(j, "cards")), New List(Of Object))
            Dim c = Json.Obj(o)
            If c IsNot Nothing Then c.Remove("ops") : c.Remove("image")
        Next
        j.Remove("roundEndOps") : j.Remove("format")
        Return Json.Stringify(j, False)
    End Function

    ''' <summary>Changes the game source (settings, design or rules) as asked and returns the new rules text (not saved as the game yet).</summary>
    Private Async Function ChangeText(request As String, a As Dictionary(Of String, Object), rules As String) As Task(Of String)
        Dim bp = Path.Combine(P.Folder, "blueprint.json")
        Dim dj = Path.Combine(P.Folder, "design.json")
        Dim text As String = Nothing
        If File.Exists(bp) Then
            Dim b = Json.Obj(Json.Parse(File.ReadAllText(bp)))
            Dim kind = Json.Str(b, "kind")
            Say("Changing the settings of the '" & kind & "' game…")
            Dim q = "Change these game settings as asked. Keep everything else exactly the same. Reply with the complete new settings." & vbLf & vbLf &
                    "=== WHAT TO CHANGE ===" & vbLf & request & vbLf & vbLf &
                    "=== WHAT THE SETTINGS MEAN ===" & vbLf & Blueprints.Describe(kind) & vbLf & vbLf &
                    "=== CURRENT SETTINGS ===" & vbLf & Json.Stringify(Json.GetV(b, "settings"))
            Dim np = Blueprints.Normalize(kind, Await AskJson("You change board game settings. Answer only with JSON.", q, Blueprints.Schema(kind)))
            Dim g = Blueprints.Generate(kind, np, GameProject.Slug(P.Name), If(Json.Obj(Json.GetV(a, "title")), Json.NewObj("en", P.Name, "el", P.Name)))
            File.WriteAllText(bp, Json.Stringify(Json.NewObj("kind", kind, "settings", np)))
            text = Json.Stringify(g)
        ElseIf File.Exists(dj) Then
            Say("Changing the Game Maker design…")
            Dim cur = GameDesign.Load(dj)
            ' only the changes come back (a full design is thousands of words: half an hour with a big model on a PC)
            Dim q = "Change this Game Maker design as asked. Reply ONLY with what changes, as JSON:" & vbLf &
                    "{""set"": {<top-level settings that change, e.g. ""maxPlayers"": 8, ""end"": {""deckEmpty"": true}>}," & vbLf &
                    " ""cards"": [{""nameEn"": ""<existing card>"", <only the keys that change, e.g. ""count"": 0, ""fromPlayers"": 5, ""countByPlayers"": {""5"": 2}>}, <a new card: all its keys>]," & vbLf &
                    " ""remove"": [""<name of a card to take out>""]}" & vbLf &
                    "Leave out everything that stays the same. Name cards exactly as in the current design." & vbLf & vbLf &
                    DesignHelp() & vbLf &
                    "=== WHAT TO CHANGE ===" & vbLf & request & vbLf & vbLf & "=== CURRENT DESIGN ===" & vbLf & DesignForChange(cur) &
                    If(rules <> "", vbLf & vbLf & "=== RULEBOOK ===" & vbLf & rules, "")
            Dim ans = Await AskJson("You change board game designs. Answer only with JSON.", q)
            Dim merged = cur.ToJson()
            Dim notes As New List(Of String)
            Dim changed As Integer
            If Json.Arr(Json.GetV(ans, "cards")) IsNot Nothing AndAlso Json.GetV(ans, "set") Is Nothing AndAlso Json.GetV(ans, "remove") Is Nothing AndAlso
               (Json.GetV(ans, "style") IsNot Nothing OrElse Json.GetV(ans, "handSize") IsNot Nothing) Then
                ' a complete design anyway: merge it card by card (keeps the written ops of cards whose rule did not change)
                Dim sets As New Dictionary(Of String, Object)
                For Each kv In ans
                    If kv.Key <> "cards" Then sets(kv.Key) = kv.Value
                Next
                changed = MergeDesignChanges(merged, Json.NewObj("set", sets, "cards", ans("cards")), notes)
            Else
                changed = MergeDesignChanges(merged, ans, notes)
            End If
            Say(If(changed = 0, "  the AI changed nothing.", "  " & String.Join(", ", notes.Take(12)) & If(notes.Count > 12, " …", "") & "."))
            Dim d = GameDesign.FromJson(merged)
            Normalize(d)
            MatchPictures(d)
            ' a special card whose rule did not change keeps its ops; changed or new ones are written again
            Dim redo As New List(Of DesignCard)
            For Each c In d.Cards.Where(Function(x) x.Effect = "custom")
                Dim nm = c.NameEn
                Dim old = cur.Cards.FirstOrDefault(Function(x) x.Effect = "custom" AndAlso String.Equals(x.NameEn, nm, StringComparison.OrdinalIgnoreCase))
                If old IsNot Nothing AndAlso old.CustomText = c.CustomText AndAlso old.Ops IsNot Nothing Then
                    c.Ops = old.Ops
                Else
                    c.Ops = Nothing : redo.Add(c)
                End If
            Next
            If d.ExtraPlayerVars.Count = 0 Then d.ExtraPlayerVars = cur.ExtraPlayerVars
            If d.RoundEndOps Is Nothing Then d.RoundEndOps = cur.RoundEndOps
            If redo.Count > 0 Then Await WriteCustomCards(d, rules, redo)
            ' the sheet's copies win, unless the designer asked for other copies themselves
            If request.StartsWith("Make the game follow the rulebook") OrElse Not Regex.IsMatch(request, "\b(cop(y|ies)|count|cards?|deck|αντίγραφ|κάρτ|τράπουλ)", RegexOptions.IgnoreCase) Then UseSheetCounts(d)
            d.Save(dj)
            Dim title = Json.Obj(Json.GetV(a, "title"))
            text = Json.Stringify(d.Compile(GameProject.Slug(P.Name), If(title, Json.NewObj("en", P.Name, "el", P.Name)), Nothing))
        Else
            Say("Changing the rules…")
            text = Await EditFullRules(File.ReadAllText(P.GameFile), "Change this game definition as requested." & vbLf & vbLf & "=== REQUEST ===" & vbLf & request, rules)
        End If
        Return text
    End Function

    ' ============================== change in plain words ==============================
    ''' <summary>"Tell the AI what's wrong": changes the game as asked, then tests it again with computer players
    ''' (and lets the AI fix what the tests find). Works on the game-type settings, the Game Maker design, or the rules.</summary>
    Public Async Function ChangeAsync(request As String, token As CancellationToken, Optional recheckBook As Boolean = False) As Task
        rulesPhase = True
        Try
            Await ChangeCoreAsync(request, token, recheckBook)
        Finally
            rulesPhase = False
        End Try
    End Function

    Private Async Function ChangeCoreAsync(request As String, token As CancellationToken, recheckBook As Boolean) As Task
        ct = token
        If Engine Is Nothing Then Throw New InvalidOperationException("No AI chosen.")
        If Not File.Exists(P.GameFile) Then Throw New InvalidOperationException("The game has no rules yet: press 'Build my game' first.")
        Dim history = Path.Combine(Work, "changes.txt")
        File.AppendAllText(history, Date.Now.ToString("s") & "  " & request & vbLf)
        Dim a = If(File.Exists(WorkFile("analysis.json")), Analysis(), Json.NewObj("title", Json.NewObj("en", P.Name, "el", P.Name)))
        StageChanged(3, "running")
        BeginStages({3, 4})
        curStage = 3
        StepTo(0, "the AI changes the game")
        Dim rules = If(File.Exists(WorkFile("manual.txt")), Await RulesText(), "")
        StepTo(0.1, "the AI changes the game")
        Dim text = Await ChangeText(request, a, rules)
        text = Finish(text, a)
        ApplyRules(text)
        If recheckBook AndAlso rules <> "" Then
            ' a fix of a rulebook difference: check again, so the list shows what is still different
            StepTo(0.7, "checking against the rulebook")
            Try
                Dim src = If(File.Exists(Path.Combine(P.Folder, "blueprint.json")), "blueprint", If(File.Exists(Path.Combine(P.Folder, "design.json")), "design", ""))
                Dim left = Await FindDifferences(DescribeBuilt(text, src), rules, RuleIdsIn(request))
                RuleDifferences.Clear() : RuleDifferences.AddRange(left)
                File.WriteAllText(WorkFile("rule-check.txt"), If(left.Count = 0, "All rules match the rulebook." & vbLf, String.Join(vbLf, left) & vbLf))
                Say(If(left.Count = 0, "✔ The rules now match the rulebook.", "⚠ " & left.Count & " rule(s) may still differ from the rulebook:" & vbLf & String.Join(vbLf, left.Select(Function(x) "  • " & x))))
            Catch ex As Exception When Not TypeOf ex Is OperationCanceledException
                Say("  the check could not run: " & ex.Message)
            End Try
        End If
        StageChanged(3, "done")
        File.Delete(WorkFile("tested.txt"))
        StageStart(4)
        Await TestAndFix()
        StepTo(1, "done")
        StageChanged(4, "done")
    End Function

    ' ============================== 5. test and fix ==============================
    Private Async Function TestAndFix() As Task
        Dim rt = Path.Combine(AppSettings.AppDir, "Runtime", "www")
        Dim server As PlaytestServer = Nothing
        For port = S.PlaytestPort + 30 To S.PlaytestPort + 60
            Try
                server = New PlaytestServer(rt, P.GameDir, port) : server.Start() : Exit For
            Catch
                server = Nothing
            End Try
        Next
        If server Is Nothing Then Throw New Exception("No free port for the test server.")
        Dim best As String = Nothing, bestScore = Integer.MaxValue
        ' every round is saved: if the PC sleeps or the Studio closes, Continue goes on from the same round
        Dim stateFile = WorkFile("fix-state.json"), bestFile = WorkFile("fix-best.json")
        Dim aiRound = 0, autoFixes = 0, lastSig = "", stuck = False
        Dim tests = LoadRuleTests()
        If tests.Count > 0 Then Say("Rule tests from the rulebook: " & tests.Count & " (every test game must pass them).")
        Dim details = ""
        Dim ignored As New HashSet(Of String)                     ' causes the designer said to ignore or leave
        Dim causeRounds As New Dictionary(Of String, Integer)     ' AI rounds spent on each cause
        Dim asked As New HashSet(Of String)
        Dim designerSays As New Dictionary(Of String, String)     ' the designer's answer for a cause
        Dim jobJs = Function() Json.NewObj("tests", tests, "cov", True, "explore", True, "sample", True)
        Try
            If File.Exists(stateFile) Then
                Dim st = Json.Obj(Json.Parse(File.ReadAllText(stateFile)))
                If st IsNot Nothing AndAlso Json.Str(st, "rules") = RulesStamp() Then
                    aiRound = CInt(Json.Num(st, "aiRounds")) : autoFixes = CInt(Json.Num(st, "autoFixes")) : lastSig = Json.Str(st, "lastSig")
                    bestScore = CInt(Math.Min(Integer.MaxValue, Json.Num(st, "bestScore", Integer.MaxValue)))
                    If File.Exists(bestFile) Then best = File.ReadAllText(bestFile)
                    If aiRound > 0 OrElse autoFixes > 0 Then Say("Going on from fix round " & aiRound & " (saved).")
                End If
            End If
        Catch
        End Try
        Dim SaveState = Sub()
                            Try
                                If best IsNot Nothing Then File.WriteAllText(bestFile, best)
                                File.WriteAllText(stateFile, Json.Stringify(Json.NewObj("rules", RulesStamp(), "aiRounds", CDbl(aiRound), "autoFixes", CDbl(autoFixes),
                                                                                         "bestScore", CDbl(bestScore), "lastSig", lastSig)))
                            Catch
                            End Try
                        End Sub
        Try
            Do
                ct.ThrowIfCancellationRequested()
                ' most games pass in the first rounds, so the bar moves fast first and slower later
                StepTo(1 - Math.Pow(0.55, aiRound), If(aiRound = 0, "checking and test games", "fix round " & aiRound & " of " & FixRounds))
                Dim text = File.ReadAllText(P.GameFile)
                ' without custom.js an unknown op or function is a real mistake, not just a warning
                Dim hasCustom = File.Exists(Path.Combine(P.GameDir, "custom.js"))
                Dim errs = RulesValidator.Check(text, P.GameDir).Where(Function(i) i.IsError OrElse (Not hasCustom AndAlso i.Text.StartsWith("unknown "))).ToList()
                Dim problems As String
                Dim score As Integer
                If errs.Count > 0 Then
                    problems = String.Join(vbLf, errs.Take(30))
                    score = 1000 + errs.Count
                    Say("Check: " & errs.Count & " mistake(s) in the rules:" & vbLf & String.Join(vbLf, errs.Take(8).Select(Function(e) "  " & e.ToString())))
                Else
                    ' a quick check first (2 games for every number of players): broken rules do not need the long test
                    Say("Quick check: computer players play 2 games for every number of players…")
                    Dim job = Json.Stringify(jobJs(), False)
                    Dim rep = Await Task.Run(Function() HeadlessTest.Run(server, 2, "easy", 120, Log, "", job, ct), ct)
                    tests = DropBrokenTests(rep, tests)
                    problems = DropIgnored(HeadlessTest.Problems(rep), ignored)
                    If problems = "" Then
                        Say("Testing: computer players play " & TestGames & " games for every number of players…")
                        Dim job2 = Json.Stringify(jobJs(), False)
                        rep = Await Task.Run(Function() HeadlessTest.Run(server, TestGames, "easy", 240, Log, "", job2, ct), ct)
                        tests = DropBrokenTests(rep, tests)
                        problems = DropIgnored(HeadlessTest.Problems(rep), ignored)
                    End If
                    details = If(rep Is Nothing, "", HeadlessTest.Details(rep))
                    score = If(problems = "", 0, 10 + problems.Split({vbLf}, StringSplitOptions.RemoveEmptyEntries).Length)
                    If rep IsNot Nothing Then File.WriteAllText(WorkFile("last-test.json"), rep)
                    If problems = "" Then Say("✔ All test games ran without problems.") Else Say("Test problems:" & vbLf & problems)
                End If
                If score < bestScore Then bestScore = score : best = text
                If score = 0 Then Exit Do
                ' 1. simple mistakes are fixed at once, without the AI
                Dim done As New List(Of String)
                Dim quick = If(autoFixes < 6, RulesAutoFix.TryFix(text, problems, done), Nothing)
                If quick IsNot Nothing Then
                    autoFixes += 1
                    Say("⚡ Fixed without the AI: " & String.Join(", ", done))
                    ApplyRules(Finish(quick, AnalysisOrDefault()))
                    SaveState()
                    Continue Do
                End If
                If aiRound >= FixRounds Then Exit Do
                ' 2. stuck: the last AI round changed nothing about the problems — more rounds would only waste time
                Dim sig = ProblemSignature(problems)
                ' 3. one cause per round: the biggest problem first (a smaller question gets a better answer)
                Dim focus = OneCause(problems)
                Dim cause = MainCause(focus.Item1)
                Dim rounds = If(causeRounds.ContainsKey(cause), causeRounds(cause), 0)
                Dim isStuck = aiRound > 0 AndAlso sig = lastSig
                ' 4. a rule that keeps failing (twice fixed, or the last round changed nothing): ask the designer
                If (isStuck OrElse rounds >= 2) AndAlso AskFix IsNot Nothing AndAlso S.AskWhenUnclear AndAlso Not asked.Contains(cause) Then
                    asked.Add(cause)
                    Dim fnd = Await Investigate(focus.Item1, details, server, tests, If(File.Exists(WorkFile("manual.txt")), Await RulesText(), ""))
                    Dim qn As New RuleQuestion With {.Problem = Regex.Replace(focus.Item1.Split({vbLf}, StringSplitOptions.RemoveEmptyEntries)(0).Trim(), "^\d+\s*[×x?]\s*", ""), .Explanation = fnd.Cause}
                    If fnd.Fix <> "" Then qn.Options.Add("Fix it like this: " & fnd.Fix)
                    qn.Options.Add(IgnoreAnswer) : qn.Options.Add(LeaveAnswer)
                    qn.Guess = qn.Options(0)
                    Say("❓ This problem keeps coming back — asking you: " & qn.Problem)
                    Dim answer = Await AskFix(qn)
                    If answer IsNot Nothing Then
                        If answer = "" Then answer = qn.Guess
                        If answer = IgnoreAnswer OrElse answer = LeaveAnswer Then
                            ignored.Add(cause)
                            Dim tid = TestOfProblem(focus.Item1, tests)
                            If tid <> "" AndAlso answer = IgnoreAnswer Then
                                tests = tests.Where(Function(o) Json.Str(Json.Obj(o), "id") <> tid).ToList() : SaveRuleTests(tests)
                            End If
                            Say("  you said: " & answer & ".")
                            lastSig = "" : SaveState()
                            Continue Do
                        End If
                        designerSays(cause) = answer
                        File.AppendAllText(WorkFile("decisions.txt"), "About '" & qn.Problem & "': " & answer & vbLf)
                        Say("  you said: " & answer)
                        isStuck = False
                    End If
                End If
                If isStuck Then
                    Say("⏹ The last fix round did not change the problems, so the fixing stops here (more rounds would give the same).")
                    stuck = True
                    Exit Do
                End If
                lastSig = sig
                aiRound += 1
                causeRounds(cause) = rounds + 1
                Say("Fix round " & aiRound & " of " & FixRounds & If(focus.Item2 > 1, " (the biggest of " & focus.Item2 & " problems first)", "") & "…")
                Dim fixedText As String = Nothing
                Try
                    Dim rules = If(File.Exists(WorkFile("manual.txt")), Await RulesText(), "")
                    ' 5. the AI first finds the cause with the test tools, then changes the rules
                    Dim fnd = Await Investigate(focus.Item1, details, server, tests, rules)
                    If fnd.WrongTest <> "" AndAlso tests.Any(Function(o) Json.Str(Json.Obj(o), "id") = fnd.WrongTest) Then
                        Say("  the AI found that the rule test '" & fnd.WrongTest & "' is itself wrong: it is taken out.")
                        tests = tests.Where(Function(o) Json.Str(Json.Obj(o), "id") <> fnd.WrongTest).ToList() : SaveRuleTests(tests)
                        SaveState()
                        Continue Do
                    End If
                    Dim baseTask = focus.Item1 & If(details <> "", vbLf & vbLf & "=== WHAT THE TEST SAW ===" & vbLf & details, "") &
                               If(fnd.Text <> "", vbLf & vbLf & fnd.Text, "") &
                               If(designerSays.ContainsKey(cause), vbLf & vbLf & "THE DESIGNER SAYS ABOUT THIS PROBLEM (follow it): " & designerSays(cause), "")
                    Dim task = baseTask & Patterns.Block(focus.Item1 & " " & fnd.Cause & " " & fnd.Fix, 2, 3000)
                    ' 6. a problem inside one special card: only that card is written again (the card writer adds its own examples)
                    If Await TryFixOneCard(If(baseTask.Length > 3500, baseTask.Substring(0, 3500) & " …", baseTask), rules) Then
                        SaveState()
                        Continue Do
                    End If
                    If File.Exists(Path.Combine(P.Folder, "design.json")) OrElse File.Exists(Path.Combine(P.Folder, "blueprint.json")) Then
                        ' a Game Maker design or a game-type setting: fix that (small), not the whole rules file
                        fixedText = Await ChangeText("The computer test games found these problems; change the game so they are gone (keep everything else):" & vbLf & task, AnalysisOrDefault(), rules)
                    Else
                        fixedText = Await EditFullRules(text, "This game definition has problems. Fix them." & If(P.Notes <> "", vbLf & "Designer notes: " & P.Notes, "") &
                                                        vbLf & vbLf & "=== PROBLEMS ===" & vbLf & task)
                    End If
                Catch ex As Exception When Not TypeOf ex Is OperationCanceledException
                    ' the build goes on with the best version so far (it is not stopped by a fix that cannot be made)
                    Say("⚠ This fix round could not run: " & ex.Message)
                    SaveState()
                    Exit Do
                End Try
                ApplyRules(Finish(fixedText, AnalysisOrDefault()))
                SaveState()
            Loop
            ' balance check for the play-test report: one thinking player against easy ones (only when the rules work)
            File.Delete(WorkFile("last-smart.json"))
            If bestScore = 0 AndAlso File.ReadAllText(P.GameFile) = best Then
                StepTo(0.9, "a thinking computer player plays a few games")
                Say("Balance check: a thinking computer player plays against easy ones…")
                Try
                    Dim sm = Await Task.Run(Function() HeadlessTest.Run(server, 6, "easy", 300, Log, "&smart=normal"), ct)
                    If sm IsNot Nothing Then File.WriteAllText(WorkFile("last-smart.json"), sm)
                Catch ex As Exception When Not TypeOf ex Is OperationCanceledException
                    Say("  (the balance check could not run: " & ex.Message & ")")
                End Try
            End If
        Finally
            server.Stop()
        End Try
        If best IsNot Nothing AndAlso File.ReadAllText(P.GameFile) <> best Then
            Say("Keeping the best version found.")
            ApplyRules(best)
        End If
        Success = bestScore = 0
        File.Delete(stateFile) : File.Delete(bestFile) ' the next Continue starts with fresh rounds
        If Not Success Then
            Say("The rules still have problems after " & If(stuck, "the fix rounds stopped helping", aiRound & " fix round(s)") & ". You can: press 'Continue' for more rounds, use a bigger model, add notes (1 · Game info → Notes) and run again, or fix them in Rules (advanced).")
            If bestScore >= 1000 Then Throw New Exception("The rules still have mistakes, so the app cannot be made yet.")
        End If
        File.WriteAllText(WorkFile("tested.txt"), Date.Now.ToString("s") & " score " & bestScore)
        MakePlayReport()
        If Success Then LearnFromGame()
    End Function

    ''' <summary>A stamp of the current rules (the saved fix rounds belong to these rules).</summary>
    Private Function RulesStamp() As String
        Return CachedAiEngine.KeyOf("rules", If(File.Exists(P.GameFile), File.ReadAllText(P.GameFile), ""), "", Nothing, Nothing)
    End Function

    ''' <summary>The problems without counts and places, to see whether a round changed anything.</summary>
    Friend Shared Function ProblemSignature(problems As String) As String
        Return String.Join("|", problems.Split({vbLf}, StringSplitOptions.RemoveEmptyEntries).
            Select(Function(l) CauseOf(l)).Where(Function(c) c <> "").Distinct().OrderBy(Function(x) x, StringComparer.Ordinal))
    End Function

    ''' <summary>The cause of one problem line: without the count in front, the place after "@" and the numbers.</summary>
    Private Shared Function CauseOf(line As String) As String
        Dim l = Regex.Replace(line.Trim(), "^\d+\s*[×x?]\s*", "")
        l = Regex.Replace(l, "\s+@\s+\S*$", "")
        If Regex.IsMatch(l, "players: only \d+ of \d+ games ended") Then Return "games do not end"
        If l.Contains("games end after") Then Return "games end at once"
        If l.Contains("nobody ever wins") Then Return "nobody wins"
        Return Regex.Replace(l, "\d+", "#")
    End Function

    ''' <summary>The lines of the biggest cause (errors before "games do not end", which they often cause) and how many causes there are.</summary>
    Friend Shared Function OneCause(problems As String) As Tuple(Of String, Integer)
        Dim lines = problems.Split({vbLf}, StringSplitOptions.RemoveEmptyEntries).Select(Function(x) x.Trim()).Where(Function(x) x <> "").ToList()
        Dim groups = lines.GroupBy(Function(l) CauseOf(l)).ToList()
        If groups.Count <= 1 Then Return Tuple.Create(problems, groups.Count)
        Dim endish = {"games do not end", "games end at once", "nobody wins"}
        Dim weight = Function(gr As IGrouping(Of String, String)) gr.Sum(Function(l)
                                                                            Dim m = Regex.Match(l, "^(\d+)\s*[×x?]")
                                                                            Return If(m.Success, Integer.Parse(m.Groups(1).Value), 1)
                                                                        End Function)
        Dim top = groups.OrderBy(Function(gr) If(endish.Contains(gr.Key), 1, 0)).ThenByDescending(weight).First()
        Dim others = groups.Where(Function(gr) gr IsNot top).Select(Function(gr) gr.First()).Take(6).ToList()
        Return Tuple.Create(String.Join(vbLf, top) & vbLf & vbLf & "(Fix only the problem above now. Other problems, for later: " & String.Join(" / ", others) & ")", groups.Count)
    End Function

    ''' <summary>The card review screen saved a changed Game Maker design: make the rules from it (the tests run again on Continue).</summary>
    Public Sub ApplyDesign(d As GameDesign)
        Dim a = If(File.Exists(WorkFile("analysis.json")), Analysis(), Json.NewObj("title", Json.NewObj("en", P.Name, "el", P.Name)))
        d.Save(Path.Combine(P.Folder, "design.json"))
        Dim title = Json.Obj(Json.GetV(a, "title"))
        ApplyRules(Finish(Json.Stringify(d.Compile(GameProject.Slug(P.Name), If(title, Json.NewObj("en", P.Name, "el", P.Name)), Nothing)), a))
        File.Delete(WorkFile("tested.txt"))
    End Sub

    ' ============================== editing the full rules ==============================
    Private Const EditsHelp As String =
        "Do NOT write the whole definition: it is too long. Reply only with the changes, as JSON {""edits"": [...]}, each edit one of:" & vbLf &
        "  {""op"": ""set"", ""path"": ""…"", ""value"": …}   — replace (or create) the value at path" & vbLf &
        "  {""op"": ""add"", ""path"": ""…"", ""value"": …}   — append the value to the list at path" & vbLf &
        "  {""op"": ""remove"", ""path"": ""…""}               — delete what is at path" & vbLf &
        "A path names the keys from the top, separated by ""/"". In a list of things that have an ""id"" use the id, otherwise the position from 0. " &
        "Examples: ""cards/guard/onPlay"", ""procs/play"", ""turn"", ""round/end"", ""zones/hand/label"", ""end/when"". Change as little as needed."

    ''' <summary>Changes the full rules (game.json) as asked. When the definition fits twice in the AI's memory (it reads it
    ''' and writes it again) the AI writes the whole new definition; otherwise only the changes, which are applied here.
    ''' Looks, rulebook pages and the quick rules text are left out for the AI and kept as they were.</summary>
    Private Async Function EditFullRules(current As String, task As String, Optional rules As String = "") As Task(Of String)
        Dim g = Json.Obj(Json.Parse(current))
        Dim keep As New Dictionary(Of String, Object)
        For Each k In {"theme", "rulebook", "rulesText"}
            If g.ContainsKey(k) Then keep(k) = g(k) : g.Remove(k)
        Next
        ' "Unknown name 'x'" is reported where it was used: tell the AI where x is written
        Dim hints As New List(Of String)
        For Each m As System.Text.RegularExpressions.Match In System.Text.RegularExpressions.Regex.Matches(task, "Unknown name '([A-Za-z_][A-Za-z0-9_]*)'")
            Dim word = m.Groups(1).Value
            If hints.Any(Function(h) h.StartsWith("'" & word & "'")) Then Continue For
            Dim found As New List(Of String)
            FindWord(g, "", word, found)
            If found.Count > 0 Then hints.Add("'" & word & "' is written at: " & String.Join(", ", found.Take(8)) & " (it is not a known name: fix it there)")
        Next
        If hints.Count > 0 Then task &= vbLf & vbLf & "=== WHERE ===" & vbLf & String.Join(vbLf, hints)
        Dim compact = Json.Stringify(g, False)
        Dim sys = RulesPrompt.SystemPrompt()
        Dim bookPart = If(String.IsNullOrEmpty(rules), "", vbLf & vbLf & "=== RULEBOOK ===" & vbLf & rules)
        Dim need = sys.Length + task.Length + bookPart.Length + compact.Length * 2.15 + 3000
        Dim result As Dictionary(Of String, Object) = Nothing
        If need < CurrentEngine.ContextChars * 0.9 AndAlso Environment.GetEnvironmentVariable("BGS_EDITS_ONLY") <> "1" Then
            Try
                result = Await AskJson(sys, task & vbLf & vbLf & "Output the complete new definition (only the JSON)." & vbLf & vbLf & "=== CURRENT DEFINITION ===" & vbLf & compact & bookPart)
            Catch ex As AiTooLongException
                result = Nothing ' the estimate was too low: write only the changes
            End Try
        End If
        If result Is Nothing Then
            Say("  (the rules are long, so the AI writes only the changes)")
            Dim ans = Await AskJson(sys, task & vbLf & vbLf & EditsHelp & vbLf & vbLf & "=== CURRENT DEFINITION ===" & vbLf & compact & bookPart)
            Dim edits = If(Json.Arr(Json.GetV(ans, "edits")), New List(Of Object))
            Dim notes As New List(Of String)
            Dim n = ApplyEdits(g, edits, notes)
            If notes.Count > 0 Then Say("  " & String.Join(" / ", notes.Take(5)))
            If n = 0 Then Throw New Exception("the AI's changes could not be applied")
            Say("  " & n & " change(s) made.")
            result = g
        End If
        For Each kv In keep
            If Not result.ContainsKey(kv.Key) Then result(kv.Key) = kv.Value
        Next
        Return Json.Stringify(result)
    End Function

    ' used by the Rules (advanced) page: the same size-safe way of changing the rules
    Public Async Function EditRulesAsync(current As String, task As String, token As CancellationToken) As Task(Of String)
        ct = token
        rulesPhase = True
        Try
            Return Await EditFullRules(current, task)
        Finally
            rulesPhase = False
        End Try
    End Function

    ''' <summary>Applies {"op","path","value"} edits; returns how many worked (the others are described in notes).</summary>
    Friend Shared Function ApplyEdits(root As Dictionary(Of String, Object), edits As List(Of Object), notes As List(Of String)) As Integer
        Dim done = 0
        For Each o In edits
            Dim e = Json.Obj(o)
            If e Is Nothing Then Continue For
            Dim op = Json.Str(e, "op", "set").ToLowerInvariant(), pth = Json.Str(e, "path").Trim().Trim("/"c)
            Dim value = Json.GetV(e, "value")
            Dim parts = pth.Split({"/"c}, StringSplitOptions.RemoveEmptyEntries)
            If parts.Length = 0 Then notes.Add("an edit had no path") : Continue For
            ' walk to the parent of the last part
            Dim cur As Object = root, ok = True
            For i = 0 To parts.Length - 2
                Dim nxt = Child(cur, parts(i))
                If nxt Is Nothing AndAlso op <> "remove" AndAlso TypeOf cur Is Dictionary(Of String, Object) Then
                    nxt = New Dictionary(Of String, Object) : CType(cur, Dictionary(Of String, Object))(parts(i)) = nxt
                End If
                If nxt Is Nothing Then ok = False : Exit For
                cur = nxt
            Next
            If Not ok Then notes.Add("not found: " & pth) : Continue For
            Dim last = parts(parts.Length - 1)
            Try
                If TypeOf cur Is Dictionary(Of String, Object) Then
                    Dim d = CType(cur, Dictionary(Of String, Object))
                    Select Case op
                        Case "remove" : If d.Remove(last) Then done += 1 Else notes.Add("not found: " & pth)
                        Case "add"
                            Dim lst = Json.Arr(Json.GetV(d, last))
                            If lst Is Nothing Then lst = New List(Of Object) : d(last) = lst
                            lst.Add(value) : done += 1
                        Case Else : d(last) = value : done += 1
                    End Select
                ElseIf TypeOf cur Is List(Of Object) Then
                    Dim lst = CType(cur, List(Of Object))
                    Dim idx = IndexIn(lst, last)
                    Select Case op
                        Case "remove" : If idx >= 0 Then lst.RemoveAt(idx) : done += 1 Else notes.Add("not found: " & pth)
                        Case "add"
                            Dim inner = If(idx >= 0, Json.Arr(lst(idx)), Nothing)
                            If inner IsNot Nothing Then inner.Add(value) Else lst.Add(value)
                            done += 1
                        Case Else
                            If idx >= 0 Then lst(idx) = value Else lst.Add(value) ' a new thing with a new id
                            done += 1
                    End Select
                Else
                    notes.Add("cannot change: " & pth)
                End If
            Catch ex As Exception
                notes.Add(pth & ": " & ex.Message)
            End Try
        Next
        Return done
    End Function

    Private Shared Sub FindWord(node As Object, at As String, word As String, found As List(Of String))
        If found.Count >= 8 Then Return
        If TypeOf node Is String Then
            If System.Text.RegularExpressions.Regex.IsMatch(CStr(node), "\b" & word & "\b") Then found.Add(If(at = "", "(top)", at))
        ElseIf TypeOf node Is Dictionary(Of String, Object) Then
            For Each kv In CType(node, Dictionary(Of String, Object))
                FindWord(kv.Value, If(at = "", "", at & "/") & kv.Key, word, found)
            Next
        ElseIf TypeOf node Is List(Of Object) Then
            Dim lst = CType(node, List(Of Object))
            For i = 0 To lst.Count - 1
                Dim d = Json.Obj(lst(i)), id = If(d IsNot Nothing, Json.Str(d, "id"), "")
                FindWord(lst(i), If(at = "", "", at & "/") & If(id <> "", id, i.ToString()), word, found)
            Next
        End If
    End Sub

    Private Shared Function Child(cur As Object, key As String) As Object
        If TypeOf cur Is Dictionary(Of String, Object) Then
            Dim d = CType(cur, Dictionary(Of String, Object))
            Return If(d.ContainsKey(key), d(key), Nothing)
        End If
        If TypeOf cur Is List(Of Object) Then
            Dim lst = CType(cur, List(Of Object))
            Dim i = IndexIn(lst, key)
            Return If(i >= 0, lst(i), Nothing)
        End If
        Return Nothing
    End Function

    Private Shared Function IndexIn(lst As List(Of Object), key As String) As Integer
        For i = 0 To lst.Count - 1
            Dim d = Json.Obj(lst(i))
            If d IsNot Nothing AndAlso Json.Str(d, "id") = key Then Return i
        Next
        Dim n As Integer
        If Integer.TryParse(key, n) AndAlso n >= 0 AndAlso n < lst.Count Then Return n
        Return -1
    End Function

    ''' <summary>Writes autobuild\playtest-report.txt from the last test games.</summary>
    Private Sub MakePlayReport()
        PlayWarnings.Clear()
        Try
            If Not File.Exists(WorkFile("last-test.json")) Then Return
            Dim smartFile = WorkFile("last-smart.json")
            Dim rep = PlayReport.Make(File.ReadAllText(WorkFile("last-test.json")), File.ReadAllText(P.GameFile), If(File.Exists(smartFile), File.ReadAllText(smartFile), Nothing))
            File.WriteAllText(WorkFile("playtest-report.txt"), rep.Text)
            PlayWarnings.AddRange(rep.Warnings)
            Say("📊 Play-test report: " & If(rep.Warnings.Count = 0, "nothing looks unusual.", rep.Warnings.Count & " thing(s) worth a look:" & vbLf & String.Join(vbLf, rep.Warnings.Select(Function(w) "  • " & w))))
        Catch ex As Exception
            Say("  (the play-test report could not be made: " & ex.Message & ")")
        End Try
    End Sub

    Private Sub ApplyRules(text As String)
        File.WriteAllText(P.GameFile, text, New UTF8Encoding(False))
        RulesReady?.Invoke(text)
    End Sub


    ' ============================== health check ==============================
    Public Class HealthItem
        Public Level As String = "ok" ' ok | warn | bad | info
        Public Text As String = ""
        Public Sub New(level As String, text As String)
            Me.Level = level : Me.Text = text
        End Sub
    End Class

    ''' <summary>Checks a game from end to end: rules, test games, play-test report, rulebook check, pictures, app and
    ''' publishing. runGames = let the computer players play again (otherwise the last test is used). No AI needed.</summary>
    Public Async Function HealthCheckAsync(runGames As Boolean, token As CancellationToken) As Task(Of List(Of HealthItem))
        ct = token
        Dim L As New List(Of HealthItem)
        If Not File.Exists(P.GameFile) Then
            L.Add(New HealthItem("bad", "The game has no rules yet — press ✨ Build my game.")) : Return L
        End If
        Dim text = File.ReadAllText(P.GameFile)
        ' 1. rules
        Dim issues = RulesValidator.Check(text, P.GameDir)
        Dim errs = issues.Where(Function(i) i.IsError).ToList()
        Dim hasCustom = File.Exists(Path.Combine(P.GameDir, "custom.js"))
        Dim unknown = issues.Where(Function(i) Not i.IsError AndAlso i.Text.StartsWith("unknown ")).ToList()
        If errs.Count > 0 Then
            L.Add(New HealthItem("bad", errs.Count & " mistake(s) in the rules: " & String.Join(" / ", errs.Take(3).Select(Function(i) i.Text)) & " — 'Continue where it stopped' lets the AI fix them."))
        ElseIf unknown.Count > 0 AndAlso Not hasCustom Then
            L.Add(New HealthItem("bad", unknown.Count & " unknown name(s) in the rules: " & String.Join(" / ", unknown.Take(3).Select(Function(i) i.Text))))
        Else
            L.Add(New HealthItem("ok", "The rules have no mistakes" & If(issues.Count > 0, " (" & issues.Count & " small note(s))", "") & "."))
        End If
        ' 2. test games
        Dim lastTest = WorkFile("last-test.json")
        If runGames AndAlso errs.Count = 0 Then
            Dim rt = Path.Combine(AppSettings.AppDir, "Runtime", "www")
            Dim server As PlaytestServer = Nothing
            For port = S.PlaytestPort + 30 To S.PlaytestPort + 60
                Try
                    server = New PlaytestServer(rt, P.GameDir, port) : server.Start() : Exit For
                Catch
                    server = Nothing
                End Try
            Next
            If server Is Nothing Then
                L.Add(New HealthItem("warn", "The test games could not start (no free port)."))
            Else
                Try
                    Say("Health check: computer players play " & TestGames & " games for every number of players…")
                    Dim rep = Await Task.Run(Function() HeadlessTest.Run(server, TestGames, "easy", 240, Log), ct)
                    If rep IsNot Nothing Then File.WriteAllText(lastTest, rep)
                    Dim pr = HeadlessTest.Problems(rep)
                    If pr = "" Then
                        L.Add(New HealthItem("ok", "Computer players finished all test games without problems."))
                    Else
                        L.Add(New HealthItem("bad", "Test games found problems: " & String.Join(" / ", pr.Split({vbLf}, StringSplitOptions.RemoveEmptyEntries).Take(3)) & " — 'Continue where it stopped' runs fix rounds."))
                    End If
                    MakePlayReport()
                Catch ex As Exception When Not TypeOf ex Is OperationCanceledException
                    L.Add(New HealthItem("warn", "The test games could not run: " & ex.Message))
                Finally
                    server.Stop()
                End Try
            End If
        ElseIf File.Exists(lastTest) Then
            Dim pr = HeadlessTest.Problems(File.ReadAllText(lastTest))
            If File.GetLastWriteTimeUtc(lastTest) < File.GetLastWriteTimeUtc(P.GameFile) Then
                L.Add(New HealthItem("warn", "The rules changed after the last test games — run the health check again to test them."))
            ElseIf pr = "" Then
                L.Add(New HealthItem("ok", "Computer players finished all test games without problems."))
            Else
                L.Add(New HealthItem("bad", "The last test games found problems: " & String.Join(" / ", pr.Split({vbLf}, StringSplitOptions.RemoveEmptyEntries).Take(3))))
            End If
            If PlayWarnings.Count = 0 Then MakePlayReport()
        Else
            L.Add(New HealthItem("warn", "The game was not tested by computer players yet."))
        End If
        ' 3. play-test report
        For Each w In PlayWarnings.Take(5) : L.Add(New HealthItem("warn", "Play-test: " & w)) : Next
        ' 4. rulebook
        Dim rc = WorkFile("rule-check.txt")
        If File.Exists(rc) Then
            Dim diffs = File.ReadAllLines(rc).Where(Function(x) x.Trim() <> "" AndAlso Not x.StartsWith("All rules match")).ToList()
            If diffs.Count = 0 Then
                L.Add(New HealthItem("ok", "The rules match the rulebook (checked by the AI)."))
            Else
                L.Add(New HealthItem("warn", diffs.Count & " rule(s) may differ from the rulebook — see the list on the Home screen (Fix this / 📖 Page)."))
            End If
        Else
            L.Add(New HealthItem("info", "The rules were not checked against the rulebook (made before 1.6, or by hand)."))
        End If
        ' 4b. the numbered rules, one by one
        Dim cs = CoverageSummary()
        If cs <> "" Then
            Dim cv = Coverage()
            Dim bad = cv.Where(Function(x) x.Status <> "ok" AndAlso x.Status <> "untested").Count()
            L.Add(New HealthItem(If(bad > 0, "warn", If(cv.Any(Function(x) x.Status = "untested"), "info", "ok")), cs & " — see 📋 Rules review."))
        End If
        Dim dec = WorkFile("decisions.txt")
        If File.Exists(dec) Then
            Dim n = File.ReadAllLines(dec).Count(Function(x) x.Trim() <> "")
            If n > 0 Then L.Add(New HealthItem("info", n & " unclear rule(s) were decided (autobuild\decisions.txt)."))
        End If
        ' 5. pictures and cards
        Try
            Dim g = Json.Obj(Json.Parse(text))
            Dim missing As New List(Of String)
            Dim check = Sub(rel As String)
                            If rel <> "" AndAlso Not File.Exists(Path.Combine(P.GameDir, rel.Replace("/"c, Path.DirectorySeparatorChar))) Then missing.Add(rel)
                        End Sub
            For Each o In If(Json.Arr(Json.GetV(g, "cards")), New List(Of Object))
                check(Json.Str(Json.Obj(o), "image"))
            Next
            Dim th = Json.Obj(Json.GetV(g, "theme"))
            If th IsNot Nothing Then check(Json.Str(th, "cover")) : check(Json.Str(th, "cardBack"))
            If missing.Count > 0 Then
                L.Add(New HealthItem("bad", missing.Count & " picture(s) are missing: " & String.Join(", ", missing.Distinct().Take(5)) & " — the app would show empty cards."))
            Else
                L.Add(New HealthItem("ok", "All pictures are there."))
            End If
        Catch
        End Try
        Dim dj = Path.Combine(P.Folder, "design.json")
        If File.Exists(dj) Then
            Try
                Dim d = GameDesign.Load(dj)
                Dim noRule = d.Cards.Where(Function(c) c.Effect = "custom" AndAlso (c.Ops Is Nothing OrElse c.Ops.Count = 0)).Select(Function(c) c.NameEn).ToList()
                If noRule.Count > 0 Then L.Add(New HealthItem("warn", "Special rule(s) that could not be written (these cards do nothing): " & String.Join(", ", noRule) & " — 🃏 Check the cards → Ask the AI…"))
            Catch
            End Try
        End If
        ' 6. app
        Dim apk = If(Directory.Exists(P.OutDir), Directory.GetFiles(P.OutDir, "*.apk").OrderByDescending(Function(f) File.GetLastWriteTimeUtc(f)).FirstOrDefault(), Nothing)
        If apk Is Nothing Then
            L.Add(New HealthItem("info", "No phone app made yet."))
        ElseIf File.Exists(apk & ".rules") AndAlso File.ReadAllText(apk & ".rules").Trim() <> AndroidBuilder.RulesHash(P) Then
            L.Add(New HealthItem("warn", "The phone app is older than the rules — press 📱 Send to my phone to make the new one."))
        Else
            L.Add(New HealthItem("ok", "The phone app is up to date (version " & P.VersionName & ")."))
        End If
        If apk IsNot Nothing AndAlso Not File.Exists(Path.Combine(P.Folder, P.KeystoreFile)) Then L.Add(New HealthItem("warn", "The signing key is missing — phones cannot update the app."))
        ' 7. publishing
        If S.AppUpdates <> "off" AndAlso apk IsNot Nothing Then
            Dim pj = Path.Combine(P.Folder, "published.json")
            Dim pubCode = If(File.Exists(pj), CInt(Json.Num(Json.Obj(Json.Parse(File.ReadAllText(pj))), "versionCode", 0)), 0)
            If pubCode = 0 Then
                L.Add(New HealthItem("info", "The app was never published — 🌍 Publish update."))
            ElseIf pubCode < P.VersionCode Then
                L.Add(New HealthItem(If(S.UpdAuto, "info", "warn"), "The newest app (version " & P.VersionName & ") is not published yet" & If(S.UpdAuto, " (it is published automatically after the build).", " — 🌍 Publish update.")))
            Else
                L.Add(New HealthItem("ok", "The newest app is published."))
            End If
        End If
        File.WriteAllText(WorkFile("health.txt"), Date.Now.ToString("s") & vbLf & String.Join(vbLf, L.Select(Function(i) i.Level.ToUpperInvariant() & ": " & i.Text)))
        Return L
    End Function

    ' ============================== Ollama helpers ==============================
    Private Const PicSchema As String = "{""type"":""object"",""properties"":{""name"":{""type"":""string""},""kind"":{""enum"":[""card"",""piece"",""tile"",""board"",""token"",""other""]},""text"":{""type"":""string""}}}"

    ' ============================== unclear rules ==============================
    Private Const UnclearSchema As String = "{""type"":""object"",""properties"":{""unclear"":{""type"":""array"",""maxItems"":5,""items"":{""type"":""object"",""properties"":{""question"":{""type"":""string""},""options"":{""type"":""array"",""maxItems"":4,""items"":{""type"":""string""}},""guess"":{""type"":""string""}},""required"":[""question"",""options"",""guess""]}}},""required"":[""unclear""]}"

    ''' <summary>After understanding the game: the AI lists rules the book leaves unclear; the person answers them, or the AI decides.
    ''' The decisions are kept in autobuild\decisions.txt and every later question sees them.</summary>
    Private Async Function FindUnclearRules() As Task
        Dim f = WorkFile("decisions.txt")
        If File.Exists(f) Then Return ' already decided for this game (delete the file to be asked again)
        Dim rules = Await RulesText()
        StepTo(0.6, "looking for unclear rules")
        Dim q = "Which rules does this rulebook leave unclear or contradictory, so that a computer version must choose? Only real gaps that change how the game plays " &
                "(for example ties, what happens when a deck runs out, how many cards with 2 players). At most 5; none is fine." & vbLf &
                "For each: a short question, 2–4 possible answers, and your best guess (one of the answers)." & vbLf &
                "Reply JSON {""unclear"": [{""question"": ""…"", ""options"": [""…""], ""guess"": ""…""}]}." & vbLf & vbLf &
                "=== RULEBOOK ===" & vbLf & rules
        Dim found As New List(Of UnclearRule)
        Try
            Dim ans = Await AskJson("You are a careful board game rules expert. Answer only with JSON.", q, UnclearSchema)
            For Each o In If(Json.Arr(Json.GetV(ans, "unclear")), New List(Of Object))
                Dim d = Json.Obj(o)
                If d Is Nothing OrElse Json.Str(d, "question").Trim() = "" Then Continue For
                Dim u As New UnclearRule With {.Question = Json.Str(d, "question").Trim(), .Guess = Json.Str(d, "guess").Trim()}
                u.Options = If(Json.Arr(Json.GetV(d, "options")), New List(Of Object)).Select(Function(x) Convert.ToString(x).Trim()).Where(Function(x) x <> "").Distinct().ToList()
                If u.Guess = "" AndAlso u.Options.Count > 0 Then u.Guess = u.Options(0)
                If u.Guess <> "" AndAlso Not u.Options.Contains(u.Guess) Then u.Options.Insert(0, u.Guess)
                If u.Options.Count > 0 Then found.Add(u)
            Next
        Catch ex As Exception When Not TypeOf ex Is OperationCanceledException
            Say("  (could not look for unclear rules: " & ex.Message & ")")
        End Try
        If found.Count = 0 Then
            Say("No unclear rules found.")
            File.WriteAllText(f, "")
            Return
        End If
        Dim answers As List(Of String) = Nothing
        Dim who = "the AI decided"
        If AskUser IsNot Nothing AndAlso S.AskWhenUnclear Then
            Say("The rulebook leaves " & found.Count & " rule(s) unclear — asking you…")
            answers = Await AskUser(found)
            If answers IsNot Nothing Then who = "you decided"
        End If
        Dim sb As New StringBuilder()
        For i = 0 To found.Count - 1
            Dim a = If(answers IsNot Nothing AndAlso i < answers.Count AndAlso answers(i).Trim() <> "", answers(i).Trim(), found(i).Guess)
            sb.AppendLine(found(i).Question & " → " & a)
        Next
        File.WriteAllText(f, sb.ToString())
        Say("Unclear rules (" & who & "):" & vbLf & String.Join(vbLf, sb.ToString().Trim().Split({vbLf}, StringSplitOptions.RemoveEmptyEntries).Select(Function(x) "  • " & x)))
    End Function

    ''' <summary>Decisions about unclear rules and the text printed on the card pictures: they go with the rulebook.</summary>
    Private Function BookExtras() As String
        Dim sb As New StringBuilder()
        Dim f = WorkFile("decisions.txt")
        If File.Exists(f) AndAlso File.ReadAllText(f).Trim() <> "" Then
            sb.AppendLine().AppendLine("=== DECISIONS ABOUT UNCLEAR RULES (follow them) ===").AppendLine(File.ReadAllText(f).Trim())
        End If
        Dim sheet = LoadSheet()
        If sheet IsNot Nothing Then
            sb.AppendLine().AppendLine("=== GAME SHEET (" & If(sheet.Confirmed, "checked by the designer — follow it exactly, above all the numbers", "filled in by the AI from the rulebook, not checked — where it differs, the rulebook is right") & ") ===").AppendLine(sheet.ToText().Trim())
        End If
        Dim led = If(leanExtras, "", LedgerForAi(Math.Max(2000, Math.Min(9000, If(CurrentEngine Is Nothing, 9000, CurrentEngine.ContextChars \ 12)))))
        If led <> "" Then sb.AppendLine().AppendLine("=== NUMBERED RULES OF THE RULEBOOK (the game must do every one of them) ===").AppendLine(led)
        Dim pj = WorkFile("pictures.json")
        If File.Exists(pj) Then
            Try
                Dim lines = Json.Arr(Json.Parse(File.ReadAllText(pj))).Select(Function(o) Json.Obj(o)).
                    Where(Function(d) d IsNot Nothing AndAlso Json.Str(d, "kind", "card") = "card" AndAlso Json.Str(d, "text").Trim().Length > 3).
                    Select(Function(d) "- " & If(Json.Str(d, "name") <> "", Json.Str(d, "name"), Path.GetFileNameWithoutExtension(Json.Str(d, "file"))) & ": " & Json.Str(d, "text").Trim().Replace(vbLf, " ")).Distinct().ToList()
                If lines.Count > 0 Then sb.AppendLine().AppendLine("=== TEXT PRINTED ON THE CARDS (read from the card pictures) ===").AppendLine(String.Join(vbLf, lines.Take(120)))
            Catch
            End Try
        End If
        Return sb.ToString()
    End Function

    ''' <summary>True after a question did not fit in the AI's memory: the numbered rule list is left out of the questions.</summary>
    Private leanExtras As Boolean

    Private Async Function Ask(system As String, user As String, jsonMode As Boolean, Optional schema As String = Nothing) As Task(Of String)
        Dim tooLong As AiTooLongException = Nothing
        Try
            Return Await AskOnce(system, user, jsonMode, schema)
        Catch ex As AiTooLongException When Not leanExtras AndAlso book.Length > 500 AndAlso user.Contains(book) AndAlso LoadLedger().Count > 0
            tooLong = ex
        End Try
        ' the numbered rules made the question too long for this AI: without them it fits (they are still checked one by one)
        leanExtras = True
        Say("  (the question was too long for the AI's memory: the numbered rule list is left out of the questions from now on)")
        Return Await AskOnce(system, user, jsonMode, schema)
    End Function

    Private Async Function AskOnce(system As String, user As String, jsonMode As Boolean, Optional schema As String = Nothing) As Task(Of String)
        ' The rulebook goes first, the same for every question of the build, so the AI keeps it read between questions
        ' (the built-in AI reuses it; Ollama and the online AIs cache it too) and only reads the new question each time.
        If book.Length > 500 AndAlso user.Contains(book) Then
            Dim u = user.Replace("=== RULEBOOK ===" & vbCrLf & book, "").Replace("=== RULEBOOK ===" & vbLf & book, "").Replace(book, "")
            Dim sys = "You help turn the board game rulebook below into a phone game. Follow the instructions in each message exactly." & vbLf & vbLf &
                      "=== RULEBOOK ===" & vbLf & book & BookExtras()
            Return Await CurrentEngine.AskAsync(sys, system & vbLf & vbLf & u.TrimEnd() & vbLf & "(The rulebook is at the start.)", If(jsonMode, If(schema, "{}"), Nothing), Nothing, Token, ct)
        End If
        Return Await CurrentEngine.AskAsync(system, user, If(jsonMode, If(schema, "{}"), Nothing), Nothing, Token, ct)
    End Function

    ''' <summary>Asks for JSON; if the answer is not valid JSON, asks once more with the error.</summary>
    Private Async Function AskJson(system As String, user As String, Optional schema As String = Nothing) As Task(Of Dictionary(Of String, Object))
        Dim ans = Await Ask(system, user, True, schema)
        For attempt = 1 To 2
            Dim problem As String = Nothing
            Try
                Dim d = Json.Obj(Json.Parse(Ai.ExtractJson(ans)))
                If d IsNot Nothing Then Return d
                problem = "The answer is not a JSON object."
            Catch ex As Exception
                problem = ex.Message
            End Try
            If attempt = 2 Then Exit For
            Say("  the answer was not valid JSON (" & problem & "), asking again…")
            ans = Await Ask(system, user & vbLf & vbLf & "IMPORTANT: your previous answer was not valid JSON (" & problem & "). Reply with one complete, valid JSON object only.", True, schema)
        Next
        Throw New Exception("The model did not give valid JSON. Try a bigger model.")
    End Function
End Class
