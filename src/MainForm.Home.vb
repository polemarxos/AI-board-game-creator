Option Strict On
Option Infer On
Imports System.Drawing
Imports System.IO
Imports System.Text
Imports System.Threading
Imports System.Windows.Forms

''' <summary>The one simple screen: choose a game, drop the rulebook and pictures, press Build, Play, Send to phone.
''' "Tell the AI what's wrong" changes the game in plain words. Everything else is behind "Show all steps".</summary>
Partial Public Class MainForm
    Friend tabHome As TabPage
    Private galleryKey As String = Nothing
    Private hFiles, hAiState, hToolsState, hResult As Label
    Private hDrop As Panel
    Private hBuild, hPlay, hPhone, hStop, hContinue, hFix, hGetAi, hGetTools As Button
    Private hStages As Label()
    Private hOut, hWish As TextBox
    Private hBusy As CancellationTokenSource
    Private ReadOnly hTokens As New StringBuilder()
    Private hTimer As System.Windows.Forms.Timer
    ' progress bar: how far this run is, what it does now, time so far and about how long is left
    Private hProg As ProgressBar
    Private hProgText As Label
    Private hProgRow As Control
    Private hDiffPanel As FlowLayoutPanel
    Private hDiffRow As Control
    Private hReport, hCards, hQueue, hPublish, hHealth, hPrint, hWeb, hRulesRev As Button
    Private hAskUnclear As CheckBox
    Private hTable As ComboBox
    Private hTableBusy As Boolean
    Private Shared ReadOnly TableLooks As String() = {"game", "felt", "wood", "dark", "blue"}
    Private hProgFrac As Double
    Private hProgWhat As String = ""
    Private hProgStart As Date
    Private hTokCount As Integer

    Private Shared ReadOnly BookExt As String() = {".pdf", ".docx", ".txt", ".md"}

    Private Function BuildHomeTab() As TabPage
        Dim tp As New TabPage("🏠 Home") With {.Padding = New Padding(18, 10, 18, 10), .AutoScroll = True, .BackColor = Color.FromArgb(250, 248, 242)}
        Dim big = New Font("Segoe UI", 12, FontStyle.Bold)
        Dim head As New Label() With {.Dock = DockStyle.Top, .Height = 46, .Font = New Font("Segoe UI", 18, FontStyle.Bold), .ForeColor = Color.FromArgb(60, 45, 30),
                                      .Text = "Make a board game app"}

        ' --- 1. which game: the "My games" gallery ---
        Dim r1 = Row(Step1("1"), Lbl("My games — click one to open it (right-click: folder, key backup):"))
        Dim r1b = Row(New Label() With {.Width = 36}, BuildGallery())

        ' --- 2. drop zone ---
        hDrop = New Panel() With {.Height = 92, .Width = 820, .BackColor = Color.White, .AllowDrop = True, .Cursor = Cursors.Hand, .Margin = New Padding(3, 4, 3, 4), .Padding = New Padding(4)}
        Dim dropText As New Label() With {.Dock = DockStyle.Fill, .TextAlign = ContentAlignment.MiddleCenter, .Font = New Font("Segoe UI", 11), .ForeColor = Color.DimGray,
            .Text = "Drop the rulebook (PDF / Word) and the card pictures or print sheets here" & vbLf & "— or click to choose files —"}
        hDrop.Controls.Add(dropText)
        AddHandler hDrop.Paint, Sub(o, e)
                                    Using pen As New Pen(Color.FromArgb(200, 160, 90), 2) With {.DashStyle = Drawing2D.DashStyle.Dash}
                                        e.Graphics.DrawRectangle(pen, 1, 1, hDrop.Width - 3, hDrop.Height - 3)
                                    End Using
                                End Sub
        For Each c As Control In {CType(hDrop, Control), dropText}
            AddHandler c.DragEnter, Sub(o, e) e.Effect = If(e.Data.GetDataPresent(DataFormats.FileDrop), DragDropEffects.Copy, DragDropEffects.None)
            AddHandler c.DragDrop, Sub(o, e) AddHomeFiles(TryCast(e.Data.GetData(DataFormats.FileDrop), String()))
            AddHandler c.Click, Sub() ChooseHomeFiles()
        Next
        dropText.AllowDrop = True
        hFiles = New Label() With {.AutoSize = True, .ForeColor = Color.DimGray, .MaximumSize = New Size(900, 0)}
        Dim r2 = Row(Step1("2"), hDrop)
        Dim r2b = Row(New Label() With {.Width = 36}, hFiles)

        ' --- 3. build ---
        hBuild = New Button() With {.Text = "✨ Build my game", .Size = New Size(230, 52), .Font = big, .FlatStyle = FlatStyle.System}
        hContinue = New Button() With {.Text = "Continue where it stopped", .Size = New Size(200, 52), .FlatStyle = FlatStyle.System}
        hStop = New Button() With {.Text = "Stop", .Size = New Size(80, 52), .FlatStyle = FlatStyle.System, .Enabled = False}
        AddHandler hBuild.Click, Sub() HomeBuild(False)
        AddHandler hContinue.Click, Sub() HomeBuild(True)
        AddHandler hStop.Click, Sub()
                                    If hBusy Is Nothing OrElse hBusy.IsCancellationRequested Then Return
                                    hBusy.Cancel()
                                    hStop.Enabled = False : hStop.Text = "Stopping…"
                                    SetStatus("Stopping…")
                                    Log("⏹ Stopping…")
                                End Sub
        hAiState = New Label() With {.AutoSize = True}
        hToolsState = New Label() With {.AutoSize = True}
        hGetAi = MkBtn("Download the AI", AddressOf HomeGetAi)
        hGetTools = MkBtn("Install tools", Sub() SetupAll())
        hAskUnclear = New CheckBox() With {.Text = "Ask me when the rulebook is unclear", .AutoSize = True, .Checked = S.AskWhenUnclear, .Margin = New Padding(16, 8, 3, 3)}
        AddHandler hAskUnclear.CheckedChanged, Sub()
                                                   S.AskWhenUnclear = hAskUnclear.Checked : S.Save()
                                               End Sub
        hQueue = New Button() With {.Text = "Build several games…", .Size = New Size(170, 52), .FlatStyle = FlatStyle.System}
        AddHandler hQueue.Click, Sub() HomeQueue()
        Dim r3 = Row(Step1("3"), hBuild, hContinue, hStop, New Label() With {.Width = 16}, hQueue)
        Dim r3b = Row(New Label() With {.Width = 36}, hAiState, hGetAi, MkBtn("AI settings…", Sub() GoTo1(tabSettings)), New Label() With {.Width = 20}, hToolsState, hGetTools, hAskUnclear)

        Dim stagesPanel As New FlowLayoutPanel() With {.AutoSize = True, .FlowDirection = FlowDirection.LeftToRight, .WrapContents = True, .Margin = New Padding(40, 2, 3, 2), .MaximumSize = New Size(1100, 0)}
        hStages = AutoBuilder.StageNames.Select(Function(n, i) New Label() With {.AutoSize = True, .Font = New Font("Segoe UI", 10), .ForeColor = Color.Gray,
                                                                                   .Text = "○ " & n, .Margin = New Padding(3, 2, 14, 2)}).ToArray()
        stagesPanel.Controls.AddRange(hStages)
        Dim r3c = Row(stagesPanel)
        hProg = New ProgressBar() With {.Width = 560, .Height = 22, .Minimum = 0, .Maximum = 1000, .Style = ProgressBarStyle.Continuous, .Margin = New Padding(40, 6, 8, 2)}
        hProgText = New Label() With {.AutoSize = True, .Font = New Font("Segoe UI", 9.5F), .ForeColor = Color.FromArgb(70, 70, 70), .Margin = New Padding(3, 8, 3, 2), .MaximumSize = New Size(560, 0)}
        hProgRow = Row(hProg, hProgText)
        hProgRow.Visible = False
        hResult = New Label() With {.AutoSize = True, .Font = New Font("Segoe UI", 10.5F, FontStyle.Bold), .MaximumSize = New Size(1000, 0), .Margin = New Padding(40, 4, 3, 4)}

        ' --- 4. play and send ---
        hPlay = New Button() With {.Text = "▶ Play it on this PC", .Size = New Size(230, 46), .Font = big, .FlatStyle = FlatStyle.System}
        hPhone = New Button() With {.Text = "📱 Send to my phone", .Size = New Size(230, 46), .Font = big, .FlatStyle = FlatStyle.System}
        AddHandler hPlay.Click, Sub() PlayInBrowser()
        AddHandler hPhone.Click, Sub() HomeSendToPhone()
        hCards = New Button() With {.Text = "🃏 Check the cards", .Size = New Size(170, 46), .FlatStyle = FlatStyle.System}
        hReport = New Button() With {.Text = "📊 Play-test report", .Size = New Size(170, 46), .FlatStyle = FlatStyle.System}
        AddHandler hCards.Click, Sub() HomeCards()
        AddHandler hReport.Click, Sub() HomeReport()
        hPublish = New Button() With {.Text = "🌍 Publish update", .Size = New Size(170, 46), .FlatStyle = FlatStyle.System}
        AddHandler hPublish.Click, Sub() HomePublish()
        hHealth = New Button() With {.Text = "🩺 Health check", .Size = New Size(170, 46), .FlatStyle = FlatStyle.System}
        AddHandler hHealth.Click, Sub() HomeHealth()
        hPrint = New Button() With {.Text = "🖨 Print-and-play", .Size = New Size(170, 46), .FlatStyle = FlatStyle.System}
        AddHandler hPrint.Click, Sub() HomePrint()
        hWeb = New Button() With {.Text = "🌐 Web version", .Size = New Size(170, 46), .FlatStyle = FlatStyle.System}
        AddHandler hWeb.Click, Sub() HomeWeb()
        Dim r4 = Row(Step1("4"), hPlay, hPhone, New Label() With {.Width = 16}, hHealth, hCards, hReport)
        hTable = New ComboBox() With {.DropDownStyle = ComboBoxStyle.DropDownList, .Width = 220, .Margin = New Padding(3, 12, 3, 3)}
        hTable.Items.AddRange({"Table: the game's colours", "Table: green felt", "Table: wood", "Table: dark", "Table: blue"})
        AddHandler hTable.SelectedIndexChanged, Sub() TableChanged()
        hRulesRev = New Button() With {.Text = "📋 Rules review", .Size = New Size(170, 46), .FlatStyle = FlatStyle.System}
        AddHandler hRulesRev.Click, Sub() HomeRulesReview()
        Dim r4b = Row(New Label() With {.Width = 36}, hRulesRev, hPrint, hWeb, hPublish, New Label() With {.Width = 16}, hTable)
        hDiffPanel = New FlowLayoutPanel() With {.AutoSize = True, .FlowDirection = FlowDirection.TopDown, .WrapContents = False, .Margin = New Padding(40, 0, 3, 6)}
        hDiffRow = Row(hDiffPanel)
        hDiffRow.Visible = False

        ' --- 5. tell the AI what's wrong ---
        hWish = New TextBox() With {.Width = 640, .Height = 54, .Multiline = True, .Font = New Font("Segoe UI", 10.5F), .ScrollBars = ScrollBars.Vertical}
        hFix = New Button() With {.Text = "Change it", .Size = New Size(140, 54), .Font = big, .FlatStyle = FlatStyle.System}
        AddHandler hFix.Click, AddressOf HomeChange
        Dim r5h = Row(Step1("5"), Lbl("Something not right? Tell the AI in your own words, e.g. ""the hero moves with two dice"" or ""the Princess is worth 8"":"))
        Dim r5 = Row(New Label() With {.Width = 36}, hWish, hFix)

        ' --- AI output ---
        hOut = New TextBox() With {.Multiline = True, .ReadOnly = True, .ScrollBars = ScrollBars.Vertical, .Height = 150, .Width = 900, .WordWrap = True,
                                   .Font = New Font("Consolas", 8.5F), .BackColor = Color.FromArgb(30, 32, 40), .ForeColor = Color.FromArgb(200, 220, 255), .Margin = New Padding(40, 2, 3, 2)}
        Dim r6 = Row(hOut)
        Dim r6h = Row(New Label() With {.Width = 36}, Lbl("What the AI is writing:"), MkBtn("Show all steps (advanced)", AddressOf ShowAllSteps),
                      MkBtn("Forget the AI's answers", AddressOf ForgetAiAnswers))
        hTimer = New System.Windows.Forms.Timer() With {.Interval = 250}
        AddHandler hTimer.Tick, Sub()
                                    Dim t As String
                                    SyncLock hTokens
                                        If hTokens.Length = 0 Then Return
                                        t = hTokens.ToString() : hTokens.Clear()
                                    End SyncLock
                                    hTokCount += t.Length
                                    If hOut.TextLength > 60000 Then hOut.Text = hOut.Text.Substring(hOut.TextLength - 20000)
                                    hOut.AppendText(t.Replace(vbCrLf, vbLf).Replace(vbLf, vbCrLf))
                                End Sub
        ' Dock=Top stacks in reverse order of adding
        Dim progTimer As New System.Windows.Forms.Timer() With {.Interval = 1000}
        AddHandler progTimer.Tick, Sub() ShowProgress()
        progTimer.Start()
        For Each c As Control In {CType(r6, Control), r6h, r5, r5h, r4b, r4, hDiffRow, Row(hResult), hProgRow, r3c, r3b, r3, r2b, r2, r1b, r1, head}
            tp.Controls.Add(c)
        Next
        ' short help when the mouse rests on a button
        Dim tips As New ToolTip() With {.AutoPopDelay = 15000, .InitialDelay = 400, .ShowAlways = True}
        tips.SetToolTip(hBuild, "Reads the rulebook, makes the rules, tests them with computer players and makes the app — all by itself.")
        tips.SetToolTip(hContinue, "Goes on from the step (and fix round) where the last build stopped.")
        tips.SetToolTip(hStop, "Stops the build. Everything done so far is kept; 'Continue where it stopped' goes on from there.")
        tips.SetToolTip(hPlay, "Opens the game in your browser, exactly as on the phone, against computer players.")
        tips.SetToolTip(hPhone, "Shows a QR code: scan it with the phone (same Wi-Fi) to install the app.")
        tips.SetToolTip(hHealth, "Checks the whole game: rules, test games, pictures, the app, the signing key, publishing.")
        tips.SetToolTip(hCards, "Every card with its picture, text and what the game makes it do — correct them here.")
        tips.SetToolTip(hReport, "What the computer test games showed: who wins, how long games take, cards that are never played.")
        tips.SetToolTip(hRulesRev, "Every numbered rule of the rulebook next to what the game does, with its check and tests. Tick what is right, correct what is not.")
        tips.SetToolTip(hPrint, "A PDF with every card at real size, cut marks and backs — to print and play at the table.")
        tips.SetToolTip(hWeb, "Publishes the game as a website that also plays on iPhone and iPad.")
        tips.SetToolTip(hPublish, "Sends the newest app to your GitHub or server; phones with the app see 'A new version is available'.")
        tips.SetToolTip(hFix, "The AI changes the game as you describe it, then tests it again.")
        tips.SetToolTip(hDrop, "Drop the rulebook (PDF / Word), card sheets or photos here — or click to choose files.")
        AddHandler tp.Resize, Sub() If hGallery IsNot Nothing Then hGallery.Width = Math.Max(600, tp.ClientSize.Width - tp.Padding.Horizontal - 100)
        Return tp
    End Function

    Private Class GameItem
        Public Name, Folder As String
        Public Overrides Function ToString() As String
            Return Name
        End Function
    End Class

    Private Shared Function Step1(n As String) As Label
        Return New Label() With {.Text = n, .AutoSize = False, .Size = New Size(30, 30), .TextAlign = ContentAlignment.MiddleCenter, .Font = New Font("Segoe UI", 13, FontStyle.Bold),
                                 .ForeColor = Color.White, .BackColor = Color.FromArgb(200, 150, 60), .Margin = New Padding(3, 8, 6, 3)}
    End Function

    Friend Sub RefreshHome()
        If hGallery Is Nothing Then Return
        ' the gallery is rebuilt only when a game, its app or the open game changed
        Try
            Dim key = If(proj?.Folder, "") & "|" & String.Join("|", AllGames().Select(Function(g) g.Folder & ":" & If(LatestApkIn(g.Folder), "")))
            If key <> galleryKey Then galleryKey = key : RefreshGallery()
        Catch ex As Exception
            ErrorLog.Problem("gallery", ex)
        End Try
        Dim has = proj IsNot Nothing
        hDrop.Enabled = has
        ' files
        If has Then
            Dim src = proj.Sources()
            Dim books = src.Where(Function(f) BookExt.Contains(Path.GetExtension(f).ToLowerInvariant())).ToList()
            hFiles.Text = If(src.Count = 0, "No files yet.", "✔ " & String.Join(", ", src.Take(8).Select(Function(f) Path.GetFileName(f))) & If(src.Count > 8, " and " & (src.Count - 8) & " more", "") &
                          If(books.Count = 0, If(src.Count > 0, "   (no rulebook file: the AI will look for rulebook pages among the photos)", "   ⚠ add the rulebook too"), ""))
            hFiles.ForeColor = If(books.Count = 0, Color.DarkOrange, Color.SeaGreen)
        Else
            hFiles.Text = "Make a new game first (＋ New game…)."
            hFiles.ForeColor = Color.DimGray
        End If
        ' AI and tools
        Dim aiOk = AiReady()
        hAiState.Text = If(aiOk, "✔ ", "⚠ ") & Ai.Describe(S)
        hAiState.ForeColor = If(aiOk, Color.SeaGreen, Color.DarkOrange)
        hGetAi.Visible = S.AiMode = "local" AndAlso Not aiOk
        Dim tools = ToolsReady()
        hToolsState.Text = If(tools, "✔ App tools ready", "⚠ App tools not installed (needed to make the app)")
        hToolsState.ForeColor = If(tools, Color.SeaGreen, Color.DarkOrange)
        hGetTools.Visible = Not tools
        ' steps
        Dim busy = hBusy IsNot Nothing
        hBuild.Enabled = has AndAlso Not busy
        hFix.Enabled = has AndAlso Not busy AndAlso File.Exists(If(proj?.GameFile, "")) AndAlso RulesReady()
        hPlay.Enabled = has AndAlso Not busy AndAlso RulesReady()
        hPhone.Enabled = has AndAlso Not busy AndAlso RulesReady()
        hStop.Enabled = busy AndAlso Not hBusy.IsCancellationRequested
        If Not busy Then hStop.Text = "Stop"
        hQueue.Enabled = Not busy
        hPublish.Visible = S.AppUpdates <> "off"
        hPublish.Enabled = has AndAlso Not busy AndAlso LatestApk() IsNot Nothing
        Dim ready = has AndAlso Not busy AndAlso File.Exists(If(proj?.GameFile, ""))
        hRulesRev.Enabled = ready AndAlso File.Exists(Path.Combine(If(proj?.Folder, ""), "autobuild", "rule-ledger.json"))
        hHealth.Enabled = ready : hPrint.Enabled = ready : hWeb.Enabled = ready : hTable.Enabled = ready
        If ready Then
            hTableBusy = True
            Try
                Dim th = Json.Obj(Json.GetV(Json.Obj(Json.Parse(File.ReadAllText(proj.GameFile))), "theme"))
                hTable.SelectedIndex = Math.Max(0, Array.IndexOf(TableLooks, If(th Is Nothing, "game", Json.Str(th, "table", "game"))))
            Catch
            End Try
            hTableBusy = False
        End If
        hCards.Enabled = has AndAlso Not busy AndAlso File.Exists(If(proj?.GameFile, ""))
        hReport.Enabled = has AndAlso Not busy AndAlso File.Exists(Path.Combine(If(proj?.Folder, ""), "autobuild", "playtest-report.txt"))
        If Not busy Then ShowDifferences()
        hDiffRow.Visible = Not busy ' the old list goes away while the game is being built; the new one comes back after
        If has AndAlso Not busy Then
            Dim ab As New AutoBuilder(S, proj)
            Dim fm = ab.FirstMissingStage()
            hContinue.Enabled = fm > 0
            For i = 0 To hStages.Length - 1
                Dim apkDone = i = 5 AndAlso Directory.Exists(proj.OutDir) AndAlso Directory.GetFiles(proj.OutDir, "*.apk").Length > 0
                HomeStage(i, If(i < fm OrElse apkDone, "done", "waiting"))
            Next
        ElseIf busy Then
            hContinue.Enabled = False ' a build is running
        Else
            hContinue.Enabled = False
            For i = 0 To hStages.Length - 1 : HomeStage(i, "waiting") : Next
        End If
    End Sub

    Private Function AiReady() As Boolean
        Select Case S.AiMode
            Case "local" : Return Ai.CurrentLocalModel(S).Downloaded
            Case "ollama" : Return S.OllamaModel <> ""
            Case "online" : Return S.OnlineKey <> ""
            Case Else : Return False
        End Select
    End Function

    Private Sub ChooseHomeFiles()
        If proj Is Nothing Then Return
        Using od As New OpenFileDialog() With {.Multiselect = True, .Title = "Add the rulebook, card sheets and photos",
            .Filter = "Rulebooks and pictures|*.pdf;*.docx;*.txt;*.md;*.png;*.jpg;*.jpeg;*.bmp;*.gif;*.tif;*.tiff;*.webp;*.zip|All files|*.*"}
            If od.ShowDialog(Me) = DialogResult.OK Then AddHomeFiles(od.FileNames)
        End Using
    End Sub

    Private Sub AddHomeFiles(files As String())
        If files Is Nothing Then Return
        ' a whole game exported from the Studio
        Dim games = files.Where(Function(x) x.EndsWith(".bgsgame", StringComparison.OrdinalIgnoreCase)).ToList()
        For Each g In games : ImportGame(g) : Next
        files = files.Except(games).ToArray()
        If proj Is Nothing OrElse files.Length = 0 Then Return
        For Each f In files
            Try
                If Directory.Exists(f) Then
                    For Each g In Directory.GetFiles(f) : proj.AddSource(g) : Log("Added " & Path.GetFileName(g)) : Next
                Else
                    proj.AddSource(f) : Log("Added " & Path.GetFileName(f))
                End If
            Catch ex As Exception
                Log("Could not add " & f & ": " & ex.Message)
            End Try
        Next
        RefreshHome()
    End Sub

    Private Async Sub HomeGetAi()
        If Await DownloadModelAsync(Ai.CurrentLocalModel(S)) Then RefreshHome()
    End Sub

    Private Sub HomeStage(i As Integer, st As String)
        If InvokeRequired Then BeginInvoke(New Action(Of Integer, String)(AddressOf HomeStage), i, st) : Return
        Dim l = hStages(i)
        Dim n = AutoBuilder.StageNames(i)
        Select Case st
            Case "done" : l.Text = "✔ " & n : l.ForeColor = Color.SeaGreen : l.Font = New Font("Segoe UI", 10)
            Case "running" : l.Text = "➜ " & n & "…" : l.ForeColor = Color.FromArgb(200, 120, 20) : l.Font = New Font("Segoe UI", 10, FontStyle.Bold)
            Case "failed" : l.Text = "✖ " & n : l.ForeColor = Color.Firebrick : l.Font = New Font("Segoe UI", 10, FontStyle.Bold)
            Case "stopped" : l.Text = "■ " & n : l.ForeColor = Color.Gray : l.Font = New Font("Segoe UI", 10)
            Case "skipped" : l.Text = "– " & n : l.ForeColor = Color.Gray : l.Font = New Font("Segoe UI", 10)
            Case Else : l.Text = "○ " & n : l.ForeColor = Color.Gray : l.Font = New Font("Segoe UI", 10)
        End Select
    End Sub

    ''' <summary>Puts new rules in the editor. Picture names the AI chose go into Game info first, so saving keeps them.</summary>
    Private Sub ApplyAiRules(text As String)
        If InvokeRequired Then Invoke(New Action(Of String)(AddressOf ApplyAiRules), text) : Return
        Try
            Dim th = Json.Obj(Json.GetV(Json.Obj(Json.Parse(text)), "theme"))
            If th IsNot Nothing Then
                If pCover.Text.Trim() = "" AndAlso Json.Str(th, "cover") <> "" Then pCover.Text = Json.Str(th, "cover")
                If pBack.Text.Trim() = "" AndAlso Json.Str(th, "cardBack") <> "" Then pBack.Text = Json.Str(th, "cardBack")
                ' the first rules of a new game: its look fills the boxes (so a later save keeps it)
                If Not themeLoaded Then
                    pRatio.Value = CDec(Math.Max(0.5, Math.Min(2.5, Json.Num(th, "cardRatio", 1.4))))
                    If pMusic.Items.Contains(Json.Str(th, "music", "calm")) Then pMusic.SelectedItem = Json.Str(th, "music", "calm")
                    SetHex(pBg, Json.Str(th, "bg", "#20263a")) : SetHex(pAccent, Json.Str(th, "accent", "#e3b04b"))
                    themeLoaded = True
                End If
            End If
        Catch
        End Try
        SetEditor(text, True)
    End Sub

    ''' <summary>Makes sure the AI can run; offers to download the built-in model. Nothing = cannot.</summary>
    Private Async Function GetEngine() As Threading.Tasks.Task(Of AiEngine)
        If S.AiMode = "off" Then
            MessageBox.Show(Me, "The AI is switched off. Turn it on in Settings → AI.", "AI") : Return Nothing
        End If
        If S.AiMode = "local" AndAlso Not Ai.CurrentLocalModel(S).Downloaded Then
            Dim m = Ai.CurrentLocalModel(S)
            If MessageBox.Show(Me, "The built-in AI (" & m.Title & ", " & m.TotalGB.ToString("0.0") & " GB) is not downloaded yet." & vbLf &
                               "It was chosen for this PC's graphics card and memory. Download it now?", "Download the AI", MessageBoxButtons.YesNo, MessageBoxIcon.Question) <> DialogResult.Yes Then Return Nothing
            If Not Await DownloadModelAsync(m) Then Return Nothing
        End If
        SetStatus("Starting the AI…")
        Try
            Return Await Threading.Tasks.Task.Run(Function() Ai.Create(S))
        Catch ex As Exception
            ErrorLog.Problem("AI start", ex)
            Log("✖ AI: " & ex.Message)
            MessageBox.Show(Me, "The AI could not start: " & ex.Message & vbLf & vbLf & "The details are in the log (Help → Report a problem).", "AI", MessageBoxButtons.OK, MessageBoxIcon.Warning)
            Return Nothing
        End Try
    End Function

    ''' <summary>The next build asks the AI everything again (saved answers are used only while the input is the same).</summary>
    Private Sub ForgetAiAnswers()
        If proj Is Nothing Then Return
        Call New AutoBuilder(S, proj).ForgetAiAnswers()
        Log("The AI's saved answers for this game were deleted: the next build asks the AI everything again.")
    End Sub

    Private Function NewBuilder(eng As AiEngine) As AutoBuilder
        Dim ab As New AutoBuilder(S, proj) With {.Engine = eng, .FixRounds = 5, .MakeApp = ToolsReady(), .Log = AddressOf Log, .StageChanged = AddressOf HomeStage}
        ab.Token = Sub(t)
                       SyncLock hTokens : hTokens.Append(t) : End SyncLock
                   End Sub
        ab.RulesReady = AddressOf ApplyAiRules
        ab.AskUser = Function(qs) AskUnclear(qs)
        ab.AskFix = Function(q) AskAboutRule(q)
        ab.AskSheet = Function(sh) AskGameSheet(sh)
        ' the rules can be written by the online AI while the rest stays on the built-in AI
        If S.RulesAi = "online" AndAlso S.AiMode <> "online" AndAlso S.OnlineKey <> "" Then
            Try
                ab.RulesEngine = New OnlineEngine(S)
            Catch ex As Exception
                Log("⚠ The online AI for the rules could not start (" & ex.Message & "): the main AI writes them.")
            End Try
        End If
        ' an independent checker: the online AI checks the rules one by one and writes the tests (it did not write the rules)
        If S.CheckAi = "online" AndAlso S.OnlineKey <> "" AndAlso Not (S.AiMode = "online") AndAlso ab.RulesEngine Is Nothing Then
            Try
                ab.CheckEngine = New OnlineEngine(S)
            Catch ex As Exception
                Log("⚠ The online AI for checking could not start (" & ex.Message & "): the main AI checks.")
            End Try
        End If
        ab.Progress = Sub(f, what)
                          hProgFrac = f : hProgWhat = what : hTokCount = 0
                          If IsHandleCreated Then BeginInvoke(New Action(AddressOf ShowProgress))
                      End Sub
        Return ab
    End Function

    ''' <summary>Updates the progress bar, its text and the Windows taskbar button (every second and on every step).</summary>
    Private Sub ShowProgress()
        If hProg Is Nothing OrElse hBusy Is Nothing Then Return
        Dim f = Math.Max(0, Math.Min(1, hProgFrac))
        hProg.Value = CInt(f * 1000)
        Dim el = Date.Now - hProgStart
        Dim sb As New StringBuilder()
        sb.Append(CInt(Math.Floor(f * 100)) & "% · " & hProgWhat)
        If hTokCount > 40 Then sb.Append(" (the AI has written " & (hTokCount \ 5).ToString("N0") & " words)")
        sb.Append(vbCrLf & Clock(el) & " so far")
        ' a rough estimate, only once there is enough to go on
        If f >= 0.08 AndAlso el.TotalSeconds >= 30 AndAlso f < 1 Then
            Dim left = TimeSpan.FromSeconds(el.TotalSeconds / f * (1 - f))
            sb.Append(" · about " & If(left.TotalMinutes < 1, "1 min", CInt(Math.Ceiling(left.TotalMinutes)) & " min") & " left")
        End If
        hProgText.Text = sb.ToString()
        Taskbar.SetProgress(Me, f)
    End Sub

