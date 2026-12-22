Option Strict On
Option Infer On
Imports System.Drawing
Imports System.IO
Imports System.Threading
Imports System.Windows.Forms

''' <summary>Settings: the tools (install / repair), the AI (built-in, Ollama, online) and updates.</summary>
Partial Public Class MainForm
    Private sToolsInfo, sPcInfo, sModelNote, sAiState As Label
    Private sJdk, sSdk, sPoppler, sEsrgan, sTess As TextBox
    Private sRulesOnline As CheckBox
    Private sCheckOnline As CheckBox
    Private sSafeMem As CheckBox
    Private sMode, sModel, sBackend, sOllamaModel, sProvider As ComboBox
    Private sOllama, sOnlineUrl, sOnlineModel, sKey As TextBox
    Private sCtx As NumericUpDown
    Private sUpdates As CheckBox
    ' phone app updates
    Private sAppUpd As ComboBox
    Private sUpdRepo, sUpdToken, sUpdSsh, sUpdDir, sUpdUrl As TextBox
    Private sUpdPort As NumericUpDown
    Private sUpdAuto As CheckBox
    Private grpUpdGit, grpUpdServer As Control
    Private gAppUpd As GroupBox
    Private sProgress As ProgressBar
    Private grpLocal, grpOllama, grpOnline As GroupBox
    Private setupCts As CancellationTokenSource
    Private settingsLoaded As Boolean
    Private Shared ReadOnly Modes As String() = {"local", "ollama", "online", "off"}

    Private Function BuildSettingsTab() As TabPage
        Dim tp As New TabPage("Settings") With {.Padding = New Padding(10), .AutoScroll = True}

        ' ---------- tools ----------
        Dim gTools As New GroupBox() With {.Text = "Tools for making apps (free, downloaded into the 'tools' folder next to the Studio)", .Dock = DockStyle.Top, .Padding = New Padding(8)}
        sToolsInfo = New Label() With {.AutoSize = True, .MaximumSize = New Size(1000, 0), .Font = New Font("Segoe UI", 10)}
        Dim folders As New TableLayoutPanel() With {.Dock = DockStyle.Top, .AutoSize = True, .ColumnCount = 3, .Visible = S.Advanced}
        folders.ColumnStyles.Add(New ColumnStyle(SizeType.AutoSize))
        folders.ColumnStyles.Add(New ColumnStyle(SizeType.Absolute, 520))
        folders.ColumnStyles.Add(New ColumnStyle(SizeType.AutoSize))
        Dim add = Sub(label As String, tb As TextBox, isFolder As Boolean)
                      folders.Controls.Add(New Label() With {.Text = label, .AutoSize = True, .Margin = New Padding(3, 8, 3, 3)})
                      tb.Width = 510 : folders.Controls.Add(tb)
                      folders.Controls.Add(MkBtn("Browse…", Sub()
                                                                If isFolder Then
                                                                    Using fb As New FolderBrowserDialog()
                                                                        If fb.ShowDialog(Me) = DialogResult.OK Then tb.Text = fb.SelectedPath
                                                                    End Using
                                                                Else
                                                                    Using od As New OpenFileDialog() With {.Filter = "Programs|*.exe|All files|*.*"}
                                                                        If od.ShowDialog(Me) = DialogResult.OK Then tb.Text = od.FileName
                                                                    End Using
                                                                End If
                                                            End Sub))
                  End Sub
        sJdk = New TextBox() : sSdk = New TextBox() : sPoppler = New TextBox() : sEsrgan = New TextBox() : sTess = New TextBox()
        add("Java folder", sJdk, True)
        add("Android files folder", sSdk, True)
        add("Poppler folder (PDF)", sPoppler, True)
        add("Real-ESRGAN (optional)", sEsrgan, False)
        add("Tesseract OCR (optional)", sTess, False)
        Dim toolButtons = Row(MkBtn("Install tools", Sub() RunTools(False), 140), MkBtn("Repair tools", Sub() RunTools(True), 140),
                              MkBtn("Stop download", Sub() setupCts?.Cancel()),
                              MkBtn("Sharper pictures (Real-ESRGAN, optional)", Sub() RunSetup("Real-ESRGAN", Function(st, ct) st.SetupRealEsrgan(S, ct))),
                              MkBtn("Get Tesseract (scanned rulebooks)…", Sub() OpenPath("https://github.com/UB-Mannheim/tesseract/wiki")),
                              MkBtn("Open the Studio folder", Sub() OpenPath(AppSettings.Root)))
        gTools.Controls.Add(folders)
        gTools.Controls.Add(toolButtons)
        gTools.Controls.Add(Row(sToolsInfo))

        ' ---------- AI ----------
        Dim gAi As New GroupBox() With {.Text = "AI (reads rulebooks, names pictures, writes and fixes the rules)", .Dock = DockStyle.Top, .Padding = New Padding(8)}
        sMode = New ComboBox() With {.DropDownStyle = ComboBoxStyle.DropDownList, .Width = 330}
        sMode.Items.AddRange({"Built-in AI (offline, recommended)", "Ollama (if you already use it)", "Online AI with your own key (best for big games)", "No AI"})
        AddHandler sMode.SelectedIndexChanged, Sub() ShowAiGroups()
        sAiState = New Label() With {.AutoSize = True, .ForeColor = Color.SeaGreen}
        sPcInfo = New Label() With {.AutoSize = True, .ForeColor = Color.DimGray, .MaximumSize = New Size(1000, 0)}

        grpLocal = New GroupBox() With {.Text = "Built-in AI", .Dock = DockStyle.Top, .Padding = New Padding(6)}
        sModel = New ComboBox() With {.DropDownStyle = ComboBoxStyle.DropDownList, .Width = 420}
        AddHandler sModel.SelectedIndexChanged, Sub() ModelPicked()
        sBackend = New ComboBox() With {.DropDownStyle = ComboBoxStyle.DropDownList, .Width = 210}
        sBackend.Items.AddRange({"Automatic", "Graphics card", "Processor only"})
        sModelNote = New Label() With {.AutoSize = True, .ForeColor = Color.DimGray, .MaximumSize = New Size(1000, 0)}
        sProgress = New ProgressBar() With {.Width = 420, .Height = 18, .Visible = False}
        grpLocal.Controls.Add(Row(sProgress))
        grpLocal.Controls.Add(Row(MkBtn("Download the AI", AddressOf DownloadModel, 160), MkBtn("Stop", Sub() setupCts?.Cancel()),
                                  MkBtn("Manage models…", AddressOf ManageModels), MkBtn("Test the AI", AddressOf TestAi)))
        grpLocal.Controls.Add(Row(sModelNote))
        grpLocal.Controls.Add(Row(Lbl("Model:"), sModel, Lbl("Runs on:"), sBackend))

        grpOllama = New GroupBox() With {.Text = "Ollama", .Dock = DockStyle.Top, .Padding = New Padding(6)}
        sOllama = New TextBox() With {.Width = 240}
        sOllamaModel = New ComboBox() With {.DropDownStyle = ComboBoxStyle.DropDown, .Width = 240}
        sCtx = New NumericUpDown() With {.Minimum = 4096, .Maximum = 262144, .Increment = 4096, .Width = 90, .Value = 32768}
        grpOllama.Controls.Add(Row(Lbl("Address:"), sOllama, Lbl("Model:"), sOllamaModel, MkBtn("↻", AddressOf FillOllamaModels, 34), Lbl("Context:"), sCtx,
                                   MkBtn("Get Ollama…", Sub() OpenPath("https://ollama.com/download")), MkBtn("Test the AI", AddressOf TestAi)))

        grpOnline = New GroupBox() With {.Text = "Online AI (your own API key; the rulebook text and pictures are sent to that service)", .Dock = DockStyle.Top, .Padding = New Padding(6)}
        sProvider = New ComboBox() With {.DropDownStyle = ComboBoxStyle.DropDownList, .Width = 260}
        sProvider.Items.AddRange({"Anthropic Claude", "OpenAI-compatible service", "Google Gemini (free key available)"})
        sOnlineUrl = New TextBox() With {.Width = 260}
        sOnlineModel = New TextBox() With {.Width = 180}
        sKey = New TextBox() With {.Width = 320, .UseSystemPasswordChar = True}
        grpOnline.Controls.Add(Row(Lbl("Address (empty = default):"), sOnlineUrl, Lbl("Model (empty = default):"), sOnlineModel))
        grpOnline.Controls.Add(Row(Lbl("Service:"), sProvider, Lbl("API key:"), sKey, MkBtn("Test the AI", AddressOf TestAi),
                                   MkBtn("Get a free Gemini key…", Sub() OpenPath("https://aistudio.google.com/apikey"))))

        gAi.Controls.Add(grpOnline)
        gAi.Controls.Add(grpOllama)
        gAi.Controls.Add(grpLocal)
        gAi.Controls.Add(Row(sPcInfo))
        sRulesOnline = New CheckBox() With {.AutoSize = True, .Text = "Write and fix the rules with the online AI (a few cents per game, much better rules) — reading the rulebook, pictures and checks stay on the AI above"}
        AddHandler sRulesOnline.CheckedChanged, Sub() ShowAiGroups()
        gAi.Controls.Add(Row(sRulesOnline))
        sCheckOnline = New CheckBox() With {.AutoSize = True, .Text = "Check the rules and write the tests with the online AI (an independent checker; used when the rules are not written online)"}
        AddHandler sCheckOnline.CheckedChanged, Sub() ShowAiGroups()
        gAi.Controls.Add(Row(sCheckOnline))
        sSafeMem = New CheckBox() With {.AutoSize = True, .Text = "Safer AI memory — a little less text at once, no guessing ahead (turn on if the Studio closes by itself while the AI works)"}
        gAi.Controls.Add(Row(sSafeMem))
        gAi.Controls.Add(Row(Lbl("Use:"), sMode, sAiState))

        ' ---------- updates ----------
        Dim gUp As New GroupBox() With {.Text = "Updates", .Dock = DockStyle.Top, .Padding = New Padding(8)}
        sUpdates = New CheckBox() With {.Text = "Check for a new version when the Studio starts", .AutoSize = True, .Margin = New Padding(3, 8, 3, 3)}
        gUp.Controls.Add(Row(sUpdates, MkBtn("Check now", Sub() CheckForUpdate(True)), Lbl("Version " & Updater.CurrentVersion.ToString(3))))

        ' ---------- phone app updates ----------
        gAppUpd = New GroupBox() With {.Text = "Publishing — phone app updates and the web version (your GitHub or your own server)", .Dock = DockStyle.Top, .Padding = New Padding(8)}
        sAppUpd = New ComboBox() With {.DropDownStyle = ComboBoxStyle.DropDownList, .Width = 330}
        sAppUpd.Items.AddRange({"Off", "GitHub releases (a public repository of yours)", "My own web server (uploaded with scp)"})
        sUpdRepo = New TextBox() With {.Width = 260}
        sUpdToken = New TextBox() With {.Width = 300, .UseSystemPasswordChar = True}
        sUpdSsh = New TextBox() With {.Width = 220}
        sUpdPort = New NumericUpDown() With {.Minimum = 1, .Maximum = 65535, .Width = 70, .Value = 22}
        sUpdDir = New TextBox() With {.Width = 260}
        sUpdUrl = New TextBox() With {.Width = 360}
        sUpdAuto = New CheckBox() With {.Text = "Publish automatically every time a new app is made", .AutoSize = True, .Margin = New Padding(3, 8, 3, 3)}
        Dim git As New FlowLayoutPanel() With {.Dock = DockStyle.Top, .AutoSize = True, .FlowDirection = FlowDirection.TopDown, .WrapContents = False}
        git.Controls.Add(Row(Lbl("Repository (owner/name):"), sUpdRepo, Lbl("Token:"), sUpdToken))
        git.Controls.Add(Row(Lbl("Make the repository public (friends download from it). The token needs 'Contents: read and write' for it (GitHub → Settings → Developer settings → Fine-grained tokens). The repository needs at least one commit.")))
        Dim srv As New FlowLayoutPanel() With {.Dock = DockStyle.Top, .AutoSize = True, .FlowDirection = FlowDirection.TopDown, .WrapContents = False}
        srv.Controls.Add(Row(Lbl("Login (user@host):"), sUpdSsh, Lbl("Port:"), sUpdPort, Lbl("Folder on the server:"), sUpdDir))
        srv.Controls.Add(Row(Lbl("The same folder on the web:"), sUpdUrl, Lbl("e.g. https://myserver.com/games")))
        srv.Controls.Add(Row(Lbl("The Studio uploads with scp using your SSH key (no password prompt) — 'ssh user@host' must work in a terminal. Any web server that serves the folder will do.")))
        grpUpdGit = git : grpUpdServer = srv
        AddHandler sAppUpd.SelectedIndexChanged, Sub()
                                                    grpUpdGit.Visible = sAppUpd.SelectedIndex = 1
                                                    grpUpdServer.Visible = sAppUpd.SelectedIndex = 2
                                                    sUpdAuto.Visible = sAppUpd.SelectedIndex > 0
                                                    SizeGroup(gAppUpd)
                                                End Sub
        gAppUpd.Controls.Add(Row(Lbl("Apps made from now on know where to look; apps made before must be installed once more. In-game, players see 'A new version is available'.")))
        gAppUpd.Controls.Add(Row(sUpdAuto))
        gAppUpd.Controls.Add(srv)
        gAppUpd.Controls.Add(git)
        gAppUpd.Controls.Add(Row(Lbl("Where:"), sAppUpd))

        For Each g In {gAppUpd, gUp, gAi, gTools}
            tp.Controls.Add(g)
        Next
        tp.Controls.Add(Row(MkBtn("Save settings", AddressOf SaveSettingsTab, 150)))
        ' sizes of the group boxes follow their content
        AddHandler tp.Layout, Sub()
                                  For Each g In {grpLocal, grpOllama, grpOnline, gTools, gAi, gUp, gAppUpd}
                                      SizeGroup(g)
                                  Next
                              End Sub
        Return tp
    End Function

    ''' <summary>Makes a group box as tall as its visible (top-docked) contents.</summary>
    Private Shared Sub SizeGroup(g As GroupBox)
        Dim h = g.Padding.Vertical + 22
        For Each c As Control In g.Controls
            If c.Visible Then h += c.Height + c.Margin.Vertical
        Next
        If g.Height <> h Then g.Height = h
    End Sub

    Private Sub ShowAiGroups()
        Dim m = Modes(Math.Max(0, sMode.SelectedIndex))
        grpLocal.Visible = m = "local" : grpOllama.Visible = m = "ollama" : grpOnline.Visible = m = "online" OrElse ((sRulesOnline.Checked OrElse (sCheckOnline IsNot Nothing AndAlso sCheckOnline.Checked)) AndAlso m <> "off")
        sRulesOnline.Visible = m <> "online" AndAlso m <> "off"
        If sCheckOnline IsNot Nothing Then sCheckOnline.Visible = m <> "online" AndAlso m <> "off"
        sAiState.Text = ""
        If m = "local" Then
            Dim mi = SelectedModel()
            If mi IsNot Nothing Then
                sAiState.Text = If(mi.Downloaded, "✔ ready", "not downloaded yet")
                sAiState.ForeColor = If(mi.Downloaded, Color.SeaGreen, Color.DarkOrange)
            End If
        End If
        tabSettings.PerformLayout()
    End Sub

    Private sModels As New List(Of ModelInfo)
    Private sModelBusy As Boolean
    Private sModelLast As Integer = -1

    Private Function SelectedModel() As ModelInfo
        If sModel.SelectedIndex < 0 OrElse sModel.SelectedIndex >= sModels.Count Then Return Nothing
        Return sModels(sModel.SelectedIndex)
    End Function

    Private Sub FillModelList(selectId As String)
        sModelBusy = True
        Dim rec = ModelCatalog.Recommend(Hardware.VramGB(), Hardware.RamGB())
        sModels = ModelCatalog.Models.ToList()
        If File.Exists(S.LocalModelFile) Then sModels.Add(Ai.CustomModel(S.LocalModelFile))
        sModel.Items.Clear()
        For Each m In sModels
            sModel.Items.Add(m.Title & " — " & m.TotalGB.ToString("0.0") & " GB" & If(m.Id = rec.Id, "  (recommended)", "") & If(m.Downloaded, "  ✔", ""))
        Next
        sModel.Items.Add("Your own model file (.gguf)…")
        Dim i = sModels.FindIndex(Function(m) m.Id = selectId)
        sModel.SelectedIndex = If(i >= 0, i, sModels.FindIndex(Function(m) m.Id = rec.Id))
        sModelLast = sModel.SelectedIndex
        sModelBusy = False
        ShowModelNote()
    End Sub

    ''' <summary>The last entry lets the user pick any .gguf model file on the PC.</summary>
    Private Sub ModelPicked()
        If sModelBusy Then Return
        If sModel.SelectedIndex = sModels.Count Then
            Using od As New OpenFileDialog() With {.Title = "Choose a GGUF model file (a mmproj*.gguf next to it lets it read pictures)", .Filter = "GGUF models|*.gguf"}
                If od.ShowDialog(Me) = DialogResult.OK AndAlso Not Path.GetFileName(od.FileName).ToLowerInvariant().StartsWith("mmproj") Then
                    S.LocalModelFile = od.FileName
                    FillModelList("custom")
                    Return
                End If
            End Using
            sModelBusy = True : sModel.SelectedIndex = sModelLast : sModelBusy = False
            Return
        End If
        sModelLast = sModel.SelectedIndex
        ShowModelNote()
    End Sub

    Private Sub ShowModelNote()
        Dim m = SelectedModel()
        If m Is Nothing Then Return
        sModelNote.Text = m.Note & "  Download: " & m.TotalGB.ToString("0.0") & " GB." & If(m.Downloaded, "  ✔ Downloaded.", "")
        ShowAiGroups()
    End Sub

    Private Sub RefreshSettingsTab()
        S.AutoDetect()
        settingsLoaded = True
        sJdk.Text = S.JdkPath : sSdk.Text = S.AndroidSdkPath : sPoppler.Text = S.PopplerPath : sEsrgan.Text = S.RealEsrganPath : sTess.Text = S.TesseractPath
        Dim missing = ToolSetup.Check(S)
        sToolsInfo.Text = If(missing.Count = 0, "✔ All tools are installed.", "Missing: " & String.Join(", ", missing) & " — press 'Install tools' (about 190 MB).")
        sToolsInfo.ForeColor = If(missing.Count = 0, Color.SeaGreen, Color.DarkOrange)
        ' AI
        Dim vram = Hardware.VramGB(), ram = Hardware.RamGB()
        Dim rec = ModelCatalog.Recommend(vram, ram)
        Dim gpu = Hardware.GpuName()
        sPcInfo.Text = "This PC: " & If(gpu = "", "graphics card unknown", gpu) & If(vram > 0, " (" & vram.ToString("0") & " GB)", "") & ", " & ram.ToString("0") & " GB RAM. Recommended: " & rec.Title & "."
        FillModelList(Ai.CurrentLocalModel(S).Id)
        sBackend.SelectedIndex = Math.Max(0, Array.IndexOf({"auto", "gpu", "cpu"}, S.LocalBackend))
        sMode.SelectedIndex = Math.Max(0, Array.IndexOf(Modes, S.AiMode))
        sRulesOnline.Checked = S.RulesAi = "online"
        sCheckOnline.Checked = S.CheckAi = "online"
        sSafeMem.Checked = S.AiSafeMemory
        sOllama.Text = S.OllamaUrl : sOllamaModel.Text = S.OllamaModel
        sCtx.Value = Math.Max(sCtx.Minimum, Math.Min(sCtx.Maximum, S.OllamaContext))
        sProvider.SelectedIndex = If(S.OnlineProvider = "anthropic", 0, If(S.OnlineProvider = "gemini", 2, 1))
        sOnlineUrl.Text = S.OnlineUrl : sOnlineModel.Text = S.OnlineModel : sKey.Text = S.OnlineKey
        sUpdates.Checked = S.CheckUpdates
        sAppUpd.SelectedIndex = Math.Max(0, Array.IndexOf({"off", "github", "server"}, S.AppUpdates))
        sUpdRepo.Text = S.UpdRepo : sUpdToken.Text = S.UpdToken : sUpdSsh.Text = S.UpdSsh : sUpdPort.Value = Math.Max(1, Math.Min(65535, S.UpdPort))
        sUpdDir.Text = S.UpdDir : sUpdUrl.Text = S.UpdUrl : sUpdAuto.Checked = S.UpdAuto
        grpUpdGit.Visible = sAppUpd.SelectedIndex = 1 : grpUpdServer.Visible = sAppUpd.SelectedIndex = 2 : sUpdAuto.Visible = sAppUpd.SelectedIndex > 0
        ShowModelNote()
        ShowAiGroups()
    End Sub

    Private Sub SaveSettingsTab()
        If Not settingsLoaded Then Return ' the boxes were never filled: keep the saved settings
        S.JdkPath = sJdk.Text.Trim() : S.AndroidSdkPath = sSdk.Text.Trim() : S.PopplerPath = sPoppler.Text.Trim()
        S.RealEsrganPath = sEsrgan.Text.Trim() : S.TesseractPath = sTess.Text.Trim()
        Dim oldMode = S.AiMode, oldModel = S.LocalModelId, oldBackend = S.LocalBackend
        S.AiMode = Modes(Math.Max(0, sMode.SelectedIndex))
        S.RulesAi = If(sRulesOnline.Checked, "online", "same")
        S.CheckAi = If(sCheckOnline.Checked, "online", "same")
        If S.AiSafeMemory <> sSafeMem.Checked Then
            ' the built-in AI is made again with the other memory the next time it is needed
            S.AiSafeMemory = sSafeMem.Checked : LocalAi.SafeMode = sSafeMem.Checked
            Try : Ai.Unload() : Catch : End Try
        End If
        Dim m = SelectedModel()
        Dim rec = ModelCatalog.Recommend(Hardware.VramGB(), Hardware.RamGB())
        S.LocalModelId = If(m Is Nothing OrElse m.Id = rec.Id, "", m.Id)
        S.LocalBackend = {"auto", "gpu", "cpu"}(Math.Max(0, sBackend.SelectedIndex))
        S.OllamaUrl = If(sOllama.Text.Trim() = "", "http://localhost:11434", sOllama.Text.Trim())
        S.OllamaModel = sOllamaModel.Text.Trim() : S.OllamaContext = CInt(sCtx.Value)
        S.OnlineProvider = If(sProvider.SelectedIndex = 1, "openai", If(sProvider.SelectedIndex = 2, "gemini", "anthropic"))
        S.OnlineUrl = sOnlineUrl.Text.Trim() : S.OnlineModel = sOnlineModel.Text.Trim() : S.OnlineKey = sKey.Text.Trim()
        S.CheckUpdates = sUpdates.Checked
        S.AppUpdates = {"off", "github", "server"}(Math.Max(0, sAppUpd.SelectedIndex))
        S.UpdRepo = sUpdRepo.Text.Trim() : S.UpdToken = sUpdToken.Text.Trim() : S.UpdSsh = sUpdSsh.Text.Trim() : S.UpdPort = CInt(sUpdPort.Value)
        S.UpdDir = sUpdDir.Text.Trim() : S.UpdUrl = sUpdUrl.Text.Trim() : S.UpdAuto = sUpdAuto.Checked
        S.Save()
        If oldModel <> S.LocalModelId OrElse oldMode <> S.AiMode Then Ai.Unload()
        If oldBackend <> S.LocalBackend Then Log("The new 'Runs on' choice is used after the Studio is restarted.")
        Log("Settings saved.")
        RefreshStart()
    End Sub

    Private Async Sub RunTools(force As Boolean)
        SaveSettingsTab()
        If force AndAlso MessageBox.Show(Me, "Download all tools again (about 190 MB)?", "Repair tools", MessageBoxButtons.YesNo, MessageBoxIcon.Question) <> DialogResult.Yes Then Return
        Await RunSetupTask(If(force, "Repairing the tools", "Installing the tools"), Function(st, ct) st.InstallOrRepair(S, force, ct))
    End Sub

    Private Sub RunSetup(name As String, job As Func(Of ToolSetup, CancellationToken, Threading.Tasks.Task))
        Dim t = RunSetupTask(name, job)
    End Sub

    Private Async Function RunSetupTask(name As String, job As Func(Of ToolSetup, CancellationToken, Threading.Tasks.Task)) As Threading.Tasks.Task(Of Boolean)
        setupCts = New CancellationTokenSource()
        Dim st As New ToolSetup()
        AddHandler st.Progress, AddressOf Log
        SetStatus(name & "…")
        Try
            Await job(st, setupCts.Token)
            S.Save()
            If settingsLoaded Then RefreshSettingsTab()
            SetStatus(name & " — done")
            RefreshStart()
            Return True
        Catch ex As OperationCanceledException
            Log("Stopped.") : SetStatus("Stopped")
        Catch ex As Exception
            Log("✖ " & name & ": " & ex.Message)
            MessageBox.Show(Me, name & ": " & ex.Message & vbLf & vbLf & "Check the internet connection and press 'Repair tools'.", "Tools", MessageBoxButtons.OK, MessageBoxIcon.Warning)
        End Try
        Return False
    End Function

    ''' <summary>Used by the Start page: installs the tools that are missing.</summary>
    Private Sub SetupAll()
        RunTools(False)
    End Sub

    Private Async Sub DownloadModel()
        SaveSettingsTab()
        Dim m = If(SelectedModel(), Ai.CurrentLocalModel(S))
        Await DownloadModelAsync(m)
    End Sub

    ''' <summary>Downloads a model with a progress bar; True when it is ready.</summary>
    Friend Async Function DownloadModelAsync(m As ModelInfo) As Threading.Tasks.Task(Of Boolean)
        If m.Downloaded Then Log(m.Title & " is already downloaded.") : Return True
        Dim drive = New DriveInfo(Path.GetPathRoot(AppSettings.ModelsDir))
        If drive.AvailableFreeSpace < (m.TotalGB + 1) * 1.0E9 Then
            MessageBox.Show(Me, "Not enough free disk space: " & m.Title & " needs " & m.TotalGB.ToString("0.0") & " GB, the disk has " & (drive.AvailableFreeSpace / 1.0E9).ToString("0.0") & " GB free.", "Download the AI")
            Return False
        End If
        setupCts = New CancellationTokenSource()
        If sProgress IsNot Nothing Then sProgress.Visible = True : sProgress.Value = 0
        Log("Downloading " & m.Title & " (" & m.TotalGB.ToString("0.0") & " GB) into " & m.Folder & " — you can keep working.")
        Dim lastLog = -1
        Try
            Await ModelCatalog.DownloadAsync(m, Sub(what, f)
                                                    BeginInvoke(New Action(Sub()
                                                                               Dim pct = CInt(Math.Max(0, Math.Min(100, f * 100)))
                                                                               If sProgress IsNot Nothing Then sProgress.Value = pct
                                                                               SetStatus("Downloading " & what & ": " & pct & "%")
                                                                               If pct \ 10 <> lastLog Then lastLog = pct \ 10 : Log("  " & what & ": " & pct & "%")
                                                                           End Sub))
                                                End Sub, setupCts.Token)
            Log("✔ " & m.Title & " is ready.")
            SetStatus("The AI is ready")
            If settingsLoaded Then RefreshSettingsTab()
            RefreshStart()
            Return True
        Catch ex As OperationCanceledException
            Log("Download stopped. Press 'Download the AI' again to continue where it stopped.")
        Catch ex As Exception
            Log("✖ Download: " & ex.Message)
            MessageBox.Show(Me, "The download failed: " & ex.Message & vbLf & "Press 'Download the AI' again to continue.", "Download the AI")
        Finally
            If sProgress IsNot Nothing Then sProgress.Visible = False
        End Try
        Return False
    End Function

    Private Async Sub FillOllamaModels()
        Try
            Dim list = Await New OllamaClient(If(sOllama.Text.Trim() = "", "http://localhost:11434", sOllama.Text.Trim())).Models()
            Dim keep = sOllamaModel.Text
            sOllamaModel.Items.Clear()
            For Each m In list : sOllamaModel.Items.Add(m) : Next
            sOllamaModel.Text = If(keep <> "", keep, If(list.Count > 0, list(0), ""))
        Catch ex As Exception
            MessageBox.Show(Me, "Ollama is not reachable (" & ex.Message & ").", "Ollama")
        End Try
    End Sub

    Private Async Sub TestAi()
        SaveSettingsTab()
        SetStatus("Testing the AI…")
        Dim t0 = Date.Now
        Try
            Dim eng = Await Threading.Tasks.Task.Run(Function() Ai.Create(S))
            Dim ans = Await eng.AskAsync("You answer briefly.", "Name three famous board games as JSON {""games"": [...]}", "{}", Nothing, Nothing, CancellationToken.None)
            MessageBox.Show(Me, "The AI works (" & eng.Name & ", " & (Date.Now - t0).TotalSeconds.ToString("0") & " s" & If(eng.CanSee, ", reads pictures", "") &
                            If(LocalAiEngine.Backend IsNot Nothing AndAlso S.AiMode = "local", ", runs on: " & LocalAiEngine.Backend, "") & ")." & vbLf & vbLf & ans, "AI")
        Catch ex As Exception
            ErrorLog.Problem("AI test", ex)
            MessageBox.Show(Me, "The AI is not working: " & Ai.Deepest(ex), "AI", MessageBoxButtons.OK, MessageBoxIcon.Warning)
        Finally
            SetStatus("Ready")
        End Try
    End Sub
    ''' <summary>Looks for a newer version on GitHub; manual = the user pressed the button.</summary>
    Friend Async Sub CheckForUpdate(manual As Boolean)
        Try
            Dim r = Await Updater.CheckAsync(CancellationToken.None)
            If r Is Nothing Then
                If manual Then MessageBox.Show(Me, "You have the newest version (" & Updater.CurrentVersion.ToString(3) & ").", "Updates")
                Return
            End If
            If Not manual AndAlso S.SkipVersion = r.Tag Then Return
            Dim notes = If(r.Notes.Length > 900, r.Notes.Substring(0, 900) & "…", r.Notes)
            Dim ans = MessageBox.Show(Me, "Version " & r.Tag & " is available (you have " & Updater.CurrentVersion.ToString(3) & ")." & vbLf & vbLf & notes & vbLf & vbLf &
                                      "Update now? Your games, tools and AI models are kept." & vbLf & "(No = later, Cancel = skip this version)",
                                      "Update", MessageBoxButtons.YesNoCancel, MessageBoxIcon.Information)
            If ans = DialogResult.Cancel Then S.SkipVersion = r.Tag : S.Save() : Return
            If ans <> DialogResult.Yes Then Return
            SaveAll(False)
            SetStatus("Downloading the update…")
            Await Updater.PrepareAsync(r, Sub(f) SetStatus("Downloading the update: " & CInt(f * 100) & "%"), CancellationToken.None)
            Log("The Studio closes now and starts again in the new version.")
            Application.Exit()
        Catch ex As Exception
            ' "access a socket in a way forbidden" (Windows error 10013) = a firewall or security program blocks the Studio
            Dim msg = ex.Message
            Dim se = TryCast(If(TryCast(ex, Net.Sockets.SocketException), ex.InnerException), Net.Sockets.SocketException)
            If (se IsNot Nothing AndAlso se.ErrorCode = 10013) OrElse msg.Contains("forbidden by its access permissions") Then
                msg = "a firewall or security program blocks the Studio from the internet. Allow BoardGameStudio.exe (outgoing, to github.com) — for example in Windows Firewall or Simple Firewall — or update by hand from the GitHub page."
            End If
            If manual Then MessageBox.Show(Me, "Could not check for updates: " & msg, "Updates")
            Log("Update check: " & msg)
        End Try
    End Sub
End Class
