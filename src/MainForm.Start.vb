Option Strict On
Option Infer On
Imports System.Drawing
Imports System.IO
Imports System.Windows.Forms

''' <summary>The Start page: every step from installing the tools to playing on the phone, with a tick when it is done.</summary>
Partial Public Class MainForm
    Private startTable As TableLayoutPanel
    Private startTitle As Label
    Private startAdvanced As CheckBox
    Private triedInBrowser, sentToPhone As Boolean

    Private Class StepInfo
        Public Title, Help, Button As String
        Public Done As Func(Of Boolean)
        Public Action As Action
        Public NeedsProject As Boolean = True
    End Class

    Private Function BuildStartTab() As TabPage
        Dim tp As New TabPage("Start") With {.Padding = New Padding(24, 16, 24, 16), .AutoScroll = True, .BackColor = Color.FromArgb(250, 248, 242)}
        startTitle = New Label() With {.Dock = DockStyle.Top, .Height = 70, .Font = New Font("Segoe UI", 20, FontStyle.Bold), .ForeColor = Color.FromArgb(60, 45, 30),
                                       .Text = "Make your own board game app"}
        Dim sub1 As New Label() With {.Dock = DockStyle.Top, .Height = 48, .Font = New Font("Segoe UI", 11), .ForeColor = Color.DimGray,
            .Text = "Follow the steps from top to bottom. No programming needed — the orange arrow ➜ shows what to do next." & vbLf &
                    "The finished app plays against the computer, over the Internet or on the same Wi-Fi, with voice chat, in English and Greek."}
        startTable = New TableLayoutPanel() With {.Dock = DockStyle.Top, .AutoSize = True, .ColumnCount = 4, .Padding = New Padding(0, 10, 0, 10)}
        startTable.ColumnStyles.Add(New ColumnStyle(SizeType.Absolute, 54))
        startTable.ColumnStyles.Add(New ColumnStyle(SizeType.Absolute, 34))
        startTable.ColumnStyles.Add(New ColumnStyle(SizeType.Absolute, 640))
        startTable.ColumnStyles.Add(New ColumnStyle(SizeType.AutoSize))
        startAdvanced = New CheckBox() With {.Text = "Show the rules editor (rules as text, AI drafting from the rulebook)", .AutoSize = True, .Dock = DockStyle.Top,
                                             .Padding = New Padding(0, 12, 0, 0), .ForeColor = Color.DimGray}
        AddHandler startAdvanced.CheckedChanged, Sub()
                                                     If S.Advanced = startAdvanced.Checked Then Return
                                                     S.Advanced = startAdvanced.Checked : S.Save() : ArrangeTabs()
                                                 End Sub
        tp.Controls.Add(startAdvanced)
        tp.Controls.Add(startTable)
        Dim magic As New Button() With {.Text = "✨ Build it for me — let the AI make the whole game from the rulebook", .AutoSize = True, .Height = 44,
                                        .Font = New Font("Segoe UI", 11, FontStyle.Bold), .FlatStyle = FlatStyle.System, .Margin = New Padding(0, 6, 0, 0)}
        AddHandler magic.Click, Sub() GoTo1(tabHome)
        Dim magicHint = Lbl("   or follow the steps below yourself:")
        magicHint.ForeColor = Color.DimGray
        tp.Controls.Add(Row(magic, magicHint))
        tp.Controls.Add(sub1)
        tp.Controls.Add(startTitle)
        Return tp
    End Function

    Private Function Steps() As List(Of StepInfo)
        Dim hasFiles = Function(dir As String, pattern As String) Directory.Exists(dir) AndAlso Directory.GetFiles(dir, pattern, SearchOption.AllDirectories).Length > 0
        Return New List(Of StepInfo) From {
            New StepInfo With {.Title = "Install the free tools (only once)", .NeedsProject = False,
                .Help = "Downloads the programs that read PDF files and make Android apps (about 190 MB, into the Studio folder). Takes a few minutes.",
                .Button = "Install everything", .Done = Function() ToolsReady(), .Action = Sub() SetupAll()},
            New StepInfo With {.Title = "Create your game", .NeedsProject = False,
                .Help = "Give it a name. It is kept in the Games folder next to the Studio — everything for this game stays in its own folder.",
                .Button = "New game…", .Done = Function() proj IsNot Nothing, .Action = Sub() NewProject()},
            New StepInfo With {.Title = "Add the rulebook and the card pictures",
                .Help = "PDF rulebook, photos of the cards, print-and-play sheets. (Optional, but you need pictures for good-looking cards.)",
                .Button = "Add files", .Done = Function() proj IsNot Nothing AndAlso proj.Sources().Count > 0, .Action = Sub() GoTo1(tabSources)},
            New StepInfo With {.Title = "Cut out the cards",
                .Help = "Open a photo or a page, press 'Find cards automatically' (or draw boxes), give each card a name, press 'Cut all'.",
                .Button = "Cut out cards", .Done = Function() proj IsNot Nothing AndAlso hasFiles(proj.ImgDir, "*.*"), .Action = Sub() GoTo1(tabCards)},
            New StepInfo With {.Title = "Describe how the game is played",
                .Help = "Pick the kind of game, list the cards and choose what each card does from a menu. Or start from an example.",
                .Button = "Make your game", .Done = Function() proj IsNot Nothing AndAlso RulesReady(), .Action = Sub() GoTo1(tabMaker)},
            New StepInfo With {.Title = "Try it on this computer",
                .Help = "Opens the game in your web browser exactly as it will look on the phone, against computer players.",
                .Button = "▶ Try it", .Done = Function() triedInBrowser, .Action = Sub() PlayInBrowser()},
            New StepInfo With {.Title = "Make the app",
                .Help = "Builds the Android app file (.apk). Takes about a minute.",
                .Button = "Make the app", .Done = Function() proj IsNot Nothing AndAlso hasFiles(proj.OutDir, "*.apk"), .Action = Sub() BuildApk()},
            New StepInfo With {.Title = "Put it on your phone",
                .Help = "Shows a QR code: scan it with the phone's camera (same Wi-Fi) and install. Send the same file to friends.",
                .Button = "📱 Send to my phone", .Done = Function() sentToPhone, .Action = Sub() SendToPhone()}}
    End Function

    Private Function ToolsReady() As Boolean
        Try
            Dim t = New AndroidBuilder(S, If(proj, New GameProject())).FindTools()
            Return t.Ready AndAlso S.PopplerPath <> "" AndAlso Directory.Exists(S.PopplerPath)
        Catch
            Return False
        End Try
    End Function

    Private Function RulesReady() As Boolean
        Try
            If Not File.Exists(proj.GameFile) Then Return False
            Dim g = Json.Obj(Json.Parse(File.ReadAllText(proj.GameFile)))
            Dim cards = Json.Arr(Json.GetV(g, "cards"))
            Dim isDice = File.Exists(Path.Combine(proj.Folder, "design.json")) AndAlso Json.GetV(g, "designedWith") IsNot Nothing
            If (cards Is Nothing OrElse cards.Count = 0) AndAlso Not isDice Then Return False
            Return Not RulesValidator.Check(File.ReadAllText(proj.GameFile), proj.GameDir).Any(Function(i) i.IsError)
        Catch
            Return False
        End Try
    End Function

    Friend Sub RefreshStart()
        If startTable Is Nothing Then Return
        startAdvanced.Checked = S.Advanced
        startTitle.Text = If(proj Is Nothing, "Make your own board game app", "Making: " & proj.Name)
        startTable.SuspendLayout()
        startTable.Controls.Clear()
        startTable.RowStyles.Clear()
        Dim list = Steps()
        Dim nextIdx = -1
        For i = 0 To list.Count - 1
            Dim done = False
            Try : done = list(i).Done() : Catch : End Try
            ' step 3 (rulebook) is optional: the arrow does not stop there
            If Not done AndAlso nextIdx < 0 AndAlso i <> 2 Then nextIdx = i
            Dim isNext = (i = nextIdx)
            Dim num As New Label() With {.Text = (i + 1).ToString(), .Font = New Font("Segoe UI", 20, FontStyle.Bold), .AutoSize = False, .Size = New Size(48, 56),
                                         .TextAlign = ContentAlignment.MiddleCenter, .ForeColor = If(done, Color.SeaGreen, If(isNext, Color.FromArgb(200, 120, 20), Color.Silver))}
            Dim mark As New Label() With {.Text = If(done, "✔", If(isNext, "➜", "")), .Font = New Font("Segoe UI", 16, FontStyle.Bold), .AutoSize = False, .Size = New Size(30, 56),
                                          .TextAlign = ContentAlignment.MiddleCenter, .ForeColor = If(done, Color.SeaGreen, Color.FromArgb(200, 120, 20))}
            Dim txt As New Label() With {.AutoSize = False, .Size = New Size(630, 56), .TextAlign = ContentAlignment.MiddleLeft,
                                         .Text = list(i).Title & vbLf & list(i).Help, .Font = New Font("Segoe UI", 9.75F)}
            Dim st = list(i)
            Dim b As New Button() With {.Text = st.Button, .Size = New Size(180, 40), .FlatStyle = FlatStyle.System, .Margin = New Padding(3, 8, 3, 8)}
            If isNext Then b.Font = New Font("Segoe UI", 10, FontStyle.Bold)
            b.Enabled = Not st.NeedsProject OrElse proj IsNot Nothing
            AddHandler b.Click, Sub()
                                    Try
                                        st.Action()
                                    Catch ex As Exception
                                        MessageBox.Show(Me, ex.Message)
                                    End Try
                                    RefreshStart()
                                End Sub
            startTable.Controls.Add(num, 0, i) : startTable.Controls.Add(mark, 1, i) : startTable.Controls.Add(txt, 2, i) : startTable.Controls.Add(b, 3, i)
            If i = 1 AndAlso proj Is Nothing Then
                Dim ob = MkBtn("Open a game…", AddressOf OpenProjectDialog, 150)
                Dim fl = Row(b, ob) : fl.Dock = DockStyle.None
                startTable.Controls.Remove(b) : startTable.Controls.Add(fl, 3, i)
            End If
        Next
        startTable.ResumeLayout()
    End Sub

    ''' <summary>Shows a tab (turns on the advanced view if needed).</summary>
    Friend Sub GoTo1(tp As TabPage)
        If Not tabs.TabPages.Contains(tp) Then S.Advanced = True : S.Save() : ArrangeTabs()
        If proj Is Nothing AndAlso tp IsNot tabStart AndAlso tp IsNot tabSettings AndAlso tp IsNot tabHome Then
            MessageBox.Show(Me, "Create or open a game first (step 2).", "Board Game Studio") : tp = tabStart
        End If
        tabs.SelectedTab = tp
    End Sub
End Class
