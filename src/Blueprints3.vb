Option Strict On
Option Infer On
Imports System.Globalization

' The four game types added in 1.16, made from the tested sample games of 1.15: lines on a grid (Connect Four, tic-tac-toe,
' Gomoku), dice with a score sheet (Yahtzee-like), drafting (Sushi Go-like), hidden teams with team votes (The Resistance-like).
Partial Public NotInheritable Class Blueprints

    ' =====================================================================================
    ' LINES — make a line of N pieces on a grid
    ' =====================================================================================
    Private Const LinesDescribe As String =
"Line game for 2 players (tic-tac-toe, Connect Four, Gomoku). Players take turns putting one of their pieces on the grid; " &
"the first to have lineLength of their pieces in a straight line wins. When the grid is full nobody wins." & vbLf &
"Parameters:" & vbLf &
"- width, height: size of the grid (3-15 each)." & vbLf &
"- lineLength: how many in a row win (3-6)." & vbLf &
"- gravity: true = a piece is dropped into a column and falls to the lowest free square (Connect Four); false = put it on any free square." & vbLf &
"- diagonal: true = diagonal lines count too." & vbLf &
"- pieceEn, pieceEl: the name of a piece (Disc, Stone, X/O…)." & vbLf &
"- music: calm|medieval|war|pirate|mystery|jazz|tango|epic."
    Private Const LinesSchema As String = "{`type`:`object`,`properties`:{`width`:{`type`:`integer`},`height`:{`type`:`integer`},`lineLength`:{`type`:`integer`},`gravity`:{`type`:`boolean`}," &
        "`diagonal`:{`type`:`boolean`},`pieceEn`:{`type`:`string`},`pieceEl`:{`type`:`string`},`music`:{`type`:`string`}},`required`:[`width`,`height`,`lineLength`,`gravity`]}"
    Private Const LinesExample As String = "{`width`:7,`height`:6,`lineLength`:4,`gravity`:true,`diagonal`:true,`pieceEn`:`Disc`,`pieceEl`:`Πούλι`,`music`:`calm`}"

    Private Shared Sub LinesProblems(p As Dictionary(Of String, Object), r As List(Of String))
        Dim w = Int(p, "width", 7, 1, 99), h = Int(p, "height", 6, 1, 99), l = Int(p, "lineLength", 4, 1, 99)
        If w < 3 OrElse h < 3 OrElse w > 15 OrElse h > 15 Then r.Add("width and height must be 3-15.")
        If l < 3 OrElse l > 6 Then r.Add("lineLength must be 3-6.")
        If l > Math.Max(w, h) Then r.Add("lineLength cannot be longer than the grid.")
    End Sub

    Private Shared Function LinesNormalize(p As Dictionary(Of String, Object)) As Dictionary(Of String, Object)
        Dim o As New Dictionary(Of String, Object)
        Dim w = Int(p, "width", 7, 3, 15), h = Int(p, "height", 6, 3, 15)
        o("width") = CDbl(w) : o("height") = CDbl(h)
        o("lineLength") = CDbl(Math.Min(Math.Max(w, h), Int(p, "lineLength", 4, 3, 6)))
        o("gravity") = Bool(p, "gravity", False) : o("diagonal") = Bool(p, "diagonal", True)
        o("pieceEn") = Str(p, "pieceEn", "Stone") : o("pieceEl") = Str(p, "pieceEl", Str(p, "pieceEn", "Πούλι"))
        o("music") = OneOf(p, "music", {"calm", "medieval", "war", "pirate", "mystery", "jazz", "tango", "epic"}, "calm")
        o("minPlayers") = 2.0 : o("maxPlayers") = 2.0
        Return o
    End Function

    Private Shared Function LinesGenerate(p As Dictionary(Of String, Object)) As Dictionary(Of String, Object)
        Dim w = CInt(Json.Num(p, "width")), h = CInt(Json.Num(p, "height")), L = CInt(Json.Num(p, "lineLength"))
        Dim grav = Bool(p, "gravity", False), diag = Bool(p, "diagonal", True)
        Dim dirs = If(diag, "[[1,0],[0,1],[1,1],[1,-1]]", "[[1,0],[0,1]]")
        Dim mine = "t => pieceAt(t) != null && pieceAt(t).owner == me"
        Dim lineCheck = "any(" & dirs & ", d => 1 + len(takeWhile(ray(dest, d[0], d[1]), " & mine & ")) + len(takeWhile(ray(dest, -d[0], -d[1]), " & mine & ")) >= " & L & ")"
        Dim g As New Dictionary(Of String, Object)
        g("players") = Json.NewObj("min", 2.0, "max", 2.0)
        g("theme") = Json.NewObj("music", Str(p, "music", "calm"), "bg", "#1b2a4a", "accent", "#f2c14e")
        g("vars") = New Dictionary(Of String, Object)
        g("playerVars") = New Dictionary(Of String, Object)
        g("zones") = NewList(Json.NewObj("id", "none", "scope", "shared", "hidden", True))
        g("cards") = New List(Of Object)
        g("board") = Json.NewObj("type", "grid", "width", CDbl(w), "height", CDbl(h))
        g("pieces") = NewList(Json.NewObj("id", "stone", "name", Tx(Str(p, "pieceEn"), Str(p, "pieceEl")), "perPlayer", True, "count", CDbl((w * h + 1) \ 2), "icon", "●"))
        Dim turn As New List(Of Object)
        If grav Then
            Dim labels As New Dictionary(Of String, Object)
            For x = 0 To w - 1 : labels(x.ToString(CultureInfo.InvariantCulture)) = Tx("Column " & (x + 1), "Στήλη " & (x + 1)) : Next
            turn.Add(Json.NewObj("op", "choose", "kind", "value", "list", "filter(range(0, " & (w - 1) & "), x => pieceAt(space(x, 0)) == null)", "as", "col", "labels", labels,
                                 "prompt", Tx("Drop a piece in a column", "Ρίξε ένα πούλι σε μια στήλη"), "bot", NumStr((w - 1) / 2.0) & " - abs(it - " & NumStr((w - 1) / 2.0) & ")"))
            turn.Add(Json.NewObj("op", "let", "name", "y", "value", "max(filter(range(0, " & (h - 1) & "), r => pieceAt(space(col, r)) == null))"))
            turn.Add(Json.NewObj("op", "let", "name", "dest", "value", "space(col, y)"))
        Else
            turn.Add(Json.NewObj("op", "choose", "kind", "space", "list", "spaces(s => pieceAt(s) == null)", "as", "dest",
                                 "prompt", Tx("Put a piece on a free square", "Βάλε ένα πούλι σε ελεύθερο τετράγωνο"),
                                 "bot", "len(filter(neighbors(it), n => pieceAt(n) != null)) + rand(3) / 10"))
        End If
        turn.Add(Json.NewObj("op", "place", "piece", "first(filter(piecesOf(me, 'stone'), pc => pc.at == null))", "at", "dest"))
        turn.Add(Json.NewObj("op", "log", "text", Tx("{p:me} plays {s:dest}", "Ο {p:me} παίζει {s:dest}")))
        turn.Add(Json.NewObj("op", "if", "cond", lineCheck, "then", NewList(Json.NewObj("op", "win", "players", "[me]",
                             "text", Tx("{p:me} has " & L & " in a row!", "Ο {p:me} έχει " & L & " στη σειρά!")))))
        g("turn") = turn
        g("end") = Json.NewObj("when", "len(spaces(s => pieceAt(s) == null)) == 0", "winners", "[]")
        g("bot") = Json.NewObj("eval", "0.5")
        g("rulesText") = Tx("Take turns putting a piece " & If(grav, "into a column (it falls down)", "on a free square") & ". The first with " & L & " in a row" & If(diag, " (also diagonally)", "") & " wins.",
                            "Παίζετε με τη σειρά βάζοντας ένα πούλι " & If(grav, "σε μια στήλη (πέφτει κάτω)", "σε ελεύθερο τετράγωνο") & ". Νικά όποιος κάνει πρώτος " & L & " στη σειρά.")
        Return g
    End Function

    ' =====================================================================================
    ' DICE SHEET — roll, keep and reroll, fill a box of a score sheet
    ' =====================================================================================
    Private Shared ReadOnly SheetKinds As String() = {"face", "kind", "fullhouse", "straight", "allsame", "chance"}
    Private Const SheetDescribe As String =
