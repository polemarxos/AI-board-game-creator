Option Strict On
Option Infer On
Imports System.Drawing
Imports System.IO
Imports System.Text
Imports System.Text.RegularExpressions
Imports System.Threading
Imports System.Windows.Forms

Partial Public Class MainForm
    Private ed As RichTextBox
    Private edPos As Label
    Private edDirty As Boolean
    Private issues As ListBox
    Private olModel As ComboBox
    Private olTexts As CheckedListBox
    Private olOut As TextBox
    Private olAuto As CheckBox
    Private olCts As CancellationTokenSource
    Private loadingEditor As Boolean

    Private Function BuildRulesTab() As TabPage
        Dim tp As New TabPage("Rules (advanced)") With {.Padding = New Padding(6)}
        ed = New RichTextBox() With {.Dock = DockStyle.Fill, .Font = New Font("Consolas", 10.5F), .WordWrap = False, .AcceptsTab = True,
                                     .DetectUrls = False, .HideSelection = False, .ScrollBars = RichTextBoxScrollBars.Both}
        AddHandler ed.TextChanged, Sub() If Not loadingEditor Then edDirty = True
        AddHandler ed.SelectionChanged, Sub() UpdatePos()
        AddHandler ed.KeyDown, Sub(o, e)
                                   If e.Control AndAlso e.KeyCode = Keys.S Then e.SuppressKeyPress = True : SaveAll()
                                   If e.KeyCode = Keys.F5 Then e.SuppressKeyPress = True : ValidateRules()
                               End Sub
        edPos = New Label() With {.Dock = DockStyle.Bottom, .Height = 20, .ForeColor = Color.DimGray}

        Dim tmpl As New ComboBox() With {.DropDownStyle = ComboBoxStyle.DropDownList, .Width = 210}
        tmpl.Items.Add("Start from a sample…")
        Dim samplesDir = Path.Combine(AppSettings.AppDir, "Samples")
        If Directory.Exists(samplesDir) Then
            For Each f In Directory.GetFiles(samplesDir, "*.json") : tmpl.Items.Add(Path.GetFileName(f)) : Next
        End If
        tmpl.SelectedIndex = 0
        AddHandler tmpl.SelectedIndexChanged, Sub()
                                                  If tmpl.SelectedIndex <= 0 Then Return
                                                  Dim f = Path.Combine(samplesDir, CStr(tmpl.SelectedItem))
                                                  tmpl.SelectedIndex = 0
                                                  If MessageBox.Show(Me, "Replace the current rules with the sample " & Path.GetFileName(f) & "? (The current version is kept in history.)", "Sample", MessageBoxButtons.YesNo) <> DialogResult.Yes Then Return
                                                  Dim g = Json.Obj(Json.Parse(File.ReadAllText(f)))
                                                  g("id") = GameProject.Slug(proj.Name)
                                                  SetEditor(Json.Stringify(g), True)
                                              End Sub
        Dim snipBtn As New Button() With {.Text = "Insert ▾", .AutoSize = True, .Height = 30, .FlatStyle = FlatStyle.System, .Margin = New Padding(3)}
        Dim sm As New ContextMenuStrip()
        For Each kv In Snippets()
            Dim txt = kv.Value
            sm.Items.Add(kv.Key, Nothing, Sub() ed.SelectedText = txt)
        Next
        AddHandler snipBtn.Click, Sub() sm.Show(snipBtn, New Point(0, snipBtn.Height))
        Dim top = Row(tmpl, snipBtn, MkBtn("Check (F5)", AddressOf ValidateRules), MkBtn("Tidy layout", AddressOf FormatRules), MkBtn("Save (Ctrl+S)", Sub() SaveAll()),
                      MkBtn("Undo", Sub() If ed.CanUndo Then ed.Undo()), MkBtn("Earlier versions", Sub() OpenPath(HistoryDir())),
                      MkBtn("Format reference", Sub() OpenPath(Path.Combine(AppSettings.AppDir, "docs", "RULES-FORMAT.md"))))
        Dim edPanel As New Panel() With {.Dock = DockStyle.Fill}
        edPanel.Controls.Add(ed) : edPanel.Controls.Add(edPos) : edPanel.Controls.Add(top)

        ' side panel
        issues = New ListBox() With {.Dock = DockStyle.Fill, .IntegralHeight = False, .HorizontalScrollbar = True}
        AddHandler issues.DoubleClick, Sub() JumpToIssue()
        olModel = New ComboBox() With {.DropDownStyle = ComboBoxStyle.DropDown, .Width = 220}
        olTexts = New CheckedListBox() With {.Dock = DockStyle.Fill, .CheckOnClick = True, .IntegralHeight = False}
        olOut = New TextBox() With {.Dock = DockStyle.Fill, .Multiline = True, .ReadOnly = True, .ScrollBars = ScrollBars.Vertical, .Font = New Font("Consolas", 8.5F)}
        olAuto = New CheckBox() With {.Text = "Fix problems automatically (2 rounds)", .Checked = True, .AutoSize = True}

        Dim side As New TableLayoutPanel() With {.Dock = DockStyle.Right, .Width = 470, .ColumnCount = 1, .RowCount = 8, .Padding = New Padding(6, 0, 0, 0)}
        side.RowStyles.Add(New RowStyle(SizeType.AutoSize))
        side.RowStyles.Add(New RowStyle(SizeType.Percent, 32))
        side.RowStyles.Add(New RowStyle(SizeType.AutoSize))
        side.RowStyles.Add(New RowStyle(SizeType.AutoSize))
        side.RowStyles.Add(New RowStyle(SizeType.Percent, 18))
        side.RowStyles.Add(New RowStyle(SizeType.AutoSize))
        side.RowStyles.Add(New RowStyle(SizeType.AutoSize))
        side.RowStyles.Add(New RowStyle(SizeType.Percent, 50))
        side.Controls.Add(Lbl("Problems (double-click to jump):", True))
        side.Controls.Add(issues)
        side.Controls.Add(Lbl("Draft with the AI", True))
        side.Controls.Add(Row(Lbl("Model"), olModel, MkBtn("↻", AddressOf RefreshModels)))
        side.Controls.Add(olTexts)
        side.Controls.Add(Row(olAuto))
        side.Controls.Add(Row(MkBtn("Draft rules from the rulebook", AddressOf DraftRules), MkBtn("Fix problems", AddressOf FixRules),
                              MkBtn("Change…", AddressOf ChangeRules), MkBtn("Stop", Sub() olCts?.Cancel())))
        side.Controls.Add(olOut)
        tp.Controls.Add(edPanel)
        tp.Controls.Add(side)
        Return tp
    End Function

    Private Function HistoryDir() As String
        Dim d = Path.Combine(proj.Folder, "history")
        Directory.CreateDirectory(d)
        Return d
    End Function

    Private Sub UpdatePos()
        Dim i = ed.SelectionStart
        Dim line = ed.GetLineFromCharIndex(i)
        Dim col = i - ed.GetFirstCharIndexFromLine(line)
        edPos.Text = "Line " & (line + 1) & ", column " & (col + 1) & "   ·   " & ed.TextLength & " characters" & If(edDirty, "   ·   not saved", "")
    End Sub

    Friend Sub LoadRulesEditor()
        If proj Is Nothing Then Return
        Dim t = If(File.Exists(proj.GameFile), File.ReadAllText(proj.GameFile), "{}")
        ' the rules file appeared (e.g. a build made it): the look boxes can now be filled from it
        If File.Exists(proj.GameFile) AndAlso Not themeLoaded Then LoadProjectFields()
        loadingEditor = True
        ed.Text = t.Replace(vbCrLf, vbLf)
        loadingEditor = False
        edDirty = False
        UpdatePos()
    End Sub

    ''' <summary>Puts new rules into the editor (keeps the old text in history) and saves.</summary>
    Friend Sub SetEditor(text As String, save As Boolean)
        KeepHistory()
        ed.SelectAll()
        ed.SelectedText = text.Replace(vbCrLf, vbLf) ' keeps Undo working
        edDirty = True
        If save Then SaveRulesEditor(True)
        ValidateRules()
    End Sub

    Private Sub KeepHistory()
        Try
            If proj IsNot Nothing AndAlso File.Exists(proj.GameFile) Then
                File.Copy(proj.GameFile, Path.Combine(HistoryDir(), "game-" & Date.Now.ToString("yyyyMMdd-HHmmss") & ".json"), True)
            End If
        Catch
        End Try
    End Sub

    ''' <summary>Writes the editor text to game.json. The Project tab's theme settings are merged in when the JSON is valid.</summary>
    Friend Function SaveRulesEditor(verbose As Boolean) As Boolean
        If proj Is Nothing Then Return False
        ' no rules yet and nothing typed: there is nothing to save
        If Not File.Exists(proj.GameFile) AndAlso Not edDirty Then Return True
        Dim text = ed.Text
        Try
            Dim g = Json.Obj(Json.Parse(text))
            If g IsNot Nothing Then
                Dim before = Json.Stringify(Json.GetV(g, "theme"), False)
                ApplyTheme(g)
                If Json.Stringify(Json.GetV(g, "theme"), False) <> before Then
                    text = Json.Stringify(g)
                    loadingEditor = True
                    Dim sel = ed.SelectionStart
                    ed.Text = text : ed.SelectionStart = Math.Min(sel, ed.TextLength)
                    loadingEditor = False
                End If
            End If
        Catch ex As Exception
            If verbose Then Log("Saved, but game.json is not valid JSON yet: " & ex.Message)
        End Try
        If File.Exists(proj.GameFile) AndAlso File.ReadAllText(proj.GameFile).Replace(vbCrLf, vbLf) = text Then edDirty = False : Return True
        ' nothing to save (an empty editor) must not create or empty a rules file
        If text.Trim() = "" Then edDirty = False : Return True
        Directory.CreateDirectory(Path.GetDirectoryName(proj.GameFile))
        File.WriteAllText(proj.GameFile, text, New UTF8Encoding(False))
        edDirty = False
        UpdatePos()
        Return True
    End Function

    ''' <summary>Changes game.json through code (used by the other tabs), then refreshes the editor.</summary>
    Friend Sub UpdateGame(change As Action(Of Dictionary(Of String, Object)))
        Dim g As Dictionary(Of String, Object)
        Try
            g = Json.Obj(Json.Parse(ed.Text))
        Catch ex As Exception
            MessageBox.Show(Me, "The rules (game.json) are not valid JSON right now, so they cannot be changed automatically: " & ex.Message, "Rules")
            Return
        End Try
        change(g)
        SetEditor(Json.Stringify(g), True)
    End Sub

    Private Sub FormatRules()
        Try
            SetEditor(Json.Stringify(Json.Parse(ed.Text)), False)
        Catch ex As Exception
            MessageBox.Show(Me, ex.Message, "Not valid JSON")
        End Try
    End Sub

    Friend Function ValidateRules() As List(Of RulesValidator.Issue)
        Dim L = RulesValidator.Check(ed.Text, If(proj Is Nothing, Nothing, proj.GameDir))
        issues.Items.Clear()
        If L.Count = 0 Then issues.Items.Add("✔ No problems found. Next: Playtest → Automatic test.")
        For Each i In L.OrderByDescending(Function(x) x.IsError) : issues.Items.Add(i) : Next
        Dim n = L.Where(Function(x) x.IsError).Count()
        SetStatus(If(n = 0, "Rules check: no errors (" & L.Count & " warnings)", "Rules check: " & n & " error(s)"))
        Return L
    End Function

    Private Sub JumpToIssue()
        Dim it = TryCast(issues.SelectedItem, RulesValidator.Issue)
        If it Is Nothing Then Return
        Dim m = Regex.Match(it.Text, "line (\d+), column (\d+)")
        If m.Success Then
            Dim ln = Integer.Parse(m.Groups(1).Value) - 1, col = Integer.Parse(m.Groups(2).Value) - 1
            Dim idx = ed.GetFirstCharIndexFromLine(Math.Min(ln, ed.Lines.Length - 1)) + col
            ed.Select(Math.Max(0, idx), 1) : ed.ScrollToCaret() : ed.Focus()
            Return
        End If
        ' find the id or op the message talks about
        Dim q = Regex.Match(it.Where & " " & it.Text, "'([^']+)'")
        If q.Success Then
            Dim i = ed.Text.IndexOf("""" & q.Groups(1).Value & """", StringComparison.Ordinal)
            If i >= 0 Then ed.Select(i, q.Groups(1).Value.Length + 2) : ed.ScrollToCaret() : ed.Focus()
        End If
    End Sub

    Private Sub RefreshRulesSide()
        If proj Is Nothing Then Return
        Dim checkedNow = olTexts.CheckedItems.Cast(Of Object).Select(Function(x) CStr(x)).ToList()
        olTexts.Items.Clear()
        Dim files As New List(Of String)
        If Directory.Exists(proj.ExtractedDir) Then files.AddRange(Directory.GetFiles(proj.ExtractedDir, "*.txt"))
        files.AddRange(proj.Sources().Where(Function(f) {".txt", ".md"}.Contains(Path.GetExtension(f).ToLowerInvariant())))
        For Each f In files
            Dim rel = f.Substring(proj.Folder.TrimEnd(Path.DirectorySeparatorChar).Length + 1)
            olTexts.Items.Add(rel, checkedNow.Count = 0 OrElse checkedNow.Contains(rel))
        Next
        If olTexts.Items.Count = 0 Then olTexts.Items.Add("(no rulebook text yet — Sources → Extract text)", False)
        If olModel.Items.Count = 0 Then RefreshModels()
        ValidateRules()
    End Sub

    Private Sub RefreshModels()
        olModel.Items.Clear()
        olModel.Items.Add(Ai.Describe(S))
        olModel.SelectedIndex = 0
        olModel.Enabled = False
        olOut.Text = "The AI chosen in Settings → AI is used: " & Ai.Describe(S) & "." & vbCrLf &
                     "You can always write or edit the rules by hand, or start from a sample." & vbCrLf
    End Sub

    Private Function RulebookText() As String
        Dim sb As New StringBuilder()
        For Each it In olTexts.CheckedItems
            Dim f = Path.Combine(proj.Folder, CStr(it))
            If File.Exists(f) Then sb.AppendLine("##### " & Path.GetFileName(f)).AppendLine(PdfTools.CleanText(File.ReadAllText(f))).AppendLine()
        Next
        Return sb.ToString()
    End Function

    Private Function CardHints() As String
        If Not Directory.Exists(proj.ImgDir) Then Return ""
        Return String.Join(vbLf, Directory.GetFiles(proj.ImgDir).Select(Function(f) "img/" & Path.GetFileName(f)))
    End Function

    ''' <summary>Sends a request to the AI, streams the answer into the side box and returns the JSON text (or Nothing).</summary>
    Private Async Function AskOllama(user As String, title As String) As Threading.Tasks.Task(Of String)
        Dim eng = Await GetEngine()
        If eng Is Nothing Then Return Nothing
        Dim model = eng.Name
        olCts = New CancellationTokenSource()
        olOut.Clear()
        Dim chars = 0
        Dim pending As New StringBuilder()
        Dim flush = Sub()
                        Dim s1 As String
                        SyncLock pending : s1 = pending.ToString() : pending.Clear() : End SyncLock
                        If s1.Length > 0 Then olOut.AppendText(s1.Replace(vbLf, vbCrLf))
                    End Sub
        Dim tm As New System.Windows.Forms.Timer() With {.Interval = 250}
        AddHandler tm.Tick, Sub()
                                flush()
                                SetStatus(title & " — " & chars & " characters received")
                            End Sub
        tm.Start()
        Log("▶ " & title & " with " & model & " (" & user.Length & " characters sent)")
        Try
            Dim ans = Await eng.AskAsync(RulesPrompt.SystemPrompt(), user, "{}", Nothing,
                                    Sub(tok)
                                        SyncLock pending : pending.Append(tok) : End SyncLock
                                        Interlocked.Add(chars, tok.Length)
                                    End Sub, olCts.Token)
            tm.Stop() : flush()
            Dim js = Ai.ExtractJson(ans)
            Try
                Return Json.Stringify(Json.Parse(js))
            Catch ex As Exception
                Log("The model's answer is not valid JSON (" & ex.Message & "). It was put in the editor so you can fix it.")
                Return js
            End Try
        Catch ex As OperationCanceledException
            Log("Stopped.") : Return Nothing
        Catch ex As Exception
            Log("✖ AI: " & ex.Message) : MessageBox.Show(Me, ex.Message, "AI") : Return Nothing
        Finally
            tm.Stop() : tm.Dispose()
            SetStatus(title & " finished")
        End Try
    End Function

    ''' <summary>Changes the rules in the editor with the AI. Long rules are changed by small edits (the same way as the
    ''' automatic build), so a big game never overflows the AI's memory. Returns the new rules text, or Nothing.</summary>
    Private Async Function EditRulesWithAi(task As String, title As String) As Threading.Tasks.Task(Of String)
        Dim eng = Await GetEngine()
        If eng Is Nothing Then Return Nothing
        olCts = New CancellationTokenSource()
        olOut.Clear()
        Dim pending As New StringBuilder()
        Dim tm As New System.Windows.Forms.Timer() With {.Interval = 250}
        AddHandler tm.Tick, Sub()
                                Dim s1 As String
                                SyncLock pending : s1 = pending.ToString() : pending.Clear() : End SyncLock
                                If s1.Length > 0 Then olOut.AppendText(s1.Replace(vbLf, vbCrLf))
                            End Sub
        tm.Start()
        Log("▶ " & title & " with " & eng.Name)
        SetStatus(title & "…")
        Try
            Dim ab = NewBuilder(eng)
            ab.Token = Sub(tok)
                           SyncLock pending : pending.Append(tok) : End SyncLock
                       End Sub
            Return Await ab.EditRulesAsync(ed.Text, task, olCts.Token)
        Catch ex As OperationCanceledException
            Log("Stopped.") : Return Nothing
        Catch ex As Exception
            Log("✖ AI: " & ex.Message) : MessageBox.Show(Me, ex.Message, "AI") : Return Nothing
        Finally
            tm.Stop() : tm.Dispose()
            SetStatus(title & " finished")
        End Try
    End Function

    Private Async Sub DraftRules()
        Dim rb = RulebookText()
        If rb.Trim() = "" Then MessageBox.Show(Me, "Tick at least one rulebook text (Sources → Extract text first).") : Return
        If ed.TextLength > 400 AndAlso MessageBox.Show(Me, "Replace the current rules with a new draft? (The current version is kept in history.)", "Draft", MessageBoxButtons.YesNo) <> DialogResult.Yes Then Return
        SaveAll(False)
        Dim res = Await AskOllama(RulesPrompt.Draft(proj.Name, rb, CardHints(), proj.Notes, S.OllamaContext), "Drafting the rules")
        If res Is Nothing Then Return
        Try
            Dim g = Json.Obj(Json.Parse(res))
            If g IsNot Nothing Then g("id") = GameProject.Slug(proj.Name) : ApplyTheme(g) : res = Json.Stringify(g)
        Catch
        End Try
        SetEditor(res, True)
        Await AutoFix()
    End Sub

    Private Async Function AutoFix() As Threading.Tasks.Task
        If Not olAuto.Checked Then Return
        For round = 1 To 2
            Dim errs = ValidateRules().Where(Function(i) i.IsError).ToList()
            If errs.Count = 0 Then Log("✔ The draft passes the rules check. Next: Playtest → Automatic test, then play it yourself.") : Return
            Log("Fix round " & round & ": " & errs.Count & " problem(s)")
            Dim res = Await EditRulesWithAi(FixTask(String.Join(vbLf, errs.Take(40))), "Fixing problems (round " & round & ")")
            If res Is Nothing Then Return
            SetEditor(res, True)
        Next
        ValidateRules()
    End Function

    Private Function FixTask(problems As String) As String
        Return "This game definition has problems. Fix them." & If(proj.Notes <> "", vbLf & "Designer notes: " & proj.Notes, "") & vbLf & vbLf & "=== PROBLEMS ===" & vbLf & problems
    End Function

    Private Async Sub FixRules()
        Dim L = ValidateRules()
        Dim problems = String.Join(vbLf, L.Where(Function(i) i.IsError).Take(40))
        If lastReport <> "" Then problems &= vbLf & "Automatic playtest found:" & vbLf & lastReport
        Dim extra = Ask("Fix problems", "Describe anything else that is wrong (optional):", "", True)
        If extra <> "" Then problems &= vbLf & "The designer says: " & extra
        If problems.Trim() = "" Then MessageBox.Show(Me, "No problems found to fix. Describe what is wrong with 'Change…'.") : Return
        SaveAll(False)
        Dim res = Await EditRulesWithAi(FixTask(problems), "Fixing the rules")
        If res IsNot Nothing Then SetEditor(res, True) : Await AutoFix()
    End Sub

    Private Async Sub ChangeRules()
        Dim req = Ask("Change the rules", "What should change? (e.g. 'Add the 2-player variant from page 7', 'The Baron card should…')", "", True)
        If req.Trim() = "" Then Return
        SaveAll(False)
        Dim res = Await EditRulesWithAi("Change this game definition as requested." & vbLf & vbLf & "=== REQUEST ===" & vbLf & req, "Changing the rules")
        If res IsNot Nothing Then SetEditor(res, True) : Await AutoFix()
    End Sub

    Private Shared Function Snippets() As List(Of KeyValuePair(Of String, String))
        Dim L As New List(Of KeyValuePair(Of String, String))
        Dim add = Sub(k As String, v As String) L.Add(New KeyValuePair(Of String, String)(k, v))
        add("Card", "{ ""id"": ""newcard"", ""name"": { ""en"": ""New card"", ""el"": ""Νέα κάρτα"" }, ""count"": 1, ""image"": ""img/newcard.jpg"", ""props"": { ""value"": 1 }," & vbLf &
            "  ""text"": { ""en"": ""What it does"", ""el"": ""Τι κάνει"" }, ""onPlay"": [ ] }")
        add("Zone (shared deck)", "{ ""id"": ""deck"", ""scope"": ""shared"", ""show"": ""count"", ""label"": { ""en"": ""Deck"", ""el"": ""Τράπουλα"" } }")
        add("Zone (player hand)", "{ ""id"": ""hand"", ""scope"": ""player"", ""show"": ""owner"", ""layout"": ""hand"", ""label"": { ""en"": ""Hand"", ""el"": ""Χέρι"" } }")
        add("Draw a card", "{ ""op"": ""move"", ""from"": ""deck"", ""to"": ""hand"" }")
        add("Choose a card from hand", "{ ""op"": ""choose"", ""kind"": ""card"", ""from"": ""hand"", ""as"": ""picked"", ""prompt"": { ""en"": ""Play a card"", ""el"": ""Παίξε μια κάρτα"" } }")
        add("Choose another player", "{ ""op"": ""choose"", ""kind"": ""player"", ""list"": ""others()"", ""as"": ""target"", ""prompt"": { ""en"": ""Choose a player"", ""el"": ""Διάλεξε παίκτη"" } }")
        add("Action menu", "{ ""op"": ""choose"", ""kind"": ""action"", ""as"": ""act"", ""prompt"": { ""en"": ""Your action"", ""el"": ""Η κίνησή σου"" }, ""options"": [" & vbLf &
            "  { ""id"": ""draw"", ""label"": { ""en"": ""Draw"", ""el"": ""Τράβα"" }, ""do"": [ ] }," & vbLf &
            "  { ""id"": ""pass"", ""label"": { ""en"": ""Pass"", ""el"": ""Πάσο"" }, ""do"": [ ] } ] }")
        add("If / else", "{ ""op"": ""if"", ""cond"": ""count('hand') == 0"", ""then"": [ ], ""else"": [ ] }")
        add("For each player", "{ ""op"": ""forEach"", ""list"": ""players()"", ""as"": ""p"", ""do"": [ ] }")
        add("Roll dice", "{ ""op"": ""roll"", ""dice"": 2, ""sides"": 6, ""as"": ""r"" }")
        add("Add points", "{ ""op"": ""add"", ""pvar"": ""score"", ""value"": 1 }")
        add("Log message", "{ ""op"": ""log"", ""text"": { ""en"": ""{p:me} does something"", ""el"": ""{p:me} κάνει κάτι"" } }")
        add("Play the card's effect", "{ ""op"": ""trigger"", ""card"": ""picked"" }")
        add("Win", "{ ""op"": ""win"", ""players"": ""me"" }")
        Return L
    End Function
End Class
