Option Strict On
Option Infer On
Imports System.IO
Imports System.Text.RegularExpressions

''' <summary>One kind of card in the Game Maker.</summary>
Public Class DesignCard
    Public NameEn As String = ""
    Public NameEl As String = ""
    Public Count As Integer = 1
    Public Value As Integer = 0
    Public Colour As String = ""
    Public Image As String = ""
    Public Effect As String = "none"
    Public N As Integer = 1
    Public TextEn As String = ""
    Public TextEl As String = ""
    ''' <summary>Names of cards that force this card to be played when both are in the hand (the Countess rule).</summary>
    Public MustPlayWith As New List(Of String)
    ''' <summary>Copies by number of players, e.g. {"5": 2} (others: Count).</summary>
    Public CountByPlayers As New Dictionary(Of String, Integer)
    ''' <summary>Effect "custom": what the card must do, in words, and the rules ops the AI wrote for it.</summary>
    Public CustomText As String = ""
    Public Ops As List(Of Object)
    ''' <summary>Value used only when hands are compared at the end of a round (e.g. 9.5 for a Princess that beats a 9). Nothing = its value.</summary>
    Public EndValue As Double? = Nothing
    ''' <summary>Added to its owner's hand value at the end of a round for each copy in front of them (the Count: +1).</summary>
    Public EndBonus As Double = 0
    ''' <summary>Effect "trap": names of the cards it answers (empty = every guessing card).</summary>
    Public TrapFrom As New List(Of String)
End Class

''' <summary>A ready-made card effect: what the player sees in the Game Maker and the text printed on the card.</summary>
Public Class EffectInfo
    Public Id, Title, TextEn, TextEl As String
    Public UsesN As Boolean
    Public Styles As String = "" ' empty = every style; otherwise a list like "shed"
    Public Overrides Function ToString() As String
        Return Title
    End Function
End Class

