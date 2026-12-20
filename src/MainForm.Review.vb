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
            For Each l In lines.Take(15)
                Dim line = l
                Dim fix = MkBtn("Fix this", Sub() FixDifferences(New List(Of String) From {line}))
                Dim ignore = MkBtn("Not a problem", Sub() IgnoreDifference(line))
                Dim t As New Label() With {.AutoSize = True, .MaximumSize = New Size(820, 0), .Text = "• " & line, .Margin = New Padding(3, 7, 6, 3)}
                hDiffPanel.Controls.Add(Row(t, fix, ignore))
            Next
        End If
        hDiffPanel.ResumeLayout()
        hDiffRow.Visible = lines.Count > 0
    End Sub

    Private Async Sub FixDifferences(lines As List(Of String))
        Await DoChange("Make the game follow the rulebook exactly. These rules differ from the rulebook:" & vbLf &
                       String.Join(vbLf, lines.Select(Function(x) "- " & x)), True)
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
                    results.Add(nm & ": " & Await RunBuild(eng, Not fresh))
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
            If Not p.Sources().Any(Function(f) BookExt.Contains(Path.GetExtension(f).ToLowerInvariant())) Then Return "no rulebook"
            Dim fm = New AutoBuilder(S, p).FirstMissingStage()
            If fm = 0 Then Return "not started"
            Dim appMade = Directory.Exists(p.OutDir) AndAlso Directory.GetFiles(p.OutDir, "*.apk").Length > 0
            If fm >= 5 AndAlso (appMade OrElse Not ToolsReady()) Then Return "finished"
            Return "stopped at: " & AutoBuilder.StageNames(Math.Min(fm, 5)).ToLowerInvariant()
        Catch
            Return "not started"
        End Try
    End Function
End Class
