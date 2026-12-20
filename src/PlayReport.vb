Option Strict On
Option Infer On
Imports System.IO
Imports System.Text

''' <summary>The play-test report: what the computer players' test games show about the rules
''' (who wins, how long games last, cards that are never or rarely played). Made from autobuild\last-test.json.</summary>
Public NotInheritable Class PlayReport
    Private Sub New()
    End Sub

    Public Class Result
        Public Text As String = ""
        Public Warnings As New List(Of String)
    End Class

    Public Shared Function Make(reportJson As String, gameJson As String, Optional smartJson As String = Nothing) As Result
        Dim res As New Result()
        Dim r = Json.Obj(Json.Parse(reportJson))
        Dim g = Json.Obj(Json.Parse(gameJson))
        Dim names As New Dictionary(Of String, String)
        Dim copies As New Dictionary(Of String, Double)
        For Each o In If(Json.Arr(Json.GetV(g, "cards")), New List(Of Object))
            Dim c = Json.Obj(o)
            If c Is Nothing Then Continue For
            Dim id = Json.Str(c, "id")
            Dim nm = Json.GetV(c, "name")
            names(id) = If(TypeOf nm Is String, CStr(nm), Json.Str(Json.Obj(nm), "en", id))
            Dim cnt = Json.GetV(c, "count")
            copies(id) = If(TypeOf cnt Is Double, CDbl(cnt), Json.Num(Json.Obj(cnt), "default", 1))
        Next
        Dim sb As New StringBuilder()
        sb.AppendLine("PLAY-TEST REPORT — " & Json.Num(r, "games") & " games by computer players (" & Json.Str(r, "level", "easy") & ")")
        sb.AppendLine()
        Dim per = Json.Obj(Json.GetV(r, "perCount"))
        Dim totalPlays As New Dictionary(Of String, Double)
        Dim totalGames = 0.0
        If per IsNot Nothing Then
            sb.AppendLine("Players  Games  Ended  Avg turns  Longest  Wins by seat (1st player first)")
            For Each kv In per
                Dim o = Json.Obj(kv.Value)
                Dim games = Json.Num(o, "games"), fin = Json.Num(o, "finished")
                Dim wins = If(Json.Arr(Json.GetV(o, "wins")), New List(Of Object)).Select(Function(x) CDbl(x)).ToList()
                Dim avg = Json.Num(o, "avgTurns"), mx = Json.Num(o, "maxTurns")
                Dim pct = If(fin > 0, String.Join(" / ", wins.Select(Function(w) CInt(100 * w / fin) & "%")), "-")
                sb.AppendLine(kv.Key.PadLeft(7) & games.ToString().PadLeft(7) & fin.ToString().PadLeft(7) & avg.ToString("0.#").PadLeft(11) & mx.ToString().PadLeft(9) & "  " & pct)
                Dim np As Integer : Integer.TryParse(kv.Key, np)
                If fin < games Then res.Warnings.Add(kv.Key & " players: " & (games - fin) & " of " & games & " games never ended.")
                If fin >= 6 AndAlso np >= 2 AndAlso wins.Count = np Then
                    Dim fair = fin / np
                    Dim best = wins.Max(), worst = wins.Min()
                    Dim seat = wins.IndexOf(best) + 1
                    ' (easy computer players are random, so only a big difference is reported)
                    If best >= Math.Max(fair * 2, fair + 4) Then res.Warnings.Add(kv.Key & " players: player " & seat & " won " & CInt(100 * best / fin) & "% of the games (fair would be about " & CInt(100 / np) & "%) — check who starts and the setup.")
                End If
                If fin > 0 AndAlso Json.Num(o, "draws") >= fin * 0.5 Then res.Warnings.Add(kv.Key & " players: " & Json.Num(o, "draws") & " of " & fin & " games had no winner.")
                If avg > 400 Then res.Warnings.Add(kv.Key & " players: games are very long (" & avg.ToString("0") & " turns on average) — check how the game ends.")
                If fin > 0 AndAlso avg < 3 Then res.Warnings.Add(kv.Key & " players: games end after " & avg.ToString("0.#") & " turns — the end condition is probably true too early.")
                totalGames += fin
                Dim plays = Json.Obj(Json.GetV(o, "plays"))
                If plays IsNot Nothing Then
                    For Each p In plays : totalPlays(p.Key) = If(totalPlays.ContainsKey(p.Key), totalPlays(p.Key), 0) + CDbl(p.Value) : Next
                End If
            Next
        End If
        If totalPlays.Count > 0 AndAlso totalGames > 0 AndAlso names.Count > 0 Then
            sb.AppendLine()
            sb.AppendLine("How often each card is played (per game, all player counts):")
            Dim perGame = names.Keys.Select(Function(id) Tuple.Create(id, If(totalPlays.ContainsKey(id), totalPlays(id), 0) / totalGames)).OrderByDescending(Function(t) t.Item2).ToList()
            For Each t In perGame
                sb.AppendLine("  " & names(t.Item1).PadRight(28) & t.Item2.ToString("0.00").PadLeft(6) & "   (" & copies(t.Item1) & " in the deck)")
            Next
            Dim never = perGame.Where(Function(t) t.Item2 = 0).Select(Function(t) names(t.Item1)).ToList()
            If never.Count > 0 Then res.Warnings.Add("Never played in any test game: " & String.Join(", ", never) & " — fine if players avoid them (like a card that makes you lose), otherwise the rules may never let them be played.")
            Dim avgAll = perGame.Average(Function(t) t.Item2 / Math.Max(1, copies(t.Item1)))
            Dim rare = perGame.Where(Function(t) t.Item2 > 0 AndAlso t.Item2 / Math.Max(1, copies(t.Item1)) < avgAll * 0.1).Select(Function(t) names(t.Item1)).ToList()
            If rare.Count > 0 Then res.Warnings.Add("Almost never played: " & String.Join(", ", rare) & " (can be right for cards players keep or avoid).")
        End If
        ' balance: one thinking player (a different seat each game) against easy ones
        If Not String.IsNullOrEmpty(smartJson) Then
            Try
                Dim sm = Json.Obj(Json.Parse(smartJson))
                Dim sp = Json.Obj(Json.GetV(sm, "perCount"))
                If sp IsNot Nothing Then
                    sb.AppendLine()
                    sb.AppendLine("Does skill matter? One thinking computer player against easy ones (it sits in a different seat each game):")
                    Dim sg = 0.0, w = 0.0, fairSum = 0.0
                    For Each kv In sp
                        Dim o = Json.Obj(kv.Value)
                        Dim n = Json.Num(o, "smartGames"), k = Json.Num(o, "smartWins")
                        Dim np As Integer : Integer.TryParse(kv.Key, np)
                        If n <= 0 OrElse np < 1 Then Continue For
                        sb.AppendLine("  " & kv.Key & " players: the thinking player won " & k & " of " & n & " (" & CInt(100 * k / n) & "%; luck alone ≈ " & CInt(100 / np) & "%)")
                        sg += n : w += k : fairSum += n / np
                    Next
                    If sg >= 6 Then
                        If w <= fairSum * 1.15 Then
                            res.Warnings.Add("A thinking player won no more often than luck alone (" & w & " of " & sg & " games) — the game may be mostly luck, or a rule that rewards good play is missing.")
                        ElseIf w >= sg * 0.9 AndAlso sg >= 10 Then
                            sb.AppendLine("  The thinking player almost always wins: good play matters a lot.")
                        End If
                    End If
                End If
            Catch
            End Try
        End If
        sb.AppendLine()
        If res.Warnings.Count = 0 Then
            sb.AppendLine("Nothing looks unusual.")
        Else
            sb.AppendLine("Worth a look:")
            For Each w In res.Warnings : sb.AppendLine("  • " & w) : Next
        End If
        sb.AppendLine()
        sb.AppendLine("The test players play almost randomly (easy), so small differences mean nothing. Use 'Tell the AI what's wrong' to change a rule.")
        res.Text = sb.ToString()
        Return res
    End Function
End Class