"Dice game with a score sheet (Yahtzee, Kniffel, Generala). On a turn a player rolls all dice, may keep some and roll the rest again (up to rolls times), " &
"then writes the result in one empty box of their sheet. When every box is filled, the highest total wins." & vbLf &
"Parameters:" & vbLf &
"- minPlayers, maxPlayers (1-6). dice: how many dice (3-8). sides: sides of a die (4-20). rolls: rolls per turn (1-4)." & vbLf &
"- boxes: the boxes of the sheet, each {nameEn, nameEl, kind, n, points}: kind 'face' = the sum of the dice showing n; 'kind' = n of a kind (the sum of all dice, or points if given); " &
"'fullhouse' = 3 of one + 2 of another (points); 'straight' = n dice in a row (points); 'allsame' = all dice the same (points); 'chance' = the sum of all dice." & vbLf &
"- bonusAt, bonus: extra points when the 'face' boxes together reach bonusAt (0 = no bonus)." & vbLf &
"- music."
    Private Const SheetSchema As String = "{`type`:`object`,`properties`:{`minPlayers`:{`type`:`integer`},`maxPlayers`:{`type`:`integer`},`dice`:{`type`:`integer`},`sides`:{`type`:`integer`},`rolls`:{`type`:`integer`}," &
        "`bonusAt`:{`type`:`integer`},`bonus`:{`type`:`integer`},`music`:{`type`:`string`}," &
        "`boxes`:{`type`:`array`,`maxItems`:16,`items`:{`type`:`object`,`properties`:{`nameEn`:{`type`:`string`},`nameEl`:{`type`:`string`},`kind`:{`type`:`string`,`enum`:[`face`,`kind`,`fullhouse`,`straight`,`allsame`,`chance`]},`n`:{`type`:`integer`},`points`:{`type`:`integer`}},`required`:[`nameEn`,`kind`]}}},`required`:[`dice`,`sides`,`rolls`,`boxes`]}"
    Private Const SheetExample As String = "{`minPlayers`:1,`maxPlayers`:4,`dice`:5,`sides`:6,`rolls`:3,`bonusAt`:63,`bonus`:35,`music`:`jazz`,`boxes`:[" &
        "{`nameEn`:`Ones`,`nameEl`:`Άσσοι`,`kind`:`face`,`n`:1},{`nameEn`:`Twos`,`nameEl`:`Δυάρια`,`kind`:`face`,`n`:2},{`nameEn`:`Threes`,`nameEl`:`Τριάρια`,`kind`:`face`,`n`:3}," &
        "{`nameEn`:`Fours`,`nameEl`:`Τεσσάρια`,`kind`:`face`,`n`:4},{`nameEn`:`Fives`,`nameEl`:`Πεντάρια`,`kind`:`face`,`n`:5},{`nameEn`:`Sixes`,`nameEl`:`Εξάρια`,`kind`:`face`,`n`:6}," &
        "{`nameEn`:`Three of a kind`,`nameEl`:`Τρία ίδια`,`kind`:`kind`,`n`:3},{`nameEn`:`Four of a kind`,`nameEl`:`Τέσσερα ίδια`,`kind`:`kind`,`n`:4}," &
        "{`nameEn`:`Full house`,`nameEl`:`Φουλ`,`kind`:`fullhouse`,`points`:25},{`nameEn`:`Small straight`,`nameEl`:`Μικρή κέντα`,`kind`:`straight`,`n`:4,`points`:30}," &
        "{`nameEn`:`Large straight`,`nameEl`:`Μεγάλη κέντα`,`kind`:`straight`,`n`:5,`points`:40},{`nameEn`:`Yahtzee`,`nameEl`:`Γιάτζι`,`kind`:`allsame`,`points`:50},{`nameEn`:`Chance`,`nameEl`:`Τύχη`,`kind`:`chance`}]}"

    Private Shared Sub SheetProblems(p As Dictionary(Of String, Object), r As List(Of String))
        Dim boxes = Objs(p, "boxes")
        If boxes.Count < 2 Then r.Add("Give at least 2 boxes.")
        For Each b In boxes
            If Not SheetKinds.Contains(Str(b, "kind")) Then r.Add("Box '" & Str(b, "nameEn") & "': kind must be one of " & String.Join(", ", SheetKinds) & ".")
        Next
    End Sub

    Private Shared Function SheetNormalize(p As Dictionary(Of String, Object)) As Dictionary(Of String, Object)
        Dim o As New Dictionary(Of String, Object)
        Dim pl = Players(p, 1, 6, 1, 4)
        o("minPlayers") = CDbl(pl.Item1) : o("maxPlayers") = CDbl(pl.Item2)
        Dim dice = Int(p, "dice", 5, 3, 8), sides = Int(p, "sides", 6, 4, 20)
        o("dice") = CDbl(dice) : o("sides") = CDbl(sides) : o("rolls") = CDbl(Int(p, "rolls", 3, 1, 4))
        o("bonusAt") = CDbl(Int(p, "bonusAt", 0, 0, 500)) : o("bonus") = CDbl(Int(p, "bonus", 0, 0, 200))
        o("music") = OneOf(p, "music", {"calm", "medieval", "war", "pirate", "mystery", "jazz", "tango", "epic"}, "jazz")
        Dim used As New HashSet(Of String)
        Dim boxes As New List(Of Object)
        For Each b In Objs(p, "boxes").Take(16)
            Dim kind = OneOf(b, "kind", SheetKinds, "chance")
            Dim n = Int(b, "n", If(kind = "kind", 3, If(kind = "straight", Math.Min(5, dice), 1)), 1, sides)
            If kind = "kind" Then n = Math.Max(2, Math.Min(dice, n))
            If kind = "straight" Then n = Math.Max(3, Math.Min(Math.Min(dice, sides), n))
            Dim id = Uniq(used, Slug(Str(b, "id", Str(b, "nameEn")), "box" & boxes.Count))
            If {"total", "rolls", "dice"}.Contains(id) Then id = Uniq(used, id & "box")
            boxes.Add(Json.NewObj("id", id, "nameEn", Str(b, "nameEn", id), "nameEl", Str(b, "nameEl", Str(b, "nameEn", id)), "kind", kind, "n", CDbl(n),
                                  "points", CDbl(Int(b, "points", If(kind = "fullhouse", 25, If(kind = "straight", 30, If(kind = "allsame", 50, 0))), 0, 500))))
        Next
        If boxes.Count < 2 Then boxes = Json.Arr(SheetNormalize(JO(SheetExample))("boxes"))
        o("boxes") = boxes
        Return o
    End Function

    Private Shared Function SheetScore(b As Dictionary(Of String, Object), dice As Integer) As String
        Dim n = CInt(Json.Num(b, "n")), pts = CInt(Json.Num(b, "points"))
        Select Case Json.Str(b, "kind")
            Case "face" : Return "count(dice, d => d == " & n & ") * " & n
            Case "kind" : Return "first(groups(dice, d => d)) >= " & n & " ? " & If(pts > 0, pts.ToString(CultureInfo.InvariantCulture), "sum(dice, d => d)") & " : 0"
            Case "fullhouse" : Return "len(groups(dice, d => d)) == 2 && first(groups(dice, d => d)) == " & (dice - 2) & " ? " & pts & " : 0"
            Case "straight" : Return "any(unique(dice), s => all(range(s, s + " & (n - 1) & "), v => contains(dice, v))) ? " & pts & " : 0"
            Case "allsame" : Return "first(groups(dice, d => d)) == " & dice & " ? " & pts & " : 0"
            Case Else : Return "sum(dice, d => d)"
        End Select
    End Function

    Private Shared Function SheetGenerate(p As Dictionary(Of String, Object)) As Dictionary(Of String, Object)
        Dim dice = CInt(Json.Num(p, "dice")), sides = CInt(Json.Num(p, "sides")), rolls = CInt(Json.Num(p, "rolls"))
        Dim boxes = Objs(p, "boxes")
        Dim g As New Dictionary(Of String, Object)
        g("players") = Json.NewObj("min", p("minPlayers"), "max", p("maxPlayers"))
        g("theme") = Json.NewObj("music", Str(p, "music", "jazz"), "bg", "#20343a", "accent", "#f2c14e")
        g("vars") = New Dictionary(Of String, Object)
        Dim pv As New Dictionary(Of String, Object)
        For Each b In boxes
            pv(Str(b, "id")) = Json.NewObj("start", Nothing, "label", Tx(Str(b, "nameEn"), Str(b, "nameEl")), "sheet", True)
        Next
        Dim bonusAt = CInt(Json.Num(p, "bonusAt")), bonus = CInt(Json.Num(p, "bonus"))
        Dim faces = boxes.Where(Function(b) Str(b, "kind") = "face").Select(Function(b) Str(b, "id")).ToList()
        If bonusAt > 0 AndAlso bonus > 0 AndAlso faces.Count > 0 Then pv("bonus") = Json.NewObj("start", 0.0, "label", Tx("Bonus", "Μπόνους"), "sheet", True)
        pv("total") = Json.NewObj("start", 0.0, "label", Tx("Total", "Σύνολο"), "icon", "★", "sheet", True)
        g("playerVars") = pv
        g("zones") = NewList(Json.NewObj("id", "none", "scope", "shared", "hidden", True))
        g("cards") = New List(Of Object)
        Dim turn As New List(Of Object)
        turn.Add(Json.NewObj("op", "roll", "dice", CDbl(dice), "sides", CDbl(sides), "as", "dice"))
        turn.Add(Json.NewObj("op", "let", "name", "rolls", "value", 1.0))
        If rolls > 1 Then
            turn.Add(Json.NewObj("op", "repeat", "while", "rolls < " & rolls, "do", NewList(
                Json.NewObj("op", "log", "text", Tx("{p:me} rolls {dice}", "Ο {p:me} φέρνει {dice}")),
                Json.NewObj("op", "choose", "kind", "cards", "list", "dice", "min", 0.0, "max", CDbl(dice), "as", "keep", "optional", True,
                            "passLabel", Tx("Keep none", "Κανένα"), "prompt", Tx("Roll {rolls} of " & rolls & " — choose the dice to KEEP (all = stop)", "Ρίψη {rolls} από " & rolls & " — διάλεξε τα ζάρια που ΚΡΑΤΑΣ (όλα = τέλος)"),
                            "bot", "countOf(dice, it) >= 2 || it >= " & sides & " ? 1 : 0"),
                Json.NewObj("op", "if", "cond", "len(keep ?? []) == " & dice, "then", NewList(Json.NewObj("op", "set", "local", "rolls", "value", CDbl(rolls))),
                            "else", NewList(Json.NewObj("op", "roll", "dice", dice & " - len(keep ?? [])", "sides", CDbl(sides), "as", "r"),
                                            Json.NewObj("op", "set", "local", "dice", "value", "concat(keep ?? [], r)"),
                                            Json.NewObj("op", "add", "local", "rolls", "value", 1.0))))))
        End If
        turn.Add(Json.NewObj("op", "log", "text", Tx("{p:me} ends with {dice}", "Ο {p:me} τελειώνει με {dice}")))
        Dim opts As New List(Of Object)
        For Each b In boxes
            Dim id = Str(b, "id")
            Dim doOps = NewList(Json.NewObj("op", "let", "name", "pts", "value", SheetScore(b, dice)),
                                Json.NewObj("op", "set", "pvar", id, "value", "pts"),
                                Json.NewObj("op", "add", "pvar", "total", "value", "pts"),
                                Json.NewObj("op", "log", "text", Tx("{p:me}: " & Str(b, "nameEn") & " = {pts}", "{p:me}: " & Str(b, "nameEl") & " = {pts}")))
            If pv.ContainsKey("bonus") AndAlso Str(b, "kind") = "face" Then
                Dim faceSum = String.Join(" + ", faces.Select(Function(f) "(me." & f & " ?? 0)"))
                doOps.Add(Json.NewObj("op", "if", "cond", "me.bonus == 0 && " & faceSum & " >= " & bonusAt, "then", NewList(
                    Json.NewObj("op", "set", "pvar", "bonus", "value", CDbl(bonus)), Json.NewObj("op", "add", "pvar", "total", "value", CDbl(bonus)),
                    Json.NewObj("op", "log", "text", Tx("{p:me} gets the bonus of " & bonus, "Ο {p:me} παίρνει το μπόνους " & bonus)))))
            End If
            opts.Add(Json.NewObj("id", id, "label", Tx(Str(b, "nameEn"), Str(b, "nameEl")), "if", "me." & id & " == null", "do", doOps))
        Next
        turn.Add(Json.NewObj("op", "choose", "kind", "action", "as", "box", "prompt", Tx("Dice {dice} — choose a box", "Ζάρια {dice} — διάλεξε κουτί"), "options", opts,
                             "bot", "1"))
        g("turn") = turn
        g("end") = Json.NewObj("when", "all(players(), p => " & String.Join(" && ", boxes.Select(Function(b) "p." & Str(b, "id") & " != null")) & ")", "winners", "best(players(), p => p.total)")
        g("bot") = Json.NewObj("eval", "me.total / 300")
        g("rulesText") = Tx("Roll " & dice & " dice; keep some and roll the rest again, up to " & rolls & " rolls. Then fill one empty box of your score sheet (📋). When all boxes are filled, the highest total wins.",
                            "Ρίξε " & dice & " ζάρια· κράτα όσα θέλεις και ξαναρίξε τα άλλα, έως " & rolls & " φορές. Μετά γράψε σε ένα κενό κουτί του φύλλου (📋). Όταν γεμίσουν όλα, νικά το μεγαλύτερο σύνολο.")
        Return g
    End Function

    ' =====================================================================================
    ' DRAFT — everyone picks a card at once and passes the rest
    ' =====================================================================================
    Private Shared ReadOnly DraftScorings As String() = {"each", "set", "ladder", "most"}
    Private Const DraftDescribe As String =
