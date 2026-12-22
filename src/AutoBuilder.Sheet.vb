Option Strict On
Option Infer On
Imports System.IO
Imports System.Text
Imports System.Text.RegularExpressions
Imports System.Threading.Tasks

' The game sheet (1.17): one page with the components and their numbers for every player count, the set-up, a turn and
' how a round and the game end. The AI fills it from the rulebook, the designer checks it once, and everything after
' (the rules, the rulebook check, the fixes) follows it. Its card numbers become rule tests without the AI.
Partial Public Class AutoBuilder

    Public Class SheetItem
        Public Name As String = ""
        ''' <summary>card, piece, die, token, board or other.</summary>
        Public Kind As String = "card"
        ''' <summary>"5", or per number of players: "2-4: 5; 5-8: 8".</summary>
        Public Copies As String = ""
        Public Note As String = ""
    End Class

    Public Class GameSheet
        Public MinPlayers As Integer = 2
        Public MaxPlayers As Integer = 4
        Public Items As New List(Of SheetItem)
        Public Setup As String = ""
        Public Turn As String = ""
        Public RoundEnd As String = ""
        Public GameEnd As String = ""
        ''' <summary>True when the designer looked at it and accepted it.</summary>
        Public Confirmed As Boolean

        Public Function ToJson() As Dictionary(Of String, Object)
            Return Json.NewObj("minPlayers", CDbl(MinPlayers), "maxPlayers", CDbl(MaxPlayers), "confirmed", Confirmed,
                               "components", Items.Select(Function(i) CObj(Json.NewObj("name", i.Name, "kind", i.Kind, "copies", i.Copies, "note", i.Note))).ToList(),
                               "setup", Setup, "turn", Turn, "roundEnd", RoundEnd, "gameEnd", GameEnd)
        End Function

        Public Shared Function FromJson(d As Dictionary(Of String, Object)) As GameSheet
            Dim g As New GameSheet
            If d Is Nothing Then Return g
            g.MinPlayers = Math.Max(1, CInt(Json.Num(d, "minPlayers", 2))) : g.MaxPlayers = Math.Max(g.MinPlayers, CInt(Json.Num(d, "maxPlayers", g.MinPlayers)))
            g.Confirmed = Json.GetV(d, "confirmed") IsNot Nothing AndAlso TypeOf Json.GetV(d, "confirmed") Is Boolean AndAlso CBool(Json.GetV(d, "confirmed"))
            For Each o In If(Json.Arr(Json.GetV(d, "components")), New List(Of Object))
                Dim c = Json.Obj(o)
                If c Is Nothing OrElse Json.Str(c, "name").Trim() = "" Then Continue For
                g.Items.Add(New SheetItem With {.Name = Json.Str(c, "name").Trim(), .Kind = Json.Str(c, "kind", "other").Trim().ToLowerInvariant(),
                            .Copies = Convert.ToString(Json.GetV(c, "copies"), Globalization.CultureInfo.InvariantCulture).Trim(), .Note = Json.Str(c, "note").Trim()})
            Next
            g.Setup = Json.Str(d, "setup").Trim() : g.Turn = Json.Str(d, "turn").Trim()
            g.RoundEnd = Json.Str(d, "roundEnd").Trim() : g.GameEnd = Json.Str(d, "gameEnd").Trim()
            Return g
        End Function

        ''' <summary>The sheet in words (for the AI's questions and the log).</summary>
        Public Function ToText() As String
            Dim sb As New StringBuilder()
            sb.AppendLine("Players: " & MinPlayers & If(MaxPlayers <> MinPlayers, "–" & MaxPlayers, ""))
            sb.AppendLine("Components (copies; ""2-4: 5; 5-8: 8"" = 5 copies with 2–4 players, 8 with 5–8):")
            For Each i In Items
                sb.AppendLine("- " & i.Name & " (" & i.Kind & "): " & If(i.Copies = "", "?", i.Copies) & If(i.Note <> "", " — " & i.Note, ""))
            Next
            If Setup <> "" Then sb.AppendLine("Set-up: " & Setup)
            If Turn <> "" Then sb.AppendLine("A turn: " & Turn)
            If RoundEnd <> "" Then sb.AppendLine("End of a round: " & RoundEnd)
            If GameEnd <> "" Then sb.AppendLine("End of the game and who wins: " & GameEnd)
            Return sb.ToString()
        End Function

        ''' <summary>Copies of an item with np players (Nothing when the text does not say).</summary>
        Public Shared Function CopiesFor(copies As String, np As Integer) As Integer?
            Dim c = If(copies, "").Trim()
            If Regex.IsMatch(c, "^\d+$") Then Return Integer.Parse(c)
            For Each m As Match In Regex.Matches(c, "(\d+)\s*(?:[-–]\s*(\d+)|(\+))?\s*(?:players?)?\s*:\s*(\d+)")
                Dim lo = Integer.Parse(m.Groups(1).Value)
                Dim hi = If(m.Groups(2).Success, Integer.Parse(m.Groups(2).Value), If(m.Groups(3).Success, 99, lo))
                If np >= lo AndAlso np <= hi Then Return Integer.Parse(m.Groups(4).Value)
            Next
            Return Nothing
        End Function
    End Class

    ''' <summary>Shows the sheet to the designer. Returns the (changed) sheet, or Nothing = keep the AI's.</summary>
    Public AskSheet As Func(Of GameSheet, Task(Of GameSheet))

    Private Const SheetSchema As String = "{""type"":""object"",""properties"":{""minPlayers"":{""type"":""integer""},""maxPlayers"":{""type"":""integer""}," &
        """components"":{""type"":""array"",""maxItems"":40,""items"":{""type"":""object"",""properties"":{""name"":{""type"":""string"",""maxLength"":60}," &
        """kind"":{""type"":""string"",""enum"":[""card"",""piece"",""die"",""token"",""board"",""other""]},""copies"":{""type"":""string"",""maxLength"":80},""note"":{""type"":""string"",""maxLength"":200}}}}," &
        """setup"":{""type"":""string"",""maxLength"":900},""turn"":{""type"":""string"",""maxLength"":900},""roundEnd"":{""type"":""string"",""maxLength"":600},""gameEnd"":{""type"":""string"",""maxLength"":600}}}"

    Private Function SheetFile() As String
        Return WorkFile("game-sheet.json")
    End Function

    ''' <summary>The game sheet of this game, or Nothing.</summary>
    Friend Function LoadSheet() As GameSheet
        Try
            If File.Exists(SheetFile()) Then Return GameSheet.FromJson(Json.Obj(Json.Parse(File.ReadAllText(SheetFile()))))
        Catch
        End Try
        Return Nothing
    End Function

    ''' <summary>Step 2: the AI fills in the game sheet; the designer checks it (when someone is there to ask).</summary>
    Private Async Function MakeGameSheet() As Task
        Dim old = LoadSheet()
        If old IsNot Nothing AndAlso old.Confirmed Then
            Say("Game sheet: checked by you earlier (" & old.Items.Count & " component(s)) — delete autobuild\game-sheet.json to make a new one.")
            Return
        End If
        Dim rules = Await RulesText()
        StepTo(0.8, "the AI fills in the game sheet")
        Say("Filling in the game sheet (components and their numbers for every player count, set-up, turn, end)…")
        Dim q = "Fill in the game sheet of this game from the rulebook. Be exact with numbers." & vbLf &
                "components: every kind of card (each card type on its own line), piece, die, token and board. copies = how many there are in the game: " &
                "a number (""5""), or, when it depends on the number of players, per player count like ""2-4: 5; 5-8: 8"" (with 2–4 players 5 copies, with 5–8 players 8). " &
                "A card used only with more players gets 0 for the others (""2-4: 0; 5-8: 1""). Leave out things that are not played with (rulebook, reference cards, box, sleeves)." & vbLf &
                "setup, turn, roundEnd, gameEnd: short, exact sentences (who starts, how many cards each player gets, what a turn is, when a round ends, when the game ends and who wins). " &
                "Write roundEnd as """" when there are no rounds." & vbLf & vbLf & "=== RULEBOOK ===" & vbLf & rules
        Dim sh As GameSheet
        Try
            sh = GameSheet.FromJson(Await AskJson("You are a careful board game rules expert. Answer only with JSON.", q, SheetSchema))
        Catch ex As Exception When Not TypeOf ex Is OperationCanceledException
            Say("  (no game sheet: " & ex.Message & ")")
            Return
        End Try
        ' a small model can fill the sheet with repeated or empty lines: those go, and a sheet that is mostly junk is not used
        Dim before = sh.Items.Count
        Dim junkNames = {"component", "components", "game sheet", "game rules", "rules", "rulebook", "setup", "set-up", "turn"}
        sh.Items = sh.Items.Where(Function(i) Not junkNames.Contains(i.Name.Trim().ToLowerInvariant()) AndAlso Regex.IsMatch(i.Copies, "\d")).
            GroupBy(Function(i) i.Name.Trim().ToLowerInvariant()).Select(Function(gr) gr.First()).ToList()
        If sh.Items.Count = 0 OrElse sh.Items.Count * 2 < before Then
            Say("  (the game sheet looked unreliable — " & before & " line(s), " & sh.Items.Count & " usable — so it is not used; a bigger model fills it in better)")
            Return
        End If
        ' the number of players: the game summary of step 2 is what the rules use; an unchecked sheet does not change it
        Dim a = AnalysisOrDefault()
        Dim pl = Json.Obj(Json.GetV(a, "players"))
        If pl IsNot Nothing AndAlso Json.Num(pl, "min", 0) > 0 Then sh.MinPlayers = CInt(Json.Num(pl, "min")) : sh.MaxPlayers = Math.Max(sh.MinPlayers, CInt(Json.Num(pl, "max", sh.MinPlayers)))
        If AskSheet IsNot Nothing AndAlso S.AskWhenUnclear Then
            Say("Please check the game sheet (the numbers matter most)…")
            Dim checkedSheet = Await AskSheet(sh)
            If checkedSheet IsNot Nothing Then
                sh = checkedSheet : sh.Confirmed = True
                Say("  ✔ game sheet checked by you.")
            Else
                Say("  the AI's game sheet is used as it is.")
            End If
        End If
        File.WriteAllText(SheetFile(), Json.Stringify(sh.ToJson()))
        Say(String.Join(vbLf, sh.ToText().Split({vbLf}, StringSplitOptions.RemoveEmptyEntries).Take(14).Select(Function(l) "  " & l.TrimEnd())))
    End Function

    ''' <summary>After the tests passed: every special card rule that was really played becomes a learned example for later games.</summary>
    Private Sub LearnFromGame()
        Try
            Dim plays As New Dictionary(Of String, Double)
            Dim lt = WorkFile("last-test.json")
            If File.Exists(lt) Then
                For Each kv In If(Json.Obj(Json.GetV(Json.Obj(Json.Parse(File.ReadAllText(lt))), "perCount")), New Dictionary(Of String, Object))
                    For Each pk In If(Json.Obj(Json.GetV(Json.Obj(kv.Value), "plays")), New Dictionary(Of String, Object))
                        plays(pk.Key) = If(plays.ContainsKey(pk.Key), plays(pk.Key), 0) + If(TypeOf pk.Value Is Double, CDbl(pk.Value), 0)
                    Next
                Next
            End If
            Dim g = Json.Obj(Json.Parse(File.ReadAllText(P.GameFile)))
            Dim dj = Path.Combine(P.Folder, "design.json")
            Dim custom As HashSet(Of String) = Nothing
            If File.Exists(dj) Then
                ' a Game Maker game: only its special (custom) cards — the others are ready-made effects
                Dim d = GameDesign.Load(dj)
                Dim gcards = If(Json.Arr(Json.GetV(g, "cards")), New List(Of Object))
                custom = New HashSet(Of String)
                For i = 0 To Math.Min(d.Cards.Count, gcards.Count) - 1
                    If d.Cards(i).Effect = "custom" Then custom.Add(Json.Str(Json.Obj(gcards(i)), "id"))
                Next
            End If
            Dim stop1 = New HashSet(Of String) From {"this", "that", "with", "your", "their", "them", "then", "when", "have", "from", "into", "card", "cards", "player", "players", "other", "each", "they", "will", "must", "also", "only", "than", "does", "were", "been"}
            Dim n = 0
            For Each o In If(Json.Arr(Json.GetV(g, "cards")), New List(Of Object))
                Dim c = Json.Obj(o)
                If c Is Nothing Then Continue For
                Dim id = Json.Str(c, "id")
                If custom IsNot Nothing AndAlso Not custom.Contains(id) Then Continue For
                If Not plays.ContainsKey(id) OrElse plays(id) <= 0 Then Continue For ' never played: not proven
                For Each ev In {"onPlay", "onChosen"}
                    Dim ops = Json.Arr(Json.GetV(c, ev))
                    If ops Is Nothing OrElse ops.Count = 0 Then Continue For
                    Dim txt = RulesText0(Json.GetV(c, "text"))
                    If txt.Trim() = "" Then Continue For
                    Dim words = Regex.Matches(txt.ToLowerInvariant(), "[\p{L}]{4,}").Cast(Of Match)().Select(Function(m) m.Value).Where(Function(w) Not stop1.Contains(w)).
                        GroupBy(Function(w) w).OrderByDescending(Function(gr) gr.Count()).Take(10).Select(Function(gr) gr.Key).ToList()
                    If words.Count < 2 Then Continue For
                    Dim title = RulesText0(Json.GetV(c, "name")) & " (" & P.Name & ")" & If(ev = "onChosen", " — a reaction (onChosen)", "") & ": " & If(txt.Length > 140, txt.Substring(0, 140) & "…", txt)
                    Patterns.Learn(title, words, ops, P.Name)
                    n += 1
                Next
                If n >= 12 Then Exit For
            Next
            If n > 0 Then Say("📚 " & n & " tested card rule(s) kept as examples for your next games (" & Patterns.LearnedCount() & " learned so far).")
        Catch ex As Exception
            Log?.Invoke("(learning from this game failed: " & ex.Message & ")")
        End Try
    End Sub

    ''' <summary>Rule tests made from the game sheet without the AI: the copies of every card it names, for every player count.</summary>
    Private Function SheetTests(text As String) As List(Of Object)
        Dim L As New List(Of Object)
        Dim sh = LoadSheet()
        If sh Is Nothing OrElse Not sh.Confirmed Then Return L ' only numbers the designer checked become tests
        Dim g = Json.Obj(Json.Parse(text))
        Dim pl = Json.Obj(Json.GetV(g, "players"))
        Dim lo = CInt(Json.Num(pl, "min", sh.MinPlayers)), hi = CInt(Json.Num(pl, "max", sh.MaxPlayers))
        Dim cards = If(Json.Arr(Json.GetV(g, "cards")), New List(Of Object)).Select(Function(o) Json.Obj(o)).Where(Function(c) c IsNot Nothing).ToList()
        Dim norm = Function(s As String) Regex.Replace(If(s, "").ToLowerInvariant(), "[^\p{L}\d]+", " ").Trim().TrimEnd("s"c)
        For Each it In sh.Items.Where(Function(i) i.Kind = "card")
            Dim c = cards.FirstOrDefault(Function(x) norm(RulesText0(Json.GetV(x, "name"))) = norm(it.Name) OrElse norm(Json.Str(x, "id")) = norm(it.Name))
            If c Is Nothing Then Continue For
            Dim id = Json.Str(c, "id")
            If Not Regex.IsMatch(id, "^[A-Za-z_]\w*$") Then Continue For
            ' group player counts with the same number of copies: one test per group
            Dim groups As New List(Of Tuple(Of Integer, Integer, Integer))
            For np = lo To hi
                Dim n = GameSheet.CopiesFor(it.Copies, np)
                If n Is Nothing Then Continue For
                If groups.Count > 0 AndAlso groups.Last().Item3 = n.Value AndAlso groups.Last().Item2 = np - 1 Then
                    groups(groups.Count - 1) = Tuple.Create(groups.Last().Item1, np, n.Value)
                Else
                    groups.Add(Tuple.Create(np, np, n.Value))
                End If
            Next
            For Each gr In groups
                Dim band = If(gr.Item1 = gr.Item2, gr.Item1.ToString(), gr.Item1 & "-" & gr.Item2)
                L.Add(Json.NewObj("id", "sheet-" & id & "-" & band, "rule", it.Name & ": " & gr.Item3 & If(gr.Item3 = 1, " copy", " copies") & " with " & band.Replace("-", "–") & " players (game sheet)",
                                  "kind", "setup", "players", band, "expect", "(typeCount." & id & " ?? 0) == " & gr.Item3))
            Next
        Next
        Return L
    End Function
End Class