#If MONOCHECK Then
    ''' <summary>Screenshot test: shows the progress bar as in a running build.</summary>
    Friend Sub DemoUnclear()
        Dim qs As New List(Of AutoBuilder.UnclearRule) From {
            New AutoBuilder.UnclearRule With {.Question = "When two players tie with the same highest card at the end of a round, who wins the round?", .Options = New List(Of String) From {"Both win a token", "The one with the higher total of played cards", "Nobody"}, .Guess = "The one with the higher total of played cards"},
            New AutoBuilder.UnclearRule With {.Question = "If the deck is empty when a Prince is played, what does the player draw?", .Options = New List(Of String) From {"The face-down set-aside card", "Nothing"}, .Guess = "The face-down set-aside card"}}
        BeginInvoke(New Action(Sub() ShowUnclearDialog(qs)))
    End Sub

    Friend Sub DemoSheet()
        Dim sh As New AutoBuilder.GameSheet With {.MinPlayers = 2, .MaxPlayers = 8, .Setup = "Shuffle the deck, remove the top card face down. With 2 players also remove 3 face up. Deal 1 card to each player.",
            .Turn = "Draw a card, then play one of your two cards and do what it says.", .RoundEnd = "When the deck is empty or only one player is left; the highest card (or the last player) wins a token.",
            .GameEnd = "The first to 7 tokens (2 players), 5 (3), 4 (4-8) wins."}
        For Each it In {({"Guard", "card", "2-4: 5; 5-8: 8", "1"}), ({"Priest", "card", "2", "2"}), ({"Count", "card", "2-4: 0; 5-8: 2", "5, only with 5-8 players"}), ({"Assassin", "card", "2-4: 0; 5-8: 1", "0"}), ({"Token of affection", "token", "25", ""})}
            sh.Items.Add(New AutoBuilder.SheetItem With {.Name = it(0), .Kind = it(1), .Copies = it(2), .Note = it(3)})
        Next
        sh.Warning = sh.TotalsWarning("Shuffle these 16 cards. With 5 to 8 players, assemble all 32 of the cards into a deck.")
        BeginInvoke(New Action(Sub() ShowSheetDialog(sh)))
    End Sub

    Friend Sub DemoRuleQuestion()
        Dim q As New AutoBuilder.RuleQuestion With {.Problem = "Rule test failed: The Assassin knocks out a player who chooses its holder with a Guard — never happened in 24 games",
            .Explanation = "The Assassin's effect is written in onPlay, so it only runs when the Assassin itself is played, never when a Guard chooses its holder."}
        q.Options.Add("Fix it like this: move the Assassin's ops to onChosen and check typeOf(by) == 'guard'")
        q.Options.Add(AutoBuilder.IgnoreAnswer) : q.Options.Add(AutoBuilder.LeaveAnswer)
        q.Guess = q.Options(0)
        BeginInvoke(New Action(Sub() ShowRuleDialog(q)))
    End Sub

    Friend Sub DemoProgress()
        BeginBusy("Building…")
        hProgStart = Date.Now.AddMinutes(-6)
        hProgFrac = 0.42 : hProgWhat = "Write the rules — checking against the rulebook" : hTokCount = 2400
        For i = 0 To 2 : HomeStage(i, "done") : Next
        HomeStage(3, "running")
        ShowProgress()
    End Sub
#End If

    Private Shared Function Clock(t As TimeSpan) As String
        Return If(t.TotalHours >= 1, CInt(Math.Floor(t.TotalHours)) & ":" & t.Minutes.ToString("00") & ":" & t.Seconds.ToString("00"), CInt(Math.Floor(t.TotalMinutes)) & ":" & t.Seconds.ToString("00"))
    End Function

    Private Sub BeginBusy(what As String)
        hBusy = New CancellationTokenSource()
        ToolRunner.StopToken = hBusy.Token
        hOut.Clear() : hTimer.Start()
        hResult.Text = ""
        hProgFrac = 0 : hProgWhat = "starting…" : hTokCount = 0 : hProgStart = Date.Now
        hProgRow.Visible = True
        ShowProgress()
        SetStatus(what)
        RefreshHome()
    End Sub

    Private Sub EndBusy()
        hTimer.Stop()
        hBusy = Nothing
        ToolRunner.StopToken = CancellationToken.None
        hProgRow.Visible = False
        Taskbar.SetProgress(Me, -1)
        RefreshHome()
        RefreshStart()
    End Sub

    ''' <summary>The table under the cards in the app (theme.table in game.json; players can still change it in the app).</summary>
    Private Sub TableChanged()
        If hTableBusy OrElse proj Is Nothing OrElse Not File.Exists(proj.GameFile) Then Return
        Try
            Dim g = Json.Obj(Json.Parse(File.ReadAllText(proj.GameFile)))
            Dim th = Json.Obj(Json.GetV(g, "theme"))
            If th Is Nothing Then th = New Dictionary(Of String, Object) : g("theme") = th
            Dim look = TableLooks(Math.Max(0, hTable.SelectedIndex))
            If look = "game" Then th.Remove("table") Else th("table") = look
            Dim text = Json.Stringify(g)
            File.WriteAllText(proj.GameFile, text, New UTF8Encoding(False))
            ApplyAiRules(text)
            Log("Table look: " & look & " (press ▶ Play it to see it; 📱 Send to my phone puts it in the app).")
        Catch ex As Exception
            Log("✖ " & ex.Message)
        End Try
    End Sub

    Private Async Sub HomeBuild(continueRun As Boolean)
        If proj Is Nothing OrElse hBusy IsNot Nothing Then Return
        If proj.Sources().Count = 0 Then
            MessageBox.Show(Me, "Add the rulebook first (PDF, Word or text file, or photos of its pages): drop it on step 2.", "Build my game") : Return
        End If
        If Not ToolsReady() Then
            If MessageBox.Show(Me, "The tools that read PDFs and make the app are not installed yet (about 190 MB, once). Install them now?" & vbLf &
                               "(No = build the game without making the app.)", "Tools", MessageBoxButtons.YesNo, MessageBoxIcon.Question) = DialogResult.Yes Then
                If Not Await RunSetupTask("Installing the tools", Function(st, ct) st.InstallOrRepair(S, False, ct)) Then Return
            End If
        End If
        If Not continueRun AndAlso File.Exists(proj.GameFile) AndAlso RulesReady() AndAlso
           MessageBox.Show(Me, "This game already has rules. Build everything again from the rulebook? (The current rules are kept in the history folder.)", "Build my game",
                           MessageBoxButtons.YesNo, MessageBoxIcon.Question) <> DialogResult.Yes Then Return
        SaveAll(False)
        Dim eng = Await GetEngine()
        If eng Is Nothing Then SetStatus("Ready") : Return
        If Not continueRun Then ClearOldDifferences()
        BeginBusy("Building " & proj.Name & " with " & eng.Name & "…")
        Dim name = proj.Name
        Try
            Dim msg = Await RunBuild(eng, continueRun)
            SetStatus("Finished")
            Taskbar.Notify(Me, name & " is ready", msg, True)
            If Not String.IsNullOrEmpty(lastApk) Then OfferKeystoreBackup()
        Catch ex As OperationCanceledException
            Log("Stopped. Press 'Continue where it stopped' to go on.")
            hResult.Text = "Stopped." : hResult.ForeColor = Color.Gray
            SetStatus("Stopped")
        Catch ex As Exception
            Log("✖ " & ex.Message)
            hResult.Text = "✖ " & ex.Message : hResult.ForeColor = Color.Firebrick
            SetStatus("Stopped with a problem")
            Taskbar.Notify(Me, name & ": the build stopped", ex.Message, False)
        Finally
            EndBusy()
        End Try
    End Sub

    Private lastApk As String

    ''' <summary>A new build from the rulebook: the differences found in the old rules no longer apply (the new rules get their own check).
    ''' Reports from playing ("From play: …") are kept.</summary>
    Private Sub ClearOldDifferences()
        Try
            Dim f = Path.Combine(proj.Folder, "autobuild", "rule-check.txt")
            If Not File.Exists(f) Then Return
            Dim keep = File.ReadAllLines(f).Where(Function(x) x.Trim().StartsWith("From play:")).ToList()
            If keep.Count = 0 Then File.Delete(f) Else File.WriteAllText(f, String.Join(vbLf, keep) & vbLf)
        Catch ex As Exception
            ErrorLog.Problem("clear old differences", ex)
        End Try
        diffKey = Nothing
    End Sub

    ''' <summary>Builds the open game (from the start or where it stopped) and shows the result; returns a short summary.
    ''' Errors and "Stop" are thrown to the caller.</summary>
    Private Async Function RunBuild(eng As AiEngine, continueRun As Boolean, Optional unattended As Boolean = False) As Threading.Tasks.Task(Of String)
        Dim ab = NewBuilder(eng)
        If unattended Then ab.AskUser = Nothing : ab.AskFix = Nothing : ab.AskSheet = Nothing ' nobody to ask (several games in a row): the AI decides
        Dim from = If(continueRun, ab.FirstMissingStage(), 0)
        If continueRun AndAlso from >= 4 Then from = 4 ' continuing after the tests means: more fix rounds
        Log("✨ Build my game — " & proj.Name & " with " & eng.Name)
        lastApk = Nothing
        Await ab.RunAsync(from, hBusy.Token)
        lastApk = ab.ApkPath
        LoadProjectFieldsVersion() ' the build may have raised the app version
        LoadMaker()
        RefreshCardImages()
        hResult.Text = If(ab.Success, "✔ Done! Computer players finished all the test games without problems.", "Done, but some test problems remain — see the log. Press 'Continue where it stopped' for more fix rounds.") &
                       If(Not String.IsNullOrEmpty(ab.ApkPath), "  The app is ready — press 📱 Send to my phone.", "  Press ▶ Play it on this PC.") &
                       If(ab.RuleDifferences.Count > 0, vbCrLf & "⚠ " & ab.RuleDifferences.Count & " rule(s) may differ from the rulebook — see the list below.", "") &
                       If(ab.PlayWarnings.Count > 0, vbCrLf & "📊 The play-test report found " & ab.PlayWarnings.Count & " thing(s) worth a look.", "") &
                       If(ab.CoverageSummary() <> "", vbCrLf & "📋 " & ab.CoverageSummary() & " — see 📋 Rules review.", "")
        hResult.ForeColor = If(ab.Success AndAlso ab.RuleDifferences.Count = 0, Color.SeaGreen, Color.DarkOrange)
        If ab.Health IsNot Nothing Then
            hResult.Text &= vbCrLf & HealthSummary(ab.Health)
            If ab.Health.Any(Function(x) x.Level = "bad") Then hResult.ForeColor = Color.DarkOrange
        End If
        If S.UpdAuto AndAlso S.AppUpdates <> "off" AndAlso Not String.IsNullOrEmpty(ab.ApkPath) Then Await PublishLatest(True)
        Return If(ab.Success, "Built and tested.", "Built; some test problems remain.") &
               If(ab.RuleDifferences.Count > 0, " " & ab.RuleDifferences.Count & " rule(s) may differ from the rulebook.", "") &
               If(Not String.IsNullOrEmpty(ab.ApkPath), " The app is ready.", "")
    End Function

    Private Async Sub HomeChange(sender As Object, e As EventArgs)
        Dim wish = hWish.Text.Trim()
        If wish.Length < 4 Then MessageBox.Show(Me, "Write what should be different, in your own words.", "Change it") : Return
        Await DoChange(wish, False)
    End Sub

    ''' <summary>"Tell the AI what's wrong" and "Fix this": changes the game, (for a rulebook difference: checks it again,) tests it.</summary>
    Private Async Function DoChange(wish As String, recheckBook As Boolean) As Threading.Tasks.Task
        If proj Is Nothing OrElse hBusy IsNot Nothing Then Return
        SaveAll(False)
        Dim eng = Await GetEngine()
        If eng Is Nothing Then SetStatus("Ready") : Return
        Dim ab = NewBuilder(eng)
        ab.FixRounds = 3
        BeginBusy("Changing the game…")
        Log("✏ Change: " & wish)
        Try
            Await ab.ChangeAsync(wish, hBusy.Token, recheckBook)
            LoadMaker()
            If Not recheckBook Then hWish.Clear()
            hResult.Text = If(ab.Success, "✔ Changed and tested. Press ▶ Play it to try it.", "Changed, but the tests still find problems — see the log.") &
                           If(recheckBook, If(ab.RuleDifferences.Count = 0, vbCrLf & "✔ The rules now match the rulebook.", vbCrLf & "⚠ " & ab.RuleDifferences.Count & " rule(s) may still differ — see the list below."), "")
            hResult.ForeColor = If(ab.Success, Color.SeaGreen, Color.DarkOrange)
            SetStatus("Changed")
            Taskbar.Notify(Me, proj.Name & " changed", If(ab.Success, "Changed and tested.", "Changed; the tests still find problems."), ab.Success)
        Catch ex As OperationCanceledException
            hResult.Text = "Stopped." : hResult.ForeColor = Color.Gray
        Catch ex As Exception
            Log("✖ " & ex.Message)
            hResult.Text = "✖ " & ex.Message : hResult.ForeColor = Color.Firebrick
            Taskbar.Notify(Me, proj.Name & ": the change stopped", ex.Message, False)
        Finally
            EndBusy()
        End Try
    End Function

    Private Sub HomeSendToPhone()
        If LatestApk() Is Nothing OrElse AppOlderThanRules() Then
            If Not ToolsReady() Then
                MessageBox.Show(Me, "The app tools are not installed yet. Press 'Install tools' first.", "Send to my phone") : Return
            End If
            ' a changed game gets a higher version number, so phones install it as an update
            If LatestApk() Is Nothing Then BuildApk() Else BumpAndBuild()
            Return ' BuildApk asks to send it to the phone when it is ready
        End If
        SendToPhone()
    End Sub

    ''' <summary>True when the rules changed after the last app was made.</summary>
    Private Function AppOlderThanRules() As Boolean
        Dim apk = LatestApk()
        If apk Is Nothing OrElse Not File.Exists(proj.GameFile) Then Return False
        Dim f = apk & ".rules"
        If Not File.Exists(f) Then Return File.GetLastWriteTimeUtc(proj.GameFile) > File.GetLastWriteTimeUtc(apk)
        Return File.ReadAllText(f).Trim() <> AndroidBuilder.RulesHash(proj)
    End Function

    Private Sub ShowAllSteps()
        S.Advanced = True : S.Save()
        ArrangeTabs()
        tabs.SelectedTab = tabStart
        RefreshStart()
    End Sub
End Class