"Drafting game (Sushi Go, 7 Wonders-like picking). Each round everyone gets a hand; all players pick one card at the same time and keep it, then pass the rest of their hand " &
"to the left, until the hands are empty. At the end of each round the kept cards score; after the last round the most points win." & vbLf &
"Parameters:" & vbLf &
"- minPlayers, maxPlayers (2-6). rounds (1-4). handSize: cards in each hand (4-12)." & vbLf &
"- cards: card types {nameEn, nameEl, image, color, count (copies), scoring, points, n, ladder}: scoring 'each' = points for every card; 'set' = points for every n cards; " &
"'ladder' = points by how many you have (ladder: list, e.g. [0,1,3,6,10,15]); 'most' = points to the player(s) with the most of these." & vbLf &
"- music."
    Private Const DraftSchema As String = "{`type`:`object`,`properties`:{`minPlayers`:{`type`:`integer`},`maxPlayers`:{`type`:`integer`},`rounds`:{`type`:`integer`},`handSize`:{`type`:`integer`},`music`:{`type`:`string`}," &
        "`cards`:{`type`:`array`,`maxItems`:16,`items`:{`type`:`object`,`properties`:{`nameEn`:{`type`:`string`},`nameEl`:{`type`:`string`},`image`:{`type`:`string`},`color`:{`type`:`string`},`count`:{`type`:`integer`}," &
        "`scoring`:{`type`:`string`,`enum`:[`each`,`set`,`ladder`,`most`]},`points`:{`type`:`integer`},`n`:{`type`:`integer`},`ladder`:{`type`:`array`,`items`:{`type`:`integer`}}},`required`:[`nameEn`,`count`,`scoring`]}}},`required`:[`rounds`,`handSize`,`cards`]}"
    Private Const DraftExample As String = "{`minPlayers`:2,`maxPlayers`:5,`rounds`:3,`handSize`:8,`music`:`calm`,`cards`:[" &
        "{`nameEn`:`Tempura`,`nameEl`:`Τεμπούρα`,`count`:14,`scoring`:`set`,`n`:2,`points`:5,`color`:`#d9a441`},{`nameEn`:`Sashimi`,`nameEl`:`Σασίμι`,`count`:14,`scoring`:`set`,`n`:3,`points`:10,`color`:`#e07a5f`}," &
        "{`nameEn`:`Dumpling`,`nameEl`:`Ντάμπλινγκ`,`count`:14,`scoring`:`ladder`,`ladder`:[0,1,3,6,10,15],`color`:`#c9b79c`},{`nameEn`:`Salmon nigiri`,`nameEl`:`Νιγκίρι σολομού`,`count`:12,`scoring`:`each`,`points`:2,`color`:`#f4a261`}," &
        "{`nameEn`:`Maki`,`nameEl`:`Μάκι`,`count`:12,`scoring`:`most`,`points`:6,`color`:`#7aa95c`}]}"

    Private Shared Sub DraftProblems(p As Dictionary(Of String, Object), r As List(Of String))
        Dim cards = Objs(p, "cards")
        If cards.Count < 2 Then r.Add("Give at least 2 card types.")
        For Each c In cards
            If Not DraftScorings.Contains(Str(c, "scoring")) Then r.Add("Card '" & Str(c, "nameEn") & "': scoring must be one of " & String.Join(", ", DraftScorings) & ".")
        Next
    End Sub

    Private Shared Function DraftNormalize(p As Dictionary(Of String, Object)) As Dictionary(Of String, Object)
        Dim o As New Dictionary(Of String, Object)
        Dim pl = Players(p, 2, 6, 2, 5)
        o("rounds") = CDbl(Int(p, "rounds", 3, 1, 4))
        Dim hand = Int(p, "handSize", 8, 4, 12)
        o("music") = OneOf(p, "music", {"calm", "medieval", "war", "pirate", "mystery", "jazz", "tango", "epic"}, "calm")
        Dim used As New HashSet(Of String)
        Dim cards As New List(Of Object)
        Dim cols = {"#d9a441", "#e07a5f", "#c9b79c", "#f4a261", "#7aa95c", "#6c8ebf", "#b56576", "#8d99ae"}
        For Each c In Objs(p, "cards").Take(16)
            Dim sc = OneOf(c, "scoring", DraftScorings, "each")
            Dim lad = If(Json.Arr(Json.GetV(c, "ladder")), New List(Of Object)).Select(Function(x) CObj(AsNum(x, 0))).ToList()
            If sc = "ladder" AndAlso lad.Count < 2 Then lad = NewList(0.0, 1.0, 3.0, 6.0, 10.0, 15.0)
            cards.Add(Json.NewObj("id", Uniq(used, Slug(Str(c, "id", Str(c, "nameEn")), "card" & cards.Count)), "nameEn", Str(c, "nameEn", "Card"), "nameEl", Str(c, "nameEl", Str(c, "nameEn", "Card")),
                                  "image", Str(c, "image"), "color", Str(c, "color", cols(cards.Count Mod cols.Length)), "count", CDbl(Int(c, "count", 8, 1, 30)),
                                  "scoring", sc, "points", CDbl(Int(c, "points", If(sc = "set", 5, If(sc = "most", 6, 1)), 0, 50)), "n", CDbl(Int(c, "n", 2, 1, 6)), "ladder", lad))
        Next
        If cards.Count < 2 Then cards = Json.Arr(DraftNormalize(JO(DraftExample))("cards"))
        ' every player needs a full hand from the deck
        Dim total = cards.Sum(Function(x) Json.Num(Json.Obj(x), "count"))
        Dim mx = pl.Item2
        While mx > pl.Item1 AndAlso mx * hand > total : mx -= 1 : End While
        If mx * hand > total Then hand = Math.Max(2, CInt(Math.Floor(total / mx)))
        o("minPlayers") = CDbl(pl.Item1) : o("maxPlayers") = CDbl(mx) : o("handSize") = CDbl(hand)
        o("cards") = cards
        Return o
    End Function

    Private Shared Function DraftScore(c As Dictionary(Of String, Object)) As String
        Dim id = Str(c, "id"), pts = CInt(Json.Num(c, "points")), n = CInt(Json.Num(c, "n"))
        Dim cnt = "count(ofType(zone('picked', p), '" & id & "'))"
        Select Case Str(c, "scoring")
            Case "set" : Return pts & " * floor(" & cnt & " / " & n & ")"
            Case "ladder"
                Dim lad = Json.Arr(c("ladder")).Select(Function(x) NumStr(AsNum(x, 0))).ToList()
                Return "[" & String.Join(", ", lad) & "][min(" & (lad.Count - 1) & ", " & cnt & ")]"
            Case "most" : Return "(" & cnt & " > 0 && all(players(), q => count(ofType(zone('picked', q), '" & id & "')) <= " & cnt & ") ? " & pts & " : 0)"
            Case Else : Return pts & " * " & cnt
        End Select
    End Function

    Private Shared Function DraftGenerate(p As Dictionary(Of String, Object)) As Dictionary(Of String, Object)
        Dim cards = Objs(p, "cards")
        Dim rounds = CInt(Json.Num(p, "rounds")), hand = CInt(Json.Num(p, "handSize"))
        Dim g As New Dictionary(Of String, Object)
        g("players") = Json.NewObj("min", p("minPlayers"), "max", p("maxPlayers"))
        g("theme") = Json.NewObj("music", Str(p, "music", "calm"), "bg", "#2a2335", "accent", "#f4a261")
        g("vars") = Json.NewObj("rounds", Json.NewObj("start", CDbl(rounds), "label", Tx("Rounds", "Γύροι"), "show", True))
        g("playerVars") = Json.NewObj("score", Json.NewObj("start", 0.0, "label", Tx("Score", "Πόντοι"), "icon", "★"))
        g("zones") = NewList(Json.NewObj("id", "deck", "scope", "shared", "show", "count", "layout", "pile", "label", Tx("Deck", "Τράπουλα")),
                             Json.NewObj("id", "hand", "scope", "player", "show", "owner", "layout", "hand", "label", Tx("Hand", "Χέρι")),
                             Json.NewObj("id", "picked", "scope", "player", "show", "all", "layout", "row", "label", Tx("Kept", "Κρατημένες")),
                             Json.NewObj("id", "pass", "scope", "player", "show", "owner", "hidden", True))
        Dim gc As New List(Of Object)
        For Each c In cards
            Dim txt As Dictionary(Of String, Object)
            Select Case Str(c, "scoring")
                Case "set" : txt = Tx(Str(c, "n") & " = " & Str(c, "points") & " points", Str(c, "n") & " = " & Str(c, "points") & " πόντοι")
                Case "ladder" : txt = Tx(String.Join("/", Json.Arr(c("ladder")).Skip(1).Select(Function(x) NumStr(AsNum(x, 0)))) & " points for 1, 2, 3…", String.Join("/", Json.Arr(c("ladder")).Skip(1).Select(Function(x) NumStr(AsNum(x, 0)))) & " πόντοι για 1, 2, 3…")
                Case "most" : txt = Tx("Most of these: " & Str(c, "points") & " points", "Τα περισσότερα: " & Str(c, "points") & " πόντοι")
                Case Else : txt = Tx(Str(c, "points") & " point(s) each", Str(c, "points") & " πόντοι η καθεμία")
            End Select
            Dim cd = Json.NewObj("id", Str(c, "id"), "name", Tx(Str(c, "nameEn"), Str(c, "nameEl")), "count", c("count"), "color", Str(c, "color"), "text", txt, "props", New Dictionary(Of String, Object))
            If Str(c, "image") <> "" Then cd("image") = Str(c, "image")
            gc.Add(cd)
        Next
        g("cards") = gc
        g("startZone") = "deck"
        g("setup") = NewList(Json.NewObj("op", "shuffle", "zone", "deck"))
        Dim score = String.Join(" + ", cards.Select(Function(c) DraftScore(c)))
        g("round") = Json.NewObj("setup", NewList(Json.NewObj("op", "deal", "from", "deck", "to", "hand", "count", CDbl(hand))),
                                 "end", "true",
                                 "after", NewList(Json.NewObj("op", "forEach", "list", "players()", "as", "p", "do", NewList(
                                                      Json.NewObj("op", "add", "pvar", "score", "of", "p", "value", score),
                                                      Json.NewObj("op", "move", "from", "picked", "fromOf", "p", "to", "deck", "pick", "all"),
                                                      Json.NewObj("op", "move", "from", "hand", "fromOf", "p", "to", "deck", "pick", "all"))),
                                                  Json.NewObj("op", "shuffle", "zone", "deck"),
                                                  Json.NewObj("op", "log", "text", Tx("Round {round} scored", "Ο γύρος {round} βαθμολογήθηκε"))))
        g("turn") = NewList(Json.NewObj("op", "repeat", "while", "count(zone('hand', me)) > 0", "do", NewList(
            Json.NewObj("op", "choose", "players", "players()", "kind", "card", "from", "hand", "as", "picks",
                        "prompt", Tx("Pick a card to keep (everyone picks at the same time)", "Διάλεξε κάρτα να κρατήσεις (όλοι διαλέγουν μαζί)"), "bot", "1 + rand(5) / 10"),
            Json.NewObj("op", "forEach", "list", "players()", "as", "p", "do", NewList(
                Json.NewObj("op", "move", "cards", "[picks[p]]", "to", "picked", "toOf", "p"),
                Json.NewObj("op", "move", "from", "hand", "fromOf", "p", "to", "pass", "toOf", "left(p)", "pick", "all"))),
            Json.NewObj("op", "forEach", "list", "players()", "as", "p", "do", NewList(
                Json.NewObj("op", "move", "from", "pass", "fromOf", "p", "to", "hand", "toOf", "p", "pick", "all"))),
            Json.NewObj("op", "log", "text", Tx("Everyone passes their hand to the left", "Όλοι δίνουν το χέρι τους αριστερά")))))
        g("end") = Json.NewObj("when", "round >= rounds", "winners", "best(players(), p => p.score)")
        g("bot") = Json.NewObj("eval", "me.score / 60")
        g("rulesText") = Tx(rounds & " rounds. Everyone picks one card at the same time and passes the rest to the left. The kept cards score at the end of each round; the most points win.",
                            rounds & " γύροι. Όλοι διαλέγουν μαζί μια κάρτα και δίνουν τις υπόλοιπες αριστερά. Οι κρατημένες κάρτες βαθμολογούνται στο τέλος κάθε γύρου· νικούν οι περισσότεροι πόντοι.")
        Return g
    End Function

    ' =====================================================================================
    ' TEAMS — hidden teams, the leader picks a team, everyone votes, the team plays success or fail
    ' =====================================================================================
    Private Const TeamsDescribe As String =
