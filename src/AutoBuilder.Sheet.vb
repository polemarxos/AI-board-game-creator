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
        ''' <summary>Shown above the sheet when something looks wrong (not saved).</summary>
        Public Warning As String = ""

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
        ''' <summary>How many cards are in play for each number of players, e.g. "2–4 players: 16 cards · 5–8 players: 26 cards".</summary>
        Public Function CardTotals() As String
            Dim cards = Items.Where(Function(i) i.Kind = "card").ToList()
            If cards.Count = 0 Then Return ""
            Dim parts As New List(Of String)
            Dim startNp = MinPlayers, last As Integer? = Nothing, lastKnown = True
            For np = MinPlayers To MaxPlayers + 1
                Dim tot As Integer? = Nothing, known = True
                If np <= MaxPlayers Then
                    Dim t = 0
                    For Each i In cards
                        Dim c = CopiesFor(i.Copies, np)
                        If c Is Nothing Then known = False Else t += c.Value
                    Next
                    tot = t
                End If
                If np > MinPlayers AndAlso (np > MaxPlayers OrElse tot <> last OrElse known <> lastKnown) Then
                    parts.Add(If(startNp = np - 1, startNp.ToString(), startNp & "–" & (np - 1)) & " players: " & last.Value & If(lastKnown, "", "+") & " cards")
                    startNp = np
                End If
                last = tot : lastKnown = known
            Next
            Return String.Join(" · ", parts)
        End Function

        ''' <summary>Deck sizes the rulebook mentions ("16 cards", "all 32 of the cards").</summary>
        Public Shared Function MentionedSizes(rules As String) As HashSet(Of Integer)
            Dim mentioned As New HashSet(Of Integer)
            For Each m As Match In Regex.Matches(If(rules, ""), "(?:\ball\s+(?:of\s+the\s+)?)?\b(\d{1,3})\s+(?:of\s+the\s+|game\s+|playing\s+|action\s+)?cards\b", RegexOptions.IgnoreCase)
                mentioned.Add(Integer.Parse(m.Groups(1).Value))
            Next
            Return mentioned
        End Function

        ''' <summary>Cards on the sheet with this many players (Nothing when a copy count is unknown).</summary>
        Public Function TotalFor(np As Integer, Optional replaceName As String = Nothing, Optional replaceCopies As String = Nothing) As Integer?
            Dim tot = 0
            For Each i In Items.Where(Function(x) x.Kind = "card")
                Dim cp = If(replaceName IsNot Nothing AndAlso String.Equals(i.Name, replaceName, StringComparison.OrdinalIgnoreCase), replaceCopies, i.Copies)
                Dim c = CopiesFor(cp, np)
                If c Is Nothing Then Return Nothing
                tot += c.Value
            Next
            Return tot
        End Function

        ''' <summary>A warning for every group of player counts whose cards on the sheet add up to less than a deck size the
        ''' rulebook mentions (e.g. 15 instead of 16, 26 instead of 32). "" = nothing odd.</summary>
        Public Function TotalsWarning(rules As String) As String
            If String.IsNullOrEmpty(rules) OrElse Not Items.Any(Function(i) i.Kind = "card") Then Return ""
            Dim mentioned = MentionedSizes(rules)
            If mentioned.Count = 0 Then Return ""
            Dim parts As New List(Of String)
            Dim seen As New HashSet(Of Integer)
            For np = MinPlayers To MaxPlayers
                Dim t = TotalFor(np)
                If t Is Nothing OrElse t.Value = 0 OrElse mentioned.Contains(t.Value) OrElse Not seen.Add(t.Value) Then Continue For
                Dim tv = t.Value
                Dim near = mentioned.Where(Function(n) n > tv AndAlso n <= tv * 2).DefaultIfEmpty(0).Min()
                If near = 0 Then Continue For
                parts.Add("with " & np & " players the cards on the sheet add up to " & tv & ", but the rulebook speaks of " & near & " cards (" & (near - tv) & " missing)")
            Next
            If parts.Count = 0 Then Return ""
            Return String.Join("; ", parts) & " — the rulebook may give those copies only on its reference cards or the card pictures."
        End Function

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
    ''' <summary>The copies on the game sheet are what the cards of the design get (the AI that writes the design often
    ''' forgets that some cards are used only with more players). Returns what changed, in words.</summary>
    Friend Shared Function ApplySheetCounts(d As GameDesign, sheet As GameSheet) As List(Of String)
        Dim done As New List(Of String)
        If d Is Nothing OrElse sheet Is Nothing Then Return done
        Dim norm = Function(x As String) Regex.Replace(If(x, "").ToLowerInvariant(), "[^\p{L}\p{N}]+", "")
        Dim items = sheet.Items.Where(Function(i) i.Kind = "card" AndAlso i.Copies <> "").ToList()
        For Each c In d.Cards
            Dim n = norm(c.NameEn)
            If n = "" Then Continue For
            Dim it = items.FirstOrDefault(Function(i) norm(i.Name) = n)
            If it Is Nothing Then
                ' "Guard" on the sheet for "Guard (Odette)" in the design, or the other way round — only when exactly one fits
                Dim close = items.Where(Function(i) norm(i.Name).Length >= 4 AndAlso (n.StartsWith(norm(i.Name)) OrElse norm(i.Name).StartsWith(n))).ToList()
                If close.Count = 1 AndAlso d.Cards.Where(Function(o) norm(o.NameEn).StartsWith(norm(close(0).Name)) OrElse norm(close(0).Name).StartsWith(norm(o.NameEn))).Count() = 1 Then it = close(0)
            End If
            If it Is Nothing Then Continue For
            Dim per As New List(Of Integer)
            For np = d.MinPlayers To Math.Max(d.MinPlayers, d.MaxPlayers)
                Dim v = GameSheet.CopiesFor(it.Copies, np)
                If v Is Nothing Then per = Nothing : Exit For
                per.Add(v.Value)
            Next
            If per Is Nothing OrElse per.All(Function(v) v = 0) Then Continue For
            Dim newCount = per(0)
            Dim newMap As New Dictionary(Of String, Integer)
            For k = 1 To per.Count - 1
                If per(k) <> per(k - 1) Then newMap((d.MinPlayers + k).ToString()) = per(k)
            Next
            ' what the design gives now, for every number of players
            Dim had As New List(Of Integer)
            For np = d.MinPlayers To Math.Max(d.MinPlayers, d.MaxPlayers)
                had.Add(DesignCopies(c, np))
            Next
            If had.SequenceEqual(per) Then Continue For
            c.Count = newCount : c.CountByPlayers = newMap
            done.Add(c.NameEn & ": " & it.Copies)
        Next
        Return done
    End Function

    ''' <summary>Copies of a design card with this many players (the way the Game Maker compiles it).</summary>
    Friend Shared Function DesignCopies(c As DesignCard, np As Integer) As Integer
        If c.CountByPlayers.Count = 0 Then Return Math.Max(1, c.Count)
        Dim keys = c.CountByPlayers.Keys.Select(Function(k) CInt(k)).Where(Function(k) k <= np).ToList()
        If keys.Count = 0 Then Return Math.Max(0, c.Count)
        Return c.CountByPlayers(keys.Max().ToString())
    End Function

    ''' <summary>The game sheet's copies go into the design before it is saved (see ApplySheetCounts).</summary>
    Private Sub UseSheetCounts(d As GameDesign)
        Dim sh = LoadSheet()
        If sh Is Nothing Then Return
        Dim ch = ApplySheetCounts(d, sh)
        If ch.Count > 0 Then Say("  copies of " & ch.Count & " card(s) set from the game sheet: " & String.Join("; ", ch))
    End Sub

    Private Const PicCheckSchema As String = "{""type"":""object"",""properties"":{""conflicts"":{""type"":""array"",""maxItems"":12,""items"":{""type"":""object"",""properties"":{" &
        """card"":{""type"":""string"",""maxLength"":40},""picture"":{""type"":""string"",""maxLength"":200},""rulebook"":{""type"":""string"",""maxLength"":200}},""required"":[""card"",""picture"",""rulebook""]}}," &
        """copies"":{""type"":""array"",""maxItems"":30,""items"":{""type"":""object"",""properties"":{""card"":{""type"":""string"",""maxLength"":40},""copies"":{""type"":""string"",""maxLength"":40}},""required"":[""card"",""copies""]}}},""required"":[""conflicts"",""copies""]}"

    ''' <summary>Copies printed on the pictures (reference cards: "Guard ×5", "5x Guard", "Guard (5)") for names on the sheet.</summary>
    Friend Shared Function PictureCopies(texts As IEnumerable(Of String), names As IEnumerable(Of String)) As Dictionary(Of String, Integer)
        Dim res As New Dictionary(Of String, Integer)(StringComparer.OrdinalIgnoreCase)
        Dim all = String.Join(vbLf, texts)
        For Each nm In names.Where(Function(x) x.Trim().Length >= 3)
            Dim e = Regex.Escape(nm.Trim())
            Dim m = Regex.Match(all, "(?im)(?:\b(\d{1,2})\s*[x×]\s*" & e & "\b|\b" & e & "\b\s*(?:[x×]\s*(\d{1,2})|\((\d{1,2})\)))")
            If m.Success Then
                Dim v = If(m.Groups(1).Success, m.Groups(1).Value, If(m.Groups(2).Success, m.Groups(2).Value, m.Groups(3).Value))
                res(nm.Trim()) = Integer.Parse(v)
            End If
        Next
        Return res
    End Function

    ''' <summary>Step 4 starts here: the text printed on the card pictures is compared with the rulebook (once per set of
    ''' pictures). Where they disagree, or where the pictures (reference cards) give copies the sheet does not have, the
    ''' designer is asked; the answers go with the unclear-rule decisions and the game sheet.</summary>
    Private Async Function PicturesVsBook() As Task
        Dim pj = WorkFile("pictures.json")
        If Not File.Exists(pj) Then Return
        Dim pics As List(Of Dictionary(Of String, Object))
        Try
            pics = Json.Arr(Json.Parse(File.ReadAllText(pj))).Select(Function(o) Json.Obj(o)).Where(Function(d) d IsNot Nothing AndAlso Json.Str(d, "text").Trim().Length > 3).ToList()
        Catch
            Return
        End Try
        If pics.Count = 0 Then Return
        Dim mark = WorkFile("picture-check.txt")
        Dim h = TextHash(File.ReadAllText(pj))
        If File.Exists(mark) AndAlso File.ReadAllText(mark).Trim() = h Then Return
        Dim rules = Await RulesText()
        Dim sheet = LoadSheet()
        StepTo(0.02, "comparing the card pictures with the rulebook")
        Say("Comparing the text on the card pictures with the rulebook…")
        Dim texts = pics.Select(Function(d) "- " & If(Json.Str(d, "name") <> "", Json.Str(d, "name"), Path.GetFileNameWithoutExtension(Json.Str(d, "file"))) & ": " & Json.Str(d, "text").Trim().Replace(vbLf, " ")).Distinct().ToList()
        Dim q = "The card pictures of this game were read (below). Compare them with the RULEBOOK." & vbLf &
                "conflicts: only REAL disagreements about a card — a different effect, a different number, a different card chosen — not shorter or other wording. " &
                "Pictures of an older edition often differ: list them." & vbLf &
                "copies: copies of a card printed on the pictures (for example a reference card: ""Guard ×5"") — only when a picture really shows them." & vbLf &
                "Reply JSON {""conflicts"": [{""card"": ""Guard"", ""picture"": ""what the picture says"", ""rulebook"": ""what the rulebook says""}], ""copies"": [{""card"": ""Guard"", ""copies"": ""5""}]}." & vbLf & vbLf &
                "=== TEXT ON THE CARD PICTURES ===" & vbLf & String.Join(vbLf, texts.Take(120)) & vbLf & vbLf & "=== RULEBOOK ===" & vbLf & rules
        Dim ans As Dictionary(Of String, Object)
        Try
            ans = Await AskJson("You compare board game cards with their rulebook. Answer only with JSON.", q, PicCheckSchema)
        Catch ex As Exception When Not TypeOf ex Is OperationCanceledException
            Say("  (the card pictures could not be compared: " & ex.Message & ")") : Return
        End Try
        Dim qs As New List(Of UnclearRule)
        Dim kinds As New List(Of String) ' "text|card" or "copies|card|value"
        For Each o In If(Json.Arr(Json.GetV(ans, "conflicts")), New List(Of Object))
            Dim d = Json.Obj(o)
            If d Is Nothing OrElse Json.Str(d, "card").Trim() = "" Then Continue For
            Dim pic = Json.Str(d, "picture").Trim(), bk = Json.Str(d, "rulebook").Trim()
            If pic = "" OrElse bk = "" OrElse Regex.Replace(pic.ToLowerInvariant(), "[^\p{L}\p{N}]+", "") = Regex.Replace(bk.ToLowerInvariant(), "[^\p{L}\p{N}]+", "") Then Continue For
            Dim u As New UnclearRule With {.Question = Json.Str(d, "card").Trim() & ": the card picture says """ & pic & """, the rulebook says """ & bk & """. Which one should the game follow?"}
            u.Options.Add("The rulebook") : u.Options.Add("The card picture") : u.Guess = "The rulebook"
            qs.Add(u) : kinds.Add("text|" & Json.Str(d, "card").Trim())
            If qs.Count >= 6 Then Exit For
        Next
        ' copies: from the AI and from "Guard ×5" written on the pictures
        Dim found As New Dictionary(Of String, String)(StringComparer.OrdinalIgnoreCase)
        For Each o In If(Json.Arr(Json.GetV(ans, "copies")), New List(Of Object))
            Dim d = Json.Obj(o)
            If d Is Nothing Then Continue For
            Dim c = Json.Str(d, "card").Trim(), v = Json.Str(d, "copies").Trim()
            If c <> "" AndAlso Regex.IsMatch(v, "\d") Then found(c) = v
        Next
        If sheet IsNot Nothing Then
            For Each kv In PictureCopies(pics.Select(Function(d) Json.Str(d, "text")), sheet.Items.Select(Function(i) i.Name))
                If Not found.ContainsKey(kv.Key) Then found(kv.Key) = kv.Value.ToString()
            Next
            For Each kv In found
                Dim it = sheet.Items.FirstOrDefault(Function(i) String.Equals(i.Name, kv.Key, StringComparison.OrdinalIgnoreCase))
                If it Is Nothing OrElse it.Copies.Replace(" ", "") = kv.Value.Replace(" ", "") Then Continue For
                ' the pictures agree with the copies for the most players: nothing to ask
                Dim n As Integer
                If Integer.TryParse(kv.Value, n) AndAlso GameSheet.CopiesFor(it.Copies, sheet.MaxPlayers) = n Then Continue For
                Dim u As New UnclearRule With {.Question = it.Name & ": the game sheet says " & If(it.Copies = "", "?", it.Copies) & " copies, the card pictures show " & kv.Value & ". How many are there?"}
                u.Options.Add("The game sheet: " & If(it.Copies = "", "?", it.Copies))
                u.Options.Add("The pictures: " & kv.Value)
                If Integer.TryParse(kv.Value, n) AndAlso sheet.MaxPlayers > sheet.MinPlayers Then
                    Dim low = GameSheet.CopiesFor(it.Copies, sheet.MinPlayers)
                    If low.HasValue AndAlso low.Value <> n Then
                        ' the usual case: a reference card shows the copies of the big game
                        Dim fromN = Enumerable.Range(sheet.MinPlayers, sheet.MaxPlayers - sheet.MinPlayers + 1).FirstOrDefault(Function(np) GameSheet.CopiesFor(it.Copies, np).GetValueOrDefault(-1) <> low.Value)
                        If fromN > sheet.MinPlayers Then u.Options.Add(sheet.MinPlayers & "-" & (fromN - 1) & ": " & low.Value & "; " & fromN & "-" & sheet.MaxPlayers & ": " & n)
                    End If
                End If
                u.Guess = u.Options(0)
                ' the pictures win when with them the deck size matches the rulebook and without them it does not
                Dim sizes = GameSheet.MentionedSizes(rules)
                For Each opt In u.Options.Skip(1)
                    Dim val = If(opt.StartsWith("The pictures:"), opt.Substring(13).Trim(), opt)
                    Dim better = Enumerable.Range(sheet.MinPlayers, Math.Max(1, sheet.MaxPlayers - sheet.MinPlayers + 1)).Any(Function(np)
                                     Dim before = sheet.TotalFor(np), after = sheet.TotalFor(np, it.Name, val)
                                     Return after.HasValue AndAlso sizes.Contains(after.Value) AndAlso Not (before.HasValue AndAlso sizes.Contains(before.Value))
                                 End Function)
                    If better Then u.Guess = opt : Exit For
                Next
                qs.Add(u) : kinds.Add("copies|" & it.Name)
                If qs.Count >= 12 Then Exit For
            Next
        End If
        File.WriteAllText(mark, h)
        If qs.Count = 0 Then Say("  ✔ the card pictures agree with the rulebook.") : Return
        Dim answers As List(Of String) = Nothing
        If AskUser IsNot Nothing AndAlso S.AskWhenUnclear Then
            Say("The card pictures and the rulebook disagree in " & qs.Count & " place(s) — asking you…")
            answers = Await AskUser(qs)
        End If
        Dim dec As New StringBuilder()
        Dim changed = False
        For i = 0 To qs.Count - 1
            Dim a = If(answers IsNot Nothing AndAlso i < answers.Count AndAlso answers(i).Trim() <> "", answers(i).Trim(), qs(i).Guess)
            If kinds(i).StartsWith("copies|") Then
                Dim it = sheet.Items.FirstOrDefault(Function(x) String.Equals(x.Name, kinds(i).Substring(7), StringComparison.OrdinalIgnoreCase))
                Dim val = If(a.StartsWith("The game sheet:"), Nothing, If(a.StartsWith("The pictures:"), a.Substring(13).Trim(), a))
                If it IsNot Nothing AndAlso val IsNot Nothing AndAlso Regex.IsMatch(val, "\d") Then it.Copies = val : changed = True
                dec.AppendLine(qs(i).Question & " → " & a)
            Else
                dec.AppendLine(qs(i).Question & " → " & a)
            End If
        Next
        If changed Then
            If answers IsNot Nothing Then sheet.Confirmed = True
            File.WriteAllText(SheetFile(), Json.Stringify(sheet.ToJson()))
            Say("  game sheet updated from the card pictures.")
        End If
        File.AppendAllText(WorkFile("decisions.txt"), dec.ToString())
        Say("Card pictures against the rulebook (" & If(answers IsNot Nothing, "you decided", "the AI decided: the rulebook wins") & "):" & vbLf &
            String.Join(vbLf, dec.ToString().Trim().Split({vbLf}, StringSplitOptions.RemoveEmptyEntries).Select(Function(x) "  • " & x)))
    End Function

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
        Dim tw = sh.TotalsWarning(rules)
        If sh.CardTotals() <> "" Then Say("  cards in play: " & sh.CardTotals())
        If tw <> "" Then Say("  ⚠ " & tw)
        sh.Warning = tw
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
    ''' <summary>The card rules of this game become learned examples now (the designer approved the game).</summary>
    Friend Sub LearnNow()
        LearnFromGame()
    End Sub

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
        ' the same name first; then without a plural "s" ("Guards" = "Guard"; "Princess" never becomes "Prince")
        Dim norm = Function(s As String) Regex.Replace(If(s, "").ToLowerInvariant(), "[^\p{L}\d]+", " ").Trim()
        Dim sing = Function(s As String) Regex.Replace(norm(s), "(?<!s)s$", "")
        For Each it In sh.Items.Where(Function(i) i.Kind = "card")
            Dim c = cards.FirstOrDefault(Function(x) norm(RulesText0(Json.GetV(x, "name"))) = norm(it.Name) OrElse norm(Json.Str(x, "id")) = norm(it.Name))
            If c Is Nothing Then c = cards.FirstOrDefault(Function(x) sing(RulesText0(Json.GetV(x, "name"))) = sing(it.Name))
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
