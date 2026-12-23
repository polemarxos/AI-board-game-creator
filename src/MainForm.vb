Option Strict On
Option Infer On
Imports System.Drawing
Imports System.IO
Imports System.Threading.Tasks
Imports System.Windows.Forms

''' <summary>Board Game Studio main window. Each tab is in its own MainForm.*.vb file.</summary>
Partial Public Class MainForm
    Inherits Form

    Friend S As AppSettings
    Friend proj As GameProject
    Private tabs As TabControl
    Private logBox As TextBox
    Private status As Label
    Private recentMenu As ToolStripMenuItem
    Private busyCount As Integer

    ' project tab controls
    Private pName, pPackage, pVersion, pNotes As TextBox
    Private pCode As NumericUpDown
    Private pOrient, pMusic As ComboBox
    Private pBg, pAccent As Button
    Private pRatio As NumericUpDown
    ' True once the look boxes (card shape, colours…) were filled from this game's game.json
    Private themeLoaded As Boolean
    Private pCover, pBack, pIcon As ComboBox
    Private pInfo As Label
    Friend tabStart, tabProject, tabSources, tabCards, tabMaker, tabRules, tabTest, tabBuild, tabSettings As TabPage

    Public Sub New()
        S = AppSettings.Load()
        LocalAi.Log = Sub(m) Log(m)
        LocalAi.Crumb = Sub(c) Crash.Mark(c)
        LocalAi.SafeMode = S.AiSafeMemory
        AddHandler OnlineEngine.Waiting, Sub(m) Log(m)
        Text = "Board Game Studio"
        Size = New Size(1360, 880)
        MinimumSize = New Size(1000, 680)
        StartPosition = FormStartPosition.CenterScreen
        Font = New Font("Segoe UI", 9.5F)
        Try
#If NETCOREAPP Then
            Icon = System.Drawing.Icon.ExtractAssociatedIcon(Environment.ProcessPath)
#Else
            Icon = System.Drawing.Icon.FromHandle(ImageTools.TextIcon("Board Games", 64, Color.FromArgb(227, 176, 75), Color.FromArgb(32, 38, 58)).GetHicon())
#End If
        Catch
        End Try

        Dim menu As New MenuStrip()
        Dim mFile As New ToolStripMenuItem("&File")
        mFile.DropDownItems.Add("&New game…", Nothing, Sub() NewProject())
        mFile.DropDownItems.Add("&Open game…", Nothing, Sub() OpenProjectDialog())
        mFile.DropDownItems.Add("&Import a game (.bgsgame)…", Nothing, Sub() ImportGame())
        mFile.DropDownItems.Add("&Export this game…", Nothing, Sub() If proj IsNot Nothing Then ExportGame(proj.Folder))
        recentMenu = New ToolStripMenuItem("Recent games")
        mFile.DropDownItems.Add(recentMenu)
        Dim saveItem As New ToolStripMenuItem("&Save", Nothing, Sub() SaveAll()) With {.ShortcutKeys = Keys.Control Or Keys.S}
        mFile.DropDownItems.Add(saveItem)
        mFile.DropDownItems.Add("Open game &folder", Nothing, Sub() If proj IsNot Nothing Then OpenPath(proj.Folder))
        Dim advItem As New ToolStripMenuItem("Show all steps (advanced)") With {.CheckOnClick = True, .Checked = S.Advanced}
        AddHandler advItem.CheckedChanged, Sub()
                                               S.Advanced = advItem.Checked : S.Save() : ArrangeTabs() : RefreshStart()
                                           End Sub
        mFile.DropDownItems.Add(advItem)
        mFile.DropDownItems.Add(New ToolStripSeparator())
        mFile.DropDownItems.Add("E&xit", Nothing, Sub() Close())
        Dim mHelp As New ToolStripMenuItem("&Help")
        mHelp.DropDownItems.Add("Rules format reference", Nothing, Sub() OpenPath(Path.Combine(AppSettings.AppDir, "docs", "RULES-FORMAT.md")))
        mHelp.DropDownItems.Add("Beginner's guide", Nothing, Sub() OpenPath(Path.Combine(AppSettings.AppDir, "docs", "GETTING-STARTED.html")))
        mHelp.DropDownItems.Add("Οδηγός για αρχάριους (Ελληνικά)", Nothing, Sub() OpenPath(Path.Combine(AppSettings.AppDir, "docs", "GETTING-STARTED-EL.html")))
        mHelp.DropDownItems.Add("How to use the Studio (all details)", Nothing, Sub() OpenPath(Path.Combine(AppSettings.AppDir, "docs", "README.md")))
        mHelp.DropDownItems.Add("Sample games folder", Nothing, Sub() OpenPath(Path.Combine(AppSettings.AppDir, "Samples")))
        mHelp.DropDownItems.Add("Benchmark the AI (overnight)…", Nothing, Sub() RunBenchmark())
        mHelp.DropDownItems.Add("Report a problem…", Nothing, Sub() ReportProblem())
        mHelp.DropDownItems.Add("Open the log folder", Nothing, Sub() OpenPath(ErrorLog.Folder))
        mHelp.DropDownItems.Add("Check for updates", Nothing, Sub() CheckForUpdate(True))
        mHelp.DropDownItems.Add("Project page (GitHub)", Nothing, Sub() OpenPath("https://github.com/" & Updater.Repo))
        mHelp.DropDownItems.Add("About", Nothing, Sub() MessageBox.Show(Me, "Board Game Studio " & Updater.CurrentVersion.ToString(3) & vbLf & vbLf &
            "Builds Android board game apps from rulebooks, card sheets and photos." & vbLf &
            "AI: built-in Qwen3.5 (llama.cpp via LLamaSharp), Ollama or an online service · PDF: Poppler · APK: Android build tools." & vbLf & vbLf &
            "Everything is kept in: " & AppSettings.Root,
            "About", MessageBoxButtons.OK, MessageBoxIcon.Information))
        menu.Items.Add(mFile) : menu.Items.Add(mHelp)

        tabs = New TabControl() With {.Dock = DockStyle.Fill, .Padding = New Point(14, 5)}
        tabStart = BuildStartTab()
        tabProject = BuildProjectTab()
        tabHome = BuildHomeTab()
        tabSources = BuildSourcesTab()
        tabCards = BuildCardsTab()
        tabMaker = BuildMakerTab()
        tabRules = BuildRulesTab()
        tabTest = BuildTestTab()
        tabBuild = BuildBuildTab()
        tabSettings = BuildSettingsTab()
        ArrangeTabs()
        AddHandler tabs.Selecting, Sub(o, e)
                                       If proj Is Nothing AndAlso e.TabPage IsNot Nothing AndAlso e.TabPage IsNot tabStart AndAlso e.TabPage IsNot tabSettings AndAlso e.TabPage IsNot tabHome Then
                                           e.Cancel = True
                                           MessageBox.Show(Me, "Make a new game or open one first (Home → ＋ New game).", "No game yet", MessageBoxButtons.OK, MessageBoxIcon.Information)
                                       End If
                                   End Sub
        AddHandler tabs.SelectedIndexChanged, Sub() OnTabShown()

        logBox = New TextBox() With {.Multiline = True, .ReadOnly = True, .ScrollBars = ScrollBars.Vertical, .Dock = DockStyle.Fill,
                                     .Font = New Font("Consolas", 9), .BackColor = Color.FromArgb(24, 24, 28), .ForeColor = Color.Gainsboro, .WordWrap = True}
        Dim split As New SplitContainer() With {.Dock = DockStyle.Fill, .Orientation = Orientation.Horizontal, .FixedPanel = FixedPanel.Panel2}
        split.Panel1.Controls.Add(tabs)
        Dim logHead As New Panel() With {.Dock = DockStyle.Top, .Height = 26}
        status = New Label() With {.Dock = DockStyle.Fill, .TextAlign = ContentAlignment.MiddleLeft, .Text = "Ready"}
        Dim clr As New Button() With {.Text = "Clear log", .Dock = DockStyle.Right, .Width = 90, .FlatStyle = FlatStyle.System}
        AddHandler clr.Click, Sub() logBox.Clear()
        logHead.Controls.Add(status) : logHead.Controls.Add(clr)
        split.Panel2.Controls.Add(logBox) : split.Panel2.Controls.Add(logHead)
        Controls.Add(split)
        Controls.Add(menu)
        MainMenuStrip = menu
        AddHandler Shown, Sub()
                              split.SplitterDistance = Math.Max(200, split.Height - 130)
                              FillRecent()
                              If S.LastProject <> "" AndAlso File.Exists(Path.Combine(S.LastProject, "project.json")) Then OpenProject(S.LastProject) Else ShowWelcome()
                              tabs.SelectedTab = tabHome
                              RefreshHome()
                              ReportLastCrash()
                              If AppSettings.UsesFallbackRoot Then Log("The Studio's own folder cannot be used for its files (read-only, or the path has Greek letters or spaces), so tools, AI models and games are kept in " & AppSettings.Root & ".")
                              If S.CheckUpdates Then CheckForUpdate(False)
                          End Sub
        AddHandler FormClosing, Sub(o, e)
                                    If proj IsNot Nothing Then SaveAll(False)
                                    StopServer()
                                    Try : S.Save() : Catch : End Try
                                End Sub
    End Sub

    ''' <summary>The last run closed by itself: say so, and when it happened while the AI used the graphics card, turn on the safer AI memory.</summary>
    Private Sub ReportLastCrash()
        Dim died = Program.LastRunDied
        If died Is Nothing Then Return
        If died <> "" Then
            Log("⚠ Last time the Studio closed by itself while " & died & " — the graphics card ran out of memory inside the AI (that kind of crash leaves no error).")
            If Not S.AiSafeMemory Then
                S.AiSafeMemory = True : LocalAi.SafeMode = True
                Try : S.Save() : Catch : End Try
                Log("✔ Safer AI memory is now on (Settings → AI): a little less text at once and no guessing ahead, so it fits next to other programs. " &
                    "Closing programs that use the graphics card (browsers with videos, games) also helps.")
            Else
                Log("Safer AI memory was already on. Close programs that use the graphics card, or choose a smaller AI model (Settings → AI), or 'Runs on: Processor only'.")
            End If
        Else
            Log("⚠ Last time the Studio closed by itself (not while the AI was working). If it happens again, Help → Report a problem.")
        End If
    End Sub

    ' ---------- helpers ----------
    Friend Sub Log(m As String)
        If m Is Nothing Then Return
        If InvokeRequired Then
            ' the file first: if the AI then takes the program down, the line is still in the log
            ErrorLog.Write(m)
            BeginInvoke(New Action(Of String)(AddressOf LogShow), m) : Return
        End If
        ErrorLog.Write(m)
        LogShow(m)
    End Sub

    Private Sub LogShow(m As String)
        If logBox.TextLength > 400000 Then logBox.Text = logBox.Text.Substring(200000)
        logBox.AppendText(m.Replace(vbLf, vbCrLf) & vbCrLf)
    End Sub

    Friend Sub SetStatus(m As String)
        If InvokeRequired Then BeginInvoke(New Action(Of String)(AddressOf SetStatus), m) : Return
        status.Text = m
    End Sub

    ''' <summary>Runs work in the background, logs errors, keeps the window responsive.</summary>
    Friend Async Function Busy(what As String, work As Action) As Task(Of Boolean)
        busyCount += 1
        SetStatus(what & "…") : Log("▶ " & what)
        UseWaitCursor = True
        Try
            Await Task.Run(work)
            SetStatus(what & " — done") : Return True
        Catch ex As Exception
            Dim msg = If(ex.InnerException IsNot Nothing, ex.InnerException.Message, ex.Message)
            Log("✖ " & what & ": " & msg) : SetStatus(what & " — failed")
            MessageBox.Show(Me, msg, what, MessageBoxButtons.OK, MessageBoxIcon.Warning)
            Return False
        Finally
            busyCount -= 1
            If busyCount = 0 Then UseWaitCursor = False
        End Try
    End Function

    Friend Shared Function MkBtn(text As String, handler As Action, Optional width As Integer = 0) As Button
        Dim b As New Button() With {.Text = text, .AutoSize = width = 0, .Height = 30, .FlatStyle = FlatStyle.System, .Margin = New Padding(3)}
        If width > 0 Then b.Width = width
        AddHandler b.Click, Sub() handler()
        Return b
    End Function

    Friend Shared Function Row(ParamArray cs() As Control) As FlowLayoutPanel
        Dim f As New FlowLayoutPanel() With {.AutoSize = True, .AutoSizeMode = AutoSizeMode.GrowAndShrink, .WrapContents = True, .Dock = DockStyle.Top, .Padding = New Padding(2)}
        For Each c In cs
            If TypeOf c Is Label Then c.Margin = New Padding(3, 9, 3, 3)
            f.Controls.Add(c)
        Next
        Return f
    End Function

    Friend Shared Function Lbl(t As String, Optional bold As Boolean = False) As Label
        Dim l As New Label() With {.Text = t, .AutoSize = True}
        If bold Then l.Font = New Font("Segoe UI", 10, FontStyle.Bold)
        Return l
    End Function

    ''' <summary>Simple text question (replaces InputBox).</summary>
    Friend Function Ask(title As String, question As String, Optional def As String = "", Optional multiline As Boolean = False) As String
        Using f As New Form() With {.Text = title, .FormBorderStyle = FormBorderStyle.FixedDialog, .StartPosition = FormStartPosition.CenterParent,
                                   .MinimizeBox = False, .MaximizeBox = False, .ClientSize = New Size(520, If(multiline, 260, 130)), .Font = Font}
            Dim l As New Label() With {.Text = question, .Left = 12, .Top = 10, .Width = 496, .Height = 36}
            Dim tb As New TextBox() With {.Text = def, .Left = 12, .Top = 48, .Width = 496, .Multiline = multiline, .ScrollBars = If(multiline, ScrollBars.Vertical, ScrollBars.None)}
            If multiline Then tb.Height = 160
            Dim ok As New Button() With {.Text = "OK", .DialogResult = DialogResult.OK, .Left = 332, .Top = f.ClientSize.Height - 40, .Width = 84}
            Dim cancel As New Button() With {.Text = "Cancel", .DialogResult = DialogResult.Cancel, .Left = 424, .Top = f.ClientSize.Height - 40, .Width = 84}
            f.Controls.AddRange(New Control() {l, tb, ok, cancel})
            f.AcceptButton = If(multiline, Nothing, ok) : f.CancelButton = cancel
            Return If(f.ShowDialog(Me) = DialogResult.OK, tb.Text, "")
        End Using
    End Function

    Friend Shared Sub OpenPath(p As String)
        Try
            Process.Start(New ProcessStartInfo(p) With {.UseShellExecute = True})
        Catch ex As Exception
            MessageBox.Show(ex.Message)
        End Try
    End Sub

    ''' <summary>Simple view: the Home screen. "Show all steps" adds every step and the rules editor.</summary>
    Friend Sub ArrangeTabs()
        Dim cur = tabs.SelectedTab
        tabs.SuspendLayout()
        tabs.TabPages.Clear()
        ' simple view: one Home screen (+ Settings); "Show all steps" adds every step and the rules editor
        Dim list = If(S.Advanced, {tabHome, tabStart, tabProject, tabSources, tabCards, tabMaker, tabRules, tabTest, tabBuild, tabSettings}, {tabHome, tabSettings})
        For Each tp In list
            tabs.TabPages.Add(tp)
        Next
        tabs.ResumeLayout()
        If cur IsNot Nothing AndAlso tabs.TabPages.Contains(cur) Then tabs.SelectedTab = cur
    End Sub

    Private Sub OnTabShown()
        Dim t = tabs.SelectedTab
        If t Is tabStart Then RefreshStart()
        If t Is tabHome Then RefreshHome()
        If t Is tabSources Then RefreshSources()
        If t Is tabCards Then RefreshCardImages()
        If t Is tabRules Then RefreshRulesSide()
        If t Is tabBuild Then RefreshBuildTab()
        If t Is tabSettings Then RefreshSettingsTab()
    End Sub

    ' ---------- projects ----------
    Private Sub ShowWelcome()
        Log("Welcome to Board Game Studio. Make a new game on the Home screen, drop the rulebook on it and press ✨ Build my game.")
        tabs.SelectedTab = tabHome
        RefreshHome()
        If Not S.FirstRunDone Then
            S.FirstRunDone = True : S.Save()
            Dim m = Ai.CurrentLocalModel(S)
            Dim needTools = Not ToolsReady()
            Dim needAi = S.AiMode = "local" AndAlso Not m.Downloaded
            If (needTools OrElse needAi) AndAlso MessageBox.Show(Me, "Welcome!" & vbLf & vbLf & "Board Game Studio needs, once:" & vbLf &
                    If(needTools, "• the free tools that read PDFs and make Android apps (about 190 MB)" & vbLf, "") &
                    If(needAi, "• the built-in AI chosen for this PC: " & m.Title & " (" & m.TotalGB.ToString("0.0") & " GB)" & vbLf, "") & vbLf &
                    "Everything goes into the Studio's own folder. Download now? You can keep working while it downloads.", "First start", MessageBoxButtons.YesNo, MessageBoxIcon.Question) = DialogResult.Yes Then
                FirstDownloads(needTools, needAi, m)
            End If
        End If
    End Sub

    Private Async Sub FirstDownloads(tools As Boolean, ai1 As Boolean, m As ModelInfo)
        If tools Then Await RunSetupTask("Installing the tools", Function(st, ct) st.InstallOrRepair(S, False, ct))
        If ai1 Then Await DownloadModelAsync(m)
        RefreshHome()
    End Sub

    Private Sub FillRecent()
        recentMenu.DropDownItems.Clear()
        For Each r In S.Recent.Where(Function(x) Directory.Exists(x))
            Dim rr = r
            recentMenu.DropDownItems.Add(r, Nothing, Sub() OpenProject(rr))
        Next
        recentMenu.Enabled = recentMenu.DropDownItems.Count > 0
    End Sub

    Private Sub NewProject()
        Dim name = Ask("New game", "Name of the game (as it should appear on the phone):", "My Board Game")
        If name.Trim() = "" Then Return
        ' games live in the Studio's Games folder — no folder questions for beginners
        Dim root = AppSettings.GamesDir
        Dim folder = Path.Combine(root, GameProject.Slug(name))
        If Directory.Exists(folder) AndAlso File.Exists(Path.Combine(folder, "project.json")) Then
            If MessageBox.Show(Me, "A game with this name already exists. Open it?", "New game", MessageBoxButtons.YesNo) = DialogResult.Yes Then OpenProject(folder)
            Return
        End If
        If proj IsNot Nothing Then SaveAll(False)
        GameProject.Create(folder, name.Trim())
        Log("Created the game folder " & folder)
        OpenProject(folder)
        tabs.SelectedTab = tabHome
        RefreshHome()
    End Sub

    Private Sub OpenProjectDialog()
        Using od As New OpenFileDialog() With {.Filter = "Board Game Studio project|project.json", .Title = "Open project.json"}
            If od.ShowDialog(Me) = DialogResult.OK Then OpenProject(Path.GetDirectoryName(od.FileName))
        End Using
    End Sub

    Friend Sub OpenProject(folder As String)
        Try
            If proj IsNot Nothing Then SaveAll(False)
            StopServer()
            proj = GameProject.Load(folder)
            S.AddRecent(folder) : S.Save() : FillRecent()
            Text = "Board Game Studio — " & proj.Name
            LoadProjectFields()
            LoadRulesEditor()
            LoadMaker()
            triedInBrowser = False : sentToPhone = False
            RefreshStart()
            RefreshHome()
            Log("Opened " & folder)
        Catch ex As Exception
            MessageBox.Show(Me, "Could not open the project: " & ex.Message)
        End Try
    End Sub

    ''' <summary>Saves the rules editor and the project settings. Theme fields from the Project tab are written into game.json.</summary>
    Friend Sub SaveAll(Optional verbose As Boolean = True)
        If proj Is Nothing Then Return
        ReadProjectFields()
        proj.Save()
        SaveRulesEditor(False)
        If verbose Then SetStatus("Saved " & Date.Now.ToShortTimeString())
    End Sub

    Private Function BuildProjectTab() As TabPage
        Dim tp As New TabPage("1 · Game info") With {.Padding = New Padding(14), .AutoScroll = True}
        Dim t As New TableLayoutPanel() With {.ColumnCount = 3, .AutoSize = True, .Dock = DockStyle.Top}
        t.ColumnStyles.Add(New ColumnStyle(SizeType.Absolute, 190))
        t.ColumnStyles.Add(New ColumnStyle(SizeType.Absolute, 420))
        t.ColumnStyles.Add(New ColumnStyle(SizeType.AutoSize))
        Dim add = Sub(label As String, c As Control, help As String)
                      t.Controls.Add(New Label() With {.Text = label, .AutoSize = True, .Margin = New Padding(3, 8, 3, 3)})
                      c.Margin = New Padding(3, 4, 3, 4)
                      If TypeOf c Is TextBox OrElse TypeOf c Is ComboBox Then c.Width = 400
                      t.Controls.Add(c)
                      t.Controls.Add(New Label() With {.Text = help, .AutoSize = True, .ForeColor = Color.DimGray, .Margin = New Padding(3, 8, 3, 3)})
                  End Sub
        pName = New TextBox() : pPackage = New TextBox() : pVersion = New TextBox()
        pCode = New NumericUpDown() With {.Minimum = 1, .Maximum = 2100000000, .Width = 120}
        pOrient = New ComboBox() With {.DropDownStyle = ComboBoxStyle.DropDownList}
        pOrient.Items.AddRange(New Object() {"portrait", "landscape", "sensorLandscape", "fullSensor"})
        pMusic = New ComboBox() With {.DropDownStyle = ComboBoxStyle.DropDownList}
        pMusic.Items.AddRange(New Object() {"calm", "medieval", "war", "pirate", "mystery", "jazz", "tango", "epic"})
        pBg = ColorButton() : pAccent = ColorButton()
        pRatio = New NumericUpDown() With {.Minimum = 0.5D, .Maximum = 2.5D, .DecimalPlaces = 2, .Increment = 0.01D, .Width = 120, .Value = 1.4D}
        pCover = ImageCombo() : pBack = ImageCombo() : pIcon = ImageCombo()
        pNotes = New TextBox() With {.Multiline = True, .Height = 90, .ScrollBars = ScrollBars.Vertical}
        add("Game name", pName, "Shown under the app icon (the Greek name comes from title.el in the rules).")
        add("Package name", pPackage, "Unique id of the app, e.g. com.boardgames.mygame. Never change it after you share the APK.")
        add("Version name", pVersion, "Shown to people, e.g. 1.0, 1.1 …")
        add("Version code", pCode, "Whole number; must grow with every APK you share, or phones refuse the update.")
        add("Screen orientation", pOrient, "portrait for most card games; sensorLandscape for wide boards.")
        add("Music style", pMusic, "Procedural music generated on the phone — no music files needed.")
        add("Table colour", pBg, "Background of the game.")
        add("Accent colour", pAccent, "Buttons, highlights and the card back pattern.")
        add("Card shape (height ÷ width)", pRatio, "Poker cards 1.40, tarot 1.71, square 1.00.")
        add("Cover picture", pCover, "Big picture on the home screen (from game\img).")
        add("Card back", pBack, "Picture for face-down cards; empty = pattern in the accent colour.")
        add("App icon", pIcon, "Empty = cover picture or first card.")
        add("Notes", pNotes, "Anything you want to remember (sent to the AI with the rulebook, for example: ignore the campaign rules).")
        pInfo = New Label() With {.AutoSize = True, .ForeColor = Color.DimGray, .Margin = New Padding(3, 14, 3, 3)}
        Dim saveB = MkBtn("Save", Sub() SaveAll(), 160)
        Dim openB = MkBtn("Open the game folder", Sub() If proj IsNot Nothing Then OpenPath(proj.Folder))
        Dim newB = MkBtn("New game…", AddressOf NewProject)
        Dim openP = MkBtn("Open game…", AddressOf OpenProjectDialog)
        tp.Controls.Add(pInfo)
        tp.Controls.Add(Row(saveB, openB, newB, openP))
        tp.Controls.Add(t)
        Return tp
    End Function

    Private Function ColorButton() As Button
        Dim b As New Button() With {.Width = 120, .Height = 28, .FlatStyle = FlatStyle.Flat, .Text = ""}
        AddHandler b.Click, Sub()
                                Using cd As New ColorDialog() With {.Color = b.BackColor, .FullOpen = True}
                                    If cd.ShowDialog(Me) = DialogResult.OK Then b.BackColor = cd.Color : b.Text = ColorTranslator.ToHtml(cd.Color)
                                End Using
                            End Sub
        Return b
    End Function

    Private Function ImageCombo() As ComboBox
        Dim c As New ComboBox() With {.DropDownStyle = ComboBoxStyle.DropDown}
        AddHandler c.DropDown, Sub()
                                   Dim cur = c.Text
                                   c.Items.Clear() : c.Items.Add("")
                                   If proj IsNot Nothing AndAlso Directory.Exists(proj.GameDir) Then
                                       For Each f In Directory.GetFiles(proj.GameDir, "*.*", SearchOption.AllDirectories).Where(Function(x) {".png", ".jpg", ".jpeg", ".webp"}.Contains(Path.GetExtension(x).ToLowerInvariant()))
                                           c.Items.Add(proj.GameRel(f))
                                       Next
                                   End If
                                   c.Text = cur
                               End Sub
        Return c
    End Function

    Private Shared Function Hex(b As Button, def As String) As String
        Return If(b.Text.StartsWith("#"), b.Text, def)
    End Function
    Private Shared Sub SetHex(b As Button, v As String)
        Try
            b.BackColor = ColorTranslator.FromHtml(v) : b.Text = v
        Catch
            b.Text = v
        End Try
    End Sub

    Private Sub LoadProjectFields()
        pName.Text = proj.Name : pPackage.Text = proj.PackageId : pVersion.Text = proj.VersionName
        pCode.Value = Math.Max(1, proj.VersionCode) : pOrient.SelectedItem = proj.Orientation
        If pOrient.SelectedIndex < 0 Then pOrient.SelectedIndex = 0
        pNotes.Text = proj.Notes : pIcon.Text = proj.Icon
        themeLoaded = False
        ' defaults first: if game.json cannot be read, these (not empty boxes) are what a later save writes
        pRatio.Value = 1.4D : pCover.Text = "" : pBack.Text = ""
        If pMusic.Items.Contains("calm") Then pMusic.SelectedItem = "calm"
        SetHex(pBg, "#20263a") : SetHex(pAccent, "#e3b04b")
        If Not File.Exists(proj.GameFile) Then pInfo.Text = "Project folder: " & proj.Folder : Return
        Try
            Dim g = proj.ReadGame()
            Dim th = If(Json.Obj(Json.GetV(g, "theme")), New Dictionary(Of String, Object))
            pMusic.SelectedItem = Json.Str(th, "music", "calm")
            If pMusic.SelectedIndex < 0 Then pMusic.SelectedIndex = 0
            SetHex(pBg, Json.Str(th, "bg", "#20263a")) : SetHex(pAccent, Json.Str(th, "accent", "#e3b04b"))
            Dim ratio = Json.Num(th, "cardRatio", 1.4)
            ' 0.5 exactly was written by a bug (1.13.1 and older) when the game folder was missing: cards became wide strips
            If Math.Abs(ratio - 0.5) < 0.001 Then
                ratio = 1.4
                Log("The card shape of this game was wrong (0.50 — wide strips); it is set back to 1.40. Rebuild the app (6 · Make the app) to update the phone.")
            End If
            pRatio.Value = CDec(Math.Max(0.5, Math.Min(2.5, ratio)))
            pCover.Text = Json.Str(th, "cover") : pBack.Text = Json.Str(th, "cardBack")
            themeLoaded = True
        Catch ex As Exception
            Log("game.json could not be read: " & ex.Message)
        End Try
        pInfo.Text = "Project folder: " & proj.Folder
    End Sub

    Private Sub ReadProjectFields()
        If proj Is Nothing Then Return
        proj.Name = pName.Text.Trim() : proj.PackageId = pPackage.Text.Trim().ToLowerInvariant() : proj.VersionName = pVersion.Text.Trim()
        proj.VersionCode = CInt(pCode.Value) : proj.Orientation = CStr(pOrient.SelectedItem) : proj.Notes = pNotes.Text : proj.Icon = pIcon.Text.Trim()
    End Sub

    ''' <summary>Writes the theme fields of the Project tab into a game definition object.</summary>
    Friend Sub ApplyTheme(g As Dictionary(Of String, Object))
        Dim th = Json.Obj(Json.GetV(g, "theme"))
        ' the boxes were never filled from this game (its game.json was missing): keep the game's own look
        If Not themeLoaded Then
            If th Is Nothing Then g("theme") = Json.NewObj("music", "calm", "bg", "#20263a", "accent", "#e3b04b", "cardRatio", 1.4)
            Return
        End If
        If th Is Nothing Then th = New Dictionary(Of String, Object) : g("theme") = th
        th("music") = CStr(If(pMusic.SelectedItem, "calm"))
        th("bg") = Hex(pBg, "#20263a") : th("accent") = Hex(pAccent, "#e3b04b")
        th("cardRatio") = CDbl(pRatio.Value)
        For Each kv In {Tuple.Create("cover", pCover.Text.Trim()), Tuple.Create("cardBack", pBack.Text.Trim())}
            If kv.Item2 = "" Then th.Remove(kv.Item1) Else th(kv.Item1) = kv.Item2
        Next
    End Sub

    ''' <summary>Packs the logs and PC details into a zip on the Desktop and opens the GitHub page to report the problem.</summary>
    Private Sub ReportProblem()
        Try
            If proj IsNot Nothing Then SaveAll(False)
            Dim withGame = proj IsNot Nothing AndAlso MessageBox.Show(Me, "Add the open game's rules (game.json) to the report? They help to find problems with this game." & vbLf &
                                                                   "(Your pictures, rulebooks and signing key are never added.)", "Report a problem",
                                                                   MessageBoxButtons.YesNo, MessageBoxIcon.Question) = DialogResult.Yes
            Dim z = ErrorLog.MakeReport(S, If(withGame, proj, Nothing))
            Log("Report saved: " & z)
            Try
                Process.Start(New ProcessStartInfo("explorer.exe", "/select,""" & z & """") With {.UseShellExecute = False})
            Catch
            End Try
            If MessageBox.Show(Me, "The report is on your Desktop:" & vbLf & Path.GetFileName(z) & vbLf & vbLf &
                               "Open the GitHub page to describe the problem and attach this file?", "Report a problem",
                               MessageBoxButtons.YesNo, MessageBoxIcon.Information) = DialogResult.Yes Then
                OpenPath("https://github.com/" & Updater.Repo & "/issues/new?title=" & Uri.EscapeDataString("Problem: ") &
                         "&body=" & Uri.EscapeDataString("What I did:" & vbLf & vbLf & "What happened:" & vbLf & vbLf & "(Drag the report zip from the Desktop here.)" & vbLf & vbLf & "---" & vbLf & ErrorLog.SystemReport(S)))
            End If
        Catch ex As Exception
            ErrorLog.Problem("report", ex)
            MessageBox.Show(Me, "Could not make the report: " & ex.Message, "Report a problem")
        End Try
    End Sub
End Class