"Hidden-team game (The Resistance, Avalon, Secret Hitler-like missions). Some players are secretly on the evil team. Each turn the leader picks a team for a mission, " &
"everybody votes on it; if most approve, the team members secretly play success or fail (only evil players may fail). A mission with fails enough fails. " &
"The good team wins with winMissions successful missions, the evil team with winMissions failed ones (or after maxRejects rejected teams in a row)." & vbLf &
"Parameters:" & vbLf &
"- minPlayers, maxPlayers (4-10). winMissions (2-5). maxRejects (0 = no limit, else 3-7). failsNeeded: fail cards that make a mission fail (1-2)." & vbLf &
"- evilByPlayers: number of evil players for each player count, e.g. {""5"": 2, ""6"": 2, ""7"": 3}." & vbLf &
"- teamSmall, teamLarge: mission team size with up to 5 players / with more (2-5)." & vbLf &
"- goodEn/goodEl, evilEn/evilEl: names of the two teams; missionEn/missionEl: what a mission is called." & vbLf &
"- music."
    Private Const TeamsSchema As String = "{`type`:`object`,`properties`:{`minPlayers`:{`type`:`integer`},`maxPlayers`:{`type`:`integer`},`winMissions`:{`type`:`integer`},`maxRejects`:{`type`:`integer`},`failsNeeded`:{`type`:`integer`}," &
        "`evilByPlayers`:{`type`:`object`},`teamSmall`:{`type`:`integer`},`teamLarge`:{`type`:`integer`},`goodEn`:{`type`:`string`},`goodEl`:{`type`:`string`},`evilEn`:{`type`:`string`},`evilEl`:{`type`:`string`}," &
        "`missionEn`:{`type`:`string`},`missionEl`:{`type`:`string`},`music`:{`type`:`string`}},`required`:[`minPlayers`,`maxPlayers`,`winMissions`]}"
    Private Const TeamsExample As String = "{`minPlayers`:5,`maxPlayers`:10,`winMissions`:3,`maxRejects`:5,`failsNeeded`:1,`evilByPlayers`:{`5`:2,`6`:2,`7`:3,`8`:3,`9`:3,`10`:4},`teamSmall`:2,`teamLarge`:3," &
        "`goodEn`:`Resistance`,`goodEl`:`Αντίσταση`,`evilEn`:`Spies`,`evilEl`:`Κατάσκοποι`,`missionEn`:`mission`,`missionEl`:`αποστολή`,`music`:`mystery`}"

    Private Shared Sub TeamsProblems(p As Dictionary(Of String, Object), r As List(Of String))
        If Int(p, "maxPlayers", 10, 1, 99) < 4 Then r.Add("A hidden-team game needs at least 4 players (maxPlayers).")
    End Sub

    Private Shared Function TeamsNormalize(p As Dictionary(Of String, Object)) As Dictionary(Of String, Object)
        Dim o As New Dictionary(Of String, Object)
        Dim pl = Players(p, 4, 10, 5, 10)
        o("minPlayers") = CDbl(pl.Item1) : o("maxPlayers") = CDbl(pl.Item2)
        o("winMissions") = CDbl(Int(p, "winMissions", 3, 2, 5))
        Dim mr = Int(p, "maxRejects", 5, 0, 7)
        o("maxRejects") = CDbl(If(mr > 0 AndAlso mr < 3, 3, mr))
        o("failsNeeded") = CDbl(Int(p, "failsNeeded", 1, 1, 2))
        Dim ev As New Dictionary(Of String, Object)
        Dim src = Json.Obj(Json.GetV(p, "evilByPlayers"))
        For n = pl.Item1 To pl.Item2
            Dim k = n.ToString(CultureInfo.InvariantCulture)
            Dim def = Math.Max(1, CInt(Math.Round(n / 3.0)))
            Dim v = If(src IsNot Nothing AndAlso src.ContainsKey(k), CInt(AsNum(src(k), def)), def)
            ev(k) = CDbl(Math.Max(1, Math.Min((n - 1) \ 2, v)))
        Next
        o("evilByPlayers") = ev
        o("teamSmall") = CDbl(Int(p, "teamSmall", 2, 2, 4)) : o("teamLarge") = CDbl(Int(p, "teamLarge", 3, 2, 5))
        o("goodEn") = Str(p, "goodEn", "Loyal") : o("goodEl") = Str(p, "goodEl", Str(p, "goodEn", "Πιστοί"))
        o("evilEn") = Str(p, "evilEn", "Traitors") : o("evilEl") = Str(p, "evilEl", Str(p, "evilEn", "Προδότες"))
        o("missionEn") = Str(p, "missionEn", "mission") : o("missionEl") = Str(p, "missionEl", Str(p, "missionEn", "αποστολή"))
        o("music") = OneOf(p, "music", {"calm", "medieval", "war", "pirate", "mystery", "jazz", "tango", "epic"}, "mystery")
        Return o
    End Function

    Private Shared Function TeamsGenerate(p As Dictionary(Of String, Object)) As Dictionary(Of String, Object)
        Dim mn = CInt(Json.Num(p, "minPlayers")), mx = CInt(Json.Num(p, "maxPlayers"))
        Dim ev = Json.Obj(p("evilByPlayers"))
        Dim win = CInt(Json.Num(p, "winMissions")), rej = CInt(Json.Num(p, "maxRejects")), need = CInt(Json.Num(p, "failsNeeded"))
        Dim small = CInt(Json.Num(p, "teamSmall")), large = CInt(Json.Num(p, "teamLarge"))
        Dim gEn = Str(p, "goodEn"), gEl = Str(p, "goodEl"), eEn = Str(p, "evilEn"), eEl = Str(p, "evilEl"), mEn = Str(p, "missionEn"), mEl = Str(p, "missionEl")
        Dim evilCnt As New Dictionary(Of String, Object), goodCnt As New Dictionary(Of String, Object)
        For n = mn To mx
            Dim k = n.ToString(CultureInfo.InvariantCulture)
            evilCnt(k) = ev(k) : goodCnt(k) = CDbl(n - CInt(Json.Num(ev, k)))
        Next
        evilCnt("default") = ev(mn.ToString(CultureInfo.InvariantCulture)) : goodCnt("default") = goodCnt(mn.ToString(CultureInfo.InvariantCulture))
        Dim g As New Dictionary(Of String, Object)
        g("players") = Json.NewObj("min", CDbl(mn), "max", CDbl(mx))
        g("theme") = Json.NewObj("music", Str(p, "music", "mystery"), "bg", "#1f1f2b", "accent", "#c94c4c")
        g("vars") = Json.NewObj("wins", Json.NewObj("start", 0.0, "label", Tx("Missions won", "Επιτυχημένες"), "show", True),
                                "fails", Json.NewObj("start", 0.0, "label", Tx("Missions failed", "Αποτυχημένες"), "show", True),
                                "rejects", Json.NewObj("start", 0.0, "label", Tx("Rejected teams", "Απορρίψεις"), "show", rej > 0),
                                "leader", 0.0)
        g("playerVars") = Json.NewObj("evil", Json.NewObj("start", False, "hidden", True, "label", Tx(eEn, eEl), "icon", "🕵", "flag", True))
        g("zones") = NewList(Json.NewObj("id", "roles", "scope", "shared", "show", "count", "hidden", True),
                             Json.NewObj("id", "role", "scope", "player", "show", "owner", "layout", "row", "label", Tx("Your team", "Η ομάδα σου")))
        g("cards") = NewList(
            Json.NewObj("id", "evil", "name", Tx(eEn, eEl), "count", evilCnt, "color", "#7a2e2e", "props", Json.NewObj("evil", True), "zone", "roles",
                        "text", Tx("Make the " & mEn & "s fail. Do not get caught.", "Κάνε τις " & mEl & " να αποτύχουν. Μην σε πιάσουν.")),
            Json.NewObj("id", "good", "name", Tx(gEn, gEl), "count", goodCnt, "color", "#2e5a7a", "props", Json.NewObj("evil", False), "zone", "roles",
                        "text", Tx("Make the " & mEn & "s succeed.", "Κάνε τις " & mEl & " να πετύχουν.")))
        g("setup") = NewList(Json.NewObj("op", "shuffle", "zone", "roles"), Json.NewObj("op", "deal", "from", "roles", "to", "role", "count", 1.0),
                             Json.NewObj("op", "forEach", "list", "players()", "as", "p", "do", NewList(Json.NewObj("op", "set", "pvar", "evil", "of", "p", "value", "first(zone('role', p)).evil"))),
                             Json.NewObj("op", "set", "var", "leader", "value", "rand(playerCount)"))
        Dim turn As New List(Of Object)
        turn.Add(Json.NewObj("op", "let", "name", "size", "value", "playerCount <= 5 ? " & small & " : " & large))
        turn.Add(Json.NewObj("op", "choose", "player", "leader", "kind", "players", "list", "players()", "min", "size", "max", "size", "as", "team",
                             "prompt", Tx("You lead: choose {size} players for the " & mEn, "Είσαι αρχηγός: διάλεξε {size} παίκτες για την " & mEl),
                             "bot", "pv(me, 'evil') ? (pv(it, 'evil') ? 1 : 0.5) : (it == me ? 1 : 0.6)"))
        turn.Add(Json.NewObj("op", "log", "text", Tx("{p:leader} picks {p:team} for the " & mEn, "Ο {p:leader} διαλέγει τους {p:team} για την " & mEl)))
        turn.Add(Json.NewObj("op", "choose", "players", "players()", "kind", "option", "as", "votes", "prompt", Tx("Vote on the team {p:team}", "Ψήφισε την ομάδα {p:team}"),
                             "bot", "it == 'yes' ? (contains(team, me) || pv(me, 'evil') ? 1 : 0.6) : 0.5",
                             "options", NewList(Json.NewObj("id", "yes", "label", Tx("Approve", "Υπέρ")), Json.NewObj("id", "no", "label", Tx("Reject", "Κατά")))))
        turn.Add(Json.NewObj("op", "let", "name", "yes", "value", "count(players(), p => votes[p] == 'yes')"))
        turn.Add(Json.NewObj("op", "log", "text", Tx("{yes} of {playerCount} approve", "{yes} από {playerCount} υπέρ")))
        Dim rejectOps = NewList(Json.NewObj("op", "log", "text", Tx("The team is rejected", "Η ομάδα απορρίπτεται")))
        If rej > 0 Then rejectOps.Add(Json.NewObj("op", "add", "var", "rejects", "value", 1.0))
        turn.Add(Json.NewObj("op", "if", "cond", "yes * 2 > playerCount", "then", NewList(
            Json.NewObj("op", "set", "var", "rejects", "value", 0.0),
            Json.NewObj("op", "choose", "players", "team", "kind", "option", "as", "played", "prompt", Tx("The " & mEn & ": play your card secretly", "Η " & mEl & ": παίξε κρυφά την κάρτα σου"),
                        "bot", "it == 'fail' ? (pv(me, 'evil') ? 0.8 : 0) : 0.5",
                        "options", NewList(Json.NewObj("id", "success", "label", Tx("Success", "Επιτυχία")), Json.NewObj("id", "fail", "label", Tx("Fail", "Αποτυχία"), "if", "me.evil"))),
            Json.NewObj("op", "let", "name", "nf", "value", "count(team, p => played[p] == 'fail')"),
            Json.NewObj("op", "if", "cond", "nf >= " & need,
                        "then", NewList(Json.NewObj("op", "add", "var", "fails", "value", 1.0), Json.NewObj("op", "log", "text", Tx("The " & mEn & " fails ({nf} fail card(s))", "Η " & mEl & " αποτυγχάνει ({nf} κάρτες αποτυχίας)"))),
                        "else", NewList(Json.NewObj("op", "add", "var", "wins", "value", 1.0), Json.NewObj("op", "log", "text", Tx("The " & mEn & " succeeds", "Η " & mEl & " πετυχαίνει"))))),
            "else", rejectOps))
        turn.Add(Json.NewObj("op", "set", "var", "leader", "value", "(leader + 1) % playerCount"))
        g("turn") = turn
        Dim evilWins = "fails >= " & win & If(rej > 0, " || rejects >= " & rej, "")
        g("end") = Json.NewObj("when", "wins >= " & win & " || " & evilWins & " || turnNo >= 60",
                               "winners", "wins >= " & win & " ? filter(players(), p => !p.evil) : filter(players(), p => p.evil)")
        g("bot") = Json.NewObj("eval", "0.5")
        g("rulesText") = Tx("Some players are secretly " & eEn & ". Each turn the leader picks a team, everybody votes, and the team plays Success or Fail in secret (only " & eEn & " may fail). " &
                            win & " successful " & mEn & "s: the " & gEn & " win; " & win & " failed ones" & If(rej > 0, " or " & rej & " rejected teams in a row", "") & ": the " & eEn & " win.",
                            "Μερικοί παίκτες είναι κρυφά " & eEl & ". Κάθε σειρά ο αρχηγός διαλέγει ομάδα, όλοι ψηφίζουν και η ομάδα παίζει κρυφά Επιτυχία ή Αποτυχία. " &
                            win & " επιτυχίες: νικούν οι " & gEl & "· " & win & " αποτυχίες: νικούν οι " & eEl & ".")
        Return g
    End Function
End Class
