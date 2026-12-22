Option Strict On
Option Infer On
Imports System.Drawing
Imports System.IO
Imports System.Windows.Forms

Partial Public Class MainForm
    Private server As PlaytestServer
    Private testGames As NumericUpDown
    Private testLevel As ComboBox
    Private testOut As TextBox
    Private testUrl As LinkLabel
    Friend lastReport As String = ""

    Private Function BuildTestTab() As TabPage
        Dim tp As New TabPage("5 · Try it") With {.Padding = New Padding(10)}
        testGames = New NumericUpDown() With {.Minimum = 1, .Maximum = 2000, .Value = 100, .Width = 70}
        testLevel = New ComboBox() With {.DropDownStyle = ComboBoxStyle.DropDownList, .Width = 100}
        testLevel.Items.AddRange(New Object() {"easy", "normal", "hard"}) : testLevel.SelectedIndex = 0
        testUrl = New LinkLabel() With {.AutoSize = True, .Text = "(server stopped)", .Margin = New Padding(3, 9, 3, 3)}
        AddHandler testUrl.LinkClicked, Sub() If server IsNot Nothing AndAlso server.Running Then OpenPath(server.Url)
        testOut = New TextBox() With {.Dock = DockStyle.Fill, .Multiline = True, .ReadOnly = True, .ScrollBars = ScrollBars.Vertical, .Font = New Font("Consolas", 10)}
        tp.Controls.Add(testOut)
        tp.Controls.Add(Row(Lbl("Automatic test:"), Lbl("games per player count"), testGames, Lbl("computer level"), testLevel,
                            MkBtn("Run automatic test in the browser", AddressOf RunAutoTest)))
        tp.Controls.Add(Row(MkBtn("▶ Play in the browser", AddressOf PlayInBrowser, 200), MkBtn("Stop server", AddressOf StopServer), Lbl("Address:"), testUrl))
        tp.Controls.Add(New Label() With {.Dock = DockStyle.Top, .Height = 64, .ForeColor = Color.DimGray, .Text =
            "The game runs in Chrome or Edge exactly as on the phone (same engine, screens, computer players and Internet lobbies)." & vbLf &
            "Tip: press F12 → toggle the device toolbar to see the phone layout. Changes to game.json and pictures are picked up when you reload the page." & vbLf &
            "The automatic test lets computer players play many games and reports rules errors, endless games, lost cards and hidden-card leaks."})
        Return tp
    End Function

    Private Sub EnsureServer()
        If server IsNot Nothing AndAlso server.Running AndAlso server.GameDir = proj.GameDir Then Return
        StopServer()
        SaveAll(False)
        Dim rt = Path.Combine(AppSettings.AppDir, "Runtime", "www")
        For tryPort = S.PlaytestPort To S.PlaytestPort + 20
            Try
                server = New PlaytestServer(rt, proj.GameDir, tryPort)
                AddHandler server.Report, AddressOf OnReport
                AddHandler server.RuleBug, AddressOf OnRuleBug
                AddHandler server.Log, AddressOf Log
                server.Start()
                Exit For
            Catch ex As Exception
                server = Nothing
                If tryPort = S.PlaytestPort + 20 Then Throw
            End Try
        Next
        testUrl.Text = server.Url
        Log("Playtest server: " & server.Url)
    End Sub

    Friend Sub StopServer()
        If server IsNot Nothing Then server.Stop() : server = Nothing
        If testUrl IsNot Nothing Then testUrl.Text = "(server stopped)"
    End Sub

    Private Sub PlayInBrowser()
        Try
            Dim errs = ValidateRules().Where(Function(i) i.IsError).ToList()
            If Not File.Exists(proj.GameFile) OrElse Not RulesReady() Then
                If MessageBox.Show(Me, "The game is not described yet (step 5 'Make your game')." & If(errs.Count > 0, vbLf & errs.Count & " problem(s) in the rules.", "") & vbLf & "Try it anyway?", "Try it", MessageBoxButtons.YesNo) <> DialogResult.Yes Then Return
            End If
            EnsureServer()
            OpenPath(server.Url)
            triedInBrowser = True
            RefreshStart()
        Catch ex As Exception
            MessageBox.Show(Me, "Could not start the playtest server: " & ex.Message)
        End Try
    End Sub

    Private Sub RunAutoTest()
        Try
            Dim errs = ValidateRules().Where(Function(i) i.IsError).ToList()
            If errs.Count > 0 Then MessageBox.Show(Me, "Fix the " & errs.Count & " error(s) from the rules check first (Rules tab).") : Return
            EnsureServer()
            testOut.Text = "Running " & testGames.Value & " games per player count in the browser… (the report appears here when it finishes)" & vbCrLf
            OpenPath(server.Url & "?autotest=" & testGames.Value & "&level=" & CStr(testLevel.SelectedItem))
        Catch ex As Exception
            MessageBox.Show(Me, "Could not start the playtest server: " & ex.Message)
        End Try
    End Sub

    Private Sub OnReport(js As String)
        If InvokeRequired Then BeginInvoke(New Action(Of String)(AddressOf OnReport), js) : Return
        Try
            Dim r = Json.Obj(Json.Parse(js))
            Dim sb As New System.Text.StringBuilder()
            sb.AppendLine("Automatic test of '" & Json.Str(r, "game") & "' — computer level " & Json.Str(r, "level") & ", " & Json.Num(r, "games") & " games")
            sb.AppendLine()
            Dim per = Json.Obj(Json.GetV(r, "perCount"))
            If per IsNot Nothing Then
                For Each kv In per
                    Dim o = Json.Obj(kv.Value)
                    Dim wins = Json.Arr(Json.GetV(o, "wins"))
                    sb.AppendLine(kv.Key & " players: " & Json.Num(o, "finished") & "/" & Json.Num(o, "games") & " finished · average " & Json.Num(o, "avgTurns") &
                                  " turns (longest " & Json.Num(o, "maxTurns") & ") · wins by seat " & If(wins Is Nothing, "", String.Join("/", wins.Select(Function(x) CStr(CInt(CDbl(x)))))) &
                                  If(Json.Num(o, "draws") > 0, " · no winner " & Json.Num(o, "draws"), "") & " · " & Json.Num(o, "ms") & " ms")
                Next
            End If
            Dim summ = Json.Arr(Json.GetV(r, "errorSummary"))
            sb.AppendLine()
            If summ Is Nothing OrElse summ.Count = 0 Then
                sb.AppendLine("✔ No problems found.") : lastReport = ""
                sb.AppendLine("Look at the numbers: very uneven wins by seat or very long games can mean a rule is modelled wrongly.")
            Else
                sb.AppendLine("Problems:")
                For Each e In summ : sb.AppendLine("  " & CStr(e)) : Next
                lastReport = String.Join(vbLf, summ.Select(Function(x) CStr(x)).Take(20))
                sb.AppendLine().AppendLine("'Fix problems' in the Rules tab sends these to the AI, or fix them by hand. The place after @ is the path in game.json (e.g. cards.3.onPlay.1 = 4th card, 2nd step).")
            End If
            testOut.Text = sb.ToString().Replace(vbLf, vbCrLf)
            Log("Automatic test finished: " & If(summ Is Nothing OrElse summ.Count = 0, "no problems", summ.Count & " kind(s) of problem"))
            Activate()
        Catch ex As Exception
            testOut.Text = "Report could not be read: " & ex.Message & vbCrLf & js
        End Try
    End Sub
End Class
