Option Strict On
Option Infer On
Imports System.Drawing
Imports System.IO
Imports System.Windows.Forms

''' <summary>Home screen extras: the list of rulebook differences with "Fix this", the play-test report,
''' "Check the cards" and "Build several games".</summary>
Partial Public Class MainForm
    Private diffKey As String = Nothing

    ' ============================== rulebook differences ==============================
    ''' <summary>Shows autobuild\rule-check.txt as a list with a "Fix this" button on every line.</summary>
    Private Sub ShowDifferences()
        If hDiffPanel Is Nothing Then Return
        Dim lines As New List(Of String)
        If proj IsNot Nothing Then
            Dim f = Path.Combine(proj.Folder, "autobuild", "rule-check.txt")
            If File.Exists(f) Then
                lines = File.ReadAllLines(f).Select(Function(x) x.Trim()).Where(Function(x) x <> "" AndAlso Not x.StartsWith("All rules match")).ToList()
            End If
        End If
        Dim key = If(proj?.Folder, "") & "|" & String.Join("|", lines)
        If key = diffKey Then Return
        diffKey = key
        hDiffPanel.SuspendLayout()
        hDiffPanel.Controls.Clear()
        If lines.Count > 0 Then
            Dim head = Lbl("⚠ These rules may differ from the rulebook (found by the AI — it can be wrong too):")
            head.Font = New Font("Segoe UI", 10, FontStyle.Bold) : head.ForeColor = Color.DarkOrange
            If lines.Count > 1 Then
                Dim all = MkBtn("Fix all " & lines.Count, Sub() FixDifferences(lines))
                hDiffPanel.Controls.Add(Row(head, all))
            Else
                hDiffPanel.Controls.Add(Row(head))
            End If
            Dim book As RulebookPages = Nothing
            Try
                book = New RulebookPages(proj)
            Catch
            End Try
            For Each l In lines.Take(15)
                Dim line = l
                Dim fix = MkBtn("Fix this", Sub() FixDifferences(New List(Of String) From {line}))
                Dim ignore = MkBtn("Not a problem", Sub() IgnoreDifference(line))
                Dim t As New Label() With {.AutoSize = True, .MaximumSize = New Size(700, 0), .Text = "• " & line, .Margin = New Padding(3, 7, 6, 3)}
                Dim pg = book?.Find(RulebookPages.BookPart(line))
                If pg IsNot Nothing Then
                    Dim bk = book
                    hDiffPanel.Controls.Add(ItemRow(t, MkBtn("📖 Page", Sub() bk.Show(Me, pg, RulebookPages.BookPart(line))), fix, ignore))
                Else
                    hDiffPanel.Controls.Add(ItemRow(t, fix, ignore))
                End If
            Next
        End If
        hDiffPanel.ResumeLayout()
        hDiffRow.Visible = lines.Count > 0
        ' the list changes size: the row around it follows (otherwise the last items can be cut off)
        hDiffRow.Height = hDiffPanel.PreferredSize.Height + hDiffPanel.Margin.Vertical + hDiffRow.Padding.Vertical
        hDiffRow.Parent?.PerformLayout()
    End Sub

    ''' <summary>One line of a list: the text on the left (it wraps), its buttons always next to it on the right.</summary>
    Friend Shared Function ItemRow(text As Label, ParamArray buttons() As Control) As TableLayoutPanel
        Dim t As New TableLayoutPanel() With {.AutoSize = True, .AutoSizeMode = AutoSizeMode.GrowAndShrink, .ColumnCount = 2, .RowCount = 1, .Margin = New Padding(0, 2, 0, 2)}
        t.ColumnStyles.Add(New ColumnStyle(SizeType.Absolute, 712))
        t.ColumnStyles.Add(New ColumnStyle(SizeType.AutoSize))
        Dim btns As New FlowLayoutPanel() With {.AutoSize = True, .AutoSizeMode = AutoSizeMode.GrowAndShrink, .WrapContents = False, .Margin = New Padding(0)}
        For Each b In buttons : btns.Controls.Add(b) : Next
        t.Controls.Add(text, 0, 0)
        t.Controls.Add(btns, 1, 0)
        Return t
    End Function

    ''' <summary>"This rule is wrong" from a game played on this PC: it joins the list on the Home screen (Fix this / Not a problem).</summary>
    Private Sub OnRuleBug(js As String)
        Try
            Dim r = Json.Obj(Json.Parse(js))
            Dim what = Json.Str(r, "what").Replace(vbCr, " ").Replace(vbLf, " ").Trim()
            If what = "" OrElse proj Is Nothing Then Return
            Dim moves = If(Json.Arr(Json.GetV(r, "log")), New List(Of Object)).Select(Function(x) Convert.ToString(x).Replace(vbLf, " ")).ToList()
            Dim line = "From play: " & what & If(moves.Count > 0, " (last moves: " & String.Join(" | ", moves.Skip(Math.Max(0, moves.Count - 4))) & ")", "")
            If line.Length > 400 Then line = line.Substring(0, 400) & "…"
            Dim dir = Path.Combine(proj.Folder, "autobuild", "play-reports")
            Directory.CreateDirectory(dir)
            File.WriteAllText(Path.Combine(dir, Date.Now.ToString("yyyyMMdd-HHmmss") & ".json"), js)
            Dim f = Path.Combine(proj.Folder, "autobuild", "rule-check.txt")
            Dim old = If(File.Exists(f), File.ReadAllLines(f).Where(Function(x) x.Trim() <> "" AndAlso Not x.StartsWith("All rules match")).ToList(), New List(Of String))
            old.Insert(0, line)
            File.WriteAllText(f, String.Join(vbLf, old) & vbLf)
            BeginInvoke(New Action(Sub()
                                       Log("⚑ A rule problem was reported from play: " & what & " — it is on the Home screen (Fix this).")
                                       Taskbar.Notify(Me, "A rule problem from play", what, False)
                                       diffKey = Nothing
                                       ShowDifferences()
                                   End Sub))
        Catch ex As Exception
            Log("(a rule problem from play could not be read: " & ex.Message & ")")
        End Try
    End Sub

    ''' <summary>Help → Benchmark the AI: builds 8 known games with this PC's AI and scores every step (Benchmark).</summary>
    Private Async Sub RunBenchmark()
        If hBusy IsNot Nothing Then MessageBox.Show(Me, "Wait until the Studio is not busy.", "Benchmark") : Return
        If Benchmark.GameIds().Count = 0 Then MessageBox.Show(Me, "The benchmark games are missing (Samples\bench).", "Benchmark") : Return
        If MessageBox.Show(Me, "The AI builds " & Benchmark.GameIds().Count & " known games from their rulebooks and every step is checked against the right answers " &
                           "(the kind of game, players, card numbers, test games, rule tests)." & vbLf & vbLf &
                           "With a big model on a PC this takes hours — start it in the evening. Your own games are not touched. Start now?", "Benchmark the AI",
                           MessageBoxButtons.YesNo, MessageBoxIcon.Question) <> DialogResult.Yes Then Return
        If proj IsNot Nothing Then SaveAll(False)
        Dim eng = Await GetEngine()
        If eng Is Nothing Then Return
        Dim rulesEng As AiEngine = Nothing
        If S.RulesAi = "online" AndAlso S.AiMode <> "online" AndAlso S.OnlineKey <> "" Then
            Try
                rulesEng = New OnlineEngine(S)
            Catch
            End Try
        End If
        BeginBusy("Benchmark of the AI…")
        Try
            Dim report = Await Benchmark.RunAsync(S, eng, rulesEng, Nothing, AddressOf Log, hBusy.Token)
            Log("📈 Benchmark done: " & report)
            Taskbar.Notify(Me, "Benchmark done", File.ReadAllLines(report).Skip(2).FirstOrDefault(), True)
            Try : Process.Start(New ProcessStartInfo(report) With {.UseShellExecute = True}) : Catch : End Try
        Catch ex As OperationCanceledException
            Log("The benchmark was stopped.")
        Catch ex As Exception
            Log("✖ Benchmark: " & ex.Message)
        Finally
            EndBusy()
        End Try
    End Sub

    Private Async Sub FixDifferences(lines As List(Of String))
        Dim fromPlay = lines.Any(Function(x) x.StartsWith("From play:"))
        Await DoChange("Make the game follow the rulebook exactly. These rules differ from the rulebook:" & vbLf &
                       String.Join(vbLf, lines.Select(Function(x) "- " & x)) &
                       If(fromPlay, vbLf & "(Lines starting with ""From play:"" were written by the designer while playing the game: that is how the game must work.)", ""), True)
        diffKey = Nothing
        ShowDifferences()
    End Sub

    ''' <summary>The AI found a difference that is not real: take it off the list.</summary>
    Private Sub IgnoreDifference(line As String)
        Dim f = Path.Combine(proj.Folder, "autobuild", "rule-check.txt")
        If Not File.Exists(f) Then Return
        Dim left = File.ReadAllLines(f).Where(Function(x) x.Trim() <> line).ToList()
        File.WriteAllText(f, If(left.All(Function(x) x.Trim() = ""), "All rules match the rulebook (the rest marked as not a problem)." & vbLf, String.Join(vbLf, left) & vbLf))
        ShowDifferences()
    End Sub

    ' ============================== play-test report ==============================
    Private Sub HomeReport()
        If proj Is Nothing Then Return
        Dim f = Path.Combine(proj.Folder, "autobuild", "playtest-report.txt")
        If Not File.Exists(f) Then MessageBox.Show(Me, "There is no report yet: it is made when the computer players test the game.", "Play-test report") : Return
        Using dlg As New Form() With {.Text = "Play-test report — " & proj.Name, .Size = New Size(900, 640), .StartPosition = FormStartPosition.CenterParent}
            Dim tb As New TextBox() With {.Multiline = True, .ReadOnly = True, .ScrollBars = ScrollBars.Both, .WordWrap = False, .Dock = DockStyle.Fill,
                                          .Font = New Font("Consolas", 10), .Text = File.ReadAllText(f).Replace(vbCrLf, vbLf).Replace(vbLf, vbCrLf), .BackColor = Color.White}
            Dim bottom As New FlowLayoutPanel() With {.Dock = DockStyle.Bottom, .Height = 46, .FlowDirection = FlowDirection.RightToLeft, .Padding = New Padding(6)}
            Dim close As New Button() With {.Text = "Close", .Size = New Size(100, 32), .DialogResult = DialogResult.Cancel}
            Dim ask As New Button() With {.Text = "Tell the AI about it…", .Size = New Size(170, 32)}
            AddHandler ask.Click, Sub()
                                      hWish.Text = "The computer test games show: "
                                      dlg.Close()
                                      hWish.Focus() : hWish.SelectionStart = hWish.TextLength
                                  End Sub
            bottom.Controls.Add(close) : bottom.Controls.Add(ask)
            dlg.CancelButton = close
            dlg.Controls.Add(tb) : dlg.Controls.Add(bottom)
            tb.SelectionStart = 0
            dlg.ShowDialog(Me)
        End Using
    End Sub

    ' ============================== check the cards ==============================
    Private Sub HomeCards()
        If proj Is Nothing OrElse Not File.Exists(proj.GameFile) Then Return
        SaveAll(False)
        Using dlg As New CardReview(proj)
            If dlg.ShowDialog(Me) <> DialogResult.OK Then Return
            If dlg.Saved IsNot Nothing Then
                Dim ab As New AutoBuilder(S, proj) With {.Log = AddressOf Log}
                ab.RulesReady = AddressOf ApplyAiRules
                Try
                    ab.ApplyDesign(dlg.Saved)
                    LoadMaker()
                    Log("🃏 Cards corrected by hand.")
                    hResult.Text = "✔ Cards saved. Press 'Continue where it stopped' so the computer players test the game again."
                    hResult.ForeColor = Color.SeaGreen
                Catch ex As Exception
                    hResult.Text = "✖ " & ex.Message : hResult.ForeColor = Color.Firebrick
                End Try
                RefreshHome()
            ElseIf Not String.IsNullOrEmpty(dlg.AskText) Then
                hWish.Text = dlg.AskText
                hWish.Focus() : hWish.SelectionStart = hWish.TextLength
            End If
        End Using
    End Sub

    ' ============================== build several games ==============================
    Private Async Sub HomeQueue()
        If hBusy IsNot Nothing Then Return
        Dim games = AllGames().ToList()
        If games.Count = 0 Then MessageBox.Show(Me, "There are no games yet.", "Build several games") : Return
        Dim chosen As New List(Of String)
        Dim again As Boolean
        Using dlg As New Form() With {.Text = "Build several games", .Size = New Size(620, 520), .StartPosition = FormStartPosition.CenterParent, .FormBorderStyle = FormBorderStyle.FixedDialog,
                                      .MaximizeBox = False, .MinimizeBox = False}
            Dim info As New Label() With {.Dock = DockStyle.Top, .Height = 58, .Padding = New Padding(8),
                                          .Text = "Tick the games to build one after another (for example overnight). Each game goes on where it stopped; games that are already finished are skipped unless you tick 'Build finished games again'."}
            Dim list As New CheckedListBox() With {.Dock = DockStyle.Fill, .CheckOnClick = True, .IntegralHeight = False}
            For Each g In games
                list.Items.Add(g.Name & "   —   " & QueueState(g.Folder), QueueState(g.Folder) <> "finished" AndAlso QueueState(g.Folder) <> "no rulebook")
            Next
            Dim againBox As New CheckBox() With {.Text = "Build finished games again (from the start)", .AutoSize = True}
            Dim ok As New Button() With {.Text = "Build", .Size = New Size(110, 32), .DialogResult = DialogResult.OK}
            Dim cancel As New Button() With {.Text = "Cancel", .Size = New Size(100, 32), .DialogResult = DialogResult.Cancel}
            Dim bottom As New FlowLayoutPanel() With {.Dock = DockStyle.Bottom, .Height = 46, .FlowDirection = FlowDirection.RightToLeft, .Padding = New Padding(6)}
            bottom.Controls.Add(cancel) : bottom.Controls.Add(ok) : bottom.Controls.Add(againBox)
            dlg.AcceptButton = ok : dlg.CancelButton = cancel
            dlg.Controls.Add(list) : dlg.Controls.Add(bottom) : dlg.Controls.Add(info)
            If dlg.ShowDialog(Me) <> DialogResult.OK Then Return
            For Each i As Integer In list.CheckedIndices : chosen.Add(games(i).Folder) : Next
            again = againBox.Checked
        End Using
        If chosen.Count = 0 Then Return
        SaveAll(False)
        Dim eng = Await GetEngine()
        If eng Is Nothing Then SetStatus("Ready") : Return
        BeginBusy("Building " & chosen.Count & " games…")
        Dim results As New List(Of String)
        Dim stopped = False
        Try
            For k = 0 To chosen.Count - 1
                Dim folder = chosen(k)
                OpenProject(folder)
                If proj Is Nothing Then results.Add(Path.GetFileName(folder) & ": could not be opened") : Continue For
                Dim nm = proj.Name
                SetStatus("Building " & nm & " (" & (k + 1) & " of " & chosen.Count & ")…")
                Log("━━━━ Game " & (k + 1) & " of " & chosen.Count & ": " & nm)
                Dim st = QueueState(folder)
                If st = "no rulebook" Then results.Add(nm & ": skipped (no rulebook)") : Continue For
                If st = "finished" AndAlso Not again Then results.Add(nm & ": already finished") : Continue For
                Dim fresh = st = "not started" OrElse (st = "finished" AndAlso again)
                hProgFrac = 0 : hProgWhat = "starting…" : hProgStart = Date.Now
                Try
                    results.Add(nm & ": " & Await RunBuild(eng, Not fresh, True))
                Catch ex As OperationCanceledException
                    results.Add(nm & ": stopped") : stopped = True : Exit For
                Catch ex As Exception
                    ErrorLog.Problem("queue " & nm, ex)
                    results.Add(nm & ": ✖ " & ex.Message)
                End Try
                RefreshHome()
            Next
        Finally
            Dim summary = String.Join(vbLf, results)
            Log("━━━━ Build several games — results:" & vbLf & summary)
            hResult.Text = "Results:" & vbCrLf & summary.Replace(vbLf, vbCrLf)
            hResult.ForeColor = If(results.Any(Function(r) r.Contains("✖")), Color.DarkOrange, Color.SeaGreen)
            SetStatus(If(stopped, "Stopped", "Finished"))
            EndBusy()
            Taskbar.Notify(Me, If(stopped, "Building stopped", "All games built"), summary, Not results.Any(Function(r) r.Contains("✖")))
        End Try
    End Sub

    ''' <summary>"no rulebook", "not started", "stopped at …" or "finished" (rules tested; the app made if the tools are installed).</summary>
    Private Function QueueState(folder As String) As String
        Try
            Dim p = GameProject.Load(folder)
            If p.Sources().Count = 0 Then Return "no rulebook"
            Dim fm = New AutoBuilder(S, p).FirstMissingStage()
            If fm = 0 Then Return "not started"
            Dim appMade = Directory.Exists(p.OutDir) AndAlso Directory.GetFiles(p.OutDir, "*.apk").Length > 0
            If fm >= 5 AndAlso (appMade OrElse Not ToolsReady()) Then Return "finished"
            Return "stopped at: " & AutoBuilder.StageNames(Math.Min(fm, 5)).ToLowerInvariant()
        Catch
            Return "not started"
        End Try
    End Function

    ' ============================== unclear rules ==============================
    ''' <summary>Shows the AI's questions about unclear rules (called from the build, on any thread).
    ''' Returns the answers, or Nothing when the person lets the AI decide.</summary>
    Private Function AskUnclear(qs As List(Of AutoBuilder.UnclearRule)) As Threading.Tasks.Task(Of List(Of String))
        Dim tcs As New Threading.Tasks.TaskCompletionSource(Of List(Of String))()
        BeginInvoke(New Action(Sub()
                                   Try
                                       tcs.SetResult(ShowUnclearDialog(qs))
                                   Catch ex As Exception
                                       tcs.SetResult(Nothing)
                                   End Try
                               End Sub))
        Return tcs.Task
    End Function

    Private Function ShowUnclearDialog(qs As List(Of AutoBuilder.UnclearRule)) As List(Of String)
        Taskbar.Notify(Me, "A question about the rules", "The rulebook leaves " & qs.Count & " rule(s) unclear. The build waits for your answer.", True)
        Using dlg As New Form() With {.Text = "The rulebook is unclear here", .Size = New Size(760, Math.Min(760, 210 + qs.Count * 92)), .StartPosition = FormStartPosition.CenterParent,
                                      .FormBorderStyle = FormBorderStyle.FixedDialog, .MaximizeBox = False, .MinimizeBox = False}
            Dim panel As New FlowLayoutPanel() With {.Dock = DockStyle.Fill, .FlowDirection = FlowDirection.TopDown, .WrapContents = False, .AutoScroll = True, .Padding = New Padding(10)}
            panel.Controls.Add(New Label() With {.AutoSize = True, .MaximumSize = New Size(700, 0), .Font = New Font("Segoe UI", 10),
                .Text = "The AI found rules the rulebook does not make clear. Choose what the game should do (the AI's guess is already chosen), or type your own answer."})
            Dim boxes As New List(Of ComboBox)
            Dim book As RulebookPages = Nothing
            Try
                If proj IsNot Nothing Then book = New RulebookPages(proj)
            Catch
            End Try
            For Each q In qs
                Dim ql As New Label() With {.AutoSize = True, .MaximumSize = New Size(600, 0), .Font = New Font("Segoe UI", 10, FontStyle.Bold), .Margin = New Padding(3, 12, 3, 2), .Text = q.Question}
                Dim hint = q.Question & " " & String.Join(" ", q.Options)
                Dim pg = book?.Find(hint)
                If pg IsNot Nothing Then
                    Dim bk = book
                    Dim pb As New Button() With {.Text = "📖 Page", .AutoSize = True, .Margin = New Padding(8, 8, 3, 2)}
                    AddHandler pb.Click, Sub() bk.Show(dlg, pg, q.Question)
                    panel.Controls.Add(Row(ql, pb))
                Else
                    panel.Controls.Add(ql)
                End If
                Dim cb As New ComboBox() With {.Width = 680, .DropDownStyle = ComboBoxStyle.DropDown, .Font = New Font("Segoe UI", 10)}
                For Each o In q.Options : cb.Items.Add(If(o = q.Guess, o & "   (the AI's guess)", o)) : Next
                cb.SelectedIndex = Math.Max(0, q.Options.IndexOf(q.Guess))
                boxes.Add(cb) : panel.Controls.Add(cb)
            Next
            Dim always As New CheckBox() With {.Text = "From now on let the AI decide (don't ask)", .AutoSize = True, .Margin = New Padding(3, 14, 3, 3)}
            panel.Controls.Add(always)
            Dim ok As New Button() With {.Text = "Use these answers", .Size = New Size(160, 34), .DialogResult = DialogResult.OK}
            Dim guess As New Button() With {.Text = "Let the AI decide", .Size = New Size(150, 34), .DialogResult = DialogResult.Ignore}
            Dim bottom As New FlowLayoutPanel() With {.Dock = DockStyle.Bottom, .Height = 48, .FlowDirection = FlowDirection.RightToLeft, .Padding = New Padding(6)}
            bottom.Controls.Add(ok) : bottom.Controls.Add(guess)
            dlg.AcceptButton = ok
            dlg.Controls.Add(panel) : dlg.Controls.Add(bottom)
            Dim r = dlg.ShowDialog(Me)
            If always.Checked Then
                S.AskWhenUnclear = False : S.Save()
                If hAskUnclear IsNot Nothing Then hAskUnclear.Checked = False
            End If
            If r <> DialogResult.OK Then Return Nothing
            Return boxes.Select(Function(b) b.Text.Replace("   (the AI's guess)", "").Trim()).ToList()
        End Using
    End Function

    ''' <summary>A rule keeps failing in the tests: shows the problem, what the AI found and its proposed fix, and asks what to do.</summary>
    Private Function AskAboutRule(q As AutoBuilder.RuleQuestion) As Threading.Tasks.Task(Of String)
        Dim tcs As New Threading.Tasks.TaskCompletionSource(Of String)()
        BeginInvoke(New Action(Sub()
                                   Try
                                       tcs.SetResult(ShowRuleDialog(q))
                                   Catch ex As Exception
                                       tcs.SetResult(Nothing)
                                   End Try
                               End Sub))
        Return tcs.Task
    End Function

    Friend Function ShowRuleDialog(q As AutoBuilder.RuleQuestion) As String
        Taskbar.Notify(Me, "A rule keeps failing", "The computer test games keep finding the same problem. The build waits for your answer.", True)
        Using dlg As New Form() With {.Text = "A rule keeps failing in the test games", .Size = New Size(800, 390), .StartPosition = FormStartPosition.CenterParent,
                                      .FormBorderStyle = FormBorderStyle.FixedDialog, .MaximizeBox = False, .MinimizeBox = False}
            Dim panel As New FlowLayoutPanel() With {.Dock = DockStyle.Fill, .FlowDirection = FlowDirection.TopDown, .WrapContents = False, .AutoScroll = True, .Padding = New Padding(10)}
            panel.Controls.Add(New Label() With {.AutoSize = True, .MaximumSize = New Size(740, 0), .Font = New Font("Segoe UI", 10),
                .Text = "The AI fixed this twice but the test games still find it. You know the game: tell it what the rule should do, or that the check is wrong."})
            Dim pl As New Label() With {.AutoSize = True, .MaximumSize = New Size(640, 0), .Font = New Font("Segoe UI", 10, FontStyle.Bold), .Margin = New Padding(3, 12, 3, 2), .Text = q.Problem}
            Dim book As RulebookPages = Nothing
            Try
                If proj IsNot Nothing Then book = New RulebookPages(proj)
            Catch
            End Try
            Dim pg = book?.Find(q.Problem & " " & q.Explanation)
            If pg IsNot Nothing Then
                Dim bk = book
                Dim pb As New Button() With {.Text = "📖 Page", .AutoSize = True, .Margin = New Padding(8, 8, 3, 2)}
                AddHandler pb.Click, Sub() bk.Show(dlg, pg, q.Problem)
                panel.Controls.Add(Row(pl, pb))
            Else
                panel.Controls.Add(pl)
            End If
            If q.Explanation <> "" Then
                panel.Controls.Add(New Label() With {.AutoSize = True, .MaximumSize = New Size(740, 0), .Font = New Font("Segoe UI", 9.5F), .ForeColor = Color.DimGray, .Margin = New Padding(3, 8, 3, 2),
                                   .Text = "What the AI found out: " & q.Explanation})
            End If
            panel.Controls.Add(New Label() With {.AutoSize = True, .Font = New Font("Segoe UI", 10), .Margin = New Padding(3, 14, 3, 2), .Text = "What should happen? (choose, or type what the rule really says)"})
            Dim cb As New ComboBox() With {.Width = 740, .DropDownStyle = ComboBoxStyle.DropDown, .Font = New Font("Segoe UI", 10)}
            For Each o In q.Options : cb.Items.Add(o) : Next
            cb.SelectedIndex = Math.Max(0, q.Options.IndexOf(q.Guess))
            panel.Controls.Add(cb)
            Dim always As New CheckBox() With {.Text = "From now on let the AI decide (don't ask)", .AutoSize = True, .Margin = New Padding(3, 14, 3, 3)}
            panel.Controls.Add(always)
            Dim ok As New Button() With {.Text = "Use this answer", .Size = New Size(160, 34), .DialogResult = DialogResult.OK}
            Dim guess As New Button() With {.Text = "Let the AI decide", .Size = New Size(150, 34), .DialogResult = DialogResult.Ignore}
            Dim bottom As New FlowLayoutPanel() With {.Dock = DockStyle.Bottom, .Height = 48, .FlowDirection = FlowDirection.RightToLeft, .Padding = New Padding(6)}
            bottom.Controls.Add(ok) : bottom.Controls.Add(guess)
            dlg.AcceptButton = ok
            dlg.Controls.Add(panel) : dlg.Controls.Add(bottom)
            Dim r = dlg.ShowDialog(Me)
            If always.Checked Then
                S.AskWhenUnclear = False : S.Save()
                If hAskUnclear IsNot Nothing Then hAskUnclear.Checked = False
            End If
            If r = DialogResult.Ignore Then Return ""
            If r <> DialogResult.OK Then Return Nothing
            Return cb.Text.Trim()
        End Using
    End Function

    ''' <summary>The game sheet: the designer checks the components, their numbers and the main rules once.</summary>
    Private Function AskGameSheet(sh As AutoBuilder.GameSheet) As Threading.Tasks.Task(Of AutoBuilder.GameSheet)
        Dim tcs As New Threading.Tasks.TaskCompletionSource(Of AutoBuilder.GameSheet)()
        BeginInvoke(New Action(Sub()
                                   Try
                                       tcs.SetResult(ShowSheetDialog(sh))
                                   Catch ex As Exception
                                       tcs.SetResult(Nothing)
                                   End Try
                               End Sub))
        Return tcs.Task
    End Function

    Friend Function ShowSheetDialog(sh As AutoBuilder.GameSheet) As AutoBuilder.GameSheet
        Taskbar.Notify(Me, "Check the game sheet", "The AI filled in the game's components and numbers. The build waits for you to check them.", True)
        Using dlg As New Form() With {.Text = "Game sheet — check the numbers (everything is made from this)", .Size = New Size(980, 760), .StartPosition = FormStartPosition.CenterParent,
                                      .MinimizeBox = False, .MinimumSize = New Size(760, 560)}
            Dim top As New Label() With {.Dock = DockStyle.Top, .Height = 46, .Padding = New Padding(10, 8, 10, 0), .Font = New Font("Segoe UI", 10),
                .Text = "The AI read this from the rulebook. Fix anything wrong — above all the copies of every card for each number of players " &
                        "(a number like 5, or per player count like 2-4: 5; 5-8: 8). The rules, the rulebook check and the tests all follow this sheet."}
            Dim plMin As New NumericUpDown() With {.Minimum = 1, .Maximum = 12, .Value = Math.Max(1, Math.Min(12, sh.MinPlayers)), .Width = 50}
            Dim plMax As New NumericUpDown() With {.Minimum = 1, .Maximum = 12, .Value = Math.Max(1, Math.Min(12, sh.MaxPlayers)), .Width = 50}
            Dim plRow As New FlowLayoutPanel() With {.Dock = DockStyle.Top, .Height = 34, .Padding = New Padding(8, 4, 0, 0)}
            plRow.Controls.Add(New Label() With {.Text = "Players:", .AutoSize = True, .Margin = New Padding(3, 6, 3, 0)})
            plRow.Controls.Add(plMin)
            plRow.Controls.Add(New Label() With {.Text = "to", .AutoSize = True, .Margin = New Padding(3, 6, 3, 0)})
            plRow.Controls.Add(plMax)
            Dim totals As New Label() With {.AutoSize = True, .Margin = New Padding(24, 6, 3, 0), .ForeColor = Color.DimGray}
            plRow.Controls.Add(totals)
            If sh.Warning <> "" Then
                top.Height = 92 : top.Text &= vbLf & "⚠ " & sh.Warning : top.ForeColor = Color.DarkRed
            End If
            Dim grid As New DataGridView() With {.Dock = DockStyle.Fill, .AllowUserToAddRows = True, .AllowUserToDeleteRows = True, .RowHeadersWidth = 24,
                                                 .AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill, .BackgroundColor = Color.White}
            grid.Columns.Add("name", "Component") : grid.Columns.Add("kind", "Kind") : grid.Columns.Add("copies", "Copies") : grid.Columns.Add("note", "Note")
            grid.Columns(0).FillWeight = 28 : grid.Columns(1).FillWeight = 10 : grid.Columns(2).FillWeight = 22 : grid.Columns(3).FillWeight = 40
            For Each it In sh.Items : grid.Rows.Add(it.Name, it.Kind, it.Copies, it.Note) : Next
            ' how many cards are in play for each number of players, kept up to date while the copies are changed
            Dim showTotals = Sub()
                                 Dim t As New AutoBuilder.GameSheet With {.MinPlayers = CInt(Math.Min(plMin.Value, plMax.Value)), .MaxPlayers = CInt(Math.Max(plMin.Value, plMax.Value))}
                                 For Each row As DataGridViewRow In grid.Rows
                                     If row.IsNewRow Then Continue For
                                     t.Items.Add(New AutoBuilder.SheetItem With {.Name = Convert.ToString(row.Cells(0).Value), .Kind = Convert.ToString(row.Cells(1).Value).Trim().ToLowerInvariant(), .Copies = Convert.ToString(row.Cells(2).Value).Trim()})
                                 Next
                                 Dim ct = t.CardTotals()
                                 totals.Text = If(ct = "", "", "Cards in play — " & ct)
                             End Sub
            showTotals()
            AddHandler grid.CellEndEdit, Sub(o, e) showTotals()
            AddHandler grid.RowsRemoved, Sub(o, e) showTotals()
            AddHandler plMin.ValueChanged, Sub(o, e) showTotals()
            AddHandler plMax.ValueChanged, Sub(o, e) showTotals()
            Dim mk = Function(title As String, txt As String) As TextBox
                         Return New TextBox() With {.Multiline = True, .ScrollBars = ScrollBars.Vertical, .Text = txt, .Dock = DockStyle.Fill, .Font = New Font("Segoe UI", 9.5F)}
                     End Function
            Dim tSetup = mk("Set-up", sh.Setup), tTurn = mk("A turn", sh.Turn), tRound = mk("End of a round", sh.RoundEnd), tEnd = mk("End of the game", sh.GameEnd)
            Dim texts As New TableLayoutPanel() With {.Dock = DockStyle.Bottom, .Height = 250, .ColumnCount = 2, .RowCount = 4, .Padding = New Padding(6)}
            texts.ColumnStyles.Add(New ColumnStyle(SizeType.Absolute, 120)) : texts.ColumnStyles.Add(New ColumnStyle(SizeType.Percent, 100))
            Dim r = 0
            For Each pair In {Tuple.Create("Set-up", tSetup), Tuple.Create("A turn", tTurn), Tuple.Create("End of a round", tRound), Tuple.Create("End of the game", tEnd)}
                texts.RowStyles.Add(New RowStyle(SizeType.Percent, 25))
                texts.Controls.Add(New Label() With {.Text = pair.Item1, .AutoSize = True, .Margin = New Padding(3, 6, 3, 0)}, 0, r)
                texts.Controls.Add(pair.Item2, 1, r)
                r += 1
            Next
            Dim ok As New Button() With {.Text = "Looks right — use it", .Size = New Size(180, 34), .DialogResult = DialogResult.OK}
            Dim skip As New Button() With {.Text = "Let the AI decide", .Size = New Size(150, 34), .DialogResult = DialogResult.Ignore}
            Dim bottom As New FlowLayoutPanel() With {.Dock = DockStyle.Bottom, .Height = 48, .FlowDirection = FlowDirection.RightToLeft, .Padding = New Padding(6)}
            bottom.Controls.Add(ok) : bottom.Controls.Add(skip)
            ' docking: the last added control takes its edge first
            dlg.Controls.Add(grid) : dlg.Controls.Add(texts) : dlg.Controls.Add(bottom) : dlg.Controls.Add(plRow) : dlg.Controls.Add(top)
            If dlg.ShowDialog(Me) <> DialogResult.OK Then Return Nothing
            Dim res As New AutoBuilder.GameSheet With {.MinPlayers = CInt(Math.Min(plMin.Value, plMax.Value)), .MaxPlayers = CInt(Math.Max(plMin.Value, plMax.Value)),
                                                       .Setup = tSetup.Text.Trim(), .Turn = tTurn.Text.Trim(), .RoundEnd = tRound.Text.Trim(), .GameEnd = tEnd.Text.Trim()}
            For Each row As DataGridViewRow In grid.Rows
                If row.IsNewRow Then Continue For
                Dim nm = Convert.ToString(row.Cells(0).Value).Trim()
                If nm = "" Then Continue For
                res.Items.Add(New AutoBuilder.SheetItem With {.Name = nm, .Kind = If(Convert.ToString(row.Cells(1).Value).Trim() = "", "other", Convert.ToString(row.Cells(1).Value).Trim().ToLowerInvariant()),
                              .Copies = Convert.ToString(row.Cells(2).Value).Trim(), .Note = Convert.ToString(row.Cells(3).Value).Trim()})
            Next
            Return res
        End Using
    End Function

    ' ============================== rules review (1.20) ==============================
    ''' <summary>Every numbered rule of the rulebook next to what the game does, with its check and tests. The designer
    ''' ticks what is right or writes a correction; "Fix" sends the corrected and the failing rules to the AI.</summary>
    Friend Sub HomeRulesReview()
        If proj Is Nothing Then Return
        Dim ab As New AutoBuilder(S, proj)
        Dim cov = ab.Coverage()
        If cov.Count = 0 Then
            MessageBox.Show(Me, "This game has no numbered rule list yet: it is made when the game is built (step 2 of Build my game).", "Rules review") : Return
        End If
        Using dlg As New Form() With {.Text = "Rules review — " & proj.Name, .Size = New Size(1300, 800), .StartPosition = FormStartPosition.CenterParent,
                                      .MinimizeBox = False, .MinimumSize = New Size(900, 500)}
            Dim top As New Label() With {.Dock = DockStyle.Top, .Height = 58, .Padding = New Padding(10, 8, 10, 0), .Font = New Font("Segoe UI", 10)}
            Dim showSummary = Sub() top.Text = ab.CoverageSummary() & vbLf & "Tick ""Right"" when the game does a rule as the rulebook says, or write the correct rule in ""Your correction"". " &
                                                "Then press Fix: the AI changes only those rules (and the ✖ ones)."
            showSummary()
            Dim filter As New ComboBox() With {.DropDownStyle = ComboBoxStyle.DropDownList, .Width = 260}
            filter.Items.AddRange({"All rules", "Only ✖ problems", "Only ⚠ not tested", "Only special cases"})
            filter.SelectedIndex = 0
            Dim bar As New FlowLayoutPanel() With {.Dock = DockStyle.Top, .Height = 36, .Padding = New Padding(8, 4, 0, 0)}
            bar.Controls.Add(New Label() With {.Text = "Show:", .AutoSize = True, .Margin = New Padding(3, 6, 3, 0)})
            bar.Controls.Add(filter)
            Dim grid As New DataGridView() With {.Dock = DockStyle.Fill, .AllowUserToAddRows = False, .AllowUserToDeleteRows = False, .RowHeadersVisible = False,
                                                 .AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill, .AutoSizeRowsMode = DataGridViewAutoSizeRowsMode.AllCells,
                                                 .BackgroundColor = Color.White, .SelectionMode = DataGridViewSelectionMode.CellSelect}
            grid.DefaultCellStyle.WrapMode = DataGridViewTriState.True
            grid.Columns.Add("id", "#") : grid.Columns.Add("page", "Page") : grid.Columns.Add("book", "The rulebook says")
            grid.Columns.Add("game", "The game does") : grid.Columns.Add("status", "Check and tests")
            grid.Columns.Add(New DataGridViewCheckBoxColumn() With {.Name = "ok", .HeaderText = "Right"})
            grid.Columns.Add("fix", "Your correction")
            Dim widths = {5, 5, 30, 26, 18, 6, 22}
            For i = 0 To widths.Length - 1 : grid.Columns(i).FillWeight = widths(i) : Next
            For i = 0 To 4 : grid.Columns(i).ReadOnly = True : Next
            Dim statusText = Function(c As AutoBuilder.RuleCoverage) As String
                                 Select Case c.Status
                                     Case "ok" : Return "✔ " & If(c.Rule.Approved AndAlso c.Tests.Count = 0, "right (you said so)", "done and tested (" & c.Tests.Count & " test" & If(c.Tests.Count = 1, "", "s") & ")")
                                     Case "untested" : Return "⚠ not tested" & If(c.Rule.Impl = "done", " (the check found it in the game)", "")
                                     Case "missing" : Return "✖ missing: " & c.Detail
                                     Case "different" : Return "✖ different: " & c.Detail
                                     Case Else : Return "✖ a test failed: " & c.Detail
                                 End Select
                             End Function
            Dim fill = Sub()
                           grid.Rows.Clear()
                           For Each c In cov
                               Dim f = filter.SelectedIndex
                               If f = 1 AndAlso (c.Status = "ok" OrElse c.Status = "untested") Then Continue For
                               If f = 2 AndAlso c.Status <> "untested" Then Continue For
                               If f = 3 AndAlso Not c.Rule.Special Then Continue For
                               Dim i = grid.Rows.Add(c.Rule.Id, If(c.Rule.Page > 0, c.Rule.Page.ToString(), ""), c.Rule.Text & If(c.Rule.Special, "  (special case)", ""),
                                                     If(c.InGame = "", "—", c.InGame), statusText(c), c.Rule.Approved, c.Rule.Correction)
                               grid.Rows(i).Tag = c
                               grid.Rows(i).DefaultCellStyle.BackColor = If(c.Status = "ok", Color.FromArgb(232, 247, 234), If(c.Status = "untested", Color.FromArgb(255, 249, 224), Color.FromArgb(253, 232, 230)))
                           Next
                       End Sub
            fill()
            AddHandler filter.SelectedIndexChanged, Sub() fill()
            Dim save = Sub()
                           Dim L = ab.LoadLedger()
                           For Each row As DataGridViewRow In grid.Rows
                               Dim c = TryCast(row.Tag, AutoBuilder.RuleCoverage)
                               If c Is Nothing Then Continue For
                               Dim r = L.FirstOrDefault(Function(x) x.Id = c.Rule.Id)
                               If r Is Nothing Then Continue For
                               r.Approved = CBool(If(row.Cells("ok").Value, False))
                               r.Correction = Convert.ToString(row.Cells("fix").Value).Trim()
                               c.Rule.Approved = r.Approved : c.Rule.Correction = r.Correction
                           Next
                           ab.SaveLedger(L)
                       End Sub
            Dim sample As New Button() With {.Text = "📜 A sample game…", .Size = New Size(170, 34)}
            AddHandler sample.Click, Sub() ShowSampleGame()
            Dim saveBtn As New Button() With {.Text = "Save", .Size = New Size(110, 34)}
            AddHandler saveBtn.Click, Sub()
                                          save()
                                          cov = ab.Coverage() : showSummary() : fill()
                                          Log("📋 Rules review saved.")
                                      End Sub
            Dim fixBtn As New Button() With {.Text = "✏ Fix the corrected and ✖ rules", .Size = New Size(260, 34), .DialogResult = DialogResult.OK}
            Dim approve As New Button() With {.Text = "⭐ Keep as a reference game", .Size = New Size(220, 34)}
            AddHandler approve.Click, Sub()
                                          save()
                                          KeepAsReference()
                                      End Sub
            Dim bottom As New FlowLayoutPanel() With {.Dock = DockStyle.Bottom, .Height = 48, .FlowDirection = FlowDirection.RightToLeft, .Padding = New Padding(6)}
            bottom.Controls.Add(fixBtn) : bottom.Controls.Add(saveBtn) : bottom.Controls.Add(approve) : bottom.Controls.Add(sample)
            dlg.Controls.Add(grid) : dlg.Controls.Add(bottom) : dlg.Controls.Add(bar) : dlg.Controls.Add(top)
            Dim res = dlg.ShowDialog(Me)
            save()
            If res <> DialogResult.OK Then Return
            ' the request: corrections first, then what the check and the tests found
            Dim L2 = ab.Coverage()
            Dim lines As New List(Of String)
            For Each c In L2.Where(Function(x) x.Rule.Correction <> "")
                lines.Add(c.Rule.Id & ": the designer says the rule is: " & c.Rule.Correction & " (the rulebook: " & c.Rule.Text & ")")
            Next
            For Each c In L2.Where(Function(x) x.Rule.Correction = "" AndAlso Not x.Rule.Approved AndAlso {"missing", "different", "failed"}.Contains(x.Status))
                lines.Add(c.Rule.Id & ": the rulebook says " & c.Rule.Text & " — " & statusText(c).TrimStart("✖"c, " "c))
            Next
            If lines.Count = 0 Then MessageBox.Show(Me, "Nothing to fix: no corrections and no ✖ rules.", "Rules review") : Return
            DoReviewFix(lines)
        End Using
    End Sub

    Private Async Sub DoReviewFix(lines As List(Of String))
        Await DoChange("Make the game follow these numbered rules exactly (from the rules review):" & vbLf & String.Join(vbLf, lines.Select(Function(x) "- " & x)) & vbLf &
                       "(Corrections written by the designer are how the game must work, even where the rulebook seems to say otherwise.)", True)
    End Sub

    ''' <summary>⭐ The open game is right: it becomes a reference game (benchmark, example, learned card rules).</summary>
    Private Sub KeepAsReference()
        If proj Is Nothing Then Return
        If MessageBox.Show(Me, "Keep """ & proj.Name & """ as a reference game?" & vbLf & vbLf &
                           "Do this only when you checked that the game follows the rulebook." & vbLf &
                           "• Help → Benchmark the AI builds it again from its rulebook and checks it against this game." & vbLf &
                           "• A new game with mostly the same cards gets it as its example." & vbLf &
                           "• Its card rules are kept as tested examples for the AI.", "Keep as a reference game", MessageBoxButtons.YesNo, MessageBoxIcon.Question) <> DialogResult.Yes Then Return
        Try
            SaveAll(False)
            Dim what = References.Keep(proj)
            Call New AutoBuilder(S, proj) With {.Log = AddressOf Log}.LearnNow()
            Log("⭐ " & proj.Name & " is a reference game now: " & what & ".")
            MessageBox.Show(Me, proj.Name & " is a reference game now." & vbLf & what & ".", "Keep as a reference game")
        Catch ex As Exception
            MessageBox.Show(Me, "It could not be kept: " & ex.Message, "Keep as a reference game")
        End Try
    End Sub

    ''' <summary>One computer game written out in full (from the last test games), to read how the game really plays.</summary>
    Private Sub ShowSampleGame()
        Dim f = Path.Combine(proj.Folder, "autobuild", "last-test.json")
        Dim smp As Dictionary(Of String, Object) = Nothing
        Try
            If File.Exists(f) Then smp = Json.Obj(Json.GetV(Json.Obj(Json.Parse(File.ReadAllText(f))), "sample"))
        Catch
        End Try
        If smp Is Nothing Then
            MessageBox.Show(Me, "There is no sample game yet: it is written during the test games (step 5 of Build my game, or Continue).", "A sample game") : Return
        End If
        Dim lines = If(Json.Arr(Json.GetV(smp, "lines")), New List(Of Object)).Select(Function(x) Convert.ToString(x)).ToList()
        Using d As New Form() With {.Text = "A sample game — " & Json.Num(smp, "players") & " computer players", .Size = New Size(900, 720), .StartPosition = FormStartPosition.CenterParent}
            Dim tb As New TextBox() With {.Multiline = True, .ReadOnly = True, .ScrollBars = ScrollBars.Both, .Dock = DockStyle.Fill, .WordWrap = False,
                                          .Font = New Font("Consolas", 10), .Text = "Read it like a game report: does every card do what the rulebook says?" & vbCrLf & vbCrLf & String.Join(vbCrLf, lines)}
            d.Controls.Add(tb)
            d.ShowDialog(Me)
        End Using
    End Sub

    ' ============================== export / import a game ==============================
    ''' <summary>One .bgsgame file (a zip) with the game's rulebook, pictures, rules and build steps — to move it to another PC or give it to a friend.</summary>
    Friend Sub ExportGame(folder As String)
        Dim p As GameProject
        Try
            p = GameProject.Load(folder)
        Catch ex As Exception
            MessageBox.Show(Me, ex.Message, "Export") : Return
        End Try
        If proj IsNot Nothing AndAlso String.Equals(proj.Folder, folder, StringComparison.OrdinalIgnoreCase) Then SaveAll(False)
        Dim keyFiles = GameArchive.KeyFiles(folder)
        Dim withKey = False
        If keyFiles.Count > 0 Then
            Dim a = MessageBox.Show(Me, "Include the signing key?" & vbLf & vbLf &
                                    "Yes — for your own other PC: apps made there update the ones already on phones." & vbLf &
                                    "No — for a friend: their apps get their own key (keep yours private).", "Export " & p.Name, MessageBoxButtons.YesNoCancel, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2)
            If a = DialogResult.Cancel Then Return
            withKey = a = DialogResult.Yes
        End If
        Using sd As New SaveFileDialog() With {.Filter = "Board Game Studio game (*.bgsgame)|*.bgsgame", .FileName = GameProject.Slug(p.Name) & ".bgsgame",
                                               .InitialDirectory = Environment.GetFolderPath(Environment.SpecialFolder.Desktop)}
            If sd.ShowDialog(Me) <> DialogResult.OK Then Return
            Try
                Dim n = GameArchive.Export(folder, sd.FileName, withKey)
                Log("📦 Exported " & p.Name & " (" & n & " files" & If(withKey, ", with the signing key", "") & ") → " & sd.FileName)
                SetStatus("Exported " & Path.GetFileName(sd.FileName))
            Catch ex As Exception
                ErrorLog.Problem("export", ex)
                MessageBox.Show(Me, "The game could not be exported: " & ex.Message, "Export")
            End Try
        End Using
    End Sub

    Friend Sub ImportGame(Optional file As String = Nothing)
        If hBusy IsNot Nothing Then Return
        If file Is Nothing Then
            Using od As New OpenFileDialog() With {.Filter = "Board Game Studio game (*.bgsgame)|*.bgsgame|Zip file (*.zip)|*.zip"}
                If od.ShowDialog(Me) <> DialogResult.OK Then Return
                file = od.FileName
            End Using
        End If
        Try
            Dim dest = GameArchive.Import(file, AppSettings.GamesDir)
            Log("📦 Imported " & Path.GetFileName(file) & " → " & dest)
            OpenProject(dest)
            galleryKey = Nothing
            RefreshHome()
        Catch ex As Exception
            ErrorLog.Problem("import", ex)
            MessageBox.Show(Me, "The game could not be imported: " & ex.Message, "Import")
        End Try
    End Sub

    ' ============================== publish (phone app updates) ==============================
    Private Async Sub HomePublish()
        Await PublishLatest(False)
    End Sub

    ''' <summary>Uploads the newest app of the open game to GitHub or the own server (Settings → Phone app updates).</summary>
    Private Async Function PublishLatest(auto As Boolean) As Threading.Tasks.Task
        If proj Is Nothing Then Return
        Dim pub As New AppPublisher(S, proj) With {.Log = AddressOf Log}
        Dim pr = pub.Problem()
        If pr <> "" Then
            If Not auto Then MessageBox.Show(Me, pr, "Publish update")
            Return
        End If
        Dim apk = LatestApk()
        If apk Is Nothing Then
            If Not auto Then MessageBox.Show(Me, "There is no app yet: build the game first.", "Publish update")
            Return
        End If
        If AppOlderThanRules() AndAlso Not auto Then
            MessageBox.Show(Me, "The rules changed after this app was made. Press 📱 Send to my phone first (it makes the new app), then publish.", "Publish update") : Return
        End If
        Dim ownBusy = hBusy Is Nothing
        If ownBusy Then BeginBusy("Publishing " & proj.Name & "…")
        hProgWhat = "uploading the app"
        Try
            Dim url = Await pub.PublishAsync(apk, "Version " & proj.VersionName)
            File.WriteAllText(Path.Combine(proj.Folder, "published.json"), Json.Stringify(Json.NewObj("versionCode", CDbl(proj.VersionCode), "versionName", proj.VersionName, "url", url, "date", Date.Now.ToString("s"))))
            Log("🌍 Published " & proj.Name & " " & proj.VersionName & " → " & url)
            If Not auto Then
                ShowDownloadLink(url)
            Else
                hResult.Text &= vbCrLf & "🌍 Published: phones with the app will be offered this version."
            End If
        Catch ex As Exception
            ErrorLog.Problem("publish", ex)
            Log("✖ Publish: " & ex.Message)
            If Not auto Then MessageBox.Show(Me, "The app could not be published: " & ex.Message, "Publish update", MessageBoxButtons.OK, MessageBoxIcon.Warning)
        Finally
            If ownBusy Then EndBusy()
        End Try
    End Function

    ''' <summary>The download link with a QR code: friends install the app from it once; after that the app updates itself.</summary>
    Private Sub ShowDownloadLink(url As String, Optional message As String = Nothing)
        Using dlg As New Form() With {.Text = "Published — " & proj.Name, .Size = New Size(560, 600), .StartPosition = FormStartPosition.CenterParent, .FormBorderStyle = FormBorderStyle.FixedDialog,
                                      .MaximizeBox = False, .MinimizeBox = False}
            Dim info As New Label() With {.Dock = DockStyle.Top, .Height = 70, .Padding = New Padding(10), .Font = New Font("Segoe UI", 10),
                                          .Text = If(message, "Phones that already have this game's app will offer the new version. Friends can install it the first time from this link or QR code:")}
            Dim pic As New PictureBox() With {.Dock = DockStyle.Fill, .SizeMode = PictureBoxSizeMode.CenterImage}
            Try
                pic.Image = QrCode.Encode(url).ToBitmap(6)
            Catch
            End Try
            Dim link As New TextBox() With {.Dock = DockStyle.Bottom, .ReadOnly = True, .Text = url, .Font = New Font("Segoe UI", 10)}
            Dim bottom As New FlowLayoutPanel() With {.Dock = DockStyle.Bottom, .Height = 46, .FlowDirection = FlowDirection.RightToLeft, .Padding = New Padding(6)}
            Dim close As New Button() With {.Text = "Close", .Size = New Size(100, 32), .DialogResult = DialogResult.Cancel}
            Dim copy As New Button() With {.Text = "Copy link", .Size = New Size(110, 32)}
            AddHandler copy.Click, Sub()
                                       Try
                                           Clipboard.SetText(url)
                                       Catch
                                       End Try
                                   End Sub
            bottom.Controls.Add(close) : bottom.Controls.Add(copy)
            dlg.CancelButton = close
            dlg.Controls.Add(pic) : dlg.Controls.Add(link) : dlg.Controls.Add(bottom) : dlg.Controls.Add(info)
            dlg.ShowDialog(Me)
        End Using
    End Sub

    ' ============================== health check ==============================
    Private Async Sub HomeHealth()
        If proj Is Nothing OrElse hBusy IsNot Nothing Then Return
        SaveAll(False)
        BeginBusy("Health check of " & proj.Name & "…")
        hProgWhat = "computer players test the game"
        Dim ab As New AutoBuilder(S, proj) With {.Log = AddressOf Log}
        Try
            Dim items = Await ab.HealthCheckAsync(True, hBusy.Token)
            EndBusy()
            ShowHealth(items)
        Catch ex As OperationCanceledException
            EndBusy()
        Catch ex As Exception
            EndBusy()
            Log("✖ Health check: " & ex.Message)
        End Try
    End Sub

    Private Function HealthSummary(items As List(Of AutoBuilder.HealthItem)) As String
        Dim bad = items.Where(Function(i) i.Level = "bad").Count(), warn = items.Where(Function(i) i.Level = "warn").Count()
        Return If(bad = 0 AndAlso warn = 0, "🩺 Health check: everything is fine.", "🩺 Health check: " & If(bad > 0, bad & " problem(s)", "") & If(bad > 0 AndAlso warn > 0, ", ", "") & If(warn > 0, warn & " thing(s) worth a look", "") & " — press 🩺 Health check for details.")
    End Function

    Private Sub ShowHealth(items As List(Of AutoBuilder.HealthItem))
        If items Is Nothing Then Return
        Using dlg As New Form() With {.Text = "Health check — " & proj.Name, .Size = New Size(860, 560), .StartPosition = FormStartPosition.CenterParent, .MinimizeBox = False}
            Dim lv As New ListView() With {.Dock = DockStyle.Fill, .View = View.Details, .FullRowSelect = True, .HeaderStyle = ColumnHeaderStyle.None, .Font = New Font("Segoe UI", 10)}
            lv.Columns.Add("", 30) : lv.Columns.Add("", 790)
            For Each lvl In {"bad", "warn", "ok", "info"}
                For Each i In items.Where(Function(x) x.Level = lvl)
                    Dim it As New ListViewItem({Select1(lvl, "✖", "⚠", "✔", "ℹ"), i.Text})
                    it.ForeColor = Select1(lvl, Color.Firebrick, Color.DarkOrange, Color.SeaGreen, Color.DimGray)
                    it.ToolTipText = i.Text
                    lv.Items.Add(it)
                Next
            Next
            lv.ShowItemToolTips = True
            Dim bad = items.Where(Function(x) x.Level = "bad").Count(), warn = items.Where(Function(x) x.Level = "warn").Count()
            Dim head As New Label() With {.Dock = DockStyle.Top, .Height = 44, .Padding = New Padding(10, 10, 10, 0), .Font = New Font("Segoe UI", 12, FontStyle.Bold),
                .Text = If(bad > 0, "✖ " & bad & " problem(s) to fix", If(warn > 0, "⚠ Works — " & warn & " thing(s) worth a look", "✔ Everything is fine")),
                .ForeColor = If(bad > 0, Color.Firebrick, If(warn > 0, Color.DarkOrange, Color.SeaGreen))}
            Dim bottom As New FlowLayoutPanel() With {.Dock = DockStyle.Bottom, .Height = 46, .FlowDirection = FlowDirection.RightToLeft, .Padding = New Padding(6)}
            Dim close As New Button() With {.Text = "Close", .Size = New Size(100, 32), .DialogResult = DialogResult.Cancel}
            Dim rep As New Button() With {.Text = "📊 Play-test report", .Size = New Size(160, 32)}
            AddHandler rep.Click, Sub() HomeReport()
            bottom.Controls.Add(close) : bottom.Controls.Add(rep)
            dlg.CancelButton = close
            dlg.Controls.Add(lv) : dlg.Controls.Add(bottom) : dlg.Controls.Add(head)
            AddHandler dlg.Shown, Sub() lv.Columns(1).Width = lv.ClientSize.Width - 34
            dlg.ShowDialog(Me)
        End Using
        RefreshHome()
    End Sub

    Private Shared Function Select1(Of T)(lvl As String, bad As T, warn As T, ok As T, info As T) As T
        Select Case lvl
            Case "bad" : Return bad
            Case "warn" : Return warn
            Case "ok" : Return ok
        End Select
        Return info
    End Function

    ' ============================== print-and-play / web version ==============================
    Private Async Sub HomePrint()
        If proj Is Nothing OrElse hBusy IsNot Nothing OrElse Not File.Exists(proj.GameFile) Then Return
        SaveAll(False)
        Dim lang = "en"
        Dim a = MessageBox.Show(Me, "Which language for the cards and rules?" & vbLf & vbLf & "Yes = English     No = Ελληνικά", "Print-and-play", MessageBoxButtons.YesNoCancel, MessageBoxIcon.Question)
        If a = DialogResult.Cancel Then Return
        If a = DialogResult.No Then lang = "el"
        Dim pdf = Path.Combine(proj.OutDir, GameProject.Slug(proj.Name) & "-print-and-play-" & lang & ".pdf")
        Directory.CreateDirectory(proj.OutDir)
        BeginBusy("Making the print-and-play PDF…")
        hProgWhat = "drawing the pages"
        Try
            Dim n = Await Threading.Tasks.Task.Run(Function() New PrintAndPlay(proj, lang).Make(pdf))
            Log("🖨 Print-and-play: " & n & " pages → " & pdf)
            hResult.Text = "🖨 Print-and-play PDF made (" & n & " A4 pages: cards with cut marks, a back page after every card page — print double-sided, flip on the long edge — then the board and the rules)."
            hResult.ForeColor = Color.SeaGreen
            OpenPath(pdf)
        Catch ex As Exception
            ErrorLog.Problem("print", ex)
            hResult.Text = "✖ The PDF could not be made: " & ex.Message : hResult.ForeColor = Color.Firebrick
        Finally
            EndBusy()
        End Try
    End Sub

    Private Async Sub HomeWeb()
        If proj Is Nothing OrElse hBusy IsNot Nothing OrElse Not File.Exists(proj.GameFile) Then Return
        Dim pr = New AppPublisher(S, proj).Problem()
        If pr <> "" Then
            MessageBox.Show(Me, "The web version goes to the same place as the app updates: your GitHub (GitHub Pages) or your own web server." & vbLf & vbLf & pr, "Web version")
            GoTo1(tabSettings) : Return
        End If
        SaveAll(False)
        BeginBusy("Publishing the web version of " & proj.Name & "…")
        hProgWhat = "uploading the web version"
        Try
            Dim url = Await New WebPublisher(S, proj) With {.Log = AddressOf Log}.PublishAsync()
            Log("🌐 Web version: " & url)
            EndBusy()
            ShowDownloadLink(url, "The game plays in any browser at this address — iPhone, iPad and PC too. On a phone, 'Add to Home Screen' makes it look like an app. " &
                                  If(S.AppUpdates = "github", "(GitHub Pages may need a minute or two the first time.)", ""))
        Catch ex As Exception
            EndBusy()
            ErrorLog.Problem("web", ex)
            Log("✖ Web version: " & ex.Message)
            MessageBox.Show(Me, "The web version could not be published: " & ex.Message, "Web version", MessageBoxButtons.OK, MessageBoxIcon.Warning)
        End Try
    End Sub
End Class
