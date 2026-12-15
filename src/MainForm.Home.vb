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
    Private hGame As ComboBox
    Private hFiles, hAiState, hToolsState, hResult As Label
    Private hDrop As Panel
    Private hBuild, hPlay, hPhone, hStop, hContinue, hFix, hGetAi, hGetTools As Button
    Private hStages As Label()
    Private hOut, hWish As TextBox
    Private hBusy As CancellationTokenSource
    Private ReadOnly hTokens As New StringBuilder()
    Private hTimer As System.Windows.Forms.Timer

    Private Shared ReadOnly BookExt As String() = {".pdf", ".docx", ".txt", ".md"}

    Private Function BuildHomeTab() As TabPage
        Dim tp As New TabPage("🏠 Home") With {.Padding = New Padding(18, 10, 18, 10), .AutoScroll = True, .BackColor = Color.FromArgb(250, 248, 242)}
        Dim big = New Font("Segoe UI", 12, FontStyle.Bold)
        Dim head As New Label() With {.Dock = DockStyle.Top, .Height = 46, .Font = New Font("Segoe UI", 18, FontStyle.Bold), .ForeColor = Color.FromArgb(60, 45, 30),
                                      .Text = "Make a board game app"}

        ' --- 1. which game ---
        hGame = New ComboBox() With {.DropDownStyle = ComboBoxStyle.DropDownList, .Width = 360, .Font = New Font("Segoe UI", 11)}
        AddHandler hGame.SelectionChangeCommitted, Sub()
                                                       Dim f = TryCast(hGame.SelectedItem, GameItem)
                                                       If f IsNot Nothing AndAlso (proj Is Nothing OrElse Not String.Equals(proj.Folder, f.Folder, StringComparison.OrdinalIgnoreCase)) Then OpenProject(f.Folder)
                                                   End Sub
        Dim r1 = Row(Step1("1"), Lbl("Game:"), hGame, MkBtn("＋ New game…", Sub() NewProject(), 130), MkBtn("Open folder", Sub() If proj IsNot Nothing Then OpenPath(proj.Folder)))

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
        AddHandler hStop.Click, Sub() hBusy?.Cancel()
        hAiState = New Label() With {.AutoSize = True}
        hToolsState = New Label() With {.AutoSize = True}
        hGetAi = MkBtn("Download the AI", AddressOf HomeGetAi)
        hGetTools = MkBtn("Install tools", Sub() SetupAll())
        Dim r3 = Row(Step1("3"), hBuild, hContinue, hStop)
        Dim r3b = Row(New Label() With {.Width = 36}, hAiState, hGetAi, MkBtn("AI settings…", Sub() GoTo1(tabSettings)), New Label() With {.Width = 20}, hToolsState, hGetTools)

        Dim stagesPanel As New FlowLayoutPanel() With {.AutoSize = True, .FlowDirection = FlowDirection.LeftToRight, .WrapContents = True, .Margin = New Padding(40, 2, 3, 2), .MaximumSize = New Size(1100, 0)}
        hStages = AutoBuilder.StageNames.Select(Function(n, i) New Label() With {.AutoSize = True, .Font = New Font("Segoe UI", 10), .ForeColor = Color.Gray,
                                                                                   .Text = "○ " & n, .Margin = New Padding(3, 2, 14, 2)}).ToArray()
        stagesPanel.Controls.AddRange(hStages)
        Dim r3c = Row(stagesPanel)
        hResult = New Label() With {.AutoSize = True, .Font = New Font("Segoe UI", 10.5F, FontStyle.Bold), .MaximumSize = New Size(1000, 0), .Margin = New Padding(40, 4, 3, 4)}

        ' --- 4. play and send ---
        hPlay = New Button() With {.Text = "▶ Play it on this PC", .Size = New Size(230, 46), .Font = big, .FlatStyle = FlatStyle.System}
        hPhone = New Button() With {.Text = "📱 Send to my phone", .Size = New Size(230, 46), .Font = big, .FlatStyle = FlatStyle.System}
        AddHandler hPlay.Click, Sub() PlayInBrowser()
        AddHandler hPhone.Click, Sub() HomeSendToPhone()
        Dim r4 = Row(Step1("4"), hPlay, hPhone)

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
        Dim r6h = Row(New Label() With {.Width = 36}, Lbl("What the AI is writing:"), MkBtn("Show all steps (advanced)", AddressOf ShowAllSteps))
        hTimer = New System.Windows.Forms.Timer() With {.Interval = 250}
        AddHandler hTimer.Tick, Sub()
                                    Dim t As String
                                    SyncLock hTokens
                                        If hTokens.Length = 0 Then Return
                                        t = hTokens.ToString() : hTokens.Clear()
                                    End SyncLock
                                    If hOut.TextLength > 60000 Then hOut.Text = hOut.Text.Substring(hOut.TextLength - 20000)
                                    hOut.AppendText(t.Replace(vbCrLf, vbLf).Replace(vbLf, vbCrLf))
                                End Sub
        ' Dock=Top stacks in reverse order of adding
        For Each c As Control In {CType(r6, Control), r6h, r5, r5h, r4, Row(hResult), r3c, r3b, r3, r2b, r2, r1, head}
            tp.Controls.Add(c)
        Next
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
        If hGame Is Nothing Then Return
        ' games: the Games folder + recent ones
        Dim items As New List(Of GameItem)
        Dim seen As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase)
        Dim addF = Sub(f As String)
                       If Not File.Exists(Path.Combine(f, "project.json")) OrElse Not seen.Add(Path.GetFullPath(f)) Then Return
                       Dim nm = Path.GetFileName(f)
                       Try
                           nm = Json.Str(Json.Obj(Json.Parse(File.ReadAllText(Path.Combine(f, "project.json")))), "name", nm)
                       Catch
                       End Try
                       items.Add(New GameItem With {.Name = nm, .Folder = f})
                   End Sub
        If proj IsNot Nothing Then addF(proj.Folder)
        For Each r In S.Recent : addF(r) : Next
        Try
            For Each d In Directory.GetDirectories(AppSettings.GamesDir) : addF(d) : Next
        Catch
        End Try
        hGame.Items.Clear()
        For Each it In items : hGame.Items.Add(it) : Next
        If proj IsNot Nothing Then hGame.SelectedIndex = 0
        Dim has = proj IsNot Nothing
        hDrop.Enabled = has
        ' files
        If has Then
            Dim src = proj.Sources()
            Dim books = src.Where(Function(f) BookExt.Contains(Path.GetExtension(f).ToLowerInvariant())).ToList()
            hFiles.Text = If(src.Count = 0, "No files yet.", "✔ " & String.Join(", ", src.Take(8).Select(Function(f) Path.GetFileName(f))) & If(src.Count > 8, " and " & (src.Count - 8) & " more", "") &
                          If(books.Count = 0, "   ⚠ add the rulebook too", ""))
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
        hStop.Enabled = busy
        If has AndAlso Not busy Then
            Dim ab As New AutoBuilder(S, proj)
            Dim fm = ab.FirstMissingStage()
            hContinue.Enabled = fm > 0
            For i = 0 To hStages.Length - 1
                Dim apkDone = i = 5 AndAlso Directory.Exists(proj.OutDir) AndAlso Directory.GetFiles(proj.OutDir, "*.apk").Length > 0
                HomeStage(i, If(i < fm OrElse apkDone, "done", "waiting"))
            Next
        ElseIf Not has Then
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
        If proj Is Nothing OrElse files Is Nothing Then Return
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
            Log("✖ AI: " & ex.Message)
            MessageBox.Show(Me, "The AI could not start: " & ex.Message, "AI", MessageBoxButtons.OK, MessageBoxIcon.Warning)
            Return Nothing
        End Try
    End Function

    Private Function NewBuilder(eng As AiEngine) As AutoBuilder
        Dim ab As New AutoBuilder(S, proj) With {.Engine = eng, .FixRounds = 5, .MakeApp = ToolsReady(), .Log = AddressOf Log, .StageChanged = AddressOf HomeStage}
        ab.Token = Sub(t)
                       SyncLock hTokens : hTokens.Append(t) : End SyncLock
                   End Sub
        ab.RulesReady = AddressOf ApplyAiRules
        Return ab
    End Function

    Private Sub BeginBusy(what As String)
        hBusy = New CancellationTokenSource()
        hOut.Clear() : hTimer.Start()
        hResult.Text = ""
        SetStatus(what)
        RefreshHome()
    End Sub

    Private Sub EndBusy()
        hTimer.Stop()
        hBusy = Nothing
        RefreshHome()
        RefreshStart()
    End Sub

    Private Async Sub HomeBuild(continueRun As Boolean)
        If proj Is Nothing OrElse hBusy IsNot Nothing Then Return
        If Not proj.Sources().Any(Function(f) BookExt.Contains(Path.GetExtension(f).ToLowerInvariant())) Then
            MessageBox.Show(Me, "Add the rulebook first (PDF, Word or text file): drop it on step 2.", "Build my game") : Return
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
        Dim ab = NewBuilder(eng)
        Dim from = If(continueRun, ab.FirstMissingStage(), 0)
        If continueRun AndAlso from >= 4 Then from = 4 ' continuing after the tests means: more fix rounds
        BeginBusy("Building " & proj.Name & " with " & eng.Name & "…")
        Log("✨ Build my game — " & proj.Name & " with " & eng.Name)
        Try
            Await ab.RunAsync(from, hBusy.Token)
            LoadMaker()
            RefreshCardImages()
            hResult.Text = If(ab.Success, "✔ Done! Computer players finished all the test games without problems.", "Done, but some test problems remain — see the log. Press 'Continue where it stopped' for more fix rounds.") &
                           If(Not String.IsNullOrEmpty(ab.ApkPath), "  The app is ready — press 📱 Send to my phone.", "  Press ▶ Play it on this PC.")
            hResult.ForeColor = If(ab.Success, Color.SeaGreen, Color.DarkOrange)
            SetStatus("Finished")
        Catch ex As OperationCanceledException
            Log("Stopped. Press 'Continue where it stopped' to go on.")
            hResult.Text = "Stopped." : hResult.ForeColor = Color.Gray
            SetStatus("Stopped")
        Catch ex As Exception
            Log("✖ " & ex.Message)
            hResult.Text = "✖ " & ex.Message : hResult.ForeColor = Color.Firebrick
            SetStatus("Stopped with a problem")
        Finally
            EndBusy()
        End Try
    End Sub

    Private Async Sub HomeChange(sender As Object, e As EventArgs)
        If proj Is Nothing OrElse hBusy IsNot Nothing Then Return
        Dim wish = hWish.Text.Trim()
        If wish.Length < 4 Then MessageBox.Show(Me, "Write what should be different, in your own words.", "Change it") : Return
        SaveAll(False)
        Dim eng = Await GetEngine()
        If eng Is Nothing Then SetStatus("Ready") : Return
        Dim ab = NewBuilder(eng)
        ab.FixRounds = 3
        BeginBusy("Changing the game…")
        Log("✏ Change: " & wish)
        Try
            Await ab.ChangeAsync(wish, hBusy.Token)
            LoadMaker()
            hWish.Clear()
            hResult.Text = If(ab.Success, "✔ Changed and tested. Press ▶ Play it to try it.", "Changed, but the tests still find problems — see the log.")
            hResult.ForeColor = If(ab.Success, Color.SeaGreen, Color.DarkOrange)
            SetStatus("Changed")
        Catch ex As OperationCanceledException
            hResult.Text = "Stopped." : hResult.ForeColor = Color.Gray
        Catch ex As Exception
            Log("✖ " & ex.Message)
            hResult.Text = "✖ " & ex.Message : hResult.ForeColor = Color.Firebrick
        Finally
            EndBusy()
        End Try
    End Sub

    Private Sub HomeSendToPhone()
        If LatestApk() Is Nothing OrElse AppOlderThanRules() Then
            If Not ToolsReady() Then
                MessageBox.Show(Me, "The app tools are not installed yet. Press 'Install tools' first.", "Send to my phone") : Return
            End If
            BuildApk() ' asks to send it to the phone when it is ready
            Return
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
