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
                Dim t As New Label() With {.AutoSize = True, .MaximumSize = New Size(760, 0), .Text = "• " & line, .Margin = New Padding(3, 7, 6, 3)}
                Dim pg = book?.Find(RulebookPages.BookPart(line))
                If pg IsNot Nothing Then
                    Dim bk = book
                    hDiffPanel.Controls.Add(Row(t, MkBtn("📖 Page", Sub() bk.Show(Me, pg, RulebookPages.BookPart(line))), fix, ignore))
                Else
                    hDiffPanel.Controls.Add(Row(t, fix, ignore))
                End If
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
    Private Sub ShowDownloadLink(url As String)
        Using dlg As New Form() With {.Text = "Published — " & proj.Name, .Size = New Size(560, 600), .StartPosition = FormStartPosition.CenterParent, .FormBorderStyle = FormBorderStyle.FixedDialog,
                                      .MaximizeBox = False, .MinimizeBox = False}
            Dim info As New Label() With {.Dock = DockStyle.Top, .Height = 70, .Padding = New Padding(10), .Font = New Font("Segoe UI", 10),
                                          .Text = "Phones that already have this game's app will offer the new version. Friends can install it the first time from this link or QR code:"}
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
End Class