''' <summary>The Game Maker's simple description of a game. It is turned into the full rules (game.json) by Compile().
''' Saved as design.json in the project.</summary>
Public Class GameDesign
    ' drawplay = draw then play one card (Love Letter) · shed = match the top card or draw (UNO / Crazy Eights)
    ' refill = play one card then refill your hand · dice = push-your-luck dice
    Public Style As String = "drawplay"
    Public MinPlayers As Integer = 2
    Public MaxPlayers As Integer = 4
    Public HandSize As Integer = 1
    Public DrawPerTurn As Integer = 1
    Public SetAside As Integer = 0
    Public MatchBy As String = "either" ' colour / value / either
    Public EndDeckEmpty As Boolean = True
    Public EndOneLeft As Boolean = True
    Public EndEmptyHand As Boolean = False
    Public EndPoints As Integer = 0
    Public Winner As String = "highCard"
    Public Rounds As Boolean = False
    Public TokensToWin As Integer = 3
    Public DiceCount As Integer = 1
    Public DiceSides As Integer = 6
    Public DiceBust As Integer = 1
    Public DiceGoal As Integer = 50
    Public RulesEn As String = ""
    Public RulesEl As String = ""
    Public Cards As New List(Of DesignCard)
    ''' <summary>Rounds to win by number of players, e.g. {"2": 7, "3": 5} (others: TokensToWin).</summary>
    Public TokensByPlayers As New Dictionary(Of String, Integer)
    ''' <summary>With exactly 2 players, this many more cards are set aside face up at the start of each round.</summary>
    Public FaceUpTwoPlayers As Integer = 0
    ''' <summary>Extra player variables and round-end ops for custom card abilities (written by the AI in the rules format).</summary>
    Public ExtraPlayerVars As New Dictionary(Of String, Object)
    Public RoundEndOps As List(Of Object)

    Public Shared ReadOnly Effects As EffectInfo() = {
        E("none", "No effect", "", "", False),
        E("custom", "Something else (the AI writes it from the card text)", "", "", False),
        E("draw", "Draw cards", "Draw {n} card(s).", "Τράβηξε {n} κάρτα/ες.", True),
        E("points", "Gain points", "Gain {n} point(s).", "Κέρδισε {n} πόντο/ους.", True),
        E("othersLose", "Every other player loses points", "Every other player loses {n} point(s).", "Κάθε άλλος παίκτης χάνει {n} πόντο/ους.", True),
        E("stealPoints", "Take points from a player", "Take {n} point(s) from another player.", "Πάρε {n} πόντο/ους από άλλον παίκτη.", True),
        E("peek", "Look at a player's hand", "Look at another player's hand.", "Δες το χέρι ενός άλλου παίκτη.", False),
        E("swap", "Swap hands with a player", "Trade the card(s) in your hand with another player still in the round.", "Αντάλλαξε το χέρι σου με άλλον παίκτη που είναι ακόμα στον γύρο.", False),
        E("guess", "Guess a card: if right, the player is out", "Name a card and choose a player. If they have it, they are out.", "Ονόμασε μια κάρτα και διάλεξε παίκτη. Αν την έχει, αποκλείεται.", False),
        E("guessNumber", "Guess a number: if right, the player is out", "Choose a player and name a number (other than {v}). If that player has that number in their hand, that player is knocked out of the round.", "Διάλεξε παίκτη και πες έναν αριθμό (όχι το {v}). Αν έχει κάρτα με αυτόν τον αριθμό, αποκλείεται από τον γύρο.", False),
        E("compare", "Compare hands: lower value is out", "Compare hands with another player. The lower value is out.", "Σύγκρινε χέρια με άλλον παίκτη. Η μικρότερη αξία αποκλείεται.", False),
        E("protect", "Protection until your next turn", "Until your next turn, other players' cards cannot choose you.", "Μέχρι τον επόμενο γύρο σου, οι κάρτες των άλλων δεν μπορούν να σε διαλέξουν.", False),
        E("discardDraw", "A player discards their hand and draws", "Choose one player still in the round (also you). They discard their hand without its effect (a discarded Princess-type card still knocks them out) and draw a new card (the set-aside card if the deck is empty).", "Διάλεξε παίκτη που είναι στον γύρο (και εσένα). Πετάει το χέρι του χωρίς το αποτέλεσμά του (μια κάρτα που αποκλείει όταν πεταχτεί, τον αποκλείει) και τραβάει νέα κάρτα (την παραμερισμένη αν τελείωσε η τράπουλα).", False),
        E("outIfPlayed", "If this card is played or discarded, you are out", "If you discard this card — no matter how or why, also because of another card — you are knocked out of the round (the rest of that other card's effect does not happen).", "Αν πετάξεις αυτή την κάρτα — με οποιονδήποτε τρόπο, και λόγω άλλης κάρτας — αποκλείεσαι από τον γύρο (το υπόλοιπο της άλλης κάρτας δεν γίνεται).", False),
        E("compareHigh", "Compare hands: HIGHER value is out", "Compare hands with another player. The higher value is out.", "Σύγκρινε χέρια με άλλον παίκτη. Η μεγαλύτερη αξία αποκλείεται.", False),
        E("guessToken", "Guess a number: if right, YOU gain a token (the player may redraw)", "Choose a player and name a number. If that player has it, you gain a token (enough tokens: you win at once), and that player may discard their card and draw a new one.", "Διάλεξε παίκτη και πες αριθμό. Αν τον έχει, κερδίζεις πόντο (με αρκετούς κερδίζεις αμέσως) και εκείνος μπορεί να πετάξει την κάρτα του και να τραβήξει νέα.", False),
        E("forceTarget", "Choose a player: the next card must choose them", "Choose a player (also you). The next card played that chooses players must choose that player.", "Διάλεξε παίκτη (και εσένα). Η επόμενη κάρτα που διαλέγει παίκτες πρέπει να διαλέξει αυτόν.", False),
        E("peekUpTo", "Look at the hands of up to n players", "Look at the hands of 1 to {n} other players.", "Δες τα χέρια 1 έως {n} άλλων παικτών.", True),
        E("switchTwo", "Two players switch hands (you may look at one)", "Choose 2 players (also you) who switch hands; then you may look at one of those hands.", "Διάλεξε 2 παίκτες (και εσένα) που αλλάζουν χέρια· μετά μπορείς να δεις ένα από τα δύο.", False),
        E("betWinner", "Bet on the round's winner: token if right", "Choose another player. If they win this round, you gain a token.", "Διάλεξε άλλον παίκτη. Αν κερδίσει τον γύρο, κερδίζεις πόντο.", False),
        E("tokenWhenOut", "Token if you are knocked out with this in front of you", "No effect when played. If you are knocked out of the round while this card is in front of you, you gain a token.", "Κανένα αποτέλεσμα όταν παίζεται. Αν αποκλειστείς ενώ η κάρτα είναι μπροστά σου, κερδίζεις πόντο.", False),
        E("trap", "Trap: whoever chooses you with a guessing card is out", "Works from your hand: if another player chooses you with a guessing card, that player is out instead; show this card, discard it and draw a new one.", "Λειτουργεί από το χέρι σου: αν άλλος παίκτης σε διαλέξει με κάρτα που μαντεύει, αποκλείεται εκείνος· δείξε την κάρτα, πέτα την και τράβα νέα.", False),
        E("give", "Give a card to a player", "Give a card from your hand to another player.", "Δώσε μια κάρτα από το χέρι σου σε άλλον παίκτη.", False),
        E("stealCard", "Take a random card from a player", "Take a random card from another player's hand.", "Πάρε μια τυχαία κάρτα από το χέρι άλλου παίκτη.", False),
        E("discardRandom", "A player discards a random card", "Another player discards a random card from their hand.", "Ένας άλλος παίκτης πετάει μια τυχαία κάρτα από το χέρι του.", False),
        E("nextDraws", "Next player draws cards", "The next player draws {n} card(s).", "Ο επόμενος παίκτης τραβάει {n} κάρτα/ες.", True),
        E("allDraw", "Every other player draws cards", "Every other player draws {n} card(s).", "Κάθε άλλος παίκτης τραβάει {n} κάρτα/ες.", True),
        E("skip", "Next player loses their turn", "The next player loses their turn.", "Ο επόμενος παίκτης χάνει τη σειρά του.", False),
        E("reverse", "Reverse the direction of play", "Reverse the direction of play.", "Αλλάζει η φορά του παιχνιδιού.", False),
        E("extraTurn", "Play again", "Take another turn.", "Παίξε ξανά.", False),
        E("wild", "Wild: play on anything and choose the colour", "Play it on any card and choose the new colour.", "Παίζεται πάνω σε οποιαδήποτε κάρτα· διάλεξε το νέο χρώμα.", False, "shed")}

    Public Shared ReadOnly Winners As String()() = {
        New String() {"highCard", "Highest card in hand"},
        New String() {"lastStanding", "Last player not out"},
        New String() {"mostPoints", "Most points"},
        New String() {"fewestPoints", "Fewest points"},
        New String() {"emptyHand", "First to empty their hand"},
        New String() {"fewestCards", "Fewest cards in hand"},
        New String() {"handHigh", "Highest total value in hand"},
        New String() {"handLow", "Lowest total value in hand"},
        New String() {"collected", "Most cards collected (won pile)"}}

    Private Shared Function E(id As String, title As String, en As String, el As String, usesN As Boolean, Optional styles As String = "") As EffectInfo
        Return New EffectInfo With {.Id = id, .Title = title, .TextEn = en, .TextEl = el, .UsesN = usesN, .Styles = styles}
    End Function

    Public Shared Function Effect(id As String) As EffectInfo
        Return If(Effects.FirstOrDefault(Function(x) x.Id = id), Effects(0))
    End Function

    ' ---------------- load / save ----------------
    Public Shared Function Load(file As String) As GameDesign
        Return FromJson(Json.Obj(Json.Parse(IO.File.ReadAllText(file))))
    End Function

    Public Shared Function FromJson(d As Dictionary(Of String, Object)) As GameDesign
        If d Is Nothing Then Throw New Exception("The design is empty.")
        Dim g As New GameDesign()
        g.Style = Json.Str(d, "style", g.Style)
        g.MinPlayers = CInt(Json.Num(d, "minPlayers", 2)) : g.MaxPlayers = CInt(Json.Num(d, "maxPlayers", 4))
        g.HandSize = CInt(Json.Num(d, "handSize", 1)) : g.DrawPerTurn = CInt(Json.Num(d, "drawPerTurn", 1)) : g.SetAside = CInt(Json.Num(d, "setAside", 0))
        g.MatchBy = Json.Str(d, "matchBy", "either")
        Dim en = Json.Obj(Json.GetV(d, "end"))
        g.EndDeckEmpty = B(en, "deckEmpty", True) : g.EndOneLeft = B(en, "oneLeft", True) : g.EndEmptyHand = B(en, "emptyHand", False) : g.EndPoints = CInt(Json.Num(en, "points", 0))
        g.Winner = Json.Str(d, "winner", "highCard")
        g.Rounds = B(d, "rounds", False) : g.TokensToWin = CInt(Json.Num(d, "tokensToWin", 3))
        Dim di = Json.Obj(Json.GetV(d, "dice"))
        g.DiceCount = CInt(Json.Num(di, "count", 1)) : g.DiceSides = CInt(Json.Num(di, "sides", 6)) : g.DiceBust = CInt(Json.Num(di, "bust", 1)) : g.DiceGoal = CInt(Json.Num(di, "goal", 50))
        g.RulesEn = Json.Str(d, "rulesEn") : g.RulesEl = Json.Str(d, "rulesEl")
        Dim cl = Json.Arr(Json.GetV(d, "cards"))
        If cl IsNot Nothing Then
            For Each o In cl
                Dim c = Json.Obj(o)
                g.Cards.Add(New DesignCard With {.NameEn = Json.Str(c, "nameEn"), .NameEl = Json.Str(c, "nameEl"), .Count = CInt(Json.Num(c, "count", 1)),
                    .Value = CInt(Json.Num(c, "value", 0)), .Colour = Json.Str(c, "colour"), .Image = Json.Str(c, "image"), .Effect = Json.Str(c, "effect", "none"),
                    .N = CInt(Json.Num(c, "n", 1)), .TextEn = Json.Str(c, "textEn"), .TextEl = Json.Str(c, "textEl"),
                    .CustomText = Json.Str(c, "customText"), .Ops = Json.Arr(Json.GetV(c, "ops")),
                    .MustPlayWith = If(Json.Arr(Json.GetV(c, "mustPlayWith")), New List(Of Object)).Select(Function(x) CStr(x)).Where(Function(x) x.Trim() <> "").ToList(),
                    .CountByPlayers = IntMap(Json.Obj(Json.GetV(c, "countByPlayers"))),
                    .EndValue = If(TypeOf Json.GetV(c, "endValue") Is Double, CType(CDbl(Json.GetV(c, "endValue")), Double?), Nothing),
                    .EndBonus = Json.Num(c, "endBonus", 0),
                    .TrapFrom = If(Json.Arr(Json.GetV(c, "trapFrom")), New List(Of Object)).Select(Function(x) CStr(x)).Where(Function(x) x.Trim() <> "").ToList()})
                ' "count 1, from 5 players: 1" says nothing new — it means the card is used only from 5 players on
                Dim dc = g.Cards(g.Cards.Count - 1)
                If dc.CountByPlayers.Count > 0 AndAlso dc.Count > 0 AndAlso dc.CountByPlayers.Values.All(Function(v) v = dc.Count) AndAlso
                   dc.CountByPlayers.Keys.Select(Function(k) CInt(k)).Min() > g.MinPlayers Then dc.Count = 0
            Next
        End If
        ' "1 copy, and 1 copy from 5 players" can only mean "1 copy, but only from 5 players on" (the AI often writes it so):
        ' without this the expansion cards were in every game (e.g. Love Letter Premium's 5–8 player cards with 2 players)
        ' "fromPlayers": the card is used only from that number of players on (the AI finds this easier to say)
        If cl IsNot Nothing Then
            For i = 0 To Math.Min(cl.Count, g.Cards.Count) - 1
                Dim fp = CInt(Json.Num(Json.Obj(cl(i)), "fromPlayers", 0))
                Dim c = g.Cards(i)
                If fp > g.MinPlayers Then
                    If Not c.CountByPlayers.Keys.Any(Function(k) CInt(k) <= fp) Then c.CountByPlayers(fp.ToString()) = Math.Max(1, c.Count)
                    c.Count = 0
                End If
            Next
        End If
        For Each c In g.Cards
            If c.CountByPlayers.Count > 0 AndAlso c.Count > 0 AndAlso c.CountByPlayers.Values.All(Function(v) v = c.Count) AndAlso
               c.CountByPlayers.Keys.Select(Function(k) CInt(k)).Min() > g.MinPlayers Then c.Count = 0
        Next
        g.TokensByPlayers = IntMap(Json.Obj(Json.GetV(d, "tokensByPlayers")))
        g.FaceUpTwoPlayers = CInt(Json.Num(d, "faceUpTwoPlayers", 0))
        g.ExtraPlayerVars = If(Json.Obj(Json.GetV(d, "extraPlayerVars")), New Dictionary(Of String, Object))
        g.RoundEndOps = Json.Arr(Json.GetV(d, "roundEndOps"))
        Return g
    End Function

    Private Shared Function IntMap(d As Dictionary(Of String, Object)) As Dictionary(Of String, Integer)
        Dim r As New Dictionary(Of String, Integer)
        If d Is Nothing Then Return r
        For Each kv In d
            Dim n As Integer
            If Integer.TryParse(kv.Key, n) AndAlso (TypeOf kv.Value Is Double OrElse TypeOf kv.Value Is Integer) Then r(n.ToString()) = Math.Max(0, CInt(Convert.ToDouble(kv.Value)))
        Next
        Return r
    End Function

    Private Shared Function MapToJson(m As Dictionary(Of String, Integer)) As Dictionary(Of String, Object)
        Return m.ToDictionary(Function(kv) kv.Key, Function(kv) CObj(CDbl(kv.Value)))
    End Function

    Private Shared Function B(d As Dictionary(Of String, Object), k As String, def As Boolean) As Boolean
        Dim v = Json.GetV(d, k)
        Return If(TypeOf v Is Boolean, CBool(v), def)
    End Function

    Public Sub Save(file As String)
        IO.File.WriteAllText(file, Json.Stringify(ToJson()))
    End Sub

    Public Function ToJson() As Dictionary(Of String, Object)
        Dim cl As New List(Of Object)
        For Each c In Cards
            Dim cj = Json.NewObj("nameEn", c.NameEn, "nameEl", c.NameEl, "count", CDbl(c.Count), "value", CDbl(c.Value), "colour", c.Colour, "image", c.Image,
                               "effect", c.Effect, "n", CDbl(c.N), "textEn", c.TextEn, "textEl", c.TextEl)
            If c.MustPlayWith.Count > 0 Then cj("mustPlayWith") = c.MustPlayWith.Cast(Of Object).ToList()
            If c.CountByPlayers.Count > 0 Then cj("countByPlayers") = MapToJson(c.CountByPlayers)
            If c.CustomText <> "" Then cj("customText") = c.CustomText
            If c.Ops IsNot Nothing Then cj("ops") = c.Ops
            If c.EndValue.HasValue Then cj("endValue") = c.EndValue.Value
            If c.EndBonus <> 0 Then cj("endBonus") = c.EndBonus
            If c.TrapFrom.Count > 0 Then cj("trapFrom") = c.TrapFrom.Cast(Of Object).ToList()
            cl.Add(cj)
        Next
        Dim d = Json.NewObj("format", "bgs-design-1", "style", Style, "minPlayers", CDbl(MinPlayers), "maxPlayers", CDbl(MaxPlayers), "handSize", CDbl(HandSize),
                            "drawPerTurn", CDbl(DrawPerTurn), "setAside", CDbl(SetAside), "matchBy", MatchBy,
                            "end", Json.NewObj("deckEmpty", EndDeckEmpty, "oneLeft", EndOneLeft, "emptyHand", EndEmptyHand, "points", CDbl(EndPoints)),
                            "winner", Winner, "rounds", Rounds, "tokensToWin", CDbl(TokensToWin),
                            "dice", Json.NewObj("count", CDbl(DiceCount), "sides", CDbl(DiceSides), "bust", CDbl(DiceBust), "goal", CDbl(DiceGoal)),
                            "rulesEn", RulesEn, "rulesEl", RulesEl, "cards", cl)
        If TokensByPlayers.Count > 0 Then d("tokensByPlayers") = MapToJson(TokensByPlayers)
        If FaceUpTwoPlayers > 0 Then d("faceUpTwoPlayers") = CDbl(FaceUpTwoPlayers)
        If ExtraPlayerVars.Count > 0 Then d("extraPlayerVars") = ExtraPlayerVars
        If RoundEndOps IsNot Nothing AndAlso RoundEndOps.Count > 0 Then d("roundEndOps") = RoundEndOps
        Return d
    End Function

    ''' <summary>Plain-language problems the Game Maker shows before creating the rules.</summary>
    Public Function Problems() As List(Of String)
        Dim L As New List(Of String)
        If MinPlayers < 1 OrElse MaxPlayers < MinPlayers Then L.Add("Players: the smallest number must not be bigger than the largest.")
        If Style = "dice" Then
            If DiceGoal < 1 Then L.Add("Dice: the goal must be at least 1.")
            Return L
        End If
        If Cards.Count = 0 Then L.Add("Add at least one card (Cards table).")
        For Each c In Cards.Where(Function(x) {"guessToken", "betWinner", "tokenWhenOut"}.Contains(x.Effect))
            If Not Rounds Then L.Add("Card '" & c.NameEn & "' gives tokens: the game must be played in rounds (rounds = true).")
        Next
        For i = 0 To Cards.Count - 1
            If Cards(i).NameEn.Trim() = "" Then L.Add("Card " & (i + 1) & " has no name.")
            If Cards(i).Count < 1 AndAlso Cards(i).CountByPlayers.Values.DefaultIfEmpty(0).Max() < 1 Then L.Add("Card '" & Cards(i).NameEn & "': 'How many' must be at least 1.")
        Next
        Dim dupes = Cards.GroupBy(Function(c) c.NameEn.Trim().ToLowerInvariant()).Where(Function(g) g.Key <> "" AndAlso g.Count() > 1).Select(Function(g) g.Key).ToList()
        If dupes.Count > 0 Then L.Add("Two cards have the same name: " & String.Join(", ", dupes) & ". Give every kind of card its own name (use 'How many' for copies).")
        Dim total = Cards.Sum(Function(c) CopiesFor(c, MaxPlayers))
        Dim need = MaxPlayers * HandSize + SetAside + If(Style = "shed", 1, 0) + MaxPlayers
        If Cards.Count > 0 AndAlso total < need Then L.Add("There are only " & total & " cards, but " & MaxPlayers & " players need about " & need & ". Add cards or lower the hand size / players.")
        If Not (EndDeckEmpty OrElse EndOneLeft OrElse EndEmptyHand OrElse EndPoints > 0) Then L.Add("Choose at least one way for the game to end.")
        If Winner = "lastStanding" AndAlso Not Cards.Any(Function(c) {"guess", "guessNumber", "compare", "outIfPlayed", "discardDraw"}.Contains(c.Effect)) Then
            L.Add("'Last player not out' needs cards that put players out (guess, compare, 'you are out').")
        End If
        If (Winner = "mostPoints" OrElse Winner = "fewestPoints" OrElse EndPoints > 0) AndAlso Not Cards.Any(Function(c) {"points", "othersLose", "stealPoints"}.Contains(c.Effect)) AndAlso Not Cards.Any(Function(c) c.Value <> 0) Then
            L.Add("Points: no card gives points. Use the 'Gain points' effect, or give cards a value (playing a card then scores its value).")
        End If
        If Style = "shed" AndAlso Cards.All(Function(c) c.Colour.Trim() = "") AndAlso MatchBy <> "value" Then L.Add("Match by colour: give the cards a colour (red, blue …) in the Colour column.")
        Return L
    End Function

    ' ================= compiling to game.json =================
    Private Shared Function T(en As String, el As String) As Dictionary(Of String, Object)
        Return Json.NewObj("en", en, "el", If(String.IsNullOrWhiteSpace(el), en, el))
    End Function
    Private Shared Function Op(name As String, ParamArray kv() As Object) As Dictionary(Of String, Object)
        Dim d = Json.NewObj(kv)
        Dim r = Json.NewObj("op", name)
        For Each x In d : r(x.Key) = x.Value : Next
        Return r
    End Function
    Private Shared Function Ops(ParamArray o() As Object) As List(Of Object)
        Return o.Where(Function(x) x IsNot Nothing).ToList()
    End Function
    Private Shared Function Q(s As String) As String
        Return "'" & s.Replace("\", "\\").Replace("'", "\'") & "'"
    End Function

    Public Shared Function CardId(c As DesignCard, index As Integer) As String
        Dim s = Regex.Replace(c.NameEn.ToLowerInvariant().Normalize(Text.NormalizationForm.FormD), "[^a-z0-9]+", "_").Trim("_"c)
        If s = "" Then s = "card"
        Return "c" & (index + 1) & "_" & If(s.Length > 20, s.Substring(0, 20), s)
    End Function

    Public Function CardTextEn(c As DesignCard) As String
        If c.TextEn.Trim() <> "" Then Return c.TextEn
        Return Effect(c.Effect).TextEn.Replace("{n}", c.N.ToString()).Replace("{v}", c.Value.ToString())
    End Function
    Public Function CardTextEl(c As DesignCard) As String
        If c.TextEl.Trim() <> "" Then Return c.TextEl
        Return Effect(c.Effect).TextEl.Replace("{n}", c.N.ToString()).Replace("{v}", c.Value.ToString())
    End Function

    Private ReadOnly Property Uses(ParamArray ids() As String) As Boolean
        Get
            Return Cards.Any(Function(c) ids.Contains(c.Effect))
        End Get
    End Property

    ''' <summary>Builds the full game definition. theme/title/id come from the existing game.json (kept).</summary>
    ''' <summary>True when the ops read "chooser" or "by" (the names a reaction gets): then they belong in "onChosen",
    ''' run when another player chooses the card's holder (e.g. the Assassin against a Guard).</summary>
    Friend Shared Function IsReaction(ops As List(Of Object)) As Boolean
        If ops Is Nothing OrElse ops.Count = 0 Then Return False
        Dim found = False
        Dim walk As Action(Of Object) = Nothing
        walk = Sub(v As Object)
                   If found Then Return
                   Dim s = TryCast(v, String)
                   If s IsNot Nothing Then
                       If System.Text.RegularExpressions.Regex.IsMatch(System.Text.RegularExpressions.Regex.Replace(s, "'[^']*'", "''"), "(?<![\w$.])(chooser|by)(?![\w$])") Then found = True
                       Return
                   End If
                   Dim d = Json.Obj(v)
                   If d IsNot Nothing Then
                       For Each kv In d
                           ' words shown to players are not rules
                           If kv.Key = "text" OrElse kv.Key = "prompt" OrElse kv.Key = "label" OrElse kv.Key = "labels" OrElse kv.Key = "name" Then Continue For
                           walk(kv.Value)
                       Next
                       Return
                   End If
                   Dim l = Json.Arr(v)
                   If l IsNot Nothing Then
                       For Each x In l : walk(x) : Next
                   End If
               End Sub
        walk(ops)
        Return found
    End Function

    Public Function Compile(id As String, title As Dictionary(Of String, Object), theme As Dictionary(Of String, Object)) As Dictionary(Of String, Object)
        Dim g = CompileRaw(id, title, theme)
        ' the AI's card effects often name card types by their name ('guard') instead of their id ('c1_guard')
        RulesAutoFix.FixCardTypeNames(g)
        Return g
    End Function

    Private Function CompileRaw(id As String, title As Dictionary(Of String, Object), theme As Dictionary(Of String, Object)) As Dictionary(Of String, Object)
        Dim g As New Dictionary(Of String, Object)
        g("format") = "bgs-1"
        g("id") = id
        g("title") = title
        g("players") = Json.NewObj("min", CDbl(MinPlayers), "max", CDbl(MaxPlayers))
        g("theme") = If(theme, Json.NewObj("music", "calm", "bg", "#20263a", "accent", "#e3b04b", "cardRatio", 1.4))
        g("designedWith") = "Board Game Studio – Game Maker"
        If Style = "dice" Then Return CompileDice(g)

        Dim needPoints = Uses("points", "othersLose", "stealPoints") OrElse Winner = "mostPoints" OrElse Winner = "fewestPoints" OrElse EndPoints > 0
        Dim scoreByValue = needPoints AndAlso Not Uses("points", "othersLose", "stealPoints") ' playing a card scores its value
        Dim usesDir = Uses("reverse", "skip", "extraTurn")
        Dim refill = Not EndDeckEmpty
        ' where played/discarded cards go: draw&play keeps each player's played cards in front of them
        ' played cards stay in front of each player only when the deck is never reshuffled
        Dim perPlayerPile = Style = "drawplay" AndAlso EndDeckEmpty
        Dim pile = If(perPlayerPile, "played", "discard")
        Dim colours = Cards.Select(Function(c) c.Colour.Trim()).Where(Function(c) c <> "").Distinct(StringComparer.OrdinalIgnoreCase).ToList()

        ' ---- variables ----
        Dim pv As New Dictionary(Of String, Object)
        If Uses("protect") Then pv("protected") = Json.NewObj("start", False, "label", T("Protected", "Προστατευμένος"), "icon", "🛡", "flag", True)
        If needPoints Then pv("points") = Json.NewObj("start", 0.0, "label", T("Points", "Πόντοι"), "icon", "★")
        If Rounds Then pv("tokens") = Json.NewObj("start", 0.0, "label", T("Rounds won", "Νίκες γύρων"), "icon", "🏆")
        If Uses("betWinner") Then pv("betOn") = Json.NewObj("start", Nothing, "hidden", True)
        For Each kv In ExtraPlayerVars
            If Not pv.ContainsKey(kv.Key) Then pv(kv.Key) = kv.Value
        Next
        If pv.Count > 0 Then g("playerVars") = pv
        Dim gv As New Dictionary(Of String, Object)
        If usesDir Then gv("dir") = Json.NewObj("start", 1.0, "hidden", True) : gv("skip") = Json.NewObj("start", 0.0, "hidden", True) : gv("again") = Json.NewObj("start", 0.0, "hidden", True)
        If Style = "shed" Then gv("colour") = Json.NewObj("start", "", "label", T("Colour", "Χρώμα"), "show", True)
        If Rounds Then gv("goal") = Json.NewObj("start", CDbl(TokensToWin), "label", T("Rounds to win", "Γύροι για νίκη"), "show", True)
        If FaceUpTwoPlayers > 0 Then gv("asideUpCount") = Json.NewObj("start", 0.0, "hidden", True)
        If EndPoints > 0 Then gv("target") = Json.NewObj("start", CDbl(EndPoints), "label", T("Points to win", "Πόντοι για νίκη"), "show", True)
        If Uses("forceTarget") Then gv("forceTarget") = Json.NewObj("start", Nothing, "hidden", True)
        gv("rt") = Json.NewObj("start", 0.0, "hidden", True) ' turn number when the round started (safety limit)
        g("vars") = gv

        ' ---- zones ----
        Dim deck = Json.NewObj("id", "deck", "scope", "shared", "show", "count", "label", T("Deck", "Τράπουλα"))
        If refill AndAlso Not perPlayerPile Then deck("refillFrom") = "discard" : deck("refillKeepTop") = Style = "shed"
        Dim zones As New List(Of Object) From {deck}
        If perPlayerPile Then
            zones.Add(Json.NewObj("id", "played", "scope", "player", "show", "all", "layout", "row", "label", T("Played", "Παιγμένες")))
            ' a hidden shared discard is still useful for refills
            zones.Add(Json.NewObj("id", "discard", "scope", "shared", "show", "all", "layout", "pile", "hidden", True))
        Else
            zones.Add(Json.NewObj("id", "discard", "scope", "shared", "show", "all", "layout", "pile", "label", T("Discard pile", "Στοίβα")))
        End If
        If SetAside > 0 Then zones.Add(Json.NewObj("id", "aside", "scope", "shared", "show", "count", "label", T("Set aside", "Στην άκρη")))
        If FaceUpTwoPlayers > 0 Then zones.Add(Json.NewObj("id", "asideUp", "scope", "shared", "show", "all", "layout", "row", "label", T("Set aside (face up)", "Στην άκρη (ανοιχτές)")))
        zones.Add(Json.NewObj("id", "hand", "scope", "player", "show", "owner", "layout", "hand", "label", T("Hand", "Χέρι")))
        g("zones") = zones
        g("startZone") = "deck"

        ' ---- cards ----
        Dim ids = Cards.Select(Function(c, i) CardId(c, i)).ToList()
        Dim cl As New List(Of Object)
        For i = 0 To Cards.Count - 1
            Dim c = Cards(i)
            Dim props = Json.NewObj("value", CDbl(c.Value))
            If c.Colour.Trim() <> "" Then props("colour") = c.Colour.Trim()
            If c.Effect = "outIfPlayed" Then props("outIfPlayed") = True
            If c.Effect = "wild" Then props("wild") = True
            If c.EndValue.HasValue Then props("endValue") = c.EndValue.Value
            If c.EndBonus <> 0 Then props("endBonus") = c.EndBonus
            Dim cnt As Object = CDbl(Math.Max(1, c.Count))
            If c.CountByPlayers.Count > 0 Then
                Dim cm = MapToJson(c.CountByPlayers)
                ' 0 is allowed here: a card used only with more players (e.g. from 5 players on)
                cm("default") = CDbl(Math.Max(0, c.Count))
                ' counts for every player number from the smallest listed upwards (the engine matches exact numbers)
                Dim keys = c.CountByPlayers.Keys.Select(Function(k1) CInt(k1)).OrderBy(Function(k1) k1).ToList()
                For np = keys(0) To Math.Max(keys(0), MaxPlayers)
                    Dim npl = np
                    Dim at = keys.Where(Function(k1) k1 <= npl).Max()
                    cm(np.ToString()) = CDbl(c.CountByPlayers(at.ToString()))
                Next
                cnt = cm
            End If
            Dim cd = Json.NewObj("id", ids(i), "name", T(c.NameEn.Trim(), c.NameEl.Trim()), "count", cnt, "props", props)
            If c.Image <> "" Then cd("image") = c.Image
            Dim css = CssColour(c.Colour)
            If c.Image = "" AndAlso css <> "" Then cd("color") = css ' text-only cards get their colour
            Dim te = CardTextEn(c), tl = CardTextEl(c)
            If te <> "" Then cd("text") = T(te, tl)
            Dim fx = If(c.Effect = "custom", If(c.Ops, New List(Of Object)), EffectOps(c, ids(i), ids, pile, perPlayerPile, colours))
            If fx.Count > 0 Then cd(If(c.Effect = "custom" AndAlso IsReaction(fx), "onChosen", "onPlay")) = fx
            For Each kv In ExtraEvents(c, ids(i), ids, pile, perPlayerPile, colours)
                cd(kv.Key) = kv.Value
            Next
            ' what the card does in this game (hold a card in the app to see it)
            Dim ruleEn As String, ruleEl As String
            If c.Effect = "custom" Then
                ruleEn = If(c.Ops IsNot Nothing AndAlso c.Ops.Count > 0, If(c.CustomText <> "", c.CustomText, te), "No effect.")
                ruleEl = If(c.Ops IsNot Nothing AndAlso c.Ops.Count > 0, If(c.TextEl <> "", c.TextEl, ruleEn), "Κανένα αποτέλεσμα.")
            ElseIf c.Effect = "none" Then
                ruleEn = "No effect when played." : ruleEl = "Κανένα αποτέλεσμα όταν παίζεται."
            Else
                ruleEn = Effect(c.Effect).TextEn.Replace("{n}", c.N.ToString()).Replace("{v}", c.Value.ToString()) : ruleEl = Effect(c.Effect).TextEl.Replace("{n}", c.N.ToString()).Replace("{v}", c.Value.ToString())
            End If
            If c.MustPlayWith.Count > 0 Then
                ruleEn = ruleEn.TrimEnd() & " You must play it if you also hold: " & String.Join(" or ", c.MustPlayWith) & "."
                ruleEl = ruleEl.TrimEnd() & " Πρέπει να την παίξεις αν έχεις και: " & String.Join(" ή ", c.MustPlayWith.Select(Function(nm) If(Cards.FirstOrDefault(Function(x) x.NameEn = nm)?.NameEl, nm))) & "."
            End If
            If c.Value <> 0 AndAlso Winner = "highCard" AndAlso Not c.EndValue.HasValue Then ruleEn &= " Worth " & c.Value & " at the end of a round." : ruleEl &= " Αξία " & c.Value & " στο τέλος του γύρου."
            If c.EndValue.HasValue Then
                Dim ev = c.EndValue.Value.ToString(Globalization.CultureInfo.InvariantCulture)
                ruleEn &= " When hands are compared at the end of a round it counts as " & ev & "." : ruleEl &= " Στη σύγκριση στο τέλος του γύρου μετράει ως " & ev & "."
            End If
            If c.EndBonus <> 0 Then
                Dim eb = c.EndBonus.ToString(Globalization.CultureInfo.InvariantCulture)
                ruleEn &= " At the end of a round, each one in front of you adds " & eb & " to your hand's value." : ruleEl &= " Στο τέλος του γύρου, κάθε μία μπροστά σου προσθέτει " & eb & " στην αξία του χεριού σου."
            End If
            cd("rule") = T(ruleEn.Trim(), ruleEl.Trim())
            cl.Add(cd)
        Next
        g("cards") = cl

        ' ---- setup / deal ----
        Dim deal = New List(Of Object)
        deal.Add(Op("shuffle", "zone", "deck"))
        If SetAside > 0 Then deal.Add(Op("move", "from", "deck", "to", "aside", "count", CDbl(SetAside)))
        If FaceUpTwoPlayers > 0 Then deal.Add(Op("if", "cond", "len(players()) == 2", "then", Ops(Op("move", "from", "deck", "to", "asideUp", "count", CDbl(FaceUpTwoPlayers)))))
        If Rounds AndAlso TokensByPlayers.Count > 0 Then deal.Add(Op("set", "var", "goal", "value", GoalExpr()))
        If HandSize > 0 Then deal.Add(Op("deal", "from", "deck", "to", "hand", "count", CDbl(HandSize)))
        If Style = "shed" Then
            deal.Add(Op("move", "from", "deck", "to", "discard"))
            deal.Add(Op("set", "var", "colour", "value", "top('discard').colour ?? " & Q(If(colours.Count > 0, colours(0), ""))))
        End If

        ' ---- turn ----
        Dim turn As New List(Of Object)
        If Uses("protect") Then turn.Add(Op("set", "pvar", "protected", "value", False))
        Dim nextExpr = If(usesDir, "dir == 1 ? next(me) : prev(me)", "next(me)")
        Select Case Style
            Case "drawplay"
                If DrawPerTurn > 0 Then turn.Add(Op("move", "from", "deck", "to", "hand", "count", CDbl(DrawPerTurn)))
                turn.Add(Op("if", "cond", "count('hand') > 0", "then", Ops(
                    Op("choose", "kind", "card", "list", ForcedPlayExpr(ids), "as", "played", "prompt", T("Play a card", "Παίξε μια κάρτα"),
                       "bot", "it.outIfPlayed ? -100 : -it.value"),
                    Op("call", "proc", "play", "args", Json.NewObj("played", "played")))))
            Case "refill"
                If DrawPerTurn > 0 Then turn.Add(Op("move", "from", "deck", "to", "hand", "count", CDbl(DrawPerTurn)))
                turn.Add(Op("if", "cond", "count('hand') > 0", "then", Ops(
                    Op("choose", "kind", "card", "from", "hand", "as", "played", "prompt", T("Play a card", "Παίξε μια κάρτα"),
                       "bot", If(scoreByValue, "it.value", "0")),
                    Op("call", "proc", "play", "args", Json.NewObj("played", "played")))))
                turn.Add(Op("if", "cond", "!me.out && count('hand') < " & HandSize, "then", Ops(
                    Op("move", "from", "deck", "to", "hand", "count", HandSize.ToString() & " - count('hand')"))))
            Case "shed"
                Dim ok = PlayableExpr()
                turn.Add(Op("let", "name", "can", "value", "filter(zone('hand'), it => " & ok & ")"))
                turn.Add(Op("if", "cond", "len(can) > 0",
                    "then", Ops(Op("choose", "kind", "card", "list", "can", "as", "played", "optional", True, "passLabel", T("Draw a card", "Τράβα κάρτα"),
                                   "prompt", T("Play a matching card or draw", "Παίξε κάρτα που ταιριάζει ή τράβα"), "bot", "it.wild ? 0 : it.value + 1", "botPass", "-5"),
                                Op("if", "cond", "played != null", "then", Ops(Op("call", "proc", "play", "args", Json.NewObj("played", "played"))),
                                   "else", Ops(Op("call", "proc", "drawOne")))),
                    "else", Ops(Op("call", "proc", "drawOne"))))
        End Select
        If usesDir Then
            turn.Add(Op("if", "cond", "again == 1",
                "then", Ops(Op("set", "var", "again", "value", 0.0), Op("extraTurn")),
                "else", Ops(Op("nextPlayer", "player", "skip == 1 ? (dir == 1 ? next(next(me)) : prev(prev(me))) : (" & nextExpr & ")"), Op("set", "var", "skip", "value", 0.0))))
        End If
        g("turn") = turn

        ' ---- procs ----
        Dim procs As New Dictionary(Of String, Object)
        Dim playOps = Ops(
            Op("move", "cards", "played", "to", pile),
            Op("log", "text", T("{p:me} plays {c:played}", "{p:me} παίζει {c:played}")),
            If(Style = "shed", Op("if", "cond", "!played.wild", "then", Ops(Op("set", "var", "colour", "value", "played.colour ?? colour"))), Nothing),
            If(scoreByValue, Op("add", "pvar", "points", "value", "played.value"), Nothing),
            Op("trigger", "card", "played"))
        procs("play") = playOps
        If Style = "shed" Then
            Dim drawn = Ops(
                Op("move", "from", "deck", "to", "hand", "as", "drawn"),
                Op("log", "text", T("{p:me} draws a card", "{p:me} τραβάει κάρτα")),
                Op("if", "cond", "isCard(drawn) && " & PlayableExpr().Replace("it.", "drawn."), "then", Ops(
                    Op("choose", "kind", "option", "as", "use", "prompt", T("Play the card you drew?", "Να παίξεις την κάρτα που τράβηξες;"), "bot", "it == 'yes' ? 1 : 0",
                       "options", New List(Of Object) From {
                           Json.NewObj("id", "yes", "label", T("Play it", "Παίξ' την"), "do", Ops(Op("call", "proc", "play", "args", Json.NewObj("played", "drawn")))),
                           Json.NewObj("id", "no", "label", T("Keep it", "Κράτα την"))}))))
            procs("drawOne") = drawn
        End If
        g("procs") = procs

        ' ---- end and winners ----
        Dim ends As New List(Of String)
        If EndDeckEmpty Then ends.Add("count('deck') == 0")
        If EndOneLeft Then ends.Add("len(active()) <= 1")
        If EndEmptyHand Then ends.Add("any(active(), p => count('hand', p) == 0)")
        If EndPoints > 0 Then ends.Add("any(players(), p => p.points >= target)")
        If ends.Count = 0 Then ends.Add("len(active()) <= 1")
        ' cards can knock players out: when only one is left the round (or game) is over, whatever else was chosen
        ' (otherwise a round can end with everybody out and nobody winning)
        Dim canKnockOut = Cards.Any(Function(c) {"guess", "guessNumber", "compare", "compareHigh", "trap", "outIfPlayed"}.Contains(c.Effect) OrElse
                                        (c.Effect = "custom" AndAlso c.Ops IsNot Nothing AndAlso Json.Stringify(c.Ops, False).Contains("""eliminate"""))) OrElse
                          (RoundEndOps IsNot Nothing AndAlso Json.Stringify(RoundEndOps, False).Contains("""eliminate"""))
        If canKnockOut AndAlso Not ends.Contains("len(active()) <= 1") Then ends.Add("len(active()) <= 1")
        ' safety: nobody can do anything any more, or the game has gone on far too long
        ends.Add("(count('deck') == 0 && all(active(), p => count('hand', p) == 0))")
        ends.Add("len(active()) == 0")
        ends.Add("turnNo - rt >= " & SafetyTurns())
        Dim endExpr = String.Join(" || ", ends)
        Dim winExpr = WinnerExpr(perPlayerPile)
        Dim revealHands = Op("forEach", "list", "active()", "as", "p", "do", Ops(Op("reveal", "cards", "zone('hand', p)", "text", T("{p:p}'s hand", "Χέρι: {p:p}"))))
        Dim needsReveal = {"highCard", "handHigh", "handLow"}.Contains(Winner)

        If Rounds Then
            Dim rs As New List(Of Object)
            rs.Add(Op("forEach", "list", "players()", "as", "p", "do", Ops(
                Op("move", "from", "hand", "fromOf", "p", "to", "deck", "pick", "all"),
                If(perPlayerPile, Op("move", "from", "played", "fromOf", "p", "to", "deck", "pick", "all"), Nothing))))
            rs.Add(Op("move", "from", "discard", "to", "deck", "pick", "all"))
            If SetAside > 0 Then rs.Add(Op("move", "from", "aside", "to", "deck", "pick", "all"))
            If FaceUpTwoPlayers > 0 Then rs.Add(Op("move", "from", "asideUp", "to", "deck", "pick", "all"))
            rs.Add(Op("revive"))
            If Uses("protect") Then rs.Add(Op("set", "pvar", "protected", "of", "players()", "value", False))
            If Uses("betWinner") Then rs.Add(Op("set", "pvar", "betOn", "of", "players()", "value", Nothing))
            If Uses("forceTarget") Then rs.Add(Op("set", "var", "forceTarget", "value", Nothing))
            If needPoints Then rs.Add(Op("set", "pvar", "points", "of", "players()", "value", 0.0))
            If usesDir Then rs.Add(Op("set", "var", "dir", "value", 1.0))
            rs.AddRange(deal)
            rs.Add(Op("set", "var", "rt", "value", "turnNo"))
            rs.Add(Op("log", "text", T("Round {round} begins.", "Ξεκινά ο γύρος {round}.")))
            Dim after = Ops(
                Op("let", "name", "ws", "value", winExpr))
            If RoundEndOps IsNot Nothing Then after.AddRange(RoundEndOps) ' custom card abilities at the end of a round (may change ws)
            after.AddRange(Ops(
                If(needsReveal, revealHands, Nothing),
                Op("add", "pvar", "tokens", "of", "ws", "value", 1.0),
                Op("log", "text", T("{p:ws} wins the round!", "{p:ws} κερδίζει τον γύρο!")),
                If(Uses("betWinner"), Op("forEach", "list", "players()", "as", "p", "do", Ops(
                    Op("if", "cond", "p.betOn != null && contains(ws, p.betOn)", "then", Ops(
                        Op("add", "pvar", "tokens", "of", "p", "value", 1.0),
                        Op("log", "text", T("{p:p} bet on the winner: +1 token.", "{p:p} πόνταρε στον νικητή: +1 πόντος.")))))), Nothing),
                Op("nextPlayer", "player", "first(ws) ?? next(me)")))
            g("round") = Json.NewObj("setup", rs, "end", endExpr, "after", after)
            Dim maxGoal = Math.Max(TokensToWin, If(TokensByPlayers.Count > 0, TokensByPlayers.Values.Max(), 0))
            g("end") = Json.NewObj("when", "any(players(), p => p.tokens >= goal) || round >= " & (maxGoal * 12 + 10), "winners", "best(players(), p => p.tokens)")
            g("bot") = Json.NewObj("horizon", "round", "eval", "me.tokens", "delta", True)
        Else
            g("setup") = deal
            g("end") = Json.NewObj("when", endExpr, "winners", winExpr)
            If needPoints Then g("bot") = Json.NewObj("eval", "me.points / max(1, max(players(), p => abs(p.points)))")
        End If
        g("rulesText") = T(If(RulesEn.Trim() = "", AutoRulesEn(), RulesEn), If(RulesEl.Trim() = "", AutoRulesEl(), RulesEl))
        Return g
    End Function

    ''' <summary>The cards a player may play: a card that must be played with certain others (the Countess rule) when they are held together, else the whole hand.</summary>
    Private Function ForcedPlayExpr(ids As List(Of String)) As String
        Dim expr = "zone('hand')"
        For i = Cards.Count - 1 To 0 Step -1
            Dim c = Cards(i)
            If c.MustPlayWith.Count = 0 Then Continue For
            Dim me1 = i
            Dim others = c.MustPlayWith.Select(Function(nm) Cards.FindIndex(Function(x) String.Equals(x.NameEn.Trim(), nm.Trim(), StringComparison.OrdinalIgnoreCase))).
                Where(Function(k1) k1 >= 0 AndAlso k1 <> me1).Select(Function(k1) "'" & ids(k1) & "'").ToList()
            If others.Count = 0 Then Continue For
            expr = "len(ofType(zone('hand'), '" & ids(i) & "')) > 0 && len(ofType(zone('hand'), [" & String.Join(", ", others) & "])) > 0 ? ofType(zone('hand'), '" & ids(i) & "') : (" & expr & ")"
        Next
        Return expr
    End Function

    Private Function GoalExpr() As String
        Dim e = TokensToWin.ToString()
        For Each kv In TokensByPlayers.OrderByDescending(Function(x) CInt(x.Key))
            e = "len(players()) == " & kv.Key & " ? " & kv.Value & " : (" & e & ")"
        Next
        Return e
    End Function

    ''' <summary>Colour words (English or Greek) to a soft card colour; empty if unknown.</summary>
    Public Shared Function CssColour(word As String) As String
        Select Case word.Trim().ToLowerInvariant()
            Case "red", "κόκκινο", "κοκκινο", "κόκκινη" : Return "#e36b5d"
            Case "blue", "μπλε", "γαλάζιο" : Return "#5d8fe3"
            Case "green", "πράσινο", "πρασινο", "πράσινη" : Return "#5dbf72"
            Case "yellow", "κίτρινο", "κιτρινο", "κίτρινη" : Return "#f0cf4a"
            Case "orange", "πορτοκαλί" : Return "#f0a04a"
            Case "purple", "μωβ" : Return "#a87ad8"
            Case "black", "μαύρο" : Return "#555555"
            Case "white", "άσπρο", "λευκό" : Return "#f4f4f4"
            Case "pink", "ροζ" : Return "#f09ac0"
            Case "brown", "καφέ" : Return "#b08250"
            Case "gray", "grey", "γκρι" : Return "#a0a0a0"
            Case Else : Return ""
        End Select
    End Function

    ''' <summary>A generous upper limit of turns so a game that cannot end by its rules still ends.</summary>
    Private Function SafetyTurns() As Integer
        Dim total = Cards.Sum(Function(c) Math.Max(1, CopiesFor(c, MaxPlayers)))
        Return Math.Max(150, total * 4)
    End Function

    Private Function PlayableExpr() As String
        Dim byColour = "(it.colour ?? '') == colour"
        Dim byValue = "it.value == (top('discard').value ?? -999)"
        Select Case MatchBy
            Case "colour" : Return "(it.wild || " & byColour & ")"
            Case "value" : Return "(it.wild || " & byValue & ")"
            Case Else : Return "(it.wild || " & byColour & " || " & byValue & ")"
        End Select
    End Function

    Private Function WinnerExpr(perPlayerPile As Boolean) As String
        Dim valueExpr = If(Cards.Any(Function(c) c.EndValue.HasValue), "c.endValue ?? c.value", "c.value")
        Dim bonus = If(perPlayerPile AndAlso Cards.Any(Function(c) c.EndBonus <> 0), " + sum(zone('played', p), c => c.endBonus ?? 0)", "")
        Dim handMax = "p => (max(zone('hand', p), c => " & valueExpr & ") ?? -999)" & bonus
        Dim tieBreak = If(perPlayerPile, "best(best(active(), " & handMax & "), p => sum(zone('played', p), c => c.value))", "best(active(), " & handMax & ")")
        Select Case Winner
            Case "lastStanding" : Return "len(active()) == 1 ? active() : " & tieBreak
            Case "mostPoints" : Return "best(players(), p => p.points)"
            Case "fewestPoints" : Return "worst(players(), p => p.points)"
            Case "emptyHand" : Return "len(filter(active(), p => count('hand', p) == 0)) > 0 ? filter(active(), p => count('hand', p) == 0) : worst(active(), p => count('hand', p))"
            Case "fewestCards" : Return "worst(active(), p => count('hand', p))"
            Case "handHigh" : Return "best(active(), p => sum(zone('hand', p), c => c.value))"
            Case "handLow" : Return "worst(active(), p => sum(zone('hand', p), c => c.value))"
            Case "collected" : Return If(perPlayerPile, "best(active(), p => count('played', p))", "best(active(), " & handMax & ")")
            Case Else : Return tieBreak
        End Select
    End Function

    ''' <summary>The ops for one card's effect. Inside: me = who played it, card = the card.</summary>
    ''' <summary>How many copies of a card are in the deck with this number of players.</summary>
    Friend Shared Function CopiesFor(c As DesignCard, players As Integer) As Integer
        If c.CountByPlayers.Count = 0 Then Return Math.Max(0, c.Count)
        Dim keys = c.CountByPlayers.Keys.Select(Function(k) CInt(k)).Where(Function(k) k <= players).ToList()
        If keys.Count = 0 Then Return Math.Max(0, c.Count)
        Return c.CountByPlayers(keys.Max().ToString())
    End Function

    ''' <summary>Extra card events of the built-in effects: "onOut" (Constable) and "onChosen" (Assassin).</summary>
    Private Function ExtraEvents(c As DesignCard, myId As String, ids As List(Of String), pile As String, perPlayerPile As Boolean, colours As List(Of String)) As Dictionary(Of String, Object)
        Dim ev As New Dictionary(Of String, Object)
        Select Case c.Effect
            Case "tokenWhenOut"
                ev("onOut") = Ops(Op("if", "cond", "card.zone == '" & pile & "'" & If(perPlayerPile, " && card.owner == me", ""), "then", Ops(
                    Op("add", "pvar", "tokens", "value", 1.0),
                    Op("log", "text", T("{p:me} is out but shows the " & c.NameEn & ": +1 token.", "{p:me} αποκλείεται αλλά δείχνει τον/την " & c.NameEn & ": +1 πόντος.")),
                    Op("if", "cond", "me.tokens >= goal", "then", Ops(Op("win", "players", "[me]", "text", T("{p:me} has enough tokens and wins!", "{p:me} έχει αρκετούς πόντους και κερδίζει!")))))))
            Case "trap"
                ' which cards it answers: the names in trapFrom, else every card that guesses (guess / guessNumber)
                Dim from = If(c.TrapFrom.Count > 0,
                    c.TrapFrom.Select(Function(nm) Cards.FindIndex(Function(x) String.Equals(x.NameEn.Trim(), nm.Trim(), StringComparison.OrdinalIgnoreCase))).Where(Function(k) k >= 0).Select(Function(k) ids(k)).ToList(),
                    Cards.Select(Function(x, k) Tuple.Create(x, k)).Where(Function(t) t.Item1.Effect = "guess" OrElse t.Item1.Effect = "guessNumber").Select(Function(t) ids(t.Item2)).ToList())
                If from.Count = 0 Then Return ev
                Dim chooserPile = Op("move", "from", "hand", "fromOf", "chooser", "to", pile, "pick", "all")
                If perPlayerPile Then chooserPile("toOf") = "chooser"
                Dim mine = Op("move", "cards", "[card]", "to", pile)
                If perPlayerPile Then mine("toOf") = "me"
                Dim drawBack = If(SetAside > 0,
                    Op("if", "cond", "count('deck') > 0", "then", Ops(Op("move", "from", "deck", "to", "hand")), "else", Ops(Op("move", "from", "aside", "to", "hand"))),
                    Op("move", "from", "deck", "to", "hand"))
                ev("onChosen") = Ops(Op("if", "cond", "by != null && contains([" & String.Join(", ", from.Select(Function(x) Q(x))) & "], typeOf(by))", "then", Ops(
                    Op("reveal", "cards", "[card]", "text", T("{p:me} reveals the " & c.NameEn & "!", "{p:me} αποκαλύπτει τον/την " & c.NameEn & "!")),
                    Op("log", "text", T("{p:chooser} is out — the " & c.NameEn & " strikes.", "{p:chooser} αποκλείεται — χτυπά ο/η " & c.NameEn & ".")),
                    chooserPile, Op("eliminate", "player", "chooser"),
                    mine, drawBack,
                    Op("cancel"))))
        End Select
        Return ev
    End Function

    Private Function EffectOps(c As DesignCard, myId As String, ids As List(Of String), pile As String, perPlayerPile As Boolean, colours As List(Of String)) As List(Of Object)
        Dim n = Math.Max(1, c.N)
        Dim targets = If(Uses("protect"), "filter(others(), p => !p.protected)", "others()")
        Dim pick = Function(prompt As Dictionary(Of String, Object), extra As String) As Dictionary(Of String, Object)
                       Return Op("choose", "kind", "player", "list", If(extra = "", targets, "filter(" & targets & ", p => " & extra & ")"), "as", "target", "prompt", prompt,
                                 "ifNone", Ops(Op("log", "text", T("No player can be chosen.", "Κανένας παίκτης δεν μπορεί να επιλεγεί."))))
                   End Function
        Dim toPile = Function(fromOf As String) As Dictionary(Of String, Object)
                         Dim m = Op("move", "from", "hand", "fromOf", fromOf, "to", pile, "pick", "all")
                         If perPlayerPile Then m("toOf") = fromOf
                         Return m
                     End Function
        Dim nm = c.NameEn
        Select Case c.Effect
            Case "draw"
                Return Ops(Op("move", "from", "deck", "to", "hand", "count", CDbl(n)))
            Case "points"
                Return Ops(Op("add", "pvar", "points", "value", CDbl(n)), Op("log", "text", T("{p:me} gains " & n & " point(s)", "{p:me} κερδίζει " & n & " πόντο/ους")))
            Case "othersLose"
                Return Ops(Op("forEach", "list", "others()", "as", "p", "do", Ops(Op("add", "pvar", "points", "of", "p", "value", CDbl(-n), "min", 0.0))))
            Case "stealPoints"
                Return Ops(pick(T("Take points from whom?", "Από ποιον παίρνεις πόντους;"), "p.points > 0"),
                    Op("if", "cond", "target != null", "then", Ops(
                        Op("let", "name", "k", "value", "min(" & n & ", target.points)"),
                        Op("add", "pvar", "points", "of", "target", "value", "-k"), Op("add", "pvar", "points", "value", "k"),
                        Op("log", "text", T("{p:me} takes {k} point(s) from {p:target}", "{p:me} παίρνει {k} πόντο/ους από {p:target}")))))
            Case "peek"
                Return Ops(pick(T("Look at whose hand?", "Ποιανού το χέρι θα δεις;"), "count('hand', p) > 0"),
                    Op("if", "cond", "target != null", "then", Ops(
                        Op("reveal", "cards", "zone('hand', target)", "to", "[me]", "text", T("{p:target}'s hand", "Το χέρι του {p:target}")),
                        Op("log", "text", T("{p:me} looks at {p:target}'s hand", "{p:me} κοιτάζει το χέρι του {p:target}")))))
            Case "swap"
                Return Ops(pick(T("Swap hands with whom?", "Ανταλλαγή με ποιον;"), ""),
                    Op("if", "cond", "target != null", "then", Ops(
                        Op("let", "name", "mine", "value", "zone('hand', me)"), Op("let", "name", "theirs", "value", "zone('hand', target)"),
                        Op("move", "cards", "mine", "to", "hand", "toOf", "target"), Op("move", "cards", "theirs", "to", "hand", "toOf", "me"),
                        Op("log", "text", T("{p:me} swaps hands with {p:target}", "{p:me} ανταλλάσσει χέρι με {p:target}")))))
            Case "guess"
                Dim others = ids.Where(Function(x) x <> myId).Select(Function(x) Q(x))
                Return Ops(pick(T(nm & ": choose a player", nm & ": διάλεξε παίκτη"), ""),
                    Op("if", "cond", "target != null", "then", Ops(
                        Op("choose", "kind", "type", "list", "[" & String.Join(", ", others) & "]", "as", "guess", "prompt", T("Name a card", "Ονόμασε μια κάρτα")),
                        Op("log", "text", T("{p:me} guesses {guess} for {p:target}", "{p:me} μαντεύει {guess} για {p:target}")),
                        Op("if", "cond", "any(zone('hand', target), x => x.type == guess)",
                           "then", Ops(Op("log", "text", T("Correct! {p:target} is out.", "Σωστά! {p:target} αποκλείεται.")), toPile("target"), Op("eliminate", "player", "target")),
                           "else", Ops(Op("log", "text", T("Wrong guess.", "Λάθος.")))))))
            Case "guessNumber"
                ' the numbers of the other cards in the game (not this card's own number)
                Dim nums = Cards.Where(Function(x) x.Value <> c.Value).Select(Function(x) x.Value).Distinct().OrderBy(Function(v) v).ToList()
                If nums.Count = 0 Then nums = Enumerable.Range(0, 10).Where(Function(v) v <> c.Value).ToList()
                Return Ops(pick(T(nm & ": choose a player", nm & ": διάλεξε παίκτη"), ""),
                    Op("if", "cond", "target != null", "then", Ops(
                        Op("choose", "kind", "value", "list", "[" & String.Join(", ", nums) & "]", "as", "guess", "prompt", T("Name a number", "Πες έναν αριθμό")),
                        Op("log", "text", T("{p:me} names {guess} for {p:target}", "{p:me} λέει {guess} για τον {p:target}")),
                        Op("if", "cond", "any(zone('hand', target), x => x.value == guess)",
                           "then", Ops(Op("log", "text", T("Correct! {p:target} is out.", "Σωστά! {p:target} αποκλείεται.")), toPile("target"), Op("eliminate", "player", "target")),
                           "else", Ops(Op("log", "text", T("Wrong guess.", "Λάθος.")))))))
            Case "compare"
                Return Ops(pick(T("Compare hands with whom?", "Σύγκριση με ποιον;"), ""),
                    Op("if", "cond", "target != null", "then", Ops(
                        Op("reveal", "cards", "concat(zone('hand', me), zone('hand', target))", "to", "[me, target]", "text", T("{p:me} vs {p:target}", "{p:me} vs {p:target}")),
                        Op("let", "name", "a", "value", "max(zone('hand', me), x => x.value) ?? -999"),
                        Op("let", "name", "b", "value", "max(zone('hand', target), x => x.value) ?? -999"),
                        Op("if", "cond", "a > b", "then", Ops(Op("log", "text", T("{p:target} is out.", "{p:target} αποκλείεται.")), toPile("target"), Op("eliminate", "player", "target"))),
                        Op("if", "cond", "b > a", "then", Ops(Op("log", "text", T("{p:me} is out.", "{p:me} αποκλείεται.")), toPile("me"), Op("eliminate", "player", "me"))),
                        Op("if", "cond", "a == b", "then", Ops(Op("log", "text", T("A tie — nothing happens.", "Ισοπαλία — τίποτα.")))))))
            Case "compareHigh"
                Return Ops(pick(T("Compare hands with whom?", "Σύγκριση με ποιον;"), ""),
                    Op("if", "cond", "target != null", "then", Ops(
                        Op("reveal", "cards", "concat(zone('hand', me), zone('hand', target))", "to", "[me, target]", "text", T("{p:me} vs {p:target}", "{p:me} vs {p:target}")),
                        Op("let", "name", "a", "value", "max(zone('hand', me), x => x.value) ?? -999"),
                        Op("let", "name", "b", "value", "max(zone('hand', target), x => x.value) ?? -999"),
                        Op("if", "cond", "a < b", "then", Ops(Op("log", "text", T("{p:target} has the higher card and is out.", "{p:target} έχει τη μεγαλύτερη κάρτα και αποκλείεται.")), toPile("target"), Op("eliminate", "player", "target"))),
                        Op("if", "cond", "b < a", "then", Ops(Op("log", "text", T("{p:me} has the higher card and is out.", "{p:me} έχει τη μεγαλύτερη κάρτα και αποκλείεται.")), toPile("me"), Op("eliminate", "player", "me"))),
                        Op("if", "cond", "a == b", "then", Ops(Op("log", "text", T("A tie — nothing happens.", "Ισοπαλία — τίποτα.")))))))
            Case "guessToken"
                Dim nums = Cards.Select(Function(x) x.Value).Distinct().OrderBy(Function(v) v).ToList()
                Dim drawBack = If(SetAside > 0,
                    Op("if", "cond", "count('deck') > 0", "then", Ops(Op("move", "from", "deck", "to", "hand", "toOf", "target")),
                       "else", Ops(Op("move", "from", "aside", "to", "hand", "toOf", "target"))),
                    Op("move", "from", "deck", "to", "hand", "toOf", "target"))
                Dim mv = Op("move", "from", "hand", "fromOf", "target", "to", pile, "pick", "all", "as", "gone")
                If perPlayerPile Then mv("toOf") = "target"
                Return Ops(pick(T(nm & ": choose a player", nm & ": διάλεξε παίκτη"), "count('hand', p) > 0"),
                    Op("if", "cond", "target != null", "then", Ops(
                        Op("choose", "kind", "value", "list", "[" & String.Join(", ", nums) & "]", "as", "guess", "prompt", T("Name a number", "Πες έναν αριθμό")),
                        Op("log", "text", T("{p:me} names {guess} for {p:target}", "{p:me} λέει {guess} για τον {p:target}")),
                        Op("if", "cond", "any(zone('hand', target), x => x.value == guess)",
                           "then", Ops(
                               Op("add", "pvar", "tokens", "value", 1.0),
                               Op("log", "text", T("Right! {p:me} gains a token.", "Σωστά! {p:me} κερδίζει ένα πόντο αγάπης.")),
                               Op("if", "cond", "me.tokens >= goal", "then", Ops(Op("win", "players", "[me]", "text", T("{p:me} has enough tokens and wins!", "{p:me} έχει αρκετούς πόντους και κερδίζει!")))),
                               Op("choose", "player", "target", "kind", "option", "as", "redraw", "prompt", T("Discard your card and draw a new one?", "Πετάς την κάρτα σου και τραβάς νέα;"),
                                  "bot", "it == 'keep' ? 1 : 0",
                                  "options", New List(Of Object) From {
                                      Json.NewObj("id", "keep", "label", T("Keep my card", "Κρατάω την κάρτα")),
                                      Json.NewObj("id", "new", "label", T("Discard and draw", "Πετάω και τραβάω"), "do", Ops(
                                          mv, Op("log", "text", T("{p:target} discards {c:gone}", "{p:target} πετάει {c:gone}")),
                                          Op("if", "cond", "any(gone, x => x.outIfPlayed)", "then", Ops(Op("eliminate", "player", "target")), "else", Ops(drawBack))))})),
                           "else", Ops(Op("log", "text", T("Wrong guess.", "Λάθος.")))))))
            Case "forceTarget"
                Return Ops(Op("choose", "kind", "player", "list", "active()", "as", "target", "prompt", T(nm & ": choose a player (also you)", nm & ": διάλεξε παίκτη (και εσύ)")),
                           Op("set", "var", "forceTarget", "value", "target"),
                           Op("log", "text", T("{p:me} chooses {p:target}: the next card that chooses players must choose them.", "{p:me} διαλέγει {p:target}: η επόμενη κάρτα που διαλέγει παίκτες πρέπει να τον διαλέξει.")))
            Case "peekUpTo"
                Return Ops(Op("choose", "kind", "players", "list", "filter(" & targets & ", p => count('hand', p) > 0)", "min", 1.0, "max", CDbl(n), "as", "looked",
                              "prompt", T("Look at the hands of up to " & n & " player(s)", "Δες τα χέρια έως " & n & " παικτών")),
                           Op("forEach", "list", "looked ?? []", "as", "t", "do", Ops(
                               Op("reveal", "cards", "zone('hand', t)", "to", "[me]", "text", T("{p:t}'s hand", "Το χέρι του {p:t}")),
                               Op("log", "text", T("{p:me} looks at {p:t}'s hand", "{p:me} κοιτάζει το χέρι του {p:t}")))))
            Case "switchTwo"
                Return Ops(Op("choose", "kind", "players", "list", "active()", "min", 2.0, "max", 2.0, "as", "two",
                              "prompt", T("Choose 2 players who switch hands (you may choose yourself)", "Διάλεξε 2 παίκτες που αλλάζουν χέρια (και εσύ)")),
                           Op("if", "cond", "two != null && len(two) == 2", "then", Ops(
                               Op("let", "name", "h1", "value", "zone('hand', two[0])"), Op("let", "name", "h2", "value", "zone('hand', two[1])"),
                               Op("move", "cards", "h1", "to", "hand", "toOf", "two[1]"), Op("move", "cards", "h2", "to", "hand", "toOf", "two[0]"),
                               Op("log", "text", T("{p:two} switch hands.", "{p:two} αλλάζουν χέρια.")),
                               Op("choose", "kind", "player", "list", "two", "as", "lookAt", "optional", True, "anyone", True,
                                  "prompt", T("Look at one of their hands?", "Θέλεις να δεις ένα από τα χέρια;")),
                               Op("if", "cond", "lookAt != null", "then", Ops(Op("reveal", "cards", "zone('hand', lookAt)", "to", "[me]", "text", T("{p:lookAt}'s hand", "Το χέρι του {p:lookAt}"))))),
                              "else", Ops(Op("log", "text", T("Not enough players can be chosen — no effect.", "Δεν μπορούν να επιλεγούν αρκετοί παίκτες — καμία επίδραση.")))))
            Case "betWinner"
                Return Ops(pick(T(nm & ": who will win this round?", nm & ": ποιος θα κερδίσει τον γύρο;"), ""),
                    Op("if", "cond", "target != null", "then", Ops(
                        Op("set", "pvar", "betOn", "value", "target"),
                        Op("log", "text", T("{p:me} bets that {p:target} wins the round.", "{p:me} ποντάρει ότι ο {p:target} κερδίζει τον γύρο.")))))
            Case "tokenWhenOut"
                Return Ops(Op("log", "text", T(nm & " stays in front of {p:me}.", "Ο/Η " & nm & " μένει μπροστά στον {p:me}.")))
            Case "trap"
                Return New List(Of Object) ' it works from the hand (onChosen), not when played
            Case "protect"
                Return Ops(Op("set", "pvar", "protected", "value", True))
            Case "discardDraw"
                Dim lst = If(Uses("protect"), "filter(active(), p => p == me || !p.protected)", "active()")
                Dim drawBack = If(SetAside > 0,
                    Op("if", "cond", "count('deck') > 0", "then", Ops(Op("move", "from", "deck", "to", "hand", "toOf", "target")),
                       "else", Ops(Op("move", "from", "aside", "to", "hand", "toOf", "target"))),
                    Op("move", "from", "deck", "to", "hand", "toOf", "target"))
                Dim mv = Op("move", "from", "hand", "fromOf", "target", "to", pile, "pick", "all", "as", "gone")
                If perPlayerPile Then mv("toOf") = "target"
                Return Ops(Op("choose", "kind", "player", "list", lst, "as", "target", "prompt", T("Who discards their hand?", "Ποιος πετάει το χέρι του;")),
                    mv,
                    Op("log", "text", T("{p:target} discards {c:gone}", "{p:target} πετάει {c:gone}")),
                    Op("if", "cond", "any(gone, x => x.outIfPlayed)", "then", Ops(Op("eliminate", "player", "target")), "else", Ops(drawBack)))
            Case "outIfPlayed"
                Return Ops(Op("log", "text", T("{p:me} is out!", "{p:me} αποκλείεται!")), toPile("me"), Op("eliminate", "player", "me"))
            Case "give"
                Return Ops(Op("if", "cond", "count('hand') > 0", "then", Ops(
                    Op("choose", "kind", "card", "from", "hand", "as", "gift", "prompt", T("Choose a card to give", "Διάλεξε κάρτα να δώσεις"), "bot", "-it.value"),
                    pick(T("Give it to whom?", "Σε ποιον τη δίνεις;"), ""),
                    Op("if", "cond", "target != null", "then", Ops(Op("move", "cards", "gift", "to", "hand", "toOf", "target"),
                        Op("log", "text", T("{p:me} gives a card to {p:target}", "{p:me} δίνει μια κάρτα στον {p:target}")))))))
            Case "stealCard"
                Return Ops(pick(T("Take a card from whom?", "Από ποιον παίρνεις κάρτα;"), "count('hand', p) > 0"),
                    Op("if", "cond", "target != null", "then", Ops(Op("move", "from", "hand", "fromOf", "target", "to", "hand", "toOf", "me", "pick", "random"),
                        Op("log", "text", T("{p:me} takes a card from {p:target}", "{p:me} παίρνει μια κάρτα από {p:target}")))))
            Case "discardRandom"
                Dim mv = Op("move", "from", "hand", "fromOf", "target", "to", pile, "pick", "random", "as", "gone")
                If perPlayerPile Then mv("toOf") = "target"
                Return Ops(pick(T("Who discards a card?", "Ποιος πετάει κάρτα;"), "count('hand', p) > 0"),
                    Op("if", "cond", "target != null", "then", Ops(mv, Op("log", "text", T("{p:target} discards {c:gone}", "{p:target} πετάει {c:gone}")),
                        Op("if", "cond", "any(gone, x => x.outIfPlayed)", "then", Ops(Op("eliminate", "player", "target"))))))
            Case "nextDraws"
                Dim nx = If(Uses("reverse"), "dir == 1 ? next(me) : prev(me)", "next(me)")
                Return Ops(Op("let", "name", "victim", "value", nx), Op("move", "from", "deck", "to", "hand", "toOf", "victim", "count", CDbl(n)),
                    Op("log", "text", T("{p:victim} draws " & n & " card(s)", "{p:victim} τραβάει " & n & " κάρτα/ες")))
            Case "allDraw"
                Return Ops(Op("forEach", "list", "others()", "as", "p", "do", Ops(Op("move", "from", "deck", "to", "hand", "toOf", "p", "count", CDbl(n)))))
            Case "skip"
                Return Ops(Op("set", "var", "skip", "value", 1.0), Op("log", "text", T("The next player loses their turn.", "Ο επόμενος παίκτης χάνει τη σειρά του.")))
            Case "reverse"
                Return Ops(Op("set", "var", "dir", "value", "-dir"), Op("log", "text", T("The direction of play changes.", "Αλλάζει η φορά.")))
            Case "extraTurn"
                Return Ops(Op("set", "var", "again", "value", 1.0), Op("log", "text", T("{p:me} plays again.", "{p:me} παίζει ξανά.")))
            Case "wild"
                If Style <> "shed" OrElse colours.Count = 0 Then Return New List(Of Object)
                Dim labels As New Dictionary(Of String, Object)
                Return Ops(Op("choose", "kind", "value", "list", "[" & String.Join(", ", colours.Select(Function(x) Q(x))) & "]", "as", "col",
                              "prompt", T("Choose the new colour", "Διάλεξε το νέο χρώμα"), "bot", "count(filter(zone('hand'), x => x.colour == it))"),
                           Op("set", "var", "colour", "value", "col"),
                           Op("log", "text", T("{p:me} chooses {col}", "{p:me} διαλέγει {col}")))
        End Select
        Return New List(Of Object)
    End Function

    Private Function CompileDice(g As Dictionary(Of String, Object)) As Dictionary(Of String, Object)
        g("vars") = Json.NewObj("goal", Json.NewObj("start", CDbl(DiceGoal), "label", T("Goal", "Στόχος"), "show", True))
        g("playerVars") = Json.NewObj("points", Json.NewObj("start", 0.0, "label", T("Points", "Πόντοι"), "icon", "★"))
        g("zones") = New List(Of Object) From {Json.NewObj("id", "none", "scope", "shared", "show", "count", "hidden", True)}
        g("cards") = New List(Of Object)
        Dim bust = DiceBust
        g("turn") = Ops(
            Op("let", "name", "total", "value", 0.0), Op("let", "name", "go", "value", True),
            Op("repeat", "while", "go", "do", Ops(
                Op("roll", "dice", CDbl(DiceCount), "sides", CDbl(DiceSides), "as", "r"),
                Op("if", "cond", "countOf(r, " & bust & ") > 0",
                   "then", Ops(Op("log", "text", T("{p:me} rolls a " & bust & " and loses {total} points!", "{p:me} φέρνει " & bust & " και χάνει {total} πόντους!")),
                               Op("set", "local", "total", "value", 0.0), Op("set", "local", "go", "value", False)),
                   "else", Ops(Op("add", "local", "total", "value", "sum(r)"),
                       Op("choose", "kind", "action", "as", "act", "prompt", T("This turn: {total} points", "Αυτόν τον γύρο: {total} πόντοι"),
                          "bot", "it == 'hold' ? (total >= 20 || me.points + total >= goal ? 1 : 0) : (total < 20 ? 1 : 0)",
                          "options", New List(Of Object) From {
                              Json.NewObj("id", "roll", "label", T("Roll again", "Ξαναρίξε")),
                              Json.NewObj("id", "hold", "label", T("Keep the points", "Κράτα τους πόντους"), "do", Ops(Op("set", "local", "go", "value", False)))}))))),
            Op("add", "pvar", "points", "value", "total"),
            Op("if", "cond", "total > 0", "then", Ops(Op("log", "text", T("{p:me} keeps {total} points (now {me.points})", "{p:me} κρατάει {total} πόντους (σύνολο {me.points})")))))
        g("end") = Json.NewObj("when", "any(players(), p => p.points >= goal)", "winners", "filter(players(), p => p.points >= goal)")
        g("bot") = Json.NewObj("eval", "me.points / goal", "maxOps", 3000.0)
        g("rulesText") = T(If(RulesEn.Trim() = "", "On your turn roll the dice as often as you like. Each roll adds to your turn total. If a " & bust & " shows, you lose the turn total and your turn ends. Stop to keep the points. First to " & DiceGoal & " points wins.", RulesEn),
                           If(RulesEl.Trim() = "", "Στη σειρά σου ρίξε τα ζάρια όσες φορές θέλεις. Κάθε ζαριά προστίθεται στο σύνολο του γύρου. Αν έρθει " & bust & ", χάνεις το σύνολο και τελειώνει η σειρά σου. Σταμάτα για να κρατήσεις τους πόντους. Νικά όποιος φτάσει πρώτος τους " & DiceGoal & " πόντους.", RulesEl))
        Return g
    End Function

    ''' <summary>The game as built, in plain words, to check it against the rulebook.</summary>
    Public Function Describe() As String
        Dim sb As New Text.StringBuilder()
        sb.AppendLine("Players: " & MinPlayers & " to " & MaxPlayers & ".")
        sb.AppendLine("Setup: everybody starts with " & HandSize & " card(s)." & If(SetAside > 0, " " & SetAside & " card(s) are set aside face down.", " No cards are set aside.") &
                      If(FaceUpTwoPlayers > 0, " With 2 players " & FaceUpTwoPlayers & " more card(s) are set aside face up.", ""))
        Select Case Style
            Case "drawplay" : sb.AppendLine("Turn: draw " & DrawPerTurn & " card(s), then play one card from your hand; its effect happens.")
            Case "shed" : sb.AppendLine("Turn: play a card that matches the top card (" & MatchBy & "), or draw " & Math.Max(1, DrawPerTurn) & ".")
            Case "refill" : sb.AppendLine("Turn: play one card, then draw back up to " & HandSize & ".")
            Case "dice" : sb.AppendLine("Turn: roll " & DiceCount & " dice (" & DiceSides & " sides) as often as you like; a " & DiceBust & " loses the turn total. First to " & DiceGoal & " wins.")
        End Select
        Dim ends As New List(Of String)
        If EndDeckEmpty Then ends.Add("the deck runs out")
        If EndOneLeft Then ends.Add("only one player is left")
        If EndEmptyHand Then ends.Add("a player has no cards left")
        If EndPoints > 0 Then ends.Add("a player has " & EndPoints & " points")
        sb.AppendLine(If(Rounds, "A round", "The game") & " ends when " & If(ends.Count = 0, "(nothing set)", String.Join(", or ", ends)) & ". Winner: " & Winners.First(Function(w) w(0) = Winner)(1).ToLowerInvariant() & ". Ties: all tied players win.")
        If Rounds Then sb.AppendLine("The round winner gets a token. Tokens needed to win the game: " & GoalTextEn() & ".")
        If RoundEndOps IsNot Nothing AndAlso RoundEndOps.Count > 0 Then sb.AppendLine("Some cards also do something at the end of the round.")
        If Cards.Any(Function(c) c.CountByPlayers.Count > 0) Then
            Dim sizes = Enumerable.Range(MinPlayers, Math.Max(1, MaxPlayers - MinPlayers + 1)).Select(Function(np) Tuple.Create(np, Cards.Sum(Function(c) CopiesFor(c, np)))).ToList()
            sb.AppendLine("Cards (deck size by players: " & String.Join(", ", sizes.GroupBy(Function(t) t.Item2).Select(Function(gr) gr.First().Item1 & If(gr.Count() > 1, "–" & gr.Last().Item1, "") & " players: " & gr.Key)) & "):")
        Else
            sb.AppendLine("Cards (" & Cards.Sum(Function(c) c.Count) & " in the deck):")
        End If
        For Each c In Cards
            Dim cnt = c.Count.ToString()
            If c.CountByPlayers.Count > 0 Then
                ' plain words per group of player counts, so "0 (1 from 5)" is not read as "no copies"
                Dim card = c
                Dim per = Enumerable.Range(MinPlayers, Math.Max(1, MaxPlayers - MinPlayers + 1)).Select(Function(np) Tuple.Create(np, CopiesFor(card, np))).ToList()
                cnt = String.Join(", ", per.GroupBy(Function(t) t.Item2).Select(Function(gr) gr.Key & If(gr.Key = 1, " copy", " copies") & " with " & gr.First().Item1 & If(gr.Count() > 1, "–" & gr.Last().Item1, "") & " players"))
            End If
            Dim what As String
            If c.Effect = "custom" Then
                what = If(c.Ops IsNot Nothing AndAlso c.Ops.Count > 0, "special: " & If(c.CustomText <> "", c.CustomText, c.TextEn), "NO EFFECT (its special rule could not be written)")
            ElseIf c.Effect = "none" Then
                what = "no effect when played"
            Else
                what = Effect(c.Effect).TextEn.Replace("{n}", c.N.ToString()).Replace("{v}", c.Value.ToString())
            End If
            sb.Append("- " & c.NameEn & If(c.CountByPlayers.Count > 0, ": " & cnt, " ×" & cnt) & ", number " & c.Value & ": " & what.TrimEnd("."c) & ".")
            If c.EndValue.HasValue Then sb.Append(" When hands are compared at the end of a round it counts as " & c.EndValue.Value.ToString(Globalization.CultureInfo.InvariantCulture) & ".")
            If c.EndBonus <> 0 Then sb.Append(" At the end of a round, each copy in front of a player adds " & c.EndBonus.ToString(Globalization.CultureInfo.InvariantCulture) & " to the value of that player's hand.")
            If c.Effect = "trap" AndAlso c.TrapFrom.Count > 0 Then sb.Append(" It answers: " & String.Join(", ", c.TrapFrom) & ".")
            If c.MustPlayWith.Count > 0 Then sb.Append(" If you ever have this card and " & String.Join(" or ", c.MustPlayWith) & " in your hand, you must discard (play) this card.")
            sb.AppendLine()
        Next
        Return sb.ToString()
    End Function

    Private Function GoalTextEn() As String
        If TokensByPlayers.Count = 0 Then Return TokensToWin & " rounds"
        Return String.Join(", ", TokensByPlayers.OrderBy(Function(kv) CInt(kv.Key)).Select(Function(kv) kv.Value & " with " & kv.Key & " players")) & ", otherwise " & TokensToWin
    End Function

    Private Function AutoRulesEn() As String
        Dim sb As New Text.StringBuilder()
        Select Case Style
            Case "drawplay" : sb.AppendLine("On your turn draw " & DrawPerTurn & " card(s), then play one card from your hand. Its effect happens.")
            Case "refill" : sb.AppendLine("On your turn play one card from your hand (its effect happens), then draw back up to " & HandSize & " cards.")
            Case "shed" : sb.AppendLine("On your turn play a card that matches the top of the discard pile by " & If(MatchBy = "either", "colour or value", MatchBy) & ", or draw a card.")
        End Select
        sb.AppendLine().AppendLine("Everybody starts with " & HandSize & " card(s)." & If(SetAside > 0, " " & SetAside & " card(s) are set aside face down.", "") &
                                   If(FaceUpTwoPlayers > 0, " With 2 players " & FaceUpTwoPlayers & " more card(s) are set aside face up.", ""))
        sb.AppendLine().AppendLine(If(Rounds, "A round", "The game") & " ends when: " & String.Join(", or ", EndTextsEn()) & ".")
        sb.AppendLine("Winner: " & Winners.First(Function(w) w(0) = Winner)(1).ToLowerInvariant() & "." & If(Rounds, " Win " & GoalTextEn() & " to win the game.", ""))
        sb.AppendLine().AppendLine("Cards:")
        For Each c In Cards
            sb.AppendLine("• " & c.NameEn & If(c.Value <> 0, " (" & c.Value & ")", "") & " ×" & c.Count & If(CardTextEn(c) <> "", ": " & CardTextEn(c), "") &
                          If(c.MustPlayWith.Count > 0 AndAlso Not CardTextEn(c).ToLowerInvariant().Contains("must"), " You must play it if you also hold: " & String.Join(" or ", c.MustPlayWith) & ".", ""))
        Next
        Return sb.ToString().Trim()
    End Function

    Private Function EndTextsEn() As List(Of String)
        Dim L As New List(Of String)
        If EndDeckEmpty Then L.Add("the deck runs out")
        If EndOneLeft Then L.Add("only one player is left")
        If EndEmptyHand Then L.Add("a player has no cards in hand")
        If EndPoints > 0 Then L.Add("a player reaches " & EndPoints & " points")
        Return L
    End Function

    Private Function AutoRulesEl() As String
        Dim sb As New Text.StringBuilder()
        Select Case Style
            Case "drawplay" : sb.AppendLine("Στη σειρά σου τράβηξε " & DrawPerTurn & " κάρτα/ες και μετά παίξε μια κάρτα από το χέρι σου. Γίνεται η επίδρασή της.")
            Case "refill" : sb.AppendLine("Στη σειρά σου παίξε μια κάρτα από το χέρι σου (γίνεται η επίδρασή της) και μετά τράβηξε ώστε να έχεις " & HandSize & " κάρτες.")
            Case "shed" : sb.AppendLine("Στη σειρά σου παίξε κάρτα που ταιριάζει με την πάνω κάρτα της στοίβας (" & If(MatchBy = "colour", "χρώμα", If(MatchBy = "value", "αξία", "χρώμα ή αξία")) & ") ή τράβηξε μια κάρτα.")
        End Select
        sb.AppendLine().AppendLine("Όλοι ξεκινούν με " & HandSize & " κάρτα/ες." & If(SetAside > 0, " " & SetAside & " κάρτα/ες μπαίνουν στην άκρη κλειστές.", "") &
                                   If(FaceUpTwoPlayers > 0, " Με 2 παίκτες άλλες " & FaceUpTwoPlayers & " μπαίνουν στην άκρη ανοιχτές.", ""))
        Dim L As New List(Of String)
        If EndDeckEmpty Then L.Add("τελειώσει η τράπουλα")
        If EndOneLeft Then L.Add("μείνει ένας παίκτης")
        If EndEmptyHand Then L.Add("κάποιος μείνει χωρίς κάρτες")
        If EndPoints > 0 Then L.Add("κάποιος φτάσει τους " & EndPoints & " πόντους")
        sb.AppendLine().AppendLine(If(Rounds, "Ο γύρος", "Το παιχνίδι") & " τελειώνει όταν " & String.Join(" ή ", L) & ".")
        If Rounds Then sb.AppendLine("Νικά όποιος κερδίσει πρώτος " & If(TokensByPlayers.Count = 0, TokensToWin & " γύρους",
            String.Join(", ", TokensByPlayers.OrderBy(Function(kv) CInt(kv.Key)).Select(Function(kv) kv.Value & " γύρους με " & kv.Key & " παίκτες")) & ", αλλιώς " & TokensToWin) & ".")
        sb.AppendLine().AppendLine("Κάρτες:")
        For Each c In Cards
            sb.AppendLine("• " & If(c.NameEl.Trim() <> "", c.NameEl, c.NameEn) & If(c.Value <> 0, " (" & c.Value & ")", "") & " ×" & c.Count & If(CardTextEl(c) <> "", ": " & CardTextEl(c), "") &
                          If(c.MustPlayWith.Count > 0 AndAlso c.TextEl.Trim() = "", " Πρέπει να παιχτεί αν έχεις και: " & String.Join(" ή ", c.MustPlayWith) & ".", ""))
        Next
        Return sb.ToString().Trim()
    End Function

    ''' <summary>Ready-made starting points shown in the Game Maker.</summary>
    Private Shared Sub AddCard(g As GameDesign, en As String, el As String, n As Integer, v As Integer, fx As String, Optional col As String = "", Optional k As Integer = 1)
        g.Cards.Add(New DesignCard With {.NameEn = en, .NameEl = el, .Count = n, .Value = v, .Effect = fx, .Colour = col, .N = k})
    End Sub

    Public Shared Function Example(kind As String) As GameDesign
        Dim g As New GameDesign()
        Select Case kind
            Case "loveletter"
                g.Style = "drawplay" : g.HandSize = 1 : g.DrawPerTurn = 1 : g.SetAside = 1 : g.MinPlayers = 2 : g.MaxPlayers = 4
                g.EndDeckEmpty = True : g.EndOneLeft = True : g.Winner = "highCard" : g.Rounds = True : g.TokensToWin = 4
                AddCard(g, "Guard", "Φρουρός", 5, 1, "guess") : AddCard(g, "Priest", "Ιερέας", 2, 2, "peek") : AddCard(g, "Baron", "Βαρόνος", 2, 3, "compare")
                AddCard(g, "Handmaid", "Υπηρέτρια", 2, 4, "protect") : AddCard(g, "Prince", "Πρίγκιπας", 2, 5, "discardDraw") : AddCard(g, "King", "Βασιλιάς", 1, 6, "swap")
                AddCard(g, "Countess", "Κόμισσα", 1, 7, "none") : AddCard(g, "Princess", "Πριγκίπισσα", 1, 8, "outIfPlayed")
                g.Cards(6).MustPlayWith.AddRange({"King", "Prince"})
                g.Cards(6).TextEn = "If you have this card and the King or Prince in your hand, you must play this card."
                g.Cards(6).TextEl = "Αν έχεις αυτή την κάρτα μαζί με τον Βασιλιά ή τον Πρίγκιπα, πρέπει να παίξεις αυτή."
                g.TokensByPlayers("2") = 7 : g.TokensByPlayers("3") = 5 : g.TokensByPlayers("4") = 4 : g.FaceUpTwoPlayers = 3
            Case "uno"
                g.Style = "shed" : g.HandSize = 7 : g.DrawPerTurn = 0 : g.MinPlayers = 2 : g.MaxPlayers = 6 : g.MatchBy = "either"
                g.EndDeckEmpty = False : g.EndOneLeft = False : g.EndEmptyHand = True : g.Winner = "emptyHand"
                For Each col In {"Red", "Blue", "Green", "Yellow"}
                    Dim el = If(col = "Red", "Κόκκινο", If(col = "Blue", "Μπλε", If(col = "Green", "Πράσινο", "Κίτρινο")))
                    For v = 1 To 9 : AddCard(g, col & " " & v, el & " " & v, 2, v, "none", col) : Next
                    AddCard(g, col & " Skip", el & " Χάσε σειρά", 2, 10, "skip", col)
                    AddCard(g, col & " Reverse", el & " Αντιστροφή", 2, 11, "reverse", col)
                    AddCard(g, col & " Draw Two", el & " Τράβα δύο", 2, 12, "nextDraws", col, 2)
                Next
                AddCard(g, "Wild", "Μπαλαντέρ", 4, 50, "wild")
            Case "points"
                g.Style = "refill" : g.HandSize = 4 : g.DrawPerTurn = 0 : g.MinPlayers = 2 : g.MaxPlayers = 5
                g.EndDeckEmpty = True : g.EndOneLeft = False : g.EndPoints = 0 : g.Winner = "mostPoints"
                AddCard(g, "Coin", "Νόμισμα", 12, 1, "points", "", 1) : AddCard(g, "Treasure", "Θησαυρός", 6, 3, "points", "", 3)
                AddCard(g, "Thief", "Κλέφτης", 5, 0, "stealPoints", "", 2) : AddCard(g, "Storm", "Καταιγίδα", 3, 0, "othersLose", "", 2)
                AddCard(g, "Map", "Χάρτης", 4, 0, "draw", "", 2) : AddCard(g, "Pirate", "Πειρατής", 4, 0, "stealCard")
            Case "dice"
                g.Style = "dice" : g.MinPlayers = 2 : g.MaxPlayers = 6
            Case Else
                AddCard(g, "Card A", "Κάρτα Α", 4, 1, "none")
        End Select
        Return g
    End Function
End Class
