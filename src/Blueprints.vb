Option Strict On
Option Infer On
Imports System.Globalization
Imports System.Text
Imports System.Text.RegularExpressions

''' <summary>Ready-made, tested game families ("blueprints"). The AI only fills in a parameter object (numbers, names,
''' effects chosen from fixed menus); <see cref="Generate"/> turns it into a complete bgs-1 game.json.
''' Small local models are much better at filling in forms than at writing rules, so most games come out playable.
''' <see cref="Normalize"/> repairs any roughly-right parameter object, so Generate always gives a working game.</summary>
Public NotInheritable Class Blueprints
    Private Sub New()
    End Sub

    Public Shared ReadOnly Kinds As String() = {"dungeon", "race", "trick", "sets", "deckbuild", "area", "auction", "workers", "coop", "bluff", "lines", "dicesheet", "draft", "teams", "routes"}

    Public Shared ReadOnly Titles As New Dictionary(Of String, String) From {
        {"dungeon", "Dungeon crawler (heroes, monsters, rooms, dice combat — like HeroQuest)"},
        {"race", "Roll-and-move race (Snakes & Ladders, Ludo, Goose game)"},
        {"trick", "Trick-taking card game (Hearts, Whist, Oh Hell, Spades-like)"},
        {"sets", "Set collection (collect sets of cards from a market)"},
        {"deckbuild", "Deck-builder (Dominion-like: buy cards, build your deck)"},
        {"area", "Area control on a map (Risk-like territories, armies, dice battles)"},
        {"auction", "Auction game (For Sale, High Society, Modern Art-like: bid for items)"},
        {"workers", "Worker placement (Stone Age, Lords of Waterdeep-like: place workers on action spaces)"},
        {"coop", "Cooperative against the game (Pandemic, Forbidden Island-like: everyone wins or loses together)"},
        {"bluff", "Bluffing with hidden roles (Coup-like: claim roles, challenge, block)"},
        {"lines", "Lines on a grid (tic-tac-toe, Connect Four, Gomoku: first to N in a row)"},
        {"dicesheet", "Dice with a score sheet (Yahtzee-like: keep and reroll, fill a box)"},
        {"draft", "Drafting (Sushi Go-like: everyone picks a card at once and passes the rest)"},
        {"teams", "Hidden teams and missions (The Resistance-like: pick a team, vote, succeed or fail)"},
        {"routes", "Routes on a map (Ticket to Ride-like: claim routes with train cards, connect ticket cities)"}}

    ' ============================== small helpers ==============================
    ''' <summary>JSON template: ` stands for a double quote; %name% is replaced by the JSON of the matching value.</summary>
    Private Shared Function J(t As String, ParamArray kv() As Object) As Object
        Dim s = t.Replace("`"c, """"c)
        For i = 0 To kv.Length - 2 Step 2
            ' %%name%% = the text itself inside a JSON string (for pieces of expressions), %name% = a JSON value
            Dim q = Json.QuoteStr(If(TypeOf kv(i + 1) Is String, CStr(kv(i + 1)), Json.Stringify(kv(i + 1), False)))
            s = s.Replace("%%" & CStr(kv(i)) & "%%", q.Substring(1, q.Length - 2))
            s = s.Replace("%" & CStr(kv(i)) & "%", Json.Stringify(kv(i + 1), False))
        Next
        Try
            Return Json.Parse(s)
        Catch ex As Json.JsonError
            Throw New Exception(ex.Message & " near: " & s.Substring(Math.Max(0, ex.Column - 60), Math.Min(100, s.Length - Math.Max(0, ex.Column - 60))))
        End Try
    End Function
    Private Shared Function JO(t As String, ParamArray kv() As Object) As Dictionary(Of String, Object)
        Return Json.Obj(J(t, kv))
    End Function
    Private Shared Function JL(t As String, ParamArray kv() As Object) As List(Of Object)
        Return Json.Arr(J(t, kv))
    End Function
    Private Shared Function Tx(en As String, el As String) As Dictionary(Of String, Object)
        Return Json.NewObj("en", en, "el", If(String.IsNullOrWhiteSpace(el), en, el))
    End Function
    Private Shared Function NewList(ParamArray items() As Object) As List(Of Object)
        Return New List(Of Object)(items)
    End Function

    Private Shared Function AsNum(v As Object, def As Double) As Double
        If TypeOf v Is Double Then Return If(Double.IsNaN(CDbl(v)) OrElse Double.IsInfinity(CDbl(v)), def, CDbl(v))
        If TypeOf v Is Boolean Then Return If(CBool(v), 1, 0)
        If TypeOf v Is String Then
            Dim d As Double
            If Double.TryParse(CStr(v).Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, d) Then Return d
        End If
        Return def
    End Function
    Private Shared Function Num(p As Dictionary(Of String, Object), key As String, def As Double, lo As Double, hi As Double) As Double
        Dim v = AsNum(If(p Is Nothing, Nothing, Json.GetV(p, key)), def)
        Return Math.Max(lo, Math.Min(hi, v))
    End Function
    Private Shared Function Int(p As Dictionary(Of String, Object), key As String, def As Integer, lo As Integer, hi As Integer) As Integer
        Return CInt(Math.Round(Num(p, key, def, lo, hi)))
    End Function
    Private Shared Function Str(p As Dictionary(Of String, Object), key As String, Optional def As String = "") As String
        If p Is Nothing Then Return def
        Dim v = Json.GetV(p, key)
        If v Is Nothing Then Return def
        If TypeOf v Is String Then Return If(CStr(v).Trim() = "", def, CStr(v).Trim())
        If TypeOf v Is Double Then Return CDbl(v).ToString(CultureInfo.InvariantCulture)
        If TypeOf v Is Boolean Then Return If(CBool(v), "true", "false")
        Return def
    End Function
    Private Shared Function Bool(p As Dictionary(Of String, Object), key As String, def As Boolean) As Boolean
        If p Is Nothing Then Return def
        Dim v = Json.GetV(p, key)
        If TypeOf v Is Boolean Then Return CBool(v)
        If TypeOf v Is Double Then Return CDbl(v) <> 0
        If TypeOf v Is String Then
            Dim s = CStr(v).Trim().ToLowerInvariant()
            If s = "true" OrElse s = "yes" OrElse s = "1" Then Return True
            If s = "false" OrElse s = "no" OrElse s = "0" Then Return False
        End If
        Return def
    End Function
    Private Shared Function Objs(p As Dictionary(Of String, Object), key As String) As List(Of Dictionary(Of String, Object))
        Dim a = If(p Is Nothing, Nothing, Json.Arr(Json.GetV(p, key)))
        If a Is Nothing Then Return New List(Of Dictionary(Of String, Object))
        Return a.Select(Function(x) Json.Obj(x)).Where(Function(x) x IsNot Nothing).ToList()
    End Function
    Private Shared Function Strs(p As Dictionary(Of String, Object), key As String) As List(Of String)
        Dim a = If(p Is Nothing, Nothing, Json.Arr(Json.GetV(p, key)))
        If a Is Nothing Then
            Dim s = Str(p, key)
            If s <> "" Then Return New List(Of String) From {s}
            Return New List(Of String)
        End If
        Return a.Select(Function(x) If(TypeOf x Is String, CStr(x), If(TypeOf x Is Double, CDbl(x).ToString(CultureInfo.InvariantCulture), ""))).ToList()
    End Function
    Private Shared Function OneOf(p As Dictionary(Of String, Object), key As String, options As String(), def As String) As String
        Dim s = Str(p, key, def)
        Dim hit = options.FirstOrDefault(Function(o) String.Equals(o, s, StringComparison.OrdinalIgnoreCase))
        Return If(hit, def)
    End Function
    Private Shared Function Clone(d As Dictionary(Of String, Object)) As Dictionary(Of String, Object)
        If d Is Nothing Then Return New Dictionary(Of String, Object)
        Return Json.Obj(Json.Parse(Json.Stringify(d, False)))
    End Function
    Private Shared Function Slug(s As String, fallback As String) As String
        Dim t = Regex.Replace(If(s, "").ToLowerInvariant(), "[^a-z0-9]+", "_").Trim("_"c)
        If t = "" Then t = fallback
        If t = "" Then Return ""
        If Char.IsDigit(t(0)) Then t = "c" & t
        If t.Length > 24 Then t = t.Substring(0, 24).TrimEnd("_"c)
        Return t
    End Function
    Private Shared Function Uniq(used As HashSet(Of String), id As String) As String
        Dim r = id, k = 2
        While used.Contains(r) : r = id & "_" & k : k += 1 : End While
        used.Add(r)
        Return r
    End Function
    Private Shared Function NameOf2(d As Dictionary(Of String, Object), fallback As String) As Dictionary(Of String, Object)
        Dim en = Str(d, "nameEn", Str(d, "name", fallback))
        Return Tx(en, Str(d, "nameEl", en))
    End Function
    Private Shared Function NumStr(v As Double) As String
        Return v.ToString(CultureInfo.InvariantCulture)
    End Function
    Private Shared Function Theme(p As Dictionary(Of String, Object), music As String, bg As String, accent As String, ratio As Double) As Dictionary(Of String, Object)
        Dim m = OneOf(p, "music", {"calm", "medieval", "war", "pirate", "mystery", "jazz", "tango", "epic"}, music)
        Return Json.NewObj("music", m, "bg", bg, "accent", accent, "cardRatio", ratio)
    End Function
    Private Shared Function Players(p As Dictionary(Of String, Object), lo As Integer, hi As Integer, defMin As Integer, defMax As Integer) As Tuple(Of Integer, Integer)
        Dim mn = Int(p, "minPlayers", defMin, lo, hi)
        Dim mx = Int(p, "maxPlayers", defMax, lo, hi)
        If mx < mn Then mx = mn
        Return Tuple.Create(mn, mx)
    End Function
    Private Shared Function Q(s As String) As String
        Return "'" & s.Replace("'", "") & "'"
    End Function

    ' ============================== public API ==============================
    Public Shared Function IsKind(kind As String) As Boolean
        Return Kinds.Contains(If(kind, "").ToLowerInvariant())
    End Function

    Public Shared Function Describe(kind As String) As String
        Select Case If(kind, "").ToLowerInvariant()
            Case "dungeon" : Return DungeonDescribe
            Case "race" : Return RaceDescribe
            Case "trick" : Return TrickDescribe
            Case "sets" : Return SetsDescribe
            Case "deckbuild" : Return DeckDescribe
            Case "area" : Return AreaDescribe
            Case "auction" : Return AuctionDescribe
            Case "workers" : Return WorkersDescribe
            Case "coop" : Return CoopDescribe
            Case "bluff" : Return BluffDescribe
            Case "lines" : Return LinesDescribe
            Case "dicesheet" : Return SheetDescribe
            Case "draft" : Return DraftDescribe
            Case "teams" : Return TeamsDescribe
            Case "routes" : Return RoutesDescribe
        End Select
        Throw New ArgumentException("Unknown blueprint kind: " & kind)
    End Function

    Public Shared Function Example(kind As String) As Dictionary(Of String, Object)
        Dim t As String
        Select Case If(kind, "").ToLowerInvariant()
            Case "dungeon" : t = DungeonExample
            Case "race" : t = RaceExample
            Case "trick" : t = TrickExample
            Case "sets" : t = SetsExample
            Case "deckbuild" : t = DeckExample
            Case "area" : t = AreaExample
            Case "auction" : t = AuctionExample
            Case "workers" : t = WorkersExample
            Case "coop" : t = CoopExample
            Case "bluff" : t = BluffExample
            Case "lines" : t = LinesExample
            Case "dicesheet" : t = SheetExample
            Case "draft" : t = DraftExample
            Case "teams" : t = TeamsExample
            Case "routes" : t = RoutesExample
            Case Else : Throw New ArgumentException("Unknown blueprint kind: " & kind)
        End Select
        Return JO(t)
    End Function

    Public Shared Function Schema(kind As String) As String
        Dim t As String
        Select Case If(kind, "").ToLowerInvariant()
            Case "dungeon" : t = DungeonSchema
            Case "race" : t = RaceSchema
            Case "trick" : t = TrickSchema
            Case "sets" : t = SetsSchema
            Case "deckbuild" : t = DeckSchema
            Case "area" : t = AreaSchema
            Case "auction" : t = AuctionSchema
            Case "workers" : t = WorkersSchema
            Case "coop" : t = CoopSchema
            Case "bluff" : t = BluffSchema
            Case "lines" : t = LinesSchema
            Case "dicesheet" : t = SheetSchema
            Case "draft" : t = DraftSchema
            Case "teams" : t = TeamsSchema
            Case "routes" : t = RoutesSchema
            Case Else : Throw New ArgumentException("Unknown blueprint kind: " & kind)
        End Select
        Return t.Replace("`"c, """"c)
    End Function

    Public Shared Function Problems(kind As String, p As Dictionary(Of String, Object)) As List(Of String)
        Dim r As New List(Of String)
        If p Is Nothing Then r.Add("The answer is not a JSON object.") : Return r
        Select Case If(kind, "").ToLowerInvariant()
            Case "dungeon" : DungeonProblems(p, r)
            Case "race" : RaceProblems(p, r)
            Case "trick" : TrickProblems(p, r)
            Case "sets" : SetsProblems(p, r)
            Case "deckbuild" : DeckProblems(p, r)
            Case "area" : AreaProblems(p, r)
            Case "auction" : AuctionProblems(p, r)
            Case "workers" : WorkersProblems(p, r)
            Case "coop" : CoopProblems(p, r)
            Case "bluff" : BluffProblems(p, r)
            Case "lines" : LinesProblems(p, r)
            Case "dicesheet" : SheetProblems(p, r)
            Case "draft" : DraftProblems(p, r)
            Case "teams" : TeamsProblems(p, r)
            Case "routes" : RoutesProblems(p, r)
            Case Else : r.Add("Unknown game kind '" & kind & "'.")
        End Select
        Return r
    End Function

    Public Shared Function Normalize(kind As String, p As Dictionary(Of String, Object)) As Dictionary(Of String, Object)
        Dim src = Clone(p)
        Select Case If(kind, "").ToLowerInvariant()
            Case "dungeon" : Return DungeonNormalize(src)
            Case "race" : Return RaceNormalize(src)
            Case "trick" : Return TrickNormalize(src)
            Case "sets" : Return SetsNormalize(src)
            Case "deckbuild" : Return DeckNormalize(src)
            Case "area" : Return AreaNormalize(src)
            Case "auction" : Return AuctionNormalize(src)
            Case "workers" : Return WorkersNormalize(src)
            Case "coop" : Return CoopNormalize(src)
            Case "bluff" : Return BluffNormalize(src)
            Case "lines" : Return LinesNormalize(src)
            Case "dicesheet" : Return SheetNormalize(src)
            Case "draft" : Return DraftNormalize(src)
            Case "teams" : Return TeamsNormalize(src)
            Case "routes" : Return RoutesNormalize(src)
        End Select
        Throw New ArgumentException("Unknown blueprint kind: " & kind)
    End Function

    ''' <summary>Builds the complete game. The parameters are normalised first, so this never fails on odd values.</summary>
    Public Shared Function Generate(kind As String, p As Dictionary(Of String, Object), id As String, title As Object) As Dictionary(Of String, Object)
        Dim k = If(kind, "").ToLowerInvariant()
        Dim n = Normalize(k, p)
        Dim g As Dictionary(Of String, Object)
        Select Case k
            Case "dungeon" : g = DungeonGenerate(n)
            Case "race" : g = RaceGenerate(n)
            Case "trick" : g = TrickGenerate(n)
            Case "sets" : g = SetsGenerate(n)
            Case "deckbuild" : g = DeckGenerate(n)
            Case "area" : g = AreaGenerate(n)
            Case "auction" : g = AuctionGenerate(n)
            Case "workers" : g = WorkersGenerate(n)
            Case "coop" : g = CoopGenerate(n)
            Case "bluff" : g = BluffGenerate(n)
            Case "lines" : g = LinesGenerate(n)
            Case "dicesheet" : g = SheetGenerate(n)
            Case "draft" : g = DraftGenerate(n)
            Case "teams" : g = TeamsGenerate(n)
            Case "routes" : g = RoutesGenerate(n)
            Case Else : Throw New ArgumentException("Unknown blueprint kind: " & kind)
        End Select
        Dim res As New Dictionary(Of String, Object)
        res("format") = "bgs-1"
        res("id") = Slug(If(id, ""), "game").Replace("_", "")
        If String.IsNullOrEmpty(CStr(res("id"))) Then res("id") = "game"
        Dim tt As Object = title
        If tt Is Nothing OrElse (TypeOf tt Is String AndAlso CStr(tt).Trim() = "") Then tt = Tx(Titles(k).Split("("c)(0).Trim(), Titles(k).Split("("c)(0).Trim())
        res("title") = tt
        For Each kv In g
            res(kv.Key) = kv.Value
        Next
        res("blueprint") = Json.NewObj("kind", k, "params", n)
        Return res
    End Function

    ' =====================================================================================
    ' DUNGEON
    ' =====================================================================================
    Private Const DungeonDescribe As String =
"Dungeon crawler (HeroQuest-like). Each player controls one hero on a square map. On a turn the hero rolls movement dice and moves, " &
"rooms light up when a hero comes next to them, then the hero acts: attack a monster next to it, cast a spell card, open a chest next to it, or rest. " &
"After each hero's turn the nearby monsters move towards that hero and attack it. A hero whose body points reach 0 is out." & vbLf &
"Parameters:" & vbLf &
"- minPlayers, maxPlayers (1-4)." & vbLf &
"- coop: true = all players win together (HeroQuest style), false = the richest hero wins." & vbLf &
"- goal: 'killAll' (defeat every monster), 'exit' (a hero reaches an X square), 'gold' (first hero with goldGoal gold)." & vbLf &
"- goldGoal: gold needed for goal 'gold'." & vbLf &
"- map: list of text rows, all the same length (8-30 wide, 6-24 tall). Letters: '#' wall, '.' floor, 'D' door, 'S' hero start square (give 4), " &
"'X' exit square, lowercase letters a-z = squares of a room (all squares of one room use the same letter; rooms stay dark until a hero is next to them). Leave out to use a ready map." & vbLf &
"- moveDice: how many six-sided dice for movement (1-3)." & vbLf &
"- hitOn: an attack die hits on this number or more (2-6, HeroQuest skull = 4). heroBlockOn / monsterBlockOn: a defence die blocks on this number or more (hero 5, monster 6)." & vbLf &
"- monsterMove: 'chase' (monsters walk towards the hero) or 'stay' (they only attack heroes next to them). monsterSteps: how far they walk (1-10)." & vbLf &
"- heroes: list of hero types {nameEn, nameEl, icon (one emoji), image (picture file or ''), body (life 2-12), attack (attack dice 1-6), defend (defence dice 1-6)}. Player 1 gets the first hero, player 2 the second, and so on." & vbLf &
"- monsters: list {nameEn, nameEl, icon, image, body (1-10), attack (1-6), defend (1-6), count (how many on the map), gold (reward for defeating it), rooms: room letters where they start, e.g. 'ab', or 'any'}." & vbLf &
"- chests: {count (0-20), goldMin, goldMax} treasure chests placed in rooms; opening one draws a treasure card if there are any, else gives gold." & vbLf &
"- cards: list {nameEn, nameEl, image, count, deck: 'treasure' (found in chests) or 'spell' (dealt to heroes at the start), effect, n, textEn, textEl}. " &
"effect is one of: gold (gain n gold), heal (heal n body), attackUp (+n attack dice for good), defendUp (+n defence dice), move (move up to n more squares), damage (n damage to a monster you can see), trap (lose n body)." & vbLf &
"- spellsPerHero: spell cards each hero gets at the start (0-6)." & vbLf &
"- maxTurns: safety limit of turns (40-400)."

    Private Const DungeonSchema As String = "{`type`:`object`,`properties`:{" &
        "`minPlayers`:{`type`:`integer`},`maxPlayers`:{`type`:`integer`},`coop`:{`type`:`boolean`}," &
        "`goal`:{`type`:`string`,`enum`:[`killAll`,`exit`,`gold`]},`goldGoal`:{`type`:`integer`}," &
        "`map`:{`type`:`array`,`items`:{`type`:`string`}},`moveDice`:{`type`:`integer`},`hitOn`:{`type`:`integer`},`heroBlockOn`:{`type`:`integer`},`monsterBlockOn`:{`type`:`integer`}," &
        "`monsterMove`:{`type`:`string`,`enum`:[`chase`,`stay`]},`monsterSteps`:{`type`:`integer`}," &
        "`heroes`:{`type`:`array`,`items`:{`type`:`object`,`properties`:{`nameEn`:{`type`:`string`},`nameEl`:{`type`:`string`},`icon`:{`type`:`string`},`image`:{`type`:`string`},`body`:{`type`:`integer`},`attack`:{`type`:`integer`},`defend`:{`type`:`integer`}},`required`:[`nameEn`,`body`,`attack`,`defend`]}}," &
        "`monsters`:{`type`:`array`,`items`:{`type`:`object`,`properties`:{`nameEn`:{`type`:`string`},`nameEl`:{`type`:`string`},`icon`:{`type`:`string`},`image`:{`type`:`string`},`body`:{`type`:`integer`},`attack`:{`type`:`integer`},`defend`:{`type`:`integer`},`count`:{`type`:`integer`},`gold`:{`type`:`integer`},`rooms`:{`type`:`string`}},`required`:[`nameEn`,`body`,`attack`,`defend`,`count`]}}," &
        "`chests`:{`type`:`object`,`properties`:{`count`:{`type`:`integer`},`goldMin`:{`type`:`integer`},`goldMax`:{`type`:`integer`}}}," &
        "`cards`:{`type`:`array`,`items`:{`type`:`object`,`properties`:{`nameEn`:{`type`:`string`},`nameEl`:{`type`:`string`},`image`:{`type`:`string`},`count`:{`type`:`integer`},`deck`:{`type`:`string`,`enum`:[`treasure`,`spell`]},`effect`:{`type`:`string`,`enum`:[`gold`,`heal`,`attackUp`,`defendUp`,`move`,`damage`,`trap`]},`n`:{`type`:`integer`},`textEn`:{`type`:`string`},`textEl`:{`type`:`string`}},`required`:[`nameEn`,`count`,`deck`,`effect`,`n`]}}," &
        "`spellsPerHero`:{`type`:`integer`},`maxTurns`:{`type`:`integer`}}," &
        "`required`:[`minPlayers`,`maxPlayers`,`coop`,`goal`,`heroes`,`monsters`]}"

    Private Const DungeonExample As String = "{`minPlayers`:1,`maxPlayers`:4,`coop`:true,`goal`:`killAll`,`goldGoal`:30,`music`:`epic`," &
        "`map`:[`#####################`,`#aaaa#....#....#bbbb#`,`#aaaaD.S..#..S.Dbbbb#`,`#aaaa#....D....#bbbb#`,`##D###....#....###D##`," &
        "`#.......S...S.......#`,`##D######.D.######D##`,`#cccc#eeeeeeeee#dddd#`,`#ccccDeeeeeeeeeDdddd#`,`#cccc#eeeeXeeee#dddd#`,`#####################`]," &
        "`moveDice`:2,`hitOn`:4,`heroBlockOn`:5,`monsterBlockOn`:6,`monsterMove`:`chase`,`monsterSteps`:4," &
        "`heroes`:[{`nameEn`:`Barbarian`,`nameEl`:`Βάρβαρος`,`icon`:`🪓`,`image`:``,`body`:8,`attack`:3,`defend`:2}," &
        "{`nameEn`:`Dwarf`,`nameEl`:`Νάνος`,`icon`:`⛏`,`image`:``,`body`:7,`attack`:2,`defend`:2}," &
        "{`nameEn`:`Elf`,`nameEl`:`Ξωτικό`,`icon`:`🏹`,`image`:``,`body`:6,`attack`:2,`defend`:2}," &
        "{`nameEn`:`Wizard`,`nameEl`:`Μάγος`,`icon`:`🧙`,`image`:``,`body`:4,`attack`:1,`defend`:2}]," &
        "`monsters`:[{`nameEn`:`Goblin`,`nameEl`:`Καλικάντζαρος`,`icon`:`👺`,`image`:``,`body`:1,`attack`:2,`defend`:1,`count`:4,`gold`:2,`rooms`:`ab`}," &
        "{`nameEn`:`Orc`,`nameEl`:`Ορκ`,`icon`:`👹`,`image`:``,`body`:1,`attack`:3,`defend`:2,`count`:3,`gold`:3,`rooms`:`cd`}," &
        "{`nameEn`:`Chaos Warrior`,`nameEl`:`Πολεμιστής του Χάους`,`icon`:`💀`,`image`:``,`body`:3,`attack`:3,`defend`:4,`count`:1,`gold`:8,`rooms`:`e`}]," &
        "`chests`:{`count`:4,`goldMin`:5,`goldMax`:25}," &
        "`cards`:[{`nameEn`:`Healing Potion`,`nameEl`:`Θεραπευτικό φίλτρο`,`image`:``,`count`:3,`deck`:`treasure`,`effect`:`heal`,`n`:4,`textEn`:``,`textEl`:``}," &
        "{`nameEn`:`Gold Coins`,`nameEl`:`Χρυσά νομίσματα`,`image`:``,`count`:4,`deck`:`treasure`,`effect`:`gold`,`n`:15,`textEn`:``,`textEl`:``}," &
        "{`nameEn`:`Pit Trap`,`nameEl`:`Παγίδα`,`image`:``,`count`:2,`deck`:`treasure`,`effect`:`trap`,`n`:1,`textEn`:``,`textEl`:``}," &
        "{`nameEn`:`Broadsword`,`nameEl`:`Σπαθί`,`image`:``,`count`:1,`deck`:`treasure`,`effect`:`attackUp`,`n`:1,`textEn`:``,`textEl`:``}," &
        "{`nameEn`:`Fire Ball`,`nameEl`:`Πύρινη σφαίρα`,`image`:``,`count`:3,`deck`:`spell`,`effect`:`damage`,`n`:2,`textEn`:``,`textEl`:``}," &
        "{`nameEn`:`Heal Body`,`nameEl`:`Θεραπεία`,`image`:``,`count`:3,`deck`:`spell`,`effect`:`heal`,`n`:4,`textEn`:``,`textEl`:``}," &
        "{`nameEn`:`Swift Wind`,`nameEl`:`Γρήγορος άνεμος`,`image`:``,`count`:2,`deck`:`spell`,`effect`:`move`,`n`:6,`textEn`:``,`textEl`:``}]," &
        "`spellsPerHero`:1,`maxTurns`:160}"

    Private Shared ReadOnly DungeonEffects As String() = {"gold", "heal", "attackUp", "defendUp", "move", "damage", "trap"}

    Private Shared Sub DungeonProblems(p As Dictionary(Of String, Object), r As List(Of String))
        If Objs(p, "heroes").Count = 0 Then r.Add("Give at least one hero in 'heroes'.")
        If Objs(p, "monsters").Count = 0 Then r.Add("Give at least one monster type in 'monsters'.")
        Dim m = Strs(p, "map")
        If m.Count > 0 Then
            If m.Count < 6 OrElse m.Max(Function(x) x.Length) < 8 Then r.Add("The map is too small (at least 8 wide and 6 tall).")
            If m.Select(Function(x) x.Length).Distinct().Count() > 1 Then r.Add("All map rows must have the same length.")
            If Not m.Any(Function(x) x.Contains("S")) Then r.Add("Mark the hero start squares with 'S' on the map.")
            If OneOf(p, "goal", {"killAll", "exit", "gold"}, "killAll") = "exit" AndAlso Not m.Any(Function(x) x.Contains("X")) Then r.Add("Goal 'exit' needs an 'X' square on the map.")
        End If
        For Each c In Objs(p, "cards")
            If Not DungeonEffects.Contains(Str(c, "effect")) Then r.Add("Card '" & Str(c, "nameEn") & "': effect must be one of " & String.Join(", ", DungeonEffects) & ".")
        Next
        Dim g = Str(p, "goal", "killAll")
        If Not {"killAll", "exit", "gold"}.Contains(g) Then r.Add("goal must be killAll, exit or gold.")
    End Sub

    Private Shared Function DefaultDungeonMap() As List(Of String)
        Return Strs(JO(DungeonExample), "map")
    End Function

    Private Shared Function DungeonNormalize(p As Dictionary(Of String, Object)) As Dictionary(Of String, Object)
        Dim o As New Dictionary(Of String, Object)
        Dim pl = Players(p, 1, 4, 1, 4)
        o("minPlayers") = CDbl(pl.Item1) : o("maxPlayers") = CDbl(pl.Item2)
        o("coop") = Bool(p, "coop", True)
        o("goal") = OneOf(p, "goal", {"killAll", "exit", "gold"}, "killAll")
        o("goldGoal") = CDbl(Int(p, "goldGoal", 30, 5, 500))
        o("music") = OneOf(p, "music", {"calm", "medieval", "war", "pirate", "mystery", "jazz", "tango", "epic"}, "epic")
        ' ---- map ----
        Dim rows = Strs(p, "map").Select(Function(x) If(x, "").Replace(vbTab, " ")).Where(Function(x) x.Trim() <> "").ToList()
        Dim ok = rows.Count >= 6 AndAlso rows.Count <= 24 AndAlso rows.Max(Function(x) x.Length) >= 8 AndAlso rows.Max(Function(x) x.Length) <= 30
        If ok Then
            Dim w = rows.Max(Function(x) x.Length)
            rows = rows.Select(Function(x)
                                   Dim sb As New StringBuilder()
                                   For Each ch In x.PadRight(w, "#"c)
                                       If ch = "#"c OrElse ch = "."c OrElse ch = "D"c OrElse ch = "S"c OrElse ch = "X"c OrElse (ch >= "a"c AndAlso ch <= "z"c) Then
                                           sb.Append(ch)
                                       ElseIf ch = " "c Then
                                           sb.Append("#"c)
                                       Else
                                           sb.Append("."c)
                                       End If
                                   Next
                                   Return sb.ToString()
                               End Function).ToList()
            ' border of walls
            rows(0) = New String("#"c, w) : rows(rows.Count - 1) = New String("#"c, w)
            rows = rows.Select(Function(x) "#" & x.Substring(1, w - 2) & "#").ToList()
            ' enough floor and connected
            Dim floor = 0
            For Each r In rows : floor += r.Count(Function(ch) ch <> "#"c) : Next
            If floor < 20 OrElse Not Connected(rows) Then ok = False
        End If
        If Not ok Then rows = DefaultDungeonMap()
        ' start squares: at least maxPlayers, on corridor squares
        Dim starts = Cells(rows, Function(ch) ch = "S"c)
        If starts.Count < 4 Then
            Dim free = Cells(rows, Function(ch) ch = "."c)
            If free.Count = 0 Then free = Cells(rows, Function(ch) ch <> "#"c AndAlso ch <> "S"c)
            Dim anchor = If(starts.Count > 0, starts(0), free(free.Count \ 2))
            For Each c In free.OrderBy(Function(f) Math.Abs(f.X - anchor.X) + Math.Abs(f.Y - anchor.Y)).Take(4 - starts.Count).ToList()
                SetCell(rows, c, "S"c)
            Next
        End If
        If o("goal").ToString() = "exit" AndAlso Cells(rows, Function(ch) ch = "X"c).Count = 0 Then
            Dim s0 = Cells(rows, Function(ch) ch = "S"c)(0)
            Dim far = Cells(rows, Function(ch) ch = "."c OrElse (ch >= "a"c AndAlso ch <= "z"c)).OrderByDescending(Function(f) Math.Abs(f.X - s0.X) + Math.Abs(f.Y - s0.Y)).FirstOrDefault()
            SetCell(rows, far, "X"c)
        End If
        o("map") = rows.Cast(Of Object).ToList()
        o("moveDice") = CDbl(Int(p, "moveDice", 2, 1, 3))
        o("hitOn") = CDbl(Int(p, "hitOn", 4, 2, 6))
        o("heroBlockOn") = CDbl(Int(p, "heroBlockOn", 5, 2, 6))
        o("monsterBlockOn") = CDbl(Int(p, "monsterBlockOn", 6, 2, 6))
        o("monsterMove") = OneOf(p, "monsterMove", {"chase", "stay"}, "chase")
        o("monsterSteps") = CDbl(Int(p, "monsterSteps", 4, 1, 10))
        ' ---- heroes ----
        Dim icons = {"🪓", "⛏", "🏹", "🧙", "🛡", "🗡"}
        Dim heroes As New List(Of Object)
        Dim k = 0
        For Each h In Objs(p, "heroes").Take(6)
            heroes.Add(Json.NewObj("nameEn", Str(h, "nameEn", Str(h, "name", "Hero " & (k + 1))), "nameEl", Str(h, "nameEl", Str(h, "nameEn", "Ήρωας " & (k + 1))),
                                   "icon", Str(h, "icon", icons(k Mod icons.Length)), "image", Str(h, "image"),
                                   "body", CDbl(Int(h, "body", 6, 2, 12)), "attack", CDbl(Int(h, "attack", 2, 1, 6)), "defend", CDbl(Int(h, "defend", 2, 1, 6))))
            k += 1
        Next
        If heroes.Count = 0 Then heroes = Json.Arr(JO(DungeonExample)("heroes"))
        o("heroes") = heroes
        ' ---- monsters ----
        Dim mons As New List(Of Object)
        k = 0
        Dim micons = {"👺", "👹", "💀", "🧟", "🕷", "🐉"}
        For Each m In Objs(p, "monsters").Take(8)
            mons.Add(Json.NewObj("nameEn", Str(m, "nameEn", Str(m, "name", "Monster " & (k + 1))), "nameEl", Str(m, "nameEl", Str(m, "nameEn", "Τέρας " & (k + 1))),
                                 "icon", Str(m, "icon", micons(k Mod micons.Length)), "image", Str(m, "image"),
                                 "body", CDbl(Int(m, "body", 1, 1, 10)), "attack", CDbl(Int(m, "attack", 2, 1, 6)), "defend", CDbl(Int(m, "defend", 1, 1, 6)),
                                 "count", CDbl(Int(m, "count", 2, 1, 12)), "gold", CDbl(Int(m, "gold", 2, 0, 100)), "rooms", Regex.Replace(Str(m, "rooms", "any"), "[^a-z]", "")))
            k += 1
        Next
        If mons.Count = 0 Then mons = Json.Arr(JO(DungeonExample)("monsters"))
        o("monsters") = mons
        Dim ch0 = Json.Obj(Json.GetV(p, "chests"))
        Dim gmin = Int(ch0, "goldMin", 5, 0, 200)
        o("chests") = Json.NewObj("count", CDbl(Int(ch0, "count", 4, 0, 20)), "goldMin", CDbl(gmin), "goldMax", CDbl(Math.Max(gmin, Int(ch0, "goldMax", 20, 0, 400))))
        Dim cards As New List(Of Object)
        For Each c In Objs(p, "cards").Take(30)
            Dim eff = OneOf(c, "effect", DungeonEffects, "")
            If eff = "" Then Continue For
            cards.Add(Json.NewObj("nameEn", Str(c, "nameEn", Str(c, "name", eff)), "nameEl", Str(c, "nameEl", Str(c, "nameEn", eff)), "image", Str(c, "image"),
                                  "count", CDbl(Int(c, "count", 1, 1, 12)), "deck", OneOf(c, "deck", {"treasure", "spell"}, "treasure"),
                                  "effect", eff, "n", CDbl(Int(c, "n", 2, 1, 50)), "textEn", Str(c, "textEn"), "textEl", Str(c, "textEl")))
        Next
        o("cards") = cards
        o("spellsPerHero") = CDbl(Int(p, "spellsPerHero", 1, 0, 6))
        o("maxTurns") = CDbl(Int(p, "maxTurns", 160, 40, 400))
        Return o
    End Function

    Private Structure Cell
        Public X, Y As Integer
        Public Sub New(x0 As Integer, y0 As Integer)
            X = x0 : Y = y0
        End Sub
        Public ReadOnly Property Key As String
            Get
                Return X & "," & Y
            End Get
        End Property
    End Structure
    Private Shared Function Cells(rows As List(Of String), f As Func(Of Char, Boolean)) As List(Of Cell)
        Dim r As New List(Of Cell)
        For y = 0 To rows.Count - 1
            For x = 0 To rows(y).Length - 1
                If f(rows(y)(x)) Then r.Add(New Cell(x, y))
            Next
        Next
        Return r
    End Function
    Private Shared Sub SetCell(rows As List(Of String), c As Cell, ch As Char)
        Dim a = rows(c.Y).ToCharArray() : a(c.X) = ch : rows(c.Y) = New String(a)
    End Sub
    Private Shared Function Connected(rows As List(Of String)) As Boolean
        Dim open = Cells(rows, Function(ch) ch <> "#"c)
        If open.Count = 0 Then Return False
        Dim seen As New HashSet(Of String) From {open(0).Key}
        Dim q As New Queue(Of Cell) : q.Enqueue(open(0))
        While q.Count > 0
            Dim c = q.Dequeue()
            For Each d In {New Cell(1, 0), New Cell(-1, 0), New Cell(0, 1), New Cell(0, -1)}
                Dim n As New Cell(c.X + d.X, c.Y + d.Y)
                If n.Y < 0 OrElse n.Y >= rows.Count OrElse n.X < 0 OrElse n.X >= rows(n.Y).Length Then Continue For
                If rows(n.Y)(n.X) = "#"c OrElse seen.Contains(n.Key) Then Continue For
                seen.Add(n.Key) : q.Enqueue(n)
            Next
        End While
        Return seen.Count = open.Count
    End Function

    Private Shared Function DungeonCardText(eff As String, n As Integer) As Dictionary(Of String, Object)
        Select Case eff
            Case "gold" : Return Tx("Gain " & n & " gold.", "Κέρδισε " & n & " χρυσά.")
            Case "heal" : Return Tx("Heal " & n & " body points.", "Θεράπευσε " & n & " πόντους ζωής.")
            Case "attackUp" : Return Tx("+" & n & " attack dice for the rest of the game.", "+" & n & " ζάρια επίθεσης για το υπόλοιπο παιχνίδι.")
            Case "defendUp" : Return Tx("+" & n & " defence dice for the rest of the game.", "+" & n & " ζάρια άμυνας για το υπόλοιπο παιχνίδι.")
            Case "move" : Return Tx("Move up to " & n & " more squares.", "Κινήσου έως " & n & " ακόμα τετράγωνα.")
            Case "damage" : Return Tx("Deal " & n & " damage to a monster you can see.", "Κάνε " & n & " ζημιά σε ένα τέρας που βλέπεις.")
            Case "trap" : Return Tx("A trap! Lose " & n & " body points.", "Παγίδα! Χάνεις " & n & " πόντους ζωής.")
        End Select
        Return Tx("", "")
    End Function

    Private Shared Function DungeonGenerate(p As Dictionary(Of String, Object)) As Dictionary(Of String, Object)
        Dim rows = Strs(p, "map")
        Dim coop = Bool(p, "coop", True), goal = Str(p, "goal", "killAll")
        If goal <> "exit" Then
            ' without the exit goal an X square is ordinary floor of the room around it
            For Each c In Cells(rows, Function(ch) ch = "X"c)
                Dim nb = "."c
                For Each d In {New Cell(1, 0), New Cell(-1, 0), New Cell(0, 1), New Cell(0, -1)}
                    Dim y = c.Y + d.Y, x = c.X + d.X
                    If y >= 0 AndAlso y < rows.Count AndAlso x >= 0 AndAlso x < rows(y).Length AndAlso rows(y)(x) >= "a"c AndAlso rows(y)(x) <= "z"c Then nb = rows(y)(x)
                Next
                SetCell(rows, c, nb)
            Next
        End If
        Dim hitOn = Int(p, "hitOn", 4, 2, 6), hb = Int(p, "heroBlockOn", 5, 2, 6), mb = Int(p, "monsterBlockOn", 6, 2, 6)
        Dim rnd As New Random(12345)
        Dim g As New Dictionary(Of String, Object)
        g("players") = Json.NewObj("min", p("minPlayers"), "max", p("maxPlayers"))
        g("theme") = Json.NewObj("music", Str(p, "music", "epic"), "bg", "#1d1a24", "accent", "#d9a441", "cardRatio", 1.4)
        g("playerVars") = JO("{`body`:{`start`:0,`label`:{`en`:`Body`,`el`:`Ζωή`},`icon`:`❤`},`gold`:{`start`:0,`label`:{`en`:`Gold`,`el`:`Χρυσός`},`icon`:`🪙`}}")
        ' legend
        Dim legend = JO("{`D`:{`door`:true},`S`:{`start`:true},`X`:{`exit`:true,`label`:{`en`:`EXIT`,`el`:`ΕΞΟΔΟΣ`},`color`:`#2e6b3a`}}")
        Dim roomLetters = rows.SelectMany(Function(r) r.ToCharArray()).Where(Function(ch) ch >= "a"c AndAlso ch <= "z"c).Distinct().ToList()
        For Each l In roomLetters
            legend(l.ToString()) = Json.NewObj("room", l.ToString(), "hidden", True)
        Next
        If goal <> "exit" Then legend("X") = New Dictionary(Of String, Object)
        g("board") = Json.NewObj("type", "grid", "cells", rows.Cast(Of Object).ToList(), "legend", legend)
        ' free squares for monsters and chests
        Dim used As New HashSet(Of String)
        For Each c In Cells(rows, Function(ch) ch = "S"c OrElse ch = "X"c OrElse ch = "D"c) : used.Add(c.Key) : Next
        ' keep the squares next to the start squares free
        For Each c In Cells(rows, Function(ch) ch = "S"c)
            For dx = -1 To 1
                For dy = -1 To 1
                    used.Add((c.X + dx) & "," & (c.Y + dy))
                Next
            Next
        Next
        Dim pick = Function(letters As String) As String
                       Dim cand = Cells(rows, Function(ch) If(letters = "" OrElse letters = "any", ch >= "a"c AndAlso ch <= "z"c, letters.Contains(ch))).Where(Function(c) Not used.Contains(c.Key)).ToList()
                       If cand.Count = 0 Then cand = Cells(rows, Function(ch) (ch >= "a"c AndAlso ch <= "z"c) OrElse ch = "."c).Where(Function(c) Not used.Contains(c.Key)).ToList()
                       If cand.Count = 0 Then Return Nothing
                       Dim c0 = cand(rnd.Next(cand.Count))
                       used.Add(c0.Key)
                       Return c0.Key
                   End Function
        Dim pieces As New List(Of Object)
        Dim heroTypes As New List(Of Object)
        Dim k = 0
        For Each h In Objs(p, "heroes")
            Dim hid = "hero" & k
            heroTypes.Add(hid)
            Dim pc = Json.NewObj("id", hid, "name", NameOf2(h, "Hero"), "perPlayer", True, "count", 1.0,
                                 "props", Json.NewObj("hero", True, "body", h("body"), "maxBody", h("body"), "attack", h("attack"), "defend", h("defend"), "moveBonus", 0.0))
            If Str(h, "image") <> "" Then pc("image") = Str(h, "image") Else pc("icon") = Str(h, "icon", "🛡")
            pieces.Add(pc) : k += 1
        Next
        k = 0
        Dim totalFoes = 0
        For Each m In Objs(p, "monsters")
            Dim ats As New List(Of Object)
            For i = 1 To Int(m, "count", 1, 1, 12)
                Dim s = pick(Str(m, "rooms", "any"))
                If s IsNot Nothing Then ats.Add(s)
            Next
            If ats.Count = 0 Then Continue For
            totalFoes += ats.Count
            Dim pc = Json.NewObj("id", "mon" & k, "name", NameOf2(m, "Monster"), "count", CDbl(ats.Count), "at", ats, "color", "#7a3b3b",
                                 "props", Json.NewObj("foe", True, "body", m("body"), "attack", m("attack"), "defend", m("defend"), "value", m("gold")))
            If Str(m, "image") <> "" Then pc("image") = Str(m, "image") Else pc("icon") = Str(m, "icon", "👹")
            pieces.Add(pc) : k += 1
        Next
        Dim chests = Json.Obj(p("chests"))
        Dim chestAt As New List(Of Object)
        For i = 1 To Int(chests, "count", 0, 0, 20)
            Dim s = pick("any")
            If s IsNot Nothing Then chestAt.Add(s)
        Next
        If chestAt.Count > 0 Then pieces.Add(Json.NewObj("id", "chest", "name", Tx("Treasure chest", "Σεντούκι"), "count", CDbl(chestAt.Count), "at", chestAt, "icon", "💰", "color", "#b8862b",
                                                         "props", Json.NewObj("chest", True)))
        g("pieces") = pieces
        g("vars") = Json.NewObj("heroTypes", Json.NewObj("start", heroTypes, "hidden", True),
                                "starts", Json.NewObj("start", Cells(rows, Function(ch) ch = "S"c).Select(Function(c) CObj("#" & c.Key)).ToList(), "hidden", True))
        ' cards
        Dim cards As New List(Of Object)
        Dim used2 As New HashSet(Of String)
        Dim hasSpells = False, hasTreasure = False
        For Each c In Objs(p, "cards")
            Dim eff = Str(c, "effect"), n = Int(c, "n", 1, 1, 50)
            Dim deck = Str(c, "deck", "treasure")
            If deck = "spell" Then hasSpells = True Else hasTreasure = True
            Dim txt As Object = DungeonCardText(eff, n)
            If Str(c, "textEn") <> "" Then txt = Tx(Str(c, "textEn"), Str(c, "textEl", Str(c, "textEn")))
            Dim cd = Json.NewObj("id", Uniq(used2, Slug(Str(c, "nameEn"), "card")), "name", NameOf2(c, "Card"), "count", c("count"),
                                 "zone", If(deck = "spell", "spellDeck", "treasure"), "props", Json.NewObj("effect", eff, "n", CDbl(n), "spell", deck = "spell"), "text", txt,
                                 "color", If(deck = "spell", "#3d5a99", "#8a6d2b"))
            If Str(c, "image") <> "" Then cd("image") = Str(c, "image")
            cards.Add(cd)
        Next
        g("zones") = JL("[{`id`:`treasure`,`scope`:`shared`,`show`:`count`,`layout`:`pile`,`label`:{`en`:`Treasure`,`el`:`Θησαυρός`}}," &
                        "{`id`:`spellDeck`,`scope`:`shared`,`show`:`count`,`hidden`:true},{`id`:`used`,`scope`:`shared`,`show`:`count`,`hidden`:true}," &
                        "{`id`:`spells`,`scope`:`player`,`show`:`owner`,`layout`:`hand`,`label`:{`en`:`Spells`,`el`:`Ξόρκια`}}]")
        g("startZone") = "treasure"
        g("cards") = cards
        Dim setup = JL("[{`op`:`shuffle`,`zone`:`treasure`},{`op`:`shuffle`,`zone`:`spellDeck`}," &
                       "{`op`:`forEach`,`list`:`players()`,`as`:`p`,`do`:[{`op`:`place`,`piece`:`first(piecesOf(p, heroTypes[p % len(heroTypes)]))`,`at`:`starts[p % len(starts)]`}]}]")
        If hasSpells AndAlso Int(p, "spellsPerHero", 1, 0, 6) > 0 Then setup.Add(JO("{`op`:`deal`,`from`:`spellDeck`,`to`:`spells`,`count`:%n%,`players`:`players()`}", "n", CDbl(Int(p, "spellsPerHero", 1, 0, 6))))
        setup.Add(JO("{`op`:`call`,`proc`:`hp`}"))
        g("setup") = setup
        Dim steps = Int(p, "monsterSteps", 4, 1, 10)
        Dim chase = Str(p, "monsterMove", "chase") = "chase"
        Dim gmin = Int(chests, "goldMin", 5, 0, 200), gmax = Int(chests, "goldMax", 20, 0, 400)
        g("procs") = JO("{" &
            "`reveal`:[{`op`:`let`,`name`:`near`,`value`:`concat([h.at], neighbors(h.at))`},{`op`:`let`,`name`:`rooms`,`value`:`unique(filter(map(near, s => s.room), r => r != null))`}," &
            "  {`op`:`if`,`cond`:`len(rooms) > 0`,`then`:[{`op`:`set`,`space`:`spaces(s => contains(rooms, s.room) && s.hidden)`,`prop`:`hidden`,`value`:false},{`op`:`sound`,`name`:`reveal`}]}]," &
            "`kill`:[{`op`:`if`,`cond`:`f.body <= 0`,`then`:[{`op`:`removePiece`,`piece`:`f`},{`op`:`add`,`pvar`:`gold`,`value`:`f.value`}," &
            "  {`op`:`log`,`text`:{`en`:`{pc:f} is defeated! +{f.value} gold`,`el`:`{pc:f} νικήθηκε! +{f.value} χρυσά`}},{`op`:`sound`,`name`:`good`}]}]," &
            "`effect`:[{`op`:`switch`,`on`:`c.effect`,`cases`:{" &
            "  `gold`:[{`op`:`add`,`pvar`:`gold`,`value`:`c.n`},{`op`:`sound`,`name`:`coin`}]," &
            "  `heal`:[{`op`:`add`,`piece`:`h`,`prop`:`body`,`value`:`c.n`,`max`:`h.maxBody`},{`op`:`sound`,`name`:`good`}]," &
            "  `attackUp`:[{`op`:`add`,`piece`:`h`,`prop`:`attack`,`value`:`c.n`,`max`:8}]," &
            "  `defendUp`:[{`op`:`add`,`piece`:`h`,`prop`:`defend`,`value`:`c.n`,`max`:8}]," &
            "  `trap`:[{`op`:`add`,`piece`:`h`,`prop`:`body`,`value`:`-c.n`},{`op`:`sound`,`name`:`bad`}]," &
            "  `move`:[{`op`:`choose`,`kind`:`space`,`list`:`reach(h.at, c.n)`,`as`:`d2`,`optional`:true,`prompt`:{`en`:`Move up to {c.n} squares`,`el`:`Κινήσου έως {c.n} τετράγωνα`}," &
            "     `bot`:`-(min(map(targets(h), s => distance(it, s))) ?? 0)`},{`op`:`if`,`cond`:`d2 != null`,`then`:[{`op`:`movePiece`,`piece`:`h`,`to`:`d2`},{`op`:`call`,`proc`:`reveal`,`args`:{`h`:`h`}}]}]," &
            "  `damage`:[{`op`:`let`,`name`:`tg`,`value`:`filter(onBoard(m => m.foe && !m.at.hidden), m => adjacent(h.at, m.at) || los(h.at, m.at))`}," &
            "     {`op`:`if`,`cond`:`len(tg) > 0`,`then`:[{`op`:`choose`,`kind`:`piece`,`list`:`tg`,`as`:`f`,`prompt`:{`en`:`Choose a monster`,`el`:`Διάλεξε τέρας`},`bot`:`-it.body`}," &
            "        {`op`:`add`,`piece`:`f`,`prop`:`body`,`value`:`-c.n`},{`op`:`log`,`text`:{`en`:`{c:c} hits {pc:f} for {c.n}`,`el`:`{c:c} χτυπά {pc:f} για {c.n}`}},{`op`:`call`,`proc`:`kill`,`args`:{`f`:`f`}}]," &
            "      `else`:[{`op`:`log`,`text`:{`en`:`No monster in sight.`,`el`:`Κανένα τέρας σε οπτική επαφή.`}}]}]" &
            "}}]," &
            "`monsters`:[{`op`:`forEach`,`list`:`filter(onBoard(m => m.foe && !m.at.hidden), m => h.at != null && distance(m.at, h.at) <= %reach%)`,`as`:`m`,`do`:[" &
            If(chase, "  {`op`:`if`,`cond`:`h.at != null && !adjacent(m.at, h.at)`,`then`:[{`op`:`let`,`name`:`opts`,`value`:`reach(m.at, %steps%)`}," &
                      "    {`op`:`if`,`cond`:`len(opts) > 0`,`then`:[{`op`:`let`,`name`:`bs`,`value`:`first(sort(opts, s => distance(s, h.at)))`}," &
                      "      {`op`:`if`,`cond`:`distance(bs, h.at) < distance(m.at, h.at)`,`then`:[{`op`:`movePiece`,`piece`:`m`,`to`:`bs`}]}]}]},", "") &
            "  {`op`:`if`,`cond`:`h.at != null && adjacent(m.at, h.at) && h.body > 0`,`then`:[{`op`:`roll`,`dice`:`m.attack`,`as`:`mr`},{`op`:`roll`,`dice`:`h.defend`,`as`:`dr`}," &
            "    {`op`:`let`,`name`:`hurt`,`value`:`max(0, count(mr, d => d >= %hit%) - count(dr, d => d >= %hb%))`}," &
            "    {`op`:`if`,`cond`:`hurt > 0`,`then`:[{`op`:`add`,`piece`:`h`,`prop`:`body`,`value`:`-hurt`},{`op`:`log`,`text`:{`en`:`{pc:m} wounds {p:me} (-{hurt})`,`el`:`{pc:m} τραυματίζει {p:me} (-{hurt})`}},{`op`:`sound`,`name`:`bad`}]," &
            "     `else`:[{`op`:`log`,`text`:{`en`:`{p:me} blocks {pc:m}`,`el`:`{p:me} αποκρούει {pc:m}`}}]}]}]}]," &
            "`hp`:[{`op`:`forEach`,`list`:`players()`,`as`:`p`,`do`:[{`op`:`set`,`pvar`:`body`,`of`:`p`,`value`:`sum(filter(piecesOf(p), x => x.hero && x.at != null), x => x.body)`}]}]," &
            "`death`:[{`op`:`if`,`cond`:`h.body <= 0`,`then`:[{`op`:`log`,`text`:{`en`:`{p:me} has fallen!`,`el`:`{p:me} έπεσε!`}},{`op`:`removePiece`,`piece`:`h`},{`op`:`eliminate`,`player`:`me`},{`op`:`sound`,`name`:`out`}]}]" &
            "}", "reach", CDbl(steps + 2), "steps", CDbl(steps), "hit", CDbl(hitOn), "hb", CDbl(hb))
        ' "targets(h)" is not a function: replace it with the expression (kept readable above)
        Dim targetExpr = "concat(map(onBoard(x => x.foe || x.chest), x => x.at), spaces(s => s.hidden" & If(goal = "exit", " || s.exit", "") & "))"
        Dim procsJson = Json.Stringify(g("procs"), False).Replace("targets(h)", targetExpr)
        g("procs") = Json.Parse(procsJson)
        ' ---- the turn ----
        Dim turn = JL("[{`op`:`let`,`name`:`h`,`value`:`first(filter(piecesOf(me), x => x.hero && x.at != null))`}," &
            "{`op`:`if`,`cond`:`h == null`,`then`:[{`op`:`eliminate`,`player`:`me`},{`op`:`endTurn`}]}," &
            "{`op`:`roll`,`dice`:%md%,`sides`:6,`as`:`r`},{`op`:`sound`,`name`:`dice`}," &
            "{`op`:`let`,`name`:`tg`,`value`:%tgx%}," &
            "{`op`:`choose`,`kind`:`space`,`list`:`reach(h.at, sum(r) + h.moveBonus)`,`as`:`dest`,`optional`:true,`passLabel`:{`en`:`Stay here`,`el`:`Μείνε εδώ`}," &
            "  `prompt`:{`en`:`You rolled {sum(r)}: move up to {sum(r) + h.moveBonus} squares`,`el`:`Έφερες {sum(r)}: κινήσου έως {sum(r) + h.moveBonus} τετράγωνα`}," &
            "  `bot`:`-(min(map(tg, s => distance(it, s))) ?? 0)`,`botPass`:`-(min(map(tg, s => distance(h.at, s))) ?? 0)`}," &
            "{`op`:`if`,`cond`:`dest != null`,`then`:[{`op`:`movePiece`,`piece`:`h`,`to`:`dest`}]}," &
            "{`op`:`call`,`proc`:`reveal`,`args`:{`h`:`h`}}]",
            "md", CDbl(Int(p, "moveDice", 2, 1, 3)), "tgx", targetExpr)
        If goal = "exit" Then
            turn.Add(JO("{`op`:`if`,`cond`:`h.at.exit`,`then`:[{`op`:`log`,`text`:{`en`:`{p:me} escapes the dungeon!`,`el`:`{p:me} δραπετεύει από το μπουντρούμι!`}},{`op`:`win`,`players`:%w%}]}",
                        "w", If(coop, "players()", "[me]")))
        End If
        turn.Add(JO("{`op`:`let`,`name`:`foes`,`value`:`filter(onBoard(m => m.foe), m => adjacent(h.at, m.at))`}"))
        turn.Add(JO("{`op`:`let`,`name`:`chests`,`value`:`filter(onBoard(m => m.chest), m => adjacent(h.at, m.at) || m.at == h.at)`}"))
        turn.Add(JO("{`op`:`let`,`name`:`seen`,`value`:`filter(onBoard(m => m.foe && !m.at.hidden), m => adjacent(h.at, m.at) || los(h.at, m.at))`}"))
        turn.Add(JO("{`op`:`let`,`name`:`castable`,`value`:`filter(zone('spells', me), c => c.effect != 'damage' || len(seen) > 0)`}"))
        turn.Add(JO("{`op`:`choose`,`kind`:`action`,`as`:`act`,`prompt`:{`en`:`Your action`,`el`:`Η ενέργειά σου`}," &
            "`bot`:`it == 'attack' ? 4 : it == 'spell' ? 3 : it == 'open' ? 2.5 : it == 'rest' ? (h.body < h.maxBody ? 1 : 0) : 0`," &
            "`options`:[" &
            "{`id`:`attack`,`label`:{`en`:`⚔ Attack`,`el`:`⚔ Επίθεση`},`if`:`len(foes) > 0`,`do`:[" &
            "  {`op`:`choose`,`kind`:`piece`,`list`:`foes`,`as`:`f`,`prompt`:{`en`:`Attack which monster?`,`el`:`Ποιο τέρας χτυπάς;`},`bot`:`-it.body`}," &
            "  {`op`:`roll`,`dice`:`h.attack`,`as`:`ar`},{`op`:`roll`,`dice`:`f.defend`,`as`:`dr`},{`op`:`sound`,`name`:`dice`}," &
            "  {`op`:`let`,`name`:`dmg`,`value`:`max(0, count(ar, d => d >= %hit%) - count(dr, d => d >= %mb%))`}," &
            "  {`op`:`add`,`piece`:`f`,`prop`:`body`,`value`:`-dmg`}," &
            "  {`op`:`log`,`text`:{`en`:`{p:me} attacks {pc:f}: {dmg} damage`,`el`:`{p:me} επιτίθεται σε {pc:f}: {dmg} ζημιά`}},{`op`:`call`,`proc`:`kill`,`args`:{`f`:`f`}}]}," &
            "{`id`:`spell`,`label`:{`en`:`✨ Cast a spell`,`el`:`✨ Ξόρκι`},`if`:`len(castable) > 0`,`do`:[" &
            "  {`op`:`choose`,`kind`:`card`,`list`:`castable`,`as`:`c`,`prompt`:{`en`:`Choose a spell`,`el`:`Διάλεξε ξόρκι`},`bot`:`it.effect == 'damage' ? 3 : it.effect == 'heal' ? (h.body < h.maxBody - 1 ? 4 : -1) : 1`}," &
            "  {`op`:`move`,`cards`:`c`,`to`:`used`},{`op`:`log`,`text`:{`en`:`{p:me} casts {c:c}`,`el`:`{p:me} ρίχνει {c:c}`}},{`op`:`call`,`proc`:`effect`,`args`:{`c`:`c`,`h`:`h`}}]}," &
            "{`id`:`open`,`label`:{`en`:`💰 Open the chest`,`el`:`💰 Άνοιξε το σεντούκι`},`if`:`len(chests) > 0`,`do`:[" &
            "  {`op`:`removePiece`,`piece`:`first(chests)`}," &
            "  {`op`:`if`,`cond`:`count('treasure') > 0`,`then`:[{`op`:`move`,`from`:`treasure`,`to`:`used`,`as`:`c`},{`op`:`reveal`,`cards`:`c`}," &
            "     {`op`:`log`,`text`:{`en`:`{p:me} finds {c:c}`,`el`:`{p:me} βρίσκει {c:c}`}},{`op`:`call`,`proc`:`effect`,`args`:{`c`:`c`,`h`:`h`}}]," &
            "   `else`:[{`op`:`let`,`name`:`gg`,`value`:`%gmin% + rand(%gspan%)`},{`op`:`add`,`pvar`:`gold`,`value`:`gg`},{`op`:`sound`,`name`:`coin`}," &
            "     {`op`:`log`,`text`:{`en`:`{p:me} finds {gg} gold`,`el`:`{p:me} βρίσκει {gg} χρυσά`}}]}]}," &
            "{`id`:`rest`,`label`:{`en`:`Rest (+1 body)`,`el`:`Ξεκούραση (+1 ζωή)`},`do`:[{`op`:`add`,`piece`:`h`,`prop`:`body`,`value`:1,`max`:`h.maxBody`}]}" &
            "]}", "hit", CDbl(hitOn), "mb", CDbl(mb), "gmin", CDbl(gmin), "gspan", CDbl(Math.Max(1, gmax - gmin + 1))))
        turn.Add(JO("{`op`:`call`,`proc`:`death`,`args`:{`h`:`h`}}"))
        turn.Add(JO("{`op`:`call`,`proc`:`hp`}"))
        turn.Add(JO("{`op`:`if`,`cond`:`h.body > 0`,`then`:[{`op`:`call`,`proc`:`monsters`,`args`:{`h`:`h`}},{`op`:`call`,`proc`:`death`,`args`:{`h`:`h`}}]}"))
        turn.Add(JO("{`op`:`call`,`proc`:`hp`}"))
        g("turn") = turn
        Dim maxT = Int(p, "maxTurns", 160, 40, 400)
        Dim winAll = If(coop, "players()", "best(players(), p => p.gold)")
        Select Case goal
            Case "gold"
                g("end") = Json.NewObj("when", "any(players(), p => p.gold >= " & Int(p, "goldGoal", 30, 5, 500) & ") || len(active()) == 0 || turnNo >= " & maxT,
                                       "winners", If(coop, "any(players(), p => p.gold >= " & Int(p, "goldGoal", 30, 5, 500) & ") ? players() : []", "best(players(), p => p.gold)"))
            Case "exit"
                g("end") = Json.NewObj("when", "len(active()) == 0 || turnNo >= " & maxT, "winners", If(coop, "[]", "best(players(), p => p.gold)"))
            Case Else
                g("end") = Json.NewObj("when", "len(onBoard(m => m.foe)) == 0 || len(active()) == 0 || turnNo >= " & maxT,
                                       "winners", If(coop, "len(onBoard(m => m.foe)) == 0 ? players() : []", "best(players(), p => p.gold)"))
        End Select
        g("bot") = Json.NewObj("eval", If(coop AndAlso goal = "killAll", "1 - len(onBoard(m => m.foe)) / " & Math.Max(1, totalFoes), "me.gold / " & If(goal = "gold", Int(p, "goldGoal", 30, 5, 500), 40)), "maxOps", 4000.0)
        g("rulesText") = Tx(
            "Each player is a hero. On your turn roll " & Int(p, "moveDice", 2, 1, 3) & " dice and move up to that many squares (dark rooms light up when you come next to them). " &
            "Then attack a monster next to you (each die showing " & hitOn & "+ hits, monsters block on " & mb & "+), cast a spell, open a chest next to you, or rest. " &
            "Afterwards nearby monsters " & If(chase, "come towards you and ", "") & "attack you (you block on " & hb & "+). " &
            If(goal = "killAll", "Defeat all the monsters" & If(coop, " together.", "; the richest hero wins."),
               If(goal = "exit", "Reach the EXIT square" & If(coop, " — then everyone wins.", " first to win."), "Collect " & Int(p, "goldGoal", 30, 5, 500) & " gold to win.")),
            "Κάθε παίκτης είναι ένας ήρωας. Στη σειρά σου ρίξε " & Int(p, "moveDice", 2, 1, 3) & " ζάρια και κινήσου έως τόσα τετράγωνα (τα σκοτεινά δωμάτια φωτίζονται όταν πλησιάσεις). " &
            "Μετά επιτέθου σε τέρας δίπλα σου (κάθε ζάρι " & hitOn & "+ χτυπά, τα τέρατα αποκρούουν με " & mb & "+), ρίξε ξόρκι, άνοιξε σεντούκι ή ξεκουράσου. " &
            "Μετά τα κοντινά τέρατα " & If(chase, "έρχονται προς εσένα και ", "") & "σου επιτίθενται (αποκρούεις με " & hb & "+). " &
            If(goal = "killAll", "Νικήστε όλα τα τέρατα" & If(coop, " μαζί.", "· νικά ο πλουσιότερος ήρωας."),
               If(goal = "exit", "Φτάσε στην ΕΞΟΔΟ" & If(coop, " — τότε νικάτε όλοι.", " πρώτος για να νικήσεις."), "Μάζεψε " & Int(p, "goldGoal", 30, 5, 500) & " χρυσά για να νικήσεις.")))
        Return g
    End Function

    ' =====================================================================================
    ' RACE
    ' =====================================================================================
    Private Const RaceDescribe As String =
"Roll-and-move race (Snakes & Ladders, Ludo, the Goose game). The track is a numbered path of squares from 1 to length. " &
"On a turn the player rolls the dice and moves one of their pieces forward. Special squares send pieces up or down, give extra rolls, make you skip a turn, and so on. " &
"The first player to bring all their pieces to the last square wins." & vbLf &
"Parameters:" & vbLf &
"- minPlayers, maxPlayers (2-6)." & vbLf &
"- length: number of squares on the track (20-120). width: squares per row on the screen (6-12)." & vbLf &
"- dice: how many dice (1-3); sides: sides per die (4-12)." & vbLf &
"- piecesPerPlayer (1-4)." & vbLf &
"- enterOn: 0 = pieces simply start moving; a number (e.g. 6) = a piece can only come onto the track when a die shows that number (Ludo)." & vbLf &
"- capture: true = landing on another player's piece sends it back to the start." & vbLf &
"- exactFinish: true = you need the exact number to reach the last square." & vbLf &
"- extraRollOn: 0 = none, or the die number that gives another turn (e.g. 6)." & vbLf &
"- specials: list {at (square number), kind, to, n}. kind: 'jump' (move to square 'to' — a ladder when 'to' is higher, a snake when lower), " &
"'forward' (n squares forward), 'back' (n squares back), 'again' (roll again), 'skip' (miss the next turn), 'start' (back to the start)." & vbLf &
"- maxTurns: safety limit (100-1000)."

    Private Const RaceSchema As String = "{`type`:`object`,`properties`:{`minPlayers`:{`type`:`integer`},`maxPlayers`:{`type`:`integer`},`length`:{`type`:`integer`},`width`:{`type`:`integer`}," &
        "`dice`:{`type`:`integer`},`sides`:{`type`:`integer`},`piecesPerPlayer`:{`type`:`integer`},`enterOn`:{`type`:`integer`},`capture`:{`type`:`boolean`},`exactFinish`:{`type`:`boolean`},`extraRollOn`:{`type`:`integer`}," &
        "`specials`:{`type`:`array`,`items`:{`type`:`object`,`properties`:{`at`:{`type`:`integer`},`kind`:{`type`:`string`,`enum`:[`jump`,`forward`,`back`,`again`,`skip`,`start`]},`to`:{`type`:`integer`},`n`:{`type`:`integer`}},`required`:[`at`,`kind`]}}," &
        "`maxTurns`:{`type`:`integer`}},`required`:[`minPlayers`,`maxPlayers`,`length`,`dice`,`sides`,`piecesPerPlayer`,`specials`]}"

    Private Const RaceExample As String = "{`minPlayers`:2,`maxPlayers`:4,`length`:64,`width`:8,`dice`:1,`sides`:6,`piecesPerPlayer`:1,`enterOn`:0,`capture`:false,`exactFinish`:false,`extraRollOn`:6,`music`:`calm`," &
        "`specials`:[{`at`:4,`kind`:`jump`,`to`:18,`n`:0},{`at`:9,`kind`:`jump`,`to`:27,`n`:0},{`at`:21,`kind`:`jump`,`to`:42,`n`:0},{`at`:36,`kind`:`jump`,`to`:52,`n`:0}," &
        "{`at`:17,`kind`:`jump`,`to`:7,`n`:0},{`at`:33,`kind`:`jump`,`to`:12,`n`:0},{`at`:47,`kind`:`jump`,`to`:26,`n`:0},{`at`:62,`kind`:`jump`,`to`:40,`n`:0}," &
        "{`at`:14,`kind`:`again`,`to`:0,`n`:0},{`at`:29,`kind`:`skip`,`to`:0,`n`:0},{`at`:44,`kind`:`back`,`to`:0,`n`:3},{`at`:55,`kind`:`forward`,`to`:0,`n`:2}],`maxTurns`:600}"

    Private Shared Sub RaceProblems(p As Dictionary(Of String, Object), r As List(Of String))
        Dim L = Int(p, "length", 0, 0, 100000)
        If L < 20 OrElse L > 120 Then r.Add("length must be between 20 and 120.")
        For Each s In Objs(p, "specials")
            Dim a = Int(s, "at", 0, -1000, 100000)
            If a <= 1 OrElse a >= L Then r.Add("Special square " & a & " must be between 2 and " & (L - 1) & ".")
            Dim k = Str(s, "kind")
            If Not {"jump", "forward", "back", "again", "skip", "start"}.Contains(k) Then r.Add("Special square " & a & ": kind must be jump, forward, back, again, skip or start.")
            If k = "jump" AndAlso (Int(s, "to", 0, -1000, 100000) < 1 OrElse Int(s, "to", 0, -1000, 100000) >= L) Then r.Add("Special square " & a & ": 'to' must be a square between 1 and " & (L - 1) & ".")
        Next
    End Sub

    Private Shared Function RaceNormalize(p As Dictionary(Of String, Object)) As Dictionary(Of String, Object)
        Dim o As New Dictionary(Of String, Object)
        Dim pl = Players(p, 2, 6, 2, 4)
        o("minPlayers") = CDbl(pl.Item1) : o("maxPlayers") = CDbl(pl.Item2)
        Dim L = Int(p, "length", 64, 20, 120)
        o("length") = CDbl(L)
        o("width") = CDbl(Int(p, "width", If(L <= 40, 8, 10), 6, 12))
        o("dice") = CDbl(Int(p, "dice", 1, 1, 3))
        o("sides") = CDbl(Int(p, "sides", 6, 4, 12))
        o("piecesPerPlayer") = CDbl(Int(p, "piecesPerPlayer", 1, 1, 4))
        Dim en = Int(p, "enterOn", 0, 0, 12)
        If en > CInt(o("sides")) Then en = CInt(o("sides"))
        o("enterOn") = CDbl(en)
        o("capture") = Bool(p, "capture", False)
        o("exactFinish") = Bool(p, "exactFinish", False)
        Dim xr = Int(p, "extraRollOn", 0, 0, 12)
        o("extraRollOn") = CDbl(If(xr > CInt(o("sides")), 0, xr))
        o("music") = OneOf(p, "music", {"calm", "medieval", "war", "pirate", "mystery", "jazz", "tango", "epic"}, "calm")
        Dim sp As New List(Of Object)
        Dim taken As New HashSet(Of Integer)
        For Each s In Objs(p, "specials")
            Dim a = Int(s, "at", 0, -1000, 100000)
            Dim k = OneOf(s, "kind", {"jump", "forward", "back", "again", "skip", "start"}, "")
            If k = "" OrElse a <= 1 OrElse a >= L OrElse taken.Contains(a) Then Continue For
            Dim t = Int(s, "to", 0, -100000, 100000), n = Int(s, "n", 2, 1, 20)
            If k = "jump" Then
                If t < 1 OrElse t >= L OrElse t = a Then Continue For
            End If
            taken.Add(a)
            sp.Add(Json.NewObj("at", CDbl(a), "kind", k, "to", CDbl(If(k = "jump", t, 0)), "n", CDbl(n)))
            If sp.Count >= 40 Then Exit For
        Next
        ' no chains: a jump must not land on another special square
        sp = sp.Where(Function(x)
                          Dim d = Json.Obj(x)
                          Return Json.Str(d, "kind") <> "jump" OrElse Not taken.Contains(CInt(Json.Num(d, "to")))
                      End Function).ToList()
        o("specials") = sp
        o("maxTurns") = CDbl(Int(p, "maxTurns", 600, 100, 1000))
        Return o
    End Function

    Private Shared Function RaceGenerate(p As Dictionary(Of String, Object)) As Dictionary(Of String, Object)
        Dim L = Int(p, "length", 64, 20, 120), W = Int(p, "width", 8, 6, 12)
        Dim H = (L + W - 1) \ W
        Dim pos As New List(Of Object)
        Dim grid As Char()() = New Char(H - 1)() {}
        For y = 0 To H - 1 : grid(y) = New String(" "c, W).ToCharArray() : Next
        Dim extra As New Dictionary(Of String, Object)
        For k = 1 To L
            Dim r = (k - 1) \ W, c = (k - 1) Mod W
            If r Mod 2 = 1 Then c = W - 1 - c
            Dim y = H - 1 - r
            grid(y)(c) = "."c
            pos.Add("#" & c & "," & y)
            extra(c & "," & y) = Json.NewObj("label", k.ToString(), "color", If(k = L, "#c9a227", If((r + c) Mod 2 = 0, "#2f3a55", "#283149")))
        Next
        Dim spMap As New Dictionary(Of String, Object)
        For Each s In Objs(p, "specials")
            Dim a = Int(s, "at", 2, 2, L - 1), kind = Str(s, "kind"), t = Int(s, "to", 0, 0, L), n = Int(s, "n", 2, 1, 20)
            spMap(a.ToString()) = Json.NewObj("kind", kind, "to", CDbl(t), "n", CDbl(n))
            Dim cellKey = CStr(pos(a - 1)).Substring(1)
            Dim lab As String, col As String
            Select Case kind
                Case "jump" : lab = a & If(t > a, "↑", "↓") & t : col = If(t > a, "#2e7d32", "#a33b3b")
                Case "forward" : lab = a & " +" & n : col = "#3c7a3c"
                Case "back" : lab = a & " −" & n : col = "#b0603a"
                Case "again" : lab = a & " 🎲" : col = "#b8962e"
                Case "skip" : lab = a & " ⏸" : col = "#555b66"
                Case Else : lab = a & " ⟲" : col = "#7a2f5a"
            End Select
            extra(cellKey) = Json.NewObj("label", lab, "color", col)
        Next
        Dim g As New Dictionary(Of String, Object)
        g("players") = Json.NewObj("min", p("minPlayers"), "max", p("maxPlayers"))
        g("theme") = Json.NewObj("music", Str(p, "music", "calm"), "bg", "#1f2740", "accent", "#f0c75e", "cardRatio", 1.4)
        g("board") = Json.NewObj("type", "grid", "cells", grid.Select(Function(rw) CObj(New String(rw))).ToList(), "extra", extra)
        Dim ppp = Int(p, "piecesPerPlayer", 1, 1, 4)
        g("pieces") = JL("[{`id`:`pawn`,`name`:{`en`:`Pawn`,`el`:`Πιόνι`},`perPlayer`:true,`count`:%n%,`icon`:`♟`,`props`:{`pos`:0,`home`:false}}]", "n", CDbl(ppp))
        g("vars") = Json.NewObj("path", Json.NewObj("start", pos, "hidden", True), "sp", Json.NewObj("start", spMap, "hidden", True))
        g("playerVars") = JO("{`home`:{`start`:0,`label`:{`en`:`Home`,`el`:`Σπίτι`},`icon`:`🏁`},`skip`:{`start`:false,`label`:{`en`:`Skips a turn`,`el`:`Χάνει γύρο`},`icon`:`⏸`,`flag`:true}}")
        g("zones") = JL("[{`id`:`none`,`scope`:`shared`,`show`:`count`,`hidden`:true}]")
        g("cards") = New List(Of Object)
        Dim exact = Bool(p, "exactFinish", False), capture = Bool(p, "capture", False)
        Dim enterOn = Int(p, "enterOn", 0, 0, 12), xr = Int(p, "extraRollOn", 0, 0, 12)
        Dim dice = Int(p, "dice", 1, 1, 3), sides = Int(p, "sides", 6, 4, 12)
        Dim canMove = "x.at != null && !x.home" & If(exact, " && x.pos + t <= " & L, "")
        Dim canEnter = If(enterOn = 0, "true", "contains(r, " & enterOn & ")")
        Dim enterTo = If(enterOn = 0, "min(t, " & L & ")", "1")
        g("procs") = JO("{`go`:[" &
            "{`op`:`let`,`name`:`np`,`value`:`min(np0, %L%)`},{`op`:`let`,`name`:`s`,`value`:`get(sp, str(np))`}," &
            "{`op`:`if`,`cond`:`s != null`,`then`:[{`op`:`switch`,`on`:`s.kind`,`cases`:{" &
            "  `jump`:[{`op`:`set`,`local`:`np`,`value`:`s.to`},{`op`:`log`,`text`:{`en`:`{p:me} jumps to square {np}`,`el`:`{p:me} πηγαίνει στο τετράγωνο {np}`}},{`op`:`sound`,`name`:`reveal`}]," &
            "  `forward`:[{`op`:`set`,`local`:`np`,`value`:`min(%L1%, np + s.n)`},{`op`:`log`,`text`:{`en`:`{p:me} moves {s.n} more`,`el`:`{p:me} προχωρά {s.n} ακόμα`}}]," &
            "  `back`:[{`op`:`set`,`local`:`np`,`value`:`max(1, np - s.n)`},{`op`:`log`,`text`:{`en`:`{p:me} goes back {s.n}`,`el`:`{p:me} γυρίζει πίσω {s.n}`}},{`op`:`sound`,`name`:`bad`}]," &
            "  `again`:[{`op`:`extraTurn`},{`op`:`log`,`text`:{`en`:`{p:me} rolls again!`,`el`:`{p:me} ξαναρίχνει!`}}]," &
            "  `skip`:[{`op`:`set`,`pvar`:`skip`,`value`:true},{`op`:`log`,`text`:{`en`:`{p:me} will miss the next turn`,`el`:`{p:me} χάνει τον επόμενο γύρο`}}]," &
            "  `start`:[{`op`:`set`,`local`:`np`,`value`:0},{`op`:`log`,`text`:{`en`:`{p:me} goes back to the start!`,`el`:`{p:me} γυρίζει στην αρχή!`}},{`op`:`sound`,`name`:`bad`}]}}]}," &
            If(capture, "{`op`:`if`,`cond`:`np > 0 && np < %L%`,`then`:[{`op`:`forEach`,`list`:`pieces(x => x.owner != me && x.pos == np && !x.home)`,`as`:`v`,`do`:[" &
                        "{`op`:`set`,`piece`:`v`,`prop`:`pos`,`value`:0},{`op`:`removePiece`,`piece`:`v`},{`op`:`log`,`text`:{`en`:`{p:me} sends {p:v.owner} back to the start!`,`el`:`{p:me} στέλνει {p:v.owner} στην αρχή!`}},{`op`:`sound`,`name`:`out`}]}]},", "") &
            "{`op`:`set`,`piece`:`pc`,`prop`:`pos`,`value`:`np`}," &
            "{`op`:`if`,`cond`:`np <= 0`,`then`:[{`op`:`removePiece`,`piece`:`pc`}],`else`:[{`op`:`movePiece`,`piece`:`pc`,`to`:`path[np - 1]`}]}," &
            "{`op`:`if`,`cond`:`np >= %L%`,`then`:[{`op`:`set`,`piece`:`pc`,`prop`:`home`,`value`:true},{`op`:`removePiece`,`piece`:`pc`},{`op`:`add`,`pvar`:`home`,`value`:1}," &
            "  {`op`:`log`,`text`:{`en`:`{p:me} brings a piece home!`,`el`:`{p:me} φέρνει ένα πιόνι στο τέρμα!`}},{`op`:`sound`,`name`:`good`}]}]}",
            "L", CDbl(L), "L1", CDbl(L - 1))
        g("turn") = JL("[" &
            "{`op`:`if`,`cond`:`me.skip`,`then`:[{`op`:`set`,`pvar`:`skip`,`value`:false},{`op`:`log`,`text`:{`en`:`{p:me} misses this turn`,`el`:`{p:me} χάνει αυτόν τον γύρο`}},{`op`:`endTurn`}]}," &
            "{`op`:`choose`,`kind`:`action`,`auto`:false,`as`:`go0`,`prompt`:{`en`:`Your turn`,`el`:`Η σειρά σου`},`options`:[{`id`:`roll`,`label`:{`en`:`🎲 Roll the dice`,`el`:`🎲 Ρίξε τα ζάρια`}}]}," &
            "{`op`:`roll`,`dice`:%dice%,`sides`:%sides%,`as`:`r`},{`op`:`sound`,`name`:`dice`},{`op`:`let`,`name`:`t`,`value`:`sum(r)`}," &
            "{`op`:`log`,`text`:{`en`:`{p:me} rolls {t}`,`el`:`{p:me} φέρνει {t}`}}," &
            "{`op`:`let`,`name`:`movable`,`value`:%cm%}," &
            "{`op`:`let`,`name`:`waiting`,`value`:`filter(piecesOf(me, 'pawn'), x => x.at == null && !x.home)`}," &
            "{`op`:`choose`,`kind`:`action`,`as`:`act`,`prompt`:{`en`:`You rolled {t}`,`el`:`Έφερες {t}`},`bot`:`it == 'enter' ? 2 : 1`,`options`:[" &
            "  {`id`:`enter`,`label`:{`en`:`Start a new piece`,`el`:`Βγάλε νέο πιόνι`},`if`:`len(waiting) > 0 && %%ce%%`,`do`:[" &
            "     {`op`:`call`,`proc`:`go`,`args`:{`pc`:`first(waiting)`,`np0`:%et%}}]}," &
            "  {`id`:`move`,`label`:{`en`:`Move a piece`,`el`:`Κίνησε πιόνι`},`if`:`len(movable) > 0`,`do`:[" &
            "     {`op`:`choose`,`kind`:`piece`,`list`:`movable`,`as`:`pc`,`prompt`:{`en`:`Move which piece {t} squares?`,`el`:`Ποιο πιόνι κινείς {t} τετράγωνα;`}," &
            "       `bot`:`(get(sp, str(it.pos + t)) != null && get(sp, str(it.pos + t)).kind == 'jump' ? (get(sp, str(it.pos + t)).to - it.pos - t) : 0) + it.pos * 0.1`}," &
            "     {`op`:`call`,`proc`:`go`,`args`:{`pc`:`pc`,`np0`:`pc.pos + t`}}]}," &
            "  {`id`:`none`,`label`:{`en`:`No move possible`,`el`:`Καμία κίνηση`},`if`:`len(movable) == 0 && !(len(waiting) > 0 && %%ce%%)`,`do`:[]}]}" &
            If(xr > 0, ",{`op`:`if`,`cond`:`contains(r, %xr%) && !me.skip`,`then`:[{`op`:`extraTurn`},{`op`:`log`,`text`:{`en`:`{p:me} rolled a %xr% and plays again`,`el`:`{p:me} έφερε %xr% και ξαναπαίζει`}}]}", "") &
            "]", "dice", CDbl(dice), "sides", CDbl(sides), "cm", "filter(piecesOf(me, 'pawn'), x => " & canMove & ")", "ce", canEnter, "et", enterTo, "xr", CDbl(xr))
        Dim maxT = Int(p, "maxTurns", 600, 100, 1000)
        g("end") = Json.NewObj("when", "any(players(), p => p.home >= " & ppp & ") || turnNo >= " & maxT,
                               "winners", "any(players(), p => p.home >= " & ppp & ") ? filter(players(), p => p.home >= " & ppp & ") : best(players(), p => sum(piecesOf(p, 'pawn'), x => x.home ? " & L & " : x.pos))")
        g("bot") = Json.NewObj("eval", "sum(piecesOf(me, 'pawn'), x => x.home ? " & L & " : x.pos) / " & (L * ppp))
        Dim spText = Objs(p, "specials").Count
        g("rulesText") = Tx(
            "Roll " & dice & " " & If(sides = 6, "", sides & "-sided ") & If(dice = 1, "die", "dice") & " and move one of your pieces forward along the track from square 1 to " & L & ". " &
            If(enterOn > 0, "A piece can only start when you roll a " & enterOn & ". ", "") &
            If(spText > 0, "Coloured squares are special: green arrows take you up, red arrows down, 🎲 rolls again, ⏸ misses a turn. ", "") &
            If(capture, "Land on another player's piece to send it back to the start. ", "") &
            If(exact, "You need the exact number to finish. ", "") &
            If(xr > 0, "Rolling a " & xr & " gives another turn. ", "") &
            "The first to bring " & If(ppp = 1, "their piece", "all " & ppp & " pieces") & " to the end wins.",
            "Ρίξε " & If(dice = 1, "το ζάρι", dice & " ζάρια") & " και προχώρησε ένα πιόνι σου στη διαδρομή από το 1 ως το " & L & ". " &
            If(enterOn > 0, "Ένα πιόνι βγαίνει μόνο όταν φέρεις " & enterOn & ". ", "") &
            If(spText > 0, "Τα χρωματιστά τετράγωνα είναι ειδικά: τα πράσινα βέλη σε ανεβάζουν, τα κόκκινα σε κατεβάζουν, το 🎲 ξαναρίχνει, το ⏸ χάνει γύρο. ", "") &
            If(capture, "Αν σταματήσεις σε πιόνι αντιπάλου, το στέλνεις στην αρχή. ", "") &
            If(exact, "Χρειάζεσαι ακριβή αριθμό για να τερματίσεις. ", "") &
            If(xr > 0, "Με " & xr & " ξαναπαίζεις. ", "") &
            "Νικά όποιος φέρει πρώτος " & If(ppp = 1, "το πιόνι του", "και τα " & ppp & " πιόνια του") & " στο τέρμα.")
        Return g
    End Function

    ' =====================================================================================
    ' TRICK-TAKING
    ' =====================================================================================
    Private Const TrickDescribe As String =
"Trick-taking card game (Whist, Hearts, Oh Hell, Spades-like). Cards are dealt; the leader plays a card, every other player plays one in turn, " &
"the highest card of the led suit wins the trick unless a trump was played (then the highest trump wins). The winner leads the next trick. " &
"Scores are added after each hand; the game ends at a target score or after a number of hands." & vbLf &
"Parameters:" & vbLf &
"- minPlayers, maxPlayers (2-7)." & vbLf &
"- suits: list {id (short, e.g. 'hearts'), nameEn, nameEl, symbol (e.g. '♥'), color (CSS colour)} — 2 to 6 suits." & vbLf &
"- ranks: list {label (printed on the card, e.g. 'A', 'K', '10'), value (strength; higher beats lower), points (points the card is worth, usually 0)} — 3 to 15 ranks, lowest first." & vbLf &
"- specialPoints: list {suit, label, points} for single cards with special points (e.g. queen of spades = 13 in Hearts)." & vbLf &
"- handSize: cards per player (0 = deal the whole deck evenly)." & vbLf &
"- trump: 'none', 'fixed' (trumpSuit is always trump), 'lastCard' (the suit of the last card dealt), 'rotate' (each hand the next suit, then a hand without trump)." & vbLf &
"- trumpSuit: suit id for 'fixed'." & vbLf &
"- mustFollow: true = you must play the led suit if you can." & vbLf &
"- passCards: cards each player passes to the left before play (Hearts = 3, else 0)." & vbLf &
"- scoring: 'tricks' (pointsPerTrick for every trick won — Whist), 'cardPoints' (add the points of the cards you won — Hearts), " &
"'bid' (players bid how many tricks they will take; exact = bidBonus + tricks, otherwise 0 — Oh Hell)." & vbLf &
"- pointsPerTrick, bidBonus, shootTheMoon (Hearts: a player who takes all the card points gives them to everyone else instead)." & vbLf &
"- lowWins: true = the lowest score wins (Hearts)." & vbLf &
"- target: the game ends when someone reaches this score (0 = not used); hands: number of hands to play (1-8; with a target, at most 6 hands are played)."

    Private Const TrickSchema As String = "{`type`:`object`,`properties`:{`minPlayers`:{`type`:`integer`},`maxPlayers`:{`type`:`integer`}," &
        "`suits`:{`type`:`array`,`items`:{`type`:`object`,`properties`:{`id`:{`type`:`string`},`nameEn`:{`type`:`string`},`nameEl`:{`type`:`string`},`symbol`:{`type`:`string`},`color`:{`type`:`string`}},`required`:[`id`,`symbol`]}}," &
        "`ranks`:{`type`:`array`,`items`:{`type`:`object`,`properties`:{`label`:{`type`:`string`},`value`:{`type`:`integer`},`points`:{`type`:`integer`}},`required`:[`label`,`value`]}}," &
        "`specialPoints`:{`type`:`array`,`items`:{`type`:`object`,`properties`:{`suit`:{`type`:`string`},`label`:{`type`:`string`},`points`:{`type`:`integer`}},`required`:[`suit`,`label`,`points`]}}," &
        "`handSize`:{`type`:`integer`},`trump`:{`type`:`string`,`enum`:[`none`,`fixed`,`lastCard`,`rotate`]},`trumpSuit`:{`type`:`string`},`mustFollow`:{`type`:`boolean`},`passCards`:{`type`:`integer`}," &
        "`scoring`:{`type`:`string`,`enum`:[`tricks`,`cardPoints`,`bid`]},`pointsPerTrick`:{`type`:`integer`},`bidBonus`:{`type`:`integer`},`shootTheMoon`:{`type`:`boolean`},`lowWins`:{`type`:`boolean`}," &
        "`target`:{`type`:`integer`},`hands`:{`type`:`integer`}},`required`:[`minPlayers`,`maxPlayers`,`suits`,`ranks`,`trump`,`scoring`]}"

    Private Const TrickExample As String = "{`minPlayers`:3,`maxPlayers`:5,`music`:`jazz`," &
        "`suits`:[{`id`:`clubs`,`nameEn`:`Clubs`,`nameEl`:`Σπαθιά`,`symbol`:`♣`,`color`:`#2b2b2b`},{`id`:`diamonds`,`nameEn`:`Diamonds`,`nameEl`:`Καρό`,`symbol`:`♦`,`color`:`#c0392b`}," &
        "{`id`:`spades`,`nameEn`:`Spades`,`nameEl`:`Μπαστούνια`,`symbol`:`♠`,`color`:`#2b2b2b`},{`id`:`hearts`,`nameEn`:`Hearts`,`nameEl`:`Κούπες`,`symbol`:`♥`,`color`:`#c0392b`}]," &
        "`ranks`:[{`label`:`2`,`value`:2,`points`:0},{`label`:`3`,`value`:3,`points`:0},{`label`:`4`,`value`:4,`points`:0},{`label`:`5`,`value`:5,`points`:0},{`label`:`6`,`value`:6,`points`:0}," &
        "{`label`:`7`,`value`:7,`points`:0},{`label`:`8`,`value`:8,`points`:0},{`label`:`9`,`value`:9,`points`:0},{`label`:`10`,`value`:10,`points`:0},{`label`:`J`,`value`:11,`points`:0}," &
        "{`label`:`Q`,`value`:12,`points`:0},{`label`:`K`,`value`:13,`points`:0},{`label`:`A`,`value`:14,`points`:0}]," &
        "`specialPoints`:[],`handSize`:0,`trump`:`none`,`trumpSuit`:``,`mustFollow`:true,`passCards`:3,`scoring`:`cardPoints`,`pointsPerTrick`:1,`bidBonus`:10," &
        "`heartsPoints`:true,`shootTheMoon`:true,`lowWins`:true,`target`:50,`hands`:0}"

    Private Shared Sub TrickProblems(p As Dictionary(Of String, Object), r As List(Of String))
        Dim s = Objs(p, "suits"), k = Objs(p, "ranks")
        If s.Count < 2 OrElse s.Count > 6 Then r.Add("Give 2 to 6 suits.")
        If k.Count < 3 OrElse k.Count > 15 Then r.Add("Give 3 to 15 ranks.")
        Dim tr = Str(p, "trump", "none")
        If Not {"none", "fixed", "lastCard", "rotate"}.Contains(tr) Then r.Add("trump must be none, fixed, lastCard or rotate.")
        If tr = "fixed" AndAlso Not s.Any(Function(x) Str(x, "id") = Str(p, "trumpSuit")) Then r.Add("trumpSuit must be the id of one of the suits.")
        If Not {"tricks", "cardPoints", "bid"}.Contains(Str(p, "scoring", "tricks")) Then r.Add("scoring must be tricks, cardPoints or bid.")
        If Int(p, "target", 0, 0, 100000) = 0 AndAlso Int(p, "hands", 0, 0, 100000) = 0 Then r.Add("Give a target score or a number of hands.")
        If s.Count * k.Count < Int(p, "maxPlayers", 4, 2, 7) * 3 Then r.Add("The deck is too small for that many players.")
    End Sub

    Private Shared Function TrickNormalize(p As Dictionary(Of String, Object)) As Dictionary(Of String, Object)
        Dim o As New Dictionary(Of String, Object)
        Dim ex = JO(TrickExample)
        Dim suits As New List(Of Object)
        Dim used As New HashSet(Of String)
        Dim syms = {"♣", "♦", "♠", "♥", "★", "●"}, cols = {"#2b2b2b", "#c0392b", "#2b2b2b", "#c0392b", "#2c6fbb", "#2e8b57"}
        Dim i = 0
        For Each s In Objs(p, "suits").Take(6)
            Dim id = Uniq(used, Slug(Str(s, "id", Str(s, "nameEn", "suit" & i)), "suit" & i))
            Dim c = Str(s, "color", cols(i Mod cols.Length))
            If Not Regex.IsMatch(c, "^#[0-9a-fA-F]{3,8}$|^[a-z]+$") Then c = cols(i Mod cols.Length)
            suits.Add(Json.NewObj("id", id, "nameEn", Str(s, "nameEn", id), "nameEl", Str(s, "nameEl", Str(s, "nameEn", id)), "symbol", Str(s, "symbol", syms(i Mod syms.Length)), "color", c))
            i += 1
        Next
        If suits.Count < 2 Then suits = Json.Arr(ex("suits"))
        Dim ranks As New List(Of Object)
        Dim seenLabels As New HashSet(Of String)
        i = 0
        For Each k In Objs(p, "ranks").Take(15)
            Dim lab = Str(k, "label", Str(k, "name", (i + 2).ToString()))
            If seenLabels.Contains(lab) Then Continue For
            seenLabels.Add(lab)
            ranks.Add(Json.NewObj("label", lab, "value", CDbl(Int(k, "value", i + 2, -100, 1000)), "points", CDbl(Int(k, "points", 0, -100, 100))))
            i += 1
        Next
        If ranks.Count < 3 Then ranks = Json.Arr(ex("ranks"))
        Dim deck = suits.Count * ranks.Count
        Dim pl = Players(p, 2, 7, 3, 4)
        Dim mx = Math.Max(2, Math.Min(pl.Item2, deck \ 3))
        o("minPlayers") = CDbl(Math.Min(pl.Item1, mx)) : o("maxPlayers") = CDbl(mx)
        o("music") = OneOf(p, "music", {"calm", "medieval", "war", "pirate", "mystery", "jazz", "tango", "epic"}, "jazz")
        o("suits") = suits : o("ranks") = ranks
        Dim spl As New List(Of Object)
        For Each s In Objs(p, "specialPoints")
            If suits.Any(Function(x) Json.Str(Json.Obj(x), "id") = Slug(Str(s, "suit"), "")) AndAlso ranks.Any(Function(x) Json.Str(Json.Obj(x), "label") = Str(s, "label")) Then
                spl.Add(Json.NewObj("suit", Slug(Str(s, "suit"), ""), "label", Str(s, "label"), "points", CDbl(Int(s, "points", 0, -100, 100))))
            End If
        Next
        o("specialPoints") = spl
        o("handSize") = CDbl(Int(p, "handSize", 0, 0, 20))
        Dim tr = OneOf(p, "trump", {"none", "fixed", "lastCard", "rotate"}, "none")
        Dim ts = Slug(Str(p, "trumpSuit"), "")
        If tr = "fixed" AndAlso Not suits.Any(Function(x) Json.Str(Json.Obj(x), "id") = ts) Then ts = Json.Str(Json.Obj(suits(0)), "id")
        o("trump") = tr : o("trumpSuit") = If(tr = "fixed", ts, "")
        o("mustFollow") = Bool(p, "mustFollow", True)
        o("passCards") = CDbl(Int(p, "passCards", 0, 0, 4))
        o("scoring") = OneOf(p, "scoring", {"tricks", "cardPoints", "bid"}, "tricks")
        o("pointsPerTrick") = CDbl(Int(p, "pointsPerTrick", 1, 1, 50))
        o("bidBonus") = CDbl(Int(p, "bidBonus", 10, 0, 100))
        ' Hearts: every heart is 1 point when "heartsPoints" is set or a suit is called hearts and no points were given
        Dim hp = Bool(p, "heartsPoints", False)
        o("heartsPoints") = hp
        o("shootTheMoon") = Bool(p, "shootTheMoon", False)
        o("lowWins") = Bool(p, "lowWins", False)
        ' a game should take about 10-25 minutes: at most 8 hands, and a target score always comes with a hand limit (6)
        Dim target = Int(p, "target", 0, 0, 10000), hands = Int(p, "hands", 0, 0, 8)
        If target = 0 AndAlso hands = 0 Then hands = 5
        If target > 0 AndAlso hands = 0 Then hands = 6
        o("target") = CDbl(target) : o("hands") = CDbl(hands)
        Return o
    End Function

    Private Shared Function TrickGenerate(p As Dictionary(Of String, Object)) As Dictionary(Of String, Object)
        Dim suits = Objs(p, "suits"), ranks = Objs(p, "ranks")
        Dim scoring = Str(p, "scoring", "tricks"), trump = Str(p, "trump", "none"), lowWins = Bool(p, "lowWins", False)
        Dim hp = Bool(p, "heartsPoints", False)
        Dim heartsSuit = suits.FirstOrDefault(Function(s) Str(s, "id").Contains("heart") OrElse Str(s, "symbol") = "♥")
        Dim cards As New List(Of Object)
        Dim totalPoints = 0
        For Each s In suits
            For Each k In ranks
                Dim pts = Int(k, "points", 0, -100, 100)
                If hp AndAlso heartsSuit IsNot Nothing AndAlso Str(s, "id") = Str(heartsSuit, "id") Then pts += 1
                Dim spc = Objs(p, "specialPoints").FirstOrDefault(Function(x) Str(x, "suit") = Str(s, "id") AndAlso Str(x, "label") = Str(k, "label"))
                If spc IsNot Nothing Then pts = Int(spc, "points", 0, -100, 100)
                totalPoints += Math.Max(0, pts)
                Dim cid = Slug(Str(s, "id") & "_" & Str(k, "label"), "c")
                Dim nm = Str(k, "label") & Str(s, "symbol")
                Dim cd = Json.NewObj("id", cid, "name", Tx(nm, nm), "count", 1.0, "color", Str(s, "color"),
                                     "props", Json.NewObj("suit", Str(s, "id"), "rank", CDbl(Int(k, "value", 0, -100, 1000)), "points", CDbl(pts)))
                If pts <> 0 Then cd("text") = Tx(pts & " point" & If(Math.Abs(pts) = 1, "", "s"), pts & If(Math.Abs(pts) = 1, " πόντος", " πόντοι"))
                cards.Add(cd)
            Next
        Next
        Dim g As New Dictionary(Of String, Object)
        g("players") = Json.NewObj("min", p("minPlayers"), "max", p("maxPlayers"))
        g("theme") = Json.NewObj("music", Str(p, "music", "jazz"), "bg", "#1e4d36", "accent", "#f2d16b", "cardRatio", 1.4)
        g("zones") = JL("[{`id`:`deck`,`scope`:`shared`,`show`:`count`,`layout`:`pile`,`label`:{`en`:`Deck`,`el`:`Τράπουλα`}}," &
                        "{`id`:`hand`,`scope`:`player`,`show`:`owner`,`layout`:`hand`,`label`:{`en`:`Hand`,`el`:`Χέρι`}}," &
                        "{`id`:`played`,`scope`:`player`,`show`:`all`,`layout`:`always`,`label`:{`en`:`Played`,`el`:`Έπαιξε`}}," &
                        "{`id`:`won`,`scope`:`player`,`show`:`count`,`layout`:`pile`,`label`:{`en`:`Tricks`,`el`:`Λεβέδες`}}," &
                        "{`id`:`passing`,`scope`:`player`,`show`:`owner`,`hidden`:true}]")
        g("startZone") = "deck"
        g("cards") = cards
        Dim suitIds = suits.Select(Function(s) CObj(Str(s, "id"))).ToList()
        Dim suitSyms As New Dictionary(Of String, Object)
        For Each s In suits : suitSyms(Str(s, "id")) = Str(s, "symbol") & " " & Str(s, "nameEn") : Next
        g("vars") = Json.NewObj("trump", Json.NewObj("start", "", "hidden", True),
                                "trumpName", Json.NewObj("start", "—", "label", Tx("Trump", "Ατού"), "show", True),
                                "suitIds", Json.NewObj("start", suitIds, "hidden", True),
                                "suitNames", Json.NewObj("start", suitSyms, "hidden", True),
                                "dealer", Json.NewObj("start", -1.0, "hidden", True),
                                "hs", Json.NewObj("start", 0.0, "hidden", True), "done", Json.NewObj("start", False, "hidden", True))
        Dim pv = JO("{`score`:{`start`:0,`label`:{`en`:`Score`,`el`:`Πόντοι`},`icon`:`★`},`tricks`:{`start`:0,`label`:{`en`:`Tricks`,`el`:`Λεβέδες`},`icon`:`🂠`}}")
        If scoring = "bid" Then pv("bid") = JO("{`start`:0,`label`:{`en`:`Bid`,`el`:`Δήλωση`},`icon`:`🎯`}")
        g("playerVars") = pv
        Dim handExpr = If(Int(p, "handSize", 0, 0, 20) = 0, "floor(count('deck') / playerCount)", "min(" & Int(p, "handSize", 0, 0, 20) & ", floor(count('deck') / playerCount))")
        Dim rs = JL("[{`op`:`forEach`,`list`:`players()`,`as`:`p`,`do`:[{`op`:`move`,`from`:`hand`,`fromOf`:`p`,`to`:`deck`,`pick`:`all`},{`op`:`move`,`from`:`played`,`fromOf`:`p`,`to`:`deck`,`pick`:`all`}," &
                    "{`op`:`move`,`from`:`won`,`fromOf`:`p`,`to`:`deck`,`pick`:`all`},{`op`:`set`,`pvar`:`tricks`,`of`:`p`,`value`:0}]}," &
                    "{`op`:`shuffle`,`zone`:`deck`},{`op`:`sound`,`name`:`shuffle`},{`op`:`set`,`var`:`dealer`,`value`:`(dealer + 1) % playerCount`}]")
        Select Case trump
            Case "fixed" : rs.Add(JO("{`op`:`set`,`var`:`trump`,`value`:%t%}", "t", Q(Str(p, "trumpSuit"))))
            Case "lastCard" : rs.Add(JO("{`op`:`set`,`var`:`trump`,`value`:`bottom('deck').suit`}"))
            Case "rotate" : rs.Add(JO("{`op`:`set`,`var`:`trump`,`value`:`(round - 1) % (len(suitIds) + 1) < len(suitIds) ? suitIds[(round - 1) % (len(suitIds) + 1)] : ''`}"))
            Case Else : rs.Add(JO("{`op`:`set`,`var`:`trump`,`value`:`''`}"))
        End Select
        rs.Add(JO("{`op`:`set`,`var`:`trumpName`,`value`:`trump == '' ? '—' : get(suitNames, trump)`}"))
        rs.Add(JO("{`op`:`set`,`var`:`hs`,`value`:%h%}", "h", handExpr))
        rs.Add(JO("{`op`:`deal`,`from`:`deck`,`to`:`hand`,`count`:`hs`,`players`:`players()`}"))
        If trump <> "none" Then rs.Add(JO("{`op`:`log`,`text`:{`en`:`Trump: {trumpName}`,`el`:`Ατού: {trumpName}`}}"))
        Dim pass = Int(p, "passCards", 0, 0, 4)
        If pass > 0 Then
            rs.Add(JO("{`op`:`if`,`cond`:`hs > %n%`,`then`:[" &
                "{`op`:`choose`,`players`:`players()`,`kind`:`cards`,`from`:`hand`,`min`:%n%,`max`:%n%,`as`:`gave`,`prompt`:{`en`:`Pass {%n%} cards to the left`,`el`:`Δώσε {%n%} φύλλα αριστερά`}," &
                "  `bot`:`sum(it, c => c.value + c.points * 3)`}," &
                "{`op`:`forEach`,`list`:`players()`,`as`:`p`,`do`:[{`op`:`move`,`cards`:`gave[p]`,`to`:`passing`,`toOf`:`left(p, 1)`}]}," &
                "{`op`:`forEach`,`list`:`players()`,`as`:`p`,`do`:[{`op`:`move`,`from`:`passing`,`fromOf`:`p`,`to`:`hand`,`toOf`:`p`,`pick`:`all`}]}]}", "n", CDbl(pass)))
        End If
        If scoring = "bid" Then
            rs.Add(JO("{`op`:`choose`,`players`:`players()`,`kind`:`number`,`min`:0,`max`:`hs`,`as`:`bids`,`prompt`:{`en`:`How many tricks will you take?`,`el`:`Πόσους λεβέδες θα πάρεις;`}," &
                "`bot`:`-abs(it - (count(zone('hand', me), c => c.rank >= %hi% || c.suit == trump) * 0.8))`}", "hi", CDbl(ranks.Max(Function(k) Int(k, "value", 0, -100, 1000)) - 2)))
            rs.Add(JO("{`op`:`forEach`,`list`:`players()`,`as`:`p`,`do`:[{`op`:`set`,`pvar`:`bid`,`of`:`p`,`value`:`bids[p]`}]}"))
        End If
        rs.Add(JO("{`op`:`nextPlayer`,`player`:`left(dealer, 1)`}"))
        Dim after As New List(Of Object)
        Select Case scoring
            Case "cardPoints"
                after.Add(JO("{`op`:`let`,`name`:`pts`,`value`:`map(players(), p => sum(zone('won', p), c => c.points))`}"))
                If Bool(p, "shootTheMoon", False) AndAlso totalPoints > 0 Then
                    after.Add(JO("{`op`:`let`,`name`:`moon`,`value`:`find(players(), p => pts[p] == %tp%)`}", "tp", CDbl(totalPoints)))
                    after.Add(JO("{`op`:`if`,`cond`:`moon != null`,`then`:[{`op`:`log`,`text`:{`en`:`{p:moon} shoots the moon!`,`el`:`{p:moon} τα πήρε όλα!`}}," &
                                 "{`op`:`forEach`,`list`:`others(moon)`,`as`:`p`,`do`:[{`op`:`add`,`pvar`:`score`,`of`:`p`,`value`:%tp%}]}]," &
                                 "`else`:[{`op`:`forEach`,`list`:`players()`,`as`:`p`,`do`:[{`op`:`add`,`pvar`:`score`,`of`:`p`,`value`:`pts[p]`}]}]}", "tp", CDbl(totalPoints)))
                Else
                    after.Add(JO("{`op`:`forEach`,`list`:`players()`,`as`:`p`,`do`:[{`op`:`add`,`pvar`:`score`,`of`:`p`,`value`:`pts[p]`}]}"))
                End If
            Case "bid"
                after.Add(JO("{`op`:`forEach`,`list`:`players()`,`as`:`p`,`do`:[{`op`:`if`,`cond`:`p.tricks == p.bid`,`then`:[{`op`:`add`,`pvar`:`score`,`of`:`p`,`value`:`%bb% + p.tricks`}," &
                             "{`op`:`log`,`text`:{`en`:`{p:p} made the bid!`,`el`:`{p:p} πέτυχε τη δήλωση!`}}]}]}", "bb", CDbl(Int(p, "bidBonus", 10, 0, 100))))
            Case Else
                after.Add(JO("{`op`:`forEach`,`list`:`players()`,`as`:`p`,`do`:[{`op`:`add`,`pvar`:`score`,`of`:`p`,`value`:`p.tricks * %pt%`}]}", "pt", CDbl(Int(p, "pointsPerTrick", 1, 1, 50))))
        End Select
        after.Add(JO("{`op`:`log`,`text`:{`en`:`Hand {round} is over.`,`el`:`Το μοίρασμα {round} τελείωσε.`}}"))
        g("round") = Json.NewObj("setup", rs, "end", "all(players(), p => count(zone('hand', p)) == 0)", "after", after)
        Dim follow = If(Bool(p, "mustFollow", True), "it.suit == led || none(zone('hand', p), c => c.suit == led)", "true")
        Dim leadBot = If(scoring = "cardPoints", "-(it.points * 5) - it.rank * 0.2", "it.rank + (it.suit == trump ? 5 : 0)")
        Dim followBot = If(scoring = "cardPoints", "(it.suit != led ? it.points * 5 + it.rank * 0.1 : -it.rank * 0.1)", "(it.suit == led || it.suit == trump ? it.rank : -it.rank * 0.1)")
        If scoring = "bid" Then
            leadBot = "(p.tricks < p.bid ? it.rank : -it.rank) + (it.suit == trump && p.tricks < p.bid ? 5 : 0)"
            followBot = "(p.tricks < p.bid ? 1 : -1) * ((it.suit == led || it.suit == trump) ? it.rank : -it.rank * 0.1)"
            leadBot = leadBot.Replace("p.", "me.")
        End If
        g("turn") = JL("[" &
            "{`op`:`choose`,`kind`:`card`,`from`:`hand`,`as`:`c`,`prompt`:{`en`:`Lead a card`,`el`:`Ξεκίνα με ένα φύλλο`},`bot`:%lb%}," &
            "{`op`:`move`,`cards`:`c`,`to`:`played`},{`op`:`sound`,`name`:`card`},{`op`:`let`,`name`:`led`,`value`:`c.suit`}," &
            "{`op`:`let`,`name`:`order`,`value`:`map(range(1, playerCount - 1), k => left(me, k))`}," &
            "{`op`:`forEach`,`list`:`order`,`as`:`p`,`do`:[" &
            "  {`op`:`choose`,`player`:`p`,`kind`:`card`,`from`:`hand`,`of`:`p`,`filter`:%fl%,`as`:`pc`,`prompt`:{`en`:`Play a card ({get(suitNames, led)} was led)`,`el`:`Παίξε ένα φύλλο (ξεκίνησε {get(suitNames, led)})`},`bot`:%fb%}," &
            "  {`op`:`move`,`cards`:`pc`,`to`:`played`,`toOf`:`p`},{`op`:`sound`,`name`:`card`}]}," &
            "{`op`:`let`,`name`:`ps`,`value`:`concat([me], order)`}," &
            "{`op`:`let`,`name`:`trs`,`value`:`filter(ps, p => trump != '' && top('played', p).suit == trump)`}," &
            "{`op`:`let`,`name`:`pool`,`value`:`len(trs) > 0 ? trs : filter(ps, p => top('played', p).suit == led)`}," &
            "{`op`:`let`,`name`:`w`,`value`:`first(best(pool, p => top('played', p).rank))`}," &
            "{`op`:`pause`,`ms`:1200}," &
            "{`op`:`log`,`text`:{`en`:`{p:w} wins the trick with {c:top('played', w)}`,`el`:`{p:w} παίρνει τη λεβέ με {c:top('played', w)}`}}," &
            "{`op`:`forEach`,`list`:`ps`,`as`:`p`,`do`:[{`op`:`move`,`from`:`played`,`fromOf`:`p`,`to`:`won`,`toOf`:`w`,`pick`:`all`}]}," &
            "{`op`:`add`,`pvar`:`tricks`,`of`:`w`,`value`:1},{`op`:`nextPlayer`,`player`:`w`}]",
            "lb", leadBot, "fl", follow, "fb", followBot)
        Dim target = Int(p, "target", 0, 0, 10000), hands = Int(p, "hands", 0, 0, 50)
        Dim conds As New List(Of String)
        ' end is checked after every trick too: only stop when the hand is over (all hands empty) AND the scores were added (round.after ran)
        If target > 0 Then conds.Add("any(players(), p => p.score >= " & target & ")")
        If hands > 0 Then conds.Add("round >= " & hands)
        after.Add(JO("{`op`:`set`,`var`:`done`,`value`:%c%}", "c", String.Join(" || ", conds)))
        g("end") = Json.NewObj("when", "done || round > 60",
                               "winners", If(lowWins, "worst(players(), p => p.score)", "best(players(), p => p.score)"))
        ' bots judge one hand at a time
        Dim ev As String
        Select Case scoring
            Case "cardPoints" : ev = "1 - sum(zone('won', me), c => c.points) / " & Math.Max(1, totalPoints)
            Case "bid" : ev = "1 - abs(me.tricks - me.bid) / max(1, hs)"
            Case Else : ev = "me.tricks / max(1, hs)"
        End Select
        If lowWins AndAlso scoring <> "cardPoints" Then ev = "1 - (" & ev & ")"
        g("bot") = Json.NewObj("eval", ev, "horizon", "round", "maxOps", 5000.0)
        Dim trumpTxtEn = If(trump = "none", "There are no trumps. ", If(trump = "fixed", "Trump is " & Str(suits.First(Function(s) Str(s, "id") = Str(p, "trumpSuit")), "nameEn") & ". ", If(trump = "lastCard", "The suit of the last card dealt is trump. ", "Trump changes every hand. ")))
        Dim trumpTxtEl = If(trump = "none", "Δεν υπάρχει ατού. ", If(trump = "fixed", "Ατού είναι " & Str(suits.First(Function(s) Str(s, "id") = Str(p, "trumpSuit")), "nameEl") & ". ", If(trump = "lastCard", "Ατού είναι το χρώμα του τελευταίου φύλλου που μοιράστηκε. ", "Το ατού αλλάζει σε κάθε μοίρασμα. ")))
        g("rulesText") = Tx(
            "Cards are dealt to everyone" & If(pass > 0, " and each player passes " & pass & " cards to the left", "") & ". " &
            If(scoring = "bid", "Everyone secretly bids how many tricks they will take. ", "") &
            "The leader plays a card, then each player plays one" & If(Bool(p, "mustFollow", True), " (you must follow the led suit if you can)", "") & ". " &
            trumpTxtEn & "The highest trump, or else the highest card of the led suit, wins the trick and leads next. " &
            If(scoring = "cardPoints", "After each hand you score the points of the cards you won" & If(Bool(p, "shootTheMoon", False), " (take them all and everyone else gets them instead)", "") & ". ",
               If(scoring = "bid", "Make your bid exactly to score " & Int(p, "bidBonus", 10, 0, 100) & " + your tricks. ", "Every trick is worth " & Int(p, "pointsPerTrick", 1, 1, 50) & " point(s). ")) &
            If(target > 0, "The game ends when someone reaches " & target & " points or after " & hands & " hands", "The game lasts " & hands & " hands") & "; the " & If(lowWins, "lowest", "highest") & " score wins.",
            "Μοιράζονται τα φύλλα" & If(pass > 0, " και κάθε παίκτης δίνει " & pass & " φύλλα αριστερά", "") & ". " &
            If(scoring = "bid", "Όλοι δηλώνουν κρυφά πόσους λεβέδες θα πάρουν. ", "") &
            "Ο πρώτος παίζει ένα φύλλο και μετά παίζει ο καθένας από ένα" & If(Bool(p, "mustFollow", True), " (πρέπει να ακολουθήσεις το χρώμα αν μπορείς)", "") & ". " &
            trumpTxtEl & "Το μεγαλύτερο ατού, αλλιώς το μεγαλύτερο φύλλο του χρώματος που ξεκίνησε, παίρνει τη λεβέ και ξεκινά την επόμενη. " &
            If(scoring = "cardPoints", "Μετά από κάθε μοίρασμα μετράς τους πόντους των φύλλων που πήρες. ",
               If(scoring = "bid", "Αν πετύχεις ακριβώς τη δήλωσή σου παίρνεις " & Int(p, "bidBonus", 10, 0, 100) & " + τους λεβέδες σου. ", "Κάθε λεβέ αξίζει " & Int(p, "pointsPerTrick", 1, 1, 50) & " πόντο(υς). ")) &
            If(target > 0, "Το παιχνίδι τελειώνει όταν κάποιος φτάσει τους " & target & " πόντους ή μετά από " & hands & " μοιράσματα", "Το παιχνίδι κρατά " & hands & " μοιράσματα") & "· νικά η " & If(lowWins, "μικρότερη", "μεγαλύτερη") & " βαθμολογία.")
        Return g
    End Function

    ' =====================================================================================
    ' SET COLLECTION
    ' =====================================================================================
    Private Const SetsDescribe As String =
"Set collection (Sushi Go, collecting sets from a market). Players pick cards one at a time and collect them in front of them; " &
"each kind of card scores in its own way. In 'draft' mode everyone gets a hand, secretly picks one card at the same time and passes the rest to the left. " &
"In 'market' mode players take turns taking one face-up card from a market that refills from the deck." & vbLf &
"Parameters:" & vbLf &
"- minPlayers, maxPlayers (2-6)." & vbLf &
"- mode: 'draft' or 'market'." & vbLf &
"- handSize: cards per player per round (draft, 4-12). marketSize: face-up cards (market, 3-8)." & vbLf &
"- rounds: rounds to play (1-5, draft)." & vbLf &
"- cards: list {nameEn, nameEl, image, color, count (copies in the deck), scoring, points, size}. scoring is one of: " &
"'flat' (each card is worth points), 'set' (every complete group of 'size' cards scores points), " &
"'progressive' (points is a list: score for 1, 2, 3… cards, e.g. [1,3,6,10,15]), " &
"'majority' (points is a list [most, second most]: players with the most / second most of this card score them), " &
"'minority' (the player with the fewest loses 'points'), " &
"'endMajority' (kept until the end of the game: most gets points[0], fewest loses points[1] — like Sushi Go puddings)."

    Private Const SetsSchema As String = "{`type`:`object`,`properties`:{`minPlayers`:{`type`:`integer`},`maxPlayers`:{`type`:`integer`},`mode`:{`type`:`string`,`enum`:[`draft`,`market`]}," &
        "`handSize`:{`type`:`integer`},`marketSize`:{`type`:`integer`},`rounds`:{`type`:`integer`}," &
        "`cards`:{`type`:`array`,`items`:{`type`:`object`,`properties`:{`nameEn`:{`type`:`string`},`nameEl`:{`type`:`string`},`image`:{`type`:`string`},`color`:{`type`:`string`},`count`:{`type`:`integer`}," &
        "`scoring`:{`type`:`string`,`enum`:[`flat`,`set`,`progressive`,`majority`,`minority`,`endMajority`]},`points`:{`type`:`array`,`items`:{`type`:`integer`}},`size`:{`type`:`integer`}},`required`:[`nameEn`,`count`,`scoring`,`points`]}}}," &
        "`required`:[`minPlayers`,`maxPlayers`,`mode`,`cards`]}"

    Private Const SetsExample As String = "{`minPlayers`:2,`maxPlayers`:5,`mode`:`draft`,`handSize`:8,`marketSize`:5,`rounds`:3,`music`:`jazz`,`cards`:[" &
        "{`nameEn`:`Tempura`,`nameEl`:`Τεμπούρα`,`image`:``,`color`:`#d9a23d`,`count`:14,`scoring`:`set`,`points`:[5],`size`:2}," &
        "{`nameEn`:`Sashimi`,`nameEl`:`Σασίμι`,`image`:``,`color`:`#e0607e`,`count`:14,`scoring`:`set`,`points`:[10],`size`:3}," &
        "{`nameEn`:`Dumpling`,`nameEl`:`Ντάμπλινγκ`,`image`:``,`color`:`#7aa6d6`,`count`:14,`scoring`:`progressive`,`points`:[1,3,6,10,15],`size`:0}," &
        "{`nameEn`:`Maki Roll`,`nameEl`:`Μάκι`,`image`:``,`color`:`#c0392b`,`count`:20,`scoring`:`majority`,`points`:[6,3],`size`:0}," &
        "{`nameEn`:`Salmon Nigiri`,`nameEl`:`Νιγκίρι σολομού`,`image`:``,`color`:`#f08a4b`,`count`:10,`scoring`:`flat`,`points`:[2],`size`:0}," &
        "{`nameEn`:`Squid Nigiri`,`nameEl`:`Νιγκίρι καλαμαριού`,`image`:``,`color`:`#9b59b6`,`count`:5,`scoring`:`flat`,`points`:[3],`size`:0}," &
        "{`nameEn`:`Egg Nigiri`,`nameEl`:`Νιγκίρι αυγού`,`image`:``,`color`:`#f1c40f`,`count`:5,`scoring`:`flat`,`points`:[1],`size`:0}," &
        "{`nameEn`:`Pudding`,`nameEl`:`Πουτίγκα`,`image`:``,`color`:`#e8c39e`,`count`:10,`scoring`:`endMajority`,`points`:[6,6],`size`:0}]}"

    Private Shared ReadOnly SetScorings As String() = {"flat", "set", "progressive", "majority", "minority", "endMajority"}

    Private Shared Sub SetsProblems(p As Dictionary(Of String, Object), r As List(Of String))
        Dim c = Objs(p, "cards")
        If c.Count < 2 Then r.Add("Give at least 2 kinds of cards.")
        For Each x In c
            If Not SetScorings.Contains(Str(x, "scoring")) Then r.Add("Card '" & Str(x, "nameEn") & "': scoring must be one of " & String.Join(", ", SetScorings) & ".")
        Next
        If Not {"draft", "market"}.Contains(Str(p, "mode", "draft")) Then r.Add("mode must be draft or market.")
    End Sub

    Private Shared Function Points(d As Dictionary(Of String, Object)) As List(Of Integer)
        Dim a = Json.Arr(Json.GetV(d, "points"))
        If a Is Nothing Then
            Dim v = AsNum(Json.GetV(d, "points"), Double.NaN)
            If Double.IsNaN(v) Then Return New List(Of Integer)
            Return New List(Of Integer) From {CInt(Math.Round(v))}
        End If
        Return a.Select(Function(x) CInt(Math.Round(Math.Max(-100, Math.Min(100, AsNum(x, 0)))))).ToList()
    End Function

    Private Shared Function SetsNormalize(p As Dictionary(Of String, Object)) As Dictionary(Of String, Object)
        Dim o As New Dictionary(Of String, Object)
        Dim pl = Players(p, 2, 6, 2, 5)
        o("minPlayers") = CDbl(pl.Item1) : o("maxPlayers") = CDbl(pl.Item2)
        o("mode") = OneOf(p, "mode", {"draft", "market"}, "draft")
        o("music") = OneOf(p, "music", {"calm", "medieval", "war", "pirate", "mystery", "jazz", "tango", "epic"}, "jazz")
        Dim cols = {"#d9a23d", "#e0607e", "#7aa6d6", "#c0392b", "#f08a4b", "#9b59b6", "#f1c40f", "#e8c39e", "#2e8b57", "#5d6d7e"}
        Dim cards As New List(Of Object)
        Dim i = 0
        For Each c In Objs(p, "cards").Take(16)
            Dim sc = OneOf(c, "scoring", SetScorings, "flat")
            Dim pts = Points(c)
            Select Case sc
                Case "flat", "set", "minority" : If pts.Count = 0 Then pts.Add(If(sc = "set", 5, If(sc = "minority", 3, 1)))
                    pts = pts.Take(1).ToList()
                Case "progressive"
                    If pts.Count < 2 Then pts = New List(Of Integer) From {1, 3, 6, 10, 15}
                    pts = pts.Take(10).ToList()
                Case "majority", "endMajority"
                    If pts.Count = 0 Then pts.Add(6)
                    If pts.Count = 1 Then pts.Add(If(sc = "majority", pts(0) \ 2, pts(0)))
                    pts = pts.Take(2).ToList()
            End Select
            Dim col = Str(c, "color", cols(i Mod cols.Length))
            If Not Regex.IsMatch(col, "^#[0-9a-fA-F]{3,8}$|^[a-z]+$") Then col = cols(i Mod cols.Length)
            cards.Add(Json.NewObj("nameEn", Str(c, "nameEn", Str(c, "name", "Card " & (i + 1))), "nameEl", Str(c, "nameEl", Str(c, "nameEn", "Κάρτα " & (i + 1))), "image", Str(c, "image"),
                                  "color", col, "count", CDbl(Int(c, "count", 6, 1, 30)), "scoring", sc, "points", pts.Select(Function(x) CObj(CDbl(x))).ToList(), "size", CDbl(Int(c, "size", 2, 2, 6))))
            i += 1
        Next
        If cards.Count < 2 Then cards = Json.Arr(JO(SetsExample)("cards"))
        o("cards") = cards
        Dim total = cards.Sum(Function(x) CInt(Json.Num(Json.Obj(x), "count")))
        Dim mx = CInt(o("maxPlayers"))
        If o("mode").ToString() = "draft" Then
            Dim rounds = Int(p, "rounds", 3, 1, 5)
            Dim hand = Int(p, "handSize", 8, 4, 12)
            ' the deck must be big enough for every round at the largest player count
            While rounds * mx * hand > total AndAlso hand > 4 : hand -= 1 : End While
            While rounds * mx * hand > total AndAlso rounds > 1 : rounds -= 1 : End While
            While rounds * mx * hand > total AndAlso mx > 2 : mx -= 1 : End While
            o("maxPlayers") = CDbl(mx) : If CInt(o("minPlayers")) > mx Then o("minPlayers") = CDbl(mx)
            o("handSize") = CDbl(hand) : o("rounds") = CDbl(rounds)
            o("marketSize") = CDbl(Int(p, "marketSize", 5, 3, 8))
        Else
            o("handSize") = CDbl(Int(p, "handSize", 8, 4, 12)) : o("rounds") = 1.0
            o("marketSize") = CDbl(Int(p, "marketSize", 5, 3, 8))
        End If
        Return o
    End Function

    Private Shared Function SetsText(sc As String, pts As List(Of Integer), size As Integer) As Dictionary(Of String, Object)
        Select Case sc
            Case "flat" : Return Tx(pts(0) & " point" & If(pts(0) = 1, "", "s") & " each.", pts(0) & If(pts(0) = 1, " πόντος", " πόντοι") & " η καθεμία.")
            Case "set" : Return Tx("Every " & size & " of these: " & pts(0) & " points.", "Κάθε " & size & " από αυτές: " & pts(0) & " πόντοι.")
            Case "progressive" : Return Tx("1, 2, 3… of these score " & String.Join(" / ", pts) & ".", "1, 2, 3… από αυτές δίνουν " & String.Join(" / ", pts) & ".")
            Case "majority" : Return Tx("Most: " & pts(0) & ", second most: " & pts(1) & ".", "Οι περισσότερες: " & pts(0) & ", δεύτερες: " & pts(1) & ".")
            Case "minority" : Return Tx("Fewest: −" & pts(0) & ".", "Οι λιγότερες: −" & pts(0) & ".")
            Case Else : Return Tx("Kept to the end. Most: " & pts(0) & ", fewest: −" & pts(1) & ".", "Μένουν ως το τέλος. Οι περισσότερες: " & pts(0) & ", οι λιγότερες: −" & pts(1) & ".")
        End Select
    End Function

    Private Shared Function SetsGenerate(p As Dictionary(Of String, Object)) As Dictionary(Of String, Object)
        Dim mode = Str(p, "mode", "draft")
        Dim g As New Dictionary(Of String, Object)
        g("players") = Json.NewObj("min", p("minPlayers"), "max", p("maxPlayers"))
        g("theme") = Json.NewObj("music", Str(p, "music", "jazz"), "bg", "#2a2238", "accent", "#f5b971", "cardRatio", 1.4)
        Dim cards As New List(Of Object)
        Dim used As New HashSet(Of String)
        Dim scoreRound As New List(Of Object), scoreEnd As New List(Of Object)
        Dim keepIds As New List(Of String)
        For Each c In Objs(p, "cards")
            Dim id = Uniq(used, Slug(Str(c, "nameEn"), "card"))
            Dim sc = Str(c, "scoring", "flat"), pts = Points(c), size = Int(c, "size", 2, 2, 6)
            Dim worth As Double
            Select Case sc
                Case "flat" : worth = pts(0)
                Case "set" : worth = pts(0) / size
                Case "progressive" : worth = pts(Math.Min(2, pts.Count - 1)) / Math.Min(3, pts.Count)
                Case "majority" : worth = pts(0) / 3.0
                Case "minority" : worth = pts(0) / 4.0
                Case Else : worth = (pts(0) + pts(1)) / 6.0
            End Select
            Dim cd = Json.NewObj("id", id, "name", NameOf2(c, "Card"), "count", c("count"), "color", Str(c, "color", "#888"), "text", SetsText(sc, pts, size),
                                 "props", Json.NewObj("worth", Math.Round(worth, 2), "keep", sc = "endMajority"))
            If Str(c, "image") <> "" Then cd("image") = Str(c, "image")
            cards.Add(cd)
            Dim cnt = "count(zone('%Z%', p), c => c.type == '" & id & "')"
            Dim cntq = "count(zone('%Z%', q), c => c.type == '" & id & "')"
            Dim expr As String
            Select Case sc
                Case "flat" : expr = cnt & " * " & pts(0)
                Case "set" : expr = "floor(" & cnt & " / " & size & ") * " & pts(0)
                Case "progressive"
                    Dim lst = "[0, " & String.Join(", ", pts) & "]"
                    expr = lst & "[min(" & cnt & ", " & pts.Count & ")]"
                Case "majority"
                    expr = "(" & cnt & " > 0 && " & cnt & " == max(map(players(), q => " & cntq & ")) ? " & pts(0) & " : (" & cnt & " > 0 && " & cnt & " == (max(filter(map(players(), q => " & cntq & "), x => x < max(map(players(), q => " & cntq & ")))) ?? -1) ? " & pts(1) & " : 0))"
                Case "minority"
                    expr = "(playerCount > 2 && " & cnt & " == min(map(players(), q => " & cntq & ")) ? -" & pts(0) & " : 0)"
                Case Else
                    expr = "(" & cnt & " == max(map(players(), q => " & cntq & ")) ? " & pts(0) & " : 0) + (playerCount > 2 && " & cnt & " == min(map(players(), q => " & cntq & ")) ? -" & pts(1) & " : 0)"
            End Select
            Dim op = JO("{`op`:`add`,`pvar`:`score`,`of`:`p`,`value`:%v%}", "v", expr.Replace("%Z%", If(sc = "endMajority", "kept", "table")))
            If sc = "endMajority" Then scoreEnd.Add(op) : keepIds.Add(id) Else scoreRound.Add(op)
        Next
        g("cards") = cards
        g("zones") = JL("[{`id`:`deck`,`scope`:`shared`,`show`:`count`,`layout`:`pile`,`label`:{`en`:`Deck`,`el`:`Τράπουλα`}}," &
                        "{`id`:`market`,`scope`:`shared`,`show`:`all`,`layout`:`row`,`label`:{`en`:`Market`,`el`:`Αγορά`}}," &
                        "{`id`:`hand`,`scope`:`player`,`show`:`owner`,`layout`:`hand`,`label`:{`en`:`Hand`,`el`:`Χέρι`}}," &
                        "{`id`:`table`,`scope`:`player`,`show`:`all`,`layout`:`row`,`label`:{`en`:`Collected`,`el`:`Συλλογή`}}," &
                        "{`id`:`kept`,`scope`:`player`,`show`:`all`,`layout`:`row`,`label`:{`en`:`Kept`,`el`:`Φυλαγμένες`}}," &
                        "{`id`:`incoming`,`scope`:`player`,`show`:`owner`,`hidden`:true}," &
                        "{`id`:`discard`,`scope`:`shared`,`show`:`count`,`hidden`:true}]")
        g("startZone") = "deck"
        g("playerVars") = JO("{`score`:{`start`:0,`label`:{`en`:`Score`,`el`:`Πόντοι`},`icon`:`★`}}")
        g("vars") = JO("{`done`:{`start`:false,`hidden`:true}}")
        Dim scoreAll = JL("[{`op`:`forEach`,`list`:`players()`,`as`:`p`,`do`:%ops%}]", "ops", scoreRound)
        Dim scoreFinal = JL("[{`op`:`forEach`,`list`:`players()`,`as`:`p`,`do`:%ops%}]", "ops", scoreEnd)
        Dim keepOps = JL("[{`op`:`forEach`,`list`:`players()`,`as`:`p`,`do`:[{`op`:`move`,`cards`:`filter(zone('table', p), c => c.keep)`,`to`:`kept`,`toOf`:`p`}," &
                         "{`op`:`move`,`from`:`table`,`fromOf`:`p`,`to`:`discard`,`pick`:`all`},{`op`:`move`,`from`:`hand`,`fromOf`:`p`,`to`:`discard`,`pick`:`all`}]}]")
        Dim procs As New Dictionary(Of String, Object)
        procs("scoreRound") = scoreAll
        procs("scoreEnd") = scoreFinal
        procs("cleanup") = keepOps
        g("procs") = procs
        Dim rounds = Int(p, "rounds", 1, 1, 5)
        If mode = "draft" Then
            g("setup") = JL("[{`op`:`shuffle`,`zone`:`deck`}]")
            g("round") = JO("{`setup`:[{`op`:`deal`,`from`:`deck`,`to`:`hand`,`count`:`min(%h%, floor(count('deck') / playerCount))`,`players`:`players()`},{`op`:`sound`,`name`:`shuffle`}]," &
                            "`end`:`all(players(), p => count(zone('hand', p)) == 0)`," &
                            "`after`:[{`op`:`call`,`proc`:`scoreRound`},{`op`:`call`,`proc`:`cleanup`},{`op`:`log`,`text`:{`en`:`Round {round} scored.`,`el`:`Ο γύρος {round} μετρήθηκε.`}}," &
                            "  {`op`:`if`,`cond`:`round >= %R% || count('deck') < playerCount`,`then`:[{`op`:`call`,`proc`:`scoreEnd`},{`op`:`set`,`var`:`done`,`value`:true}]}]}",
                            "h", CDbl(Int(p, "handSize", 8, 4, 12)), "R", CDbl(rounds))
            g("turn") = JL("[{`op`:`choose`,`players`:`filter(players(), p => count(zone('hand', p)) > 0)`,`kind`:`card`,`from`:`hand`,`as`:`picks`,`prompt`:{`en`:`Pick a card to keep`,`el`:`Διάλεξε μια κάρτα να κρατήσεις`},`bot`:`it.worth`}," &
                           "{`op`:`forEach`,`list`:`players()`,`as`:`p`,`do`:[{`op`:`if`,`cond`:`get(picks, str(p)) != null`,`then`:[{`op`:`move`,`cards`:`get(picks, str(p))`,`to`:`table`,`toOf`:`p`}]}]},{`op`:`sound`,`name`:`card`}," &
                           "{`op`:`forEach`,`list`:`players()`,`as`:`p`,`do`:[{`op`:`move`,`from`:`hand`,`fromOf`:`p`,`to`:`incoming`,`toOf`:`left(p, 1)`,`pick`:`all`}]}," &
                           "{`op`:`forEach`,`list`:`players()`,`as`:`p`,`do`:[{`op`:`move`,`from`:`incoming`,`fromOf`:`p`,`to`:`hand`,`toOf`:`p`,`pick`:`all`}]}]")
        Else
            g("setup") = JL("[{`op`:`shuffle`,`zone`:`deck`},{`op`:`move`,`from`:`deck`,`to`:`market`,`count`:%m%}]", "m", CDbl(Int(p, "marketSize", 5, 3, 8)))
            g("turn") = JL("[{`op`:`choose`,`kind`:`card`,`from`:`market`,`as`:`c`,`prompt`:{`en`:`Take a card`,`el`:`Πάρε μια κάρτα`},`bot`:`it.worth`}," &
                           "{`op`:`move`,`cards`:`c`,`to`:`table`},{`op`:`sound`,`name`:`card`},{`op`:`log`,`text`:{`en`:`{p:me} takes {c:c}`,`el`:`{p:me} παίρνει {c:c}`}}," &
                           "{`op`:`if`,`cond`:`count('deck') > 0`,`then`:[{`op`:`move`,`from`:`deck`,`to`:`market`}]}," &
                           "{`op`:`if`,`cond`:`count('market') == 0`,`then`:[{`op`:`call`,`proc`:`scoreRound`},{`op`:`forEach`,`list`:`players()`,`as`:`p`,`do`:[{`op`:`move`,`cards`:`filter(zone('table', p), c => c.keep)`,`to`:`kept`,`toOf`:`p`}]},{`op`:`call`,`proc`:`scoreEnd`},{`op`:`set`,`var`:`done`,`value`:true}]}]")
        End If
        g("end") = Json.NewObj("when", "done || turnNo >= 2000", "winners", "best(players(), p => p.score)")
        g("bot") = Json.NewObj("eval", "(me.score + sum(zone('table', me), c => c.worth) + sum(zone('kept', me), c => c.worth)) / 60", "maxOps", 5000.0)
        g("rulesText") = If(mode = "draft",
            Tx("Each round everyone gets " & Int(p, "handSize", 8, 4, 12) & " cards. Everyone secretly picks one card to keep, then passes the rest to the left. When the hands are empty, the collected cards score (see the text on each card). " & rounds & " round(s); the highest score wins.",
               "Σε κάθε γύρο όλοι παίρνουν " & Int(p, "handSize", 8, 4, 12) & " κάρτες. Όλοι διαλέγουν κρυφά μία κάρτα να κρατήσουν και δίνουν τις υπόλοιπες αριστερά. Όταν αδειάσουν τα χέρια, οι κάρτες που μαζέψατε μετράνε (δες το κείμενο κάθε κάρτας). " & rounds & " γύρος(οι)· νικά η μεγαλύτερη βαθμολογία."),
            Tx("On your turn take one face-up card from the market; it refills from the deck. When the market is empty the collected cards score (see the text on each card). The highest score wins.",
               "Στη σειρά σου πάρε μία ανοιχτή κάρτα από την αγορά· η αγορά συμπληρώνεται από την τράπουλα. Όταν αδειάσει η αγορά, οι κάρτες που μαζέψατε μετράνε (δες το κείμενο κάθε κάρτας). Νικά η μεγαλύτερη βαθμολογία."))
        Return g
    End Function

    ' =====================================================================================
    ' DECK-BUILDER
    ' =====================================================================================
    Private Const DeckDescribe As String =
"Deck-builder (Dominion-like). Everyone starts with the same small deck and draws a hand. On a turn you play action cards, then use the coins in your hand to buy " &
"new cards from the supply piles; bought cards go to your discard pile and are shuffled into your deck later. At the end the player with the most victory points in their whole deck wins." & vbLf &
"Parameters:" & vbLf &
"- minPlayers, maxPlayers (2-4)." & vbLf &
"- handSize (3-7)." & vbLf &
"- cards: list of every card {id (short), nameEn, nameEl, image, color, cost (0-12), coins (money it gives), points (victory points), draw (+cards), actions (+actions), buys (+buys), " &
"trash (may remove up to n cards from your hand), gain (gain a card costing up to n), supply (copies in the supply pile; 0 = only in the starting deck), textEn, textEl}. " &
"A card that only gives coins is a treasure, one that only gives points is a victory card, any other is an action." & vbLf &
"- startDeck: list {card (id), count} — the starting deck of every player (e.g. 7 copper + 3 estates)." & vbLf &
"- endCard: id of the card whose empty pile ends the game (e.g. the biggest victory card), or ''." & vbLf &
"- emptyPiles: the game also ends when this many supply piles are empty (2-4)." & vbLf &
"- maxTurns: safety limit (20-200)."

    Private Const DeckSchema As String = "{`type`:`object`,`properties`:{`minPlayers`:{`type`:`integer`},`maxPlayers`:{`type`:`integer`},`handSize`:{`type`:`integer`}," &
        "`cards`:{`type`:`array`,`items`:{`type`:`object`,`properties`:{`id`:{`type`:`string`},`nameEn`:{`type`:`string`},`nameEl`:{`type`:`string`},`image`:{`type`:`string`},`color`:{`type`:`string`}," &
        "`cost`:{`type`:`integer`},`coins`:{`type`:`integer`},`points`:{`type`:`integer`},`draw`:{`type`:`integer`},`actions`:{`type`:`integer`},`buys`:{`type`:`integer`},`trash`:{`type`:`integer`},`gain`:{`type`:`integer`}," &
        "`supply`:{`type`:`integer`},`textEn`:{`type`:`string`},`textEl`:{`type`:`string`}},`required`:[`id`,`nameEn`,`cost`,`supply`]}}," &
        "`startDeck`:{`type`:`array`,`items`:{`type`:`object`,`properties`:{`card`:{`type`:`string`},`count`:{`type`:`integer`}},`required`:[`card`,`count`]}}," &
        "`endCard`:{`type`:`string`},`emptyPiles`:{`type`:`integer`},`maxTurns`:{`type`:`integer`}},`required`:[`minPlayers`,`maxPlayers`,`cards`,`startDeck`]}"

    Private Const DeckExample As String = "{`minPlayers`:2,`maxPlayers`:4,`handSize`:5,`music`:`medieval`,`cards`:[" &
        "{`id`:`copper`,`nameEn`:`Copper`,`nameEl`:`Χαλκός`,`image`:``,`color`:`#b87333`,`cost`:0,`coins`:1,`points`:0,`draw`:0,`actions`:0,`buys`:0,`trash`:0,`gain`:0,`supply`:30,`textEn`:``,`textEl`:``}," &
        "{`id`:`silver`,`nameEn`:`Silver`,`nameEl`:`Ασήμι`,`image`:``,`color`:`#9ea7b3`,`cost`:3,`coins`:2,`points`:0,`draw`:0,`actions`:0,`buys`:0,`trash`:0,`gain`:0,`supply`:30,`textEn`:``,`textEl`:``}," &
        "{`id`:`gold`,`nameEn`:`Gold`,`nameEl`:`Χρυσός`,`image`:``,`color`:`#d4af37`,`cost`:6,`coins`:3,`points`:0,`draw`:0,`actions`:0,`buys`:0,`trash`:0,`gain`:0,`supply`:20,`textEn`:``,`textEl`:``}," &
        "{`id`:`estate`,`nameEn`:`Estate`,`nameEl`:`Κτήμα`,`image`:``,`color`:`#4f8a3c`,`cost`:2,`coins`:0,`points`:1,`draw`:0,`actions`:0,`buys`:0,`trash`:0,`gain`:0,`supply`:8,`textEn`:``,`textEl`:``}," &
        "{`id`:`duchy`,`nameEn`:`Duchy`,`nameEl`:`Δουκάτο`,`image`:``,`color`:`#3d7a2c`,`cost`:5,`coins`:0,`points`:3,`draw`:0,`actions`:0,`buys`:0,`trash`:0,`gain`:0,`supply`:8,`textEn`:``,`textEl`:``}," &
        "{`id`:`province`,`nameEn`:`Province`,`nameEl`:`Επαρχία`,`image`:``,`color`:`#2c5e1e`,`cost`:8,`coins`:0,`points`:6,`draw`:0,`actions`:0,`buys`:0,`trash`:0,`gain`:0,`supply`:8,`textEn`:``,`textEl`:``}," &
        "{`id`:`village`,`nameEn`:`Village`,`nameEl`:`Χωριό`,`image`:``,`color`:`#c98b4e`,`cost`:3,`coins`:0,`points`:0,`draw`:1,`actions`:2,`buys`:0,`trash`:0,`gain`:0,`supply`:10,`textEn`:``,`textEl`:``}," &
        "{`id`:`smithy`,`nameEn`:`Smithy`,`nameEl`:`Σιδηρουργείο`,`image`:``,`color`:`#7a5a3a`,`cost`:4,`coins`:0,`points`:0,`draw`:3,`actions`:0,`buys`:0,`trash`:0,`gain`:0,`supply`:10,`textEn`:``,`textEl`:``}," &
        "{`id`:`market`,`nameEn`:`Market`,`nameEl`:`Αγορά`,`image`:``,`color`:`#b5654a`,`cost`:5,`coins`:1,`points`:0,`draw`:1,`actions`:1,`buys`:1,`trash`:0,`gain`:0,`supply`:10,`textEn`:``,`textEl`:``}," &
        "{`id`:`chapel`,`nameEn`:`Chapel`,`nameEl`:`Παρεκκλήσι`,`image`:``,`color`:`#8a8fa8`,`cost`:2,`coins`:0,`points`:0,`draw`:0,`actions`:0,`buys`:0,`trash`:4,`gain`:0,`supply`:10,`textEn`:``,`textEl`:``}," &
        "{`id`:`workshop`,`nameEn`:`Workshop`,`nameEl`:`Εργαστήριο`,`image`:``,`color`:`#9a7b4f`,`cost`:3,`coins`:0,`points`:0,`draw`:0,`actions`:0,`buys`:0,`trash`:0,`gain`:4,`supply`:10,`textEn`:``,`textEl`:``}," &
        "{`id`:`festival`,`nameEn`:`Festival`,`nameEl`:`Γιορτή`,`image`:``,`color`:`#d06a8a`,`cost`:5,`coins`:2,`points`:0,`draw`:0,`actions`:2,`buys`:1,`trash`:0,`gain`:0,`supply`:10,`textEn`:``,`textEl`:``}]," &
        "`startDeck`:[{`card`:`copper`,`count`:7},{`card`:`estate`,`count`:3}],`endCard`:`province`,`emptyPiles`:3,`maxTurns`:120}"

    Private Shared ReadOnly DeckFields As String() = {"coins", "points", "draw", "actions", "buys", "trash", "gain"}

    Private Shared Sub DeckProblems(p As Dictionary(Of String, Object), r As List(Of String))
        Dim cards = Objs(p, "cards")
        If cards.Count < 3 Then r.Add("Give at least 3 cards.")
        Dim ids = cards.Select(Function(c) Slug(Str(c, "id", Str(c, "nameEn")), "")).ToList()
        For Each s In Objs(p, "startDeck")
            If Not ids.Contains(Slug(Str(s, "card"), "")) Then r.Add("startDeck uses unknown card '" & Str(s, "card") & "'.")
        Next
        If Objs(p, "startDeck").Sum(Function(s) Int(s, "count", 0, 0, 100)) < Int(p, "handSize", 5, 3, 7) Then r.Add("The starting deck must have at least handSize cards.")
        If Not cards.Any(Function(c) Int(c, "coins", 0, 0, 20) > 0) Then r.Add("At least one card must give coins.")
        If Not cards.Any(Function(c) Int(c, "points", 0, -20, 50) > 0) Then r.Add("At least one card must give victory points.")
        If Str(p, "endCard") <> "" AndAlso Not ids.Contains(Slug(Str(p, "endCard"), "")) Then r.Add("endCard must be the id of one of the cards.")
    End Sub

    Private Shared Function DeckNormalize(p As Dictionary(Of String, Object)) As Dictionary(Of String, Object)
        Dim o As New Dictionary(Of String, Object)
        Dim ex = JO(DeckExample)
        Dim pl = Players(p, 2, 4, 2, 4)
        o("minPlayers") = CDbl(pl.Item1) : o("maxPlayers") = CDbl(pl.Item2)
        o("music") = OneOf(p, "music", {"calm", "medieval", "war", "pirate", "mystery", "jazz", "tango", "epic"}, "medieval")
        o("handSize") = CDbl(Int(p, "handSize", 5, 3, 7))
        Dim used As New HashSet(Of String)
        Dim cards As New List(Of Object)
        Dim cols = {"#b87333", "#9ea7b3", "#d4af37", "#4f8a3c", "#c98b4e", "#7a5a3a", "#b5654a", "#8a8fa8", "#d06a8a", "#5d8aa8", "#a0522d", "#6b8e23"}
        Dim i = 0
        For Each c In Objs(p, "cards").Take(16)
            Dim id = Uniq(used, Slug(Str(c, "id", Str(c, "nameEn", "card" & i)), "card" & i))
            Dim col = Str(c, "color", cols(i Mod cols.Length))
            If Not Regex.IsMatch(col, "^#[0-9a-fA-F]{3,8}$|^[a-z]+$") Then col = cols(i Mod cols.Length)
            Dim d = Json.NewObj("id", id, "nameEn", Str(c, "nameEn", Str(c, "name", id)), "nameEl", Str(c, "nameEl", Str(c, "nameEn", id)), "image", Str(c, "image"), "color", col,
                                "cost", CDbl(Int(c, "cost", 3, 0, 12)), "coins", CDbl(Int(c, "coins", 0, 0, 8)), "points", CDbl(Int(c, "points", 0, -5, 15)),
                                "draw", CDbl(Int(c, "draw", 0, 0, 5)), "actions", CDbl(Int(c, "actions", 0, 0, 4)), "buys", CDbl(Int(c, "buys", 0, 0, 3)),
                                "trash", CDbl(Int(c, "trash", 0, 0, 4)), "gain", CDbl(Int(c, "gain", 0, 0, 10)), "supply", CDbl(Int(c, "supply", 10, 0, 40)),
                                "textEn", Str(c, "textEn"), "textEl", Str(c, "textEl"))
            cards.Add(d) : i += 1
        Next
        Dim ok = cards.Count >= 3 AndAlso cards.Any(Function(c) Json.Num(Json.Obj(c), "coins") > 0) AndAlso
                 cards.Any(Function(c) Json.Num(Json.Obj(c), "points") > 0 AndAlso Json.Num(Json.Obj(c), "supply") > 0) AndAlso
                 cards.Any(Function(c) Json.Num(Json.Obj(c), "coins") > 0 AndAlso Json.Num(Json.Obj(c), "cost") <= 4 AndAlso Json.Num(Json.Obj(c), "supply") > 0)
        If Not ok Then cards = Json.Arr(ex("cards")) : used = New HashSet(Of String)(cards.Select(Function(c) Json.Str(Json.Obj(c), "id")))
        o("cards") = cards
        Dim ids = cards.Select(Function(c) Json.Str(Json.Obj(c), "id")).ToList()
        Dim sd As New List(Of Object)
        For Each s In Objs(p, "startDeck")
            Dim cid = Slug(Str(s, "card"), "")
            If Not ids.Contains(cid) Then Continue For
            sd.Add(Json.NewObj("card", cid, "count", CDbl(Int(s, "count", 1, 1, 15))))
        Next
        Dim total = sd.Sum(Function(x) CInt(Json.Num(Json.Obj(x), "count")))
        Dim money = sd.Sum(Function(x)
                               Dim d = Json.Obj(x)
                               Return Json.Num(Json.Obj(cards(ids.IndexOf(Json.Str(d, "card")))), "coins") * Json.Num(d, "count")
                           End Function)
        If total < CInt(o("handSize")) OrElse total > 20 OrElse money < 3 Then
            ' a sensible start: the cheapest money card ×7 and the cheapest points card ×3
            Dim cheapMoney = cards.Select(Function(c) Json.Obj(c)).Where(Function(c) Json.Num(c, "coins") > 0).OrderBy(Function(c) Json.Num(c, "cost")).First()
            Dim cheapVp = cards.Select(Function(c) Json.Obj(c)).Where(Function(c) Json.Num(c, "points") > 0).OrderBy(Function(c) Json.Num(c, "cost")).FirstOrDefault()
            sd = New List(Of Object) From {Json.NewObj("card", Json.Str(cheapMoney, "id"), "count", 7.0)}
            If cheapVp IsNot Nothing Then sd.Add(Json.NewObj("card", Json.Str(cheapVp, "id"), "count", 3.0))
        End If
        o("startDeck") = sd
        Dim ec = Slug(Str(p, "endCard"), "")
        If Not ids.Contains(ec) OrElse Json.Num(Json.Obj(cards(ids.IndexOf(ec))), "supply") = 0 Then
            Dim best = cards.Select(Function(c) Json.Obj(c)).Where(Function(c) Json.Num(c, "points") > 0 AndAlso Json.Num(c, "supply") > 0).OrderByDescending(Function(c) Json.Num(c, "points")).FirstOrDefault()
            ec = If(best Is Nothing, "", Json.Str(best, "id"))
        End If
        o("endCard") = ec
        o("emptyPiles") = CDbl(Int(p, "emptyPiles", 3, 2, 4))
        o("maxTurns") = CDbl(Int(p, "maxTurns", 120, 20, 200))
        Return o
    End Function

    Private Shared Function DeckText(c As Dictionary(Of String, Object)) As Dictionary(Of String, Object)
        Dim en As New List(Of String), el As New List(Of String)
        Dim n = Function(k As String) CInt(Json.Num(c, k))
        If n("draw") > 0 Then en.Add("+" & n("draw") & " card" & If(n("draw") > 1, "s", "")) : el.Add("+" & n("draw") & If(n("draw") > 1, " κάρτες", " κάρτα"))
        If n("actions") > 0 Then en.Add("+" & n("actions") & " action" & If(n("actions") > 1, "s", "")) : el.Add("+" & n("actions") & If(n("actions") > 1, " ενέργειες", " ενέργεια"))
        If n("buys") > 0 Then en.Add("+" & n("buys") & " buy") : el.Add("+" & n("buys") & " αγορά")
        If n("coins") > 0 Then en.Add("+" & n("coins") & " coin" & If(n("coins") > 1, "s", "")) : el.Add("+" & n("coins") & If(n("coins") > 1, " νομίσματα", " νόμισμα"))
        If n("trash") > 0 Then en.Add("remove up to " & n("trash") & " cards from your hand") : el.Add("πέτα έως " & n("trash") & " κάρτες από το χέρι σου")
        If n("gain") > 0 Then en.Add("gain a card costing up to " & n("gain")) : el.Add("πάρε μια κάρτα που κοστίζει έως " & n("gain"))
        If n("points") <> 0 Then en.Add(n("points") & " victory point" & If(Math.Abs(n("points")) = 1, "", "s")) : el.Add(n("points") & If(Math.Abs(n("points")) = 1, " πόντος νίκης", " πόντοι νίκης"))
        Return Tx(String.Join(", ", en) & ". Cost " & n("cost") & ".", String.Join(", ", el) & ". Κόστος " & n("cost") & ".")
    End Function

    Private Shared Function DeckGenerate(p As Dictionary(Of String, Object)) As Dictionary(Of String, Object)
        Dim cardsP = Objs(p, "cards")
        Dim hs = Int(p, "handSize", 5, 3, 7)
        Dim g As New Dictionary(Of String, Object)
        g("players") = Json.NewObj("min", p("minPlayers"), "max", p("maxPlayers"))
        g("theme") = Json.NewObj("music", Str(p, "music", "medieval"), "bg", "#2b2320", "accent", "#e0b15a", "cardRatio", 1.4)
        Dim zones = JL("[{`id`:`pool`,`scope`:`shared`,`show`:`count`,`hidden`:true},{`id`:`trash`,`scope`:`shared`,`show`:`count`,`hidden`:true}," &
                       "{`id`:`deck`,`scope`:`player`,`show`:`count`,`layout`:`pile`,`label`:{`en`:`Deck`,`el`:`Τράπουλα`}}," &
                       "{`id`:`hand`,`scope`:`player`,`show`:`owner`,`layout`:`hand`,`label`:{`en`:`Hand`,`el`:`Χέρι`}}," &
                       "{`id`:`play`,`scope`:`player`,`show`:`all`,`layout`:`row`,`label`:{`en`:`In play`,`el`:`Στο παιχνίδι`}}," &
                       "{`id`:`discard`,`scope`:`player`,`show`:`top`,`layout`:`pile`,`label`:{`en`:`Discard`,`el`:`Πεταμένες`}}]")
        Dim cards As New List(Of Object)
        Dim piles As New List(Of Object)
        For Each c In cardsP
            Dim id = Str(c, "id")
            Dim kind = If(Int(c, "draw", 0, 0, 5) + Int(c, "actions", 0, 0, 4) + Int(c, "buys", 0, 0, 3) + Int(c, "trash", 0, 0, 4) + Int(c, "gain", 0, 0, 10) > 0, "action",
                          If(Int(c, "coins", 0, 0, 8) > 0, "treasure", "victory"))
            Dim props = Json.NewObj("kind", kind, "cost", c("cost"))
            For Each f In DeckFields : props(f) = c(f) : Next
            Dim txt As Object = If(Str(c, "textEn") <> "", Tx(Str(c, "textEn"), Str(c, "textEl", Str(c, "textEn"))), DeckText(c))
            Dim sup = Int(c, "supply", 0, 0, 40)
            If sup > 0 Then
                Dim zid = "pile_" & id
                zones.Add(Json.NewObj("id", zid, "scope", "shared", "show", "top", "layout", "pile", "label", Tx(Str(c, "nameEn") & " 🪙" & Int(c, "cost", 0, 0, 12), Str(c, "nameEl") & " 🪙" & Int(c, "cost", 0, 0, 12))))
                piles.Add(zid)
                Dim cd = Json.NewObj("id", id, "name", NameOf2(c, id), "count", CDbl(sup), "zone", zid, "color", Str(c, "color", "#888"), "props", props, "text", txt)
                If Str(c, "image") <> "" Then cd("image") = Str(c, "image")
                cards.Add(cd)
            End If
            Dim sc = Objs(p, "startDeck").Where(Function(s) Str(s, "card") = id).Sum(Function(s) Int(s, "count", 0, 0, 20))
            If sc > 0 Then
                Dim cd = Json.NewObj("id", id & "_s", "name", NameOf2(c, id), "count", CDbl(sc), "perPlayer", True, "zone", "pool", "color", Str(c, "color", "#888"), "props", Clone(props), "text", txt)
                If Str(c, "image") <> "" Then cd("image") = Str(c, "image")
                cards.Add(cd)
            End If
        Next
        g("zones") = zones
        g("startZone") = "pool"
        g("cards") = cards
        g("vars") = Json.NewObj("piles", Json.NewObj("start", piles, "hidden", True))
        g("playerVars") = JO("{`vp`:{`start`:0,`label`:{`en`:`Victory points`,`el`:`Πόντοι νίκης`},`icon`:`🏆`}," &
                             "`coins`:{`start`:0,`label`:{`en`:`Coins`,`el`:`Νομίσματα`},`icon`:`🪙`},`actions`:{`start`:0,`hidden`:true},`buys`:{`start`:0,`hidden`:true}}")
        Dim allMine = "concat(zone('deck', p), zone('hand', p), zone('discard', p), zone('play', p))"
        g("procs") = JO("{" &
            "`draw`:[{`op`:`repeat`,`times`:`n`,`do`:[{`op`:`if`,`cond`:`count(zone('deck', me)) == 0`,`then`:[{`op`:`move`,`from`:`discard`,`to`:`deck`,`pick`:`all`},{`op`:`shuffle`,`zone`:`deck`}]}," &
            "   {`op`:`if`,`cond`:`count(zone('deck', me)) > 0`,`then`:[{`op`:`move`,`from`:`deck`,`to`:`hand`}]}]}]," &
            "`fx`:[{`op`:`add`,`pvar`:`coins`,`value`:`c.coins`},{`op`:`add`,`pvar`:`actions`,`value`:`c.actions`},{`op`:`add`,`pvar`:`buys`,`value`:`c.buys`}," &
            "  {`op`:`if`,`cond`:`c.draw > 0`,`then`:[{`op`:`call`,`proc`:`draw`,`args`:{`n`:`c.draw`}}]}," &
            "  {`op`:`if`,`cond`:`c.trash > 0 && count(zone('hand', me)) > 0`,`then`:[{`op`:`choose`,`kind`:`cards`,`from`:`hand`,`min`:0,`max`:`c.trash`,`as`:`tr`," &
            "     `prompt`:{`en`:`Remove up to {c.trash} cards from the game`,`el`:`Πέτα έως {c.trash} κάρτες από το παιχνίδι`},`bot`:`sum(it, x => (x.kind == 'victory' ? 2 : 0) + (x.kind == 'treasure' && x.cost == 0 ? 1.5 : -3) + (x.points > 0 ? -5 : 0))`}," &
            "     {`op`:`move`,`cards`:`tr`,`to`:`trash`}]}," &
            "  {`op`:`if`,`cond`:`c.gain > 0`,`then`:[{`op`:`let`,`name`:`offer`,`value`:`filter(map(piles, z => top(z)), x => x != null && x.cost <= c.gain)`}," &
            "     {`op`:`if`,`cond`:`len(offer) > 0`,`then`:[{`op`:`choose`,`kind`:`card`,`list`:`offer`,`as`:`gn`,`prompt`:{`en`:`Gain a card costing up to {c.gain}`,`el`:`Πάρε μια κάρτα έως {c.gain}`},`bot`:`it.cost + it.points`}," &
            "        {`op`:`move`,`cards`:`gn`,`to`:`discard`},{`op`:`log`,`text`:{`en`:`{p:me} gains {c:gn}`,`el`:`{p:me} παίρνει {c:gn}`}}]}]}]," &
            "`score`:[{`op`:`forEach`,`list`:`players()`,`as`:`p`,`do`:[{`op`:`set`,`pvar`:`vp`,`of`:`p`,`value`:%vp%}]}]" &
            "}", "vp", "sum(" & allMine & ", c => c.points)")
        g("setup") = JL("[{`op`:`forEach`,`list`:`players()`,`as`:`p`,`do`:[{`op`:`move`,`cards`:`filter(zone('pool'), c => c.owner == p)`,`to`:`deck`,`toOf`:`p`},{`op`:`shuffle`,`zone`:`deck`,`of`:`p`}," &
                        "  {`op`:`call`,`proc`:`draw`,`me`:`p`,`args`:{`n`:%hs%}}]},{`op`:`call`,`proc`:`score`}]", "hs", CDbl(hs))
        ' perPlayer cards are owned by their player? not guaranteed: deal them out instead when the owner is unknown
        Dim setupFix = JL("[{`op`:`forEach`,`list`:`players()`,`as`:`p`,`do`:[%moves%,{`op`:`shuffle`,`zone`:`deck`,`of`:`p`},{`op`:`call`,`proc`:`draw`,`me`:`p`,`args`:{`n`:%hs%}}]},{`op`:`call`,`proc`:`score`}]",
                          "moves", "MOVES", "hs", CDbl(hs))
        Dim moves As New List(Of Object)
        For Each s In Objs(p, "startDeck")
            moves.Add(JO("{`op`:`move`,`cards`:%e%,`to`:`deck`,`toOf`:`p`}", "e", "slice(filter(zone('pool'), c => c.type == '" & Str(s, "card") & "_s'), 0, " & Int(s, "count", 1, 1, 20) & ")"))
        Next
        Dim forOp = Json.Obj(setupFix(0))
        Dim doList = Json.Arr(forOp("do"))
        doList.RemoveAt(0)
        doList.InsertRange(0, moves)
        g("setup") = setupFix
        Dim actionBot = "it.actions * 3 + it.draw * 2 + it.coins + it.buys + it.gain * 0.3 + it.trash * 0.5"
        Dim buyBot = "it.points * (turnNo > " & (CInt(p("maxPlayers")) * 10) & " ? 3 : 1.2) + it.coins * 2.2 + it.draw * 1.6 + it.actions * 1.2 + it.cost * 0.4 + (it.trash > 0 && turnNo < 10 ? 2 : 0) - (it.points > 0 && it.coins == 0 && turnNo < " & (CInt(p("maxPlayers")) * 6) & " ? 6 : 0)"
        g("turn") = JL("[" &
            "{`op`:`set`,`pvar`:`actions`,`value`:1},{`op`:`set`,`pvar`:`buys`,`value`:1},{`op`:`set`,`pvar`:`coins`,`value`:0}," &
            "{`op`:`let`,`name`:`go`,`value`:true}," &
            "{`op`:`repeat`,`while`:`go`,`do`:[" &
            "  {`op`:`if`,`cond`:`me.actions <= 0 || none(zone('hand', me), c => c.kind == 'action')`,`then`:[{`op`:`set`,`local`:`go`,`value`:false}],`else`:[" &
            "    {`op`:`choose`,`kind`:`card`,`from`:`hand`,`filter`:`it.kind == 'action'`,`as`:`a`,`optional`:true,`passLabel`:{`en`:`Done with actions`,`el`:`Τέλος ενεργειών`}," &
            "      `prompt`:{`en`:`Play an action card ({me.actions} left)`,`el`:`Παίξε κάρτα ενέργειας (μένουν {me.actions})`},`bot`:%ab%,`botPass`:`-1`}," &
            "    {`op`:`if`,`cond`:`a == null`,`then`:[{`op`:`set`,`local`:`go`,`value`:false}],`else`:[" &
            "      {`op`:`move`,`cards`:`a`,`to`:`play`},{`op`:`add`,`pvar`:`actions`,`value`:-1},{`op`:`sound`,`name`:`card`},{`op`:`log`,`text`:{`en`:`{p:me} plays {c:a}`,`el`:`{p:me} παίζει {c:a}`}}," &
            "      {`op`:`call`,`proc`:`fx`,`args`:{`c`:`a`}}]}]}]}," &
            "{`op`:`let`,`name`:`tr`,`value`:`filter(zone('hand', me), c => c.kind == 'treasure')`},{`op`:`move`,`cards`:`tr`,`to`:`play`},{`op`:`add`,`pvar`:`coins`,`value`:`sum(tr, c => c.coins)`}," &
            "{`op`:`set`,`local`:`go`,`value`:true}," &
            "{`op`:`repeat`,`while`:`go`,`do`:[" &
            "  {`op`:`let`,`name`:`offer`,`value`:`filter(map(piles, z => top(z)), c => c != null && c.cost <= me.coins)`}," &
            "  {`op`:`if`,`cond`:`me.buys <= 0 || len(offer) == 0`,`then`:[{`op`:`set`,`local`:`go`,`value`:false}],`else`:[" &
            "    {`op`:`choose`,`kind`:`card`,`list`:`offer`,`as`:`b`,`optional`:true,`passLabel`:{`en`:`Buy nothing more`,`el`:`Τέλος αγορών`}," &
            "      `prompt`:{`en`:`Buy a card ({me.coins} coins)`,`el`:`Αγόρασε κάρτα ({me.coins} νομίσματα)`},`bot`:%bb%,`botPass`:`0.5`}," &
            "    {`op`:`if`,`cond`:`b == null`,`then`:[{`op`:`set`,`local`:`go`,`value`:false}],`else`:[" &
            "      {`op`:`move`,`cards`:`b`,`to`:`discard`},{`op`:`add`,`pvar`:`coins`,`value`:`-b.cost`},{`op`:`add`,`pvar`:`buys`,`value`:-1},{`op`:`sound`,`name`:`coin`}," &
            "      {`op`:`log`,`text`:{`en`:`{p:me} buys {c:b}`,`el`:`{p:me} αγοράζει {c:b}`}}]}]}]}," &
            "{`op`:`move`,`from`:`hand`,`to`:`discard`,`pick`:`all`},{`op`:`move`,`from`:`play`,`to`:`discard`,`pick`:`all`}," &
            "{`op`:`set`,`pvar`:`coins`,`value`:0},{`op`:`call`,`proc`:`draw`,`args`:{`n`:%hs%}},{`op`:`call`,`proc`:`score`}]",
            "ab", actionBot, "bb", buyBot, "hs", CDbl(hs))
        Dim ec = Str(p, "endCard")
        Dim endExpr = "count(filter(piles, z => count(z) == 0)) >= " & Int(p, "emptyPiles", 3, 2, 4) & If(ec <> "", " || count('pile_" & ec & "') == 0", "") & " || turnNo >= " & (Int(p, "maxTurns", 120, 20, 200) * 1)
        g("end") = Json.NewObj("when", endExpr, "winners", "best(players(), p => sum(" & allMine & ", c => c.points))")
        g("bot") = Json.NewObj("eval", "(me.vp + sum(concat(zone('deck', me), zone('hand', me), zone('discard', me), zone('play', me)), c => c.coins) * 0.3) / 40", "maxOps", 4000.0)
        g("rulesText") = Tx(
            "Everyone starts with the same small deck and draws " & hs & " cards. On your turn play action cards (one action, more if cards give extra actions), then all your money cards are counted and you can buy " &
            "one card from the supply (more with extra buys). Bought cards go to your discard pile; when your deck runs out the discard pile is shuffled into a new deck. " &
            "The game ends when " & If(ec <> "", "the " & Str(cardsP.First(Function(c) Str(c, "id") = ec), "nameEn") & " pile or ", "") & Int(p, "emptyPiles", 3, 2, 4) & " supply piles are empty. Most victory points in your whole deck wins.",
            "Όλοι ξεκινούν με την ίδια μικρή τράπουλα και τραβούν " & hs & " κάρτες. Στη σειρά σου παίξε κάρτες ενέργειας (μία ενέργεια, περισσότερες αν οι κάρτες δίνουν), μετά μετρούν τα χρήματά σου και αγοράζεις " &
            "μία κάρτα από τις στοίβες (περισσότερες με επιπλέον αγορές). Οι κάρτες που αγοράζεις πάνε στις πεταμένες· όταν τελειώσει η τράπουλά σου, οι πεταμένες ανακατεύονται σε νέα τράπουλα. " &
            "Το παιχνίδι τελειώνει όταν αδειάσει " & If(ec <> "", "η στοίβα " & Str(cardsP.First(Function(c) Str(c, "id") = ec), "nameEl") & " ή ", "") & Int(p, "emptyPiles", 3, 2, 4) & " στοίβες. Νικά όποιος έχει τους περισσότερους πόντους νίκης σε όλη του την τράπουλα.")
        Return g
    End Function

    ' =====================================================================================
    ' AREA CONTROL
    ' =====================================================================================
    Private Const AreaDescribe As String =
"Area control on a map (Risk-like). The map is a set of named territories joined by borders. Every territory belongs to one player and holds a number of armies. " &
"On a turn a player receives new armies and places them on their territories, then may attack neighbouring enemy territories with dice battles, conquering them when the defenders are gone." & vbLf &
"Parameters:" & vbLf &
"- minPlayers, maxPlayers (2-6)." & vbLf &
"- spaces: list of territories {id (short), nameEn, nameEl, x, y (position on the map picture, 0-1), links (ids of neighbouring territories), region (region id)} — 8 to 42 territories." & vbLf &
"- regions: list {id, nameEn, nameEl, bonus (extra armies per turn for owning the whole region)}." & vbLf &
"- image: map picture file or ''." & vbLf &
"- startArmies: extra armies each player places at the start (0-30)." & vbLf &
"- reinforceMin: minimum new armies per turn (1-10); reinforcePer: +1 army for every this many territories owned (2-6)." & vbLf &
"- attackDice (1-3) / defendDice (1-3): most dice used by attacker / defender; defenderWinsTies: true like Risk." & vbLf &
"- maxAttacks: attacks allowed per turn (1-30)." & vbLf &
"- goal: 'eliminate' (last player standing), 'control' (own controlCount territories), 'regions' (own regionCount whole regions)." & vbLf &
"- controlCount, regionCount, maxTurns (safety limit; then the player with most territories wins)."

    Private Const AreaSchema As String = "{`type`:`object`,`properties`:{`minPlayers`:{`type`:`integer`},`maxPlayers`:{`type`:`integer`}," &
        "`spaces`:{`type`:`array`,`items`:{`type`:`object`,`properties`:{`id`:{`type`:`string`},`nameEn`:{`type`:`string`},`nameEl`:{`type`:`string`},`x`:{`type`:`number`},`y`:{`type`:`number`}," &
        "`links`:{`type`:`array`,`items`:{`type`:`string`}},`region`:{`type`:`string`}},`required`:[`id`,`nameEn`,`links`]}}," &
        "`regions`:{`type`:`array`,`items`:{`type`:`object`,`properties`:{`id`:{`type`:`string`},`nameEn`:{`type`:`string`},`nameEl`:{`type`:`string`},`bonus`:{`type`:`integer`}},`required`:[`id`,`bonus`]}}," &
        "`image`:{`type`:`string`},`startArmies`:{`type`:`integer`},`reinforceMin`:{`type`:`integer`},`reinforcePer`:{`type`:`integer`},`attackDice`:{`type`:`integer`},`defendDice`:{`type`:`integer`}," &
        "`defenderWinsTies`:{`type`:`boolean`},`maxAttacks`:{`type`:`integer`},`goal`:{`type`:`string`,`enum`:[`eliminate`,`control`,`regions`]},`controlCount`:{`type`:`integer`},`regionCount`:{`type`:`integer`},`maxTurns`:{`type`:`integer`}}," &
        "`required`:[`minPlayers`,`maxPlayers`,`spaces`,`goal`]}"

    Private Const AreaExample As String = "{`minPlayers`:2,`maxPlayers`:4,`music`:`war`,`image`:``," &
        "`regions`:[{`id`:`north`,`nameEn`:`The North`,`nameEl`:`Ο Βορράς`,`bonus`:3},{`id`:`west`,`nameEn`:`The West`,`nameEl`:`Η Δύση`,`bonus`:2},{`id`:`east`,`nameEn`:`The East`,`nameEl`:`Η Ανατολή`,`bonus`:2},{`id`:`south`,`nameEn`:`The South`,`nameEl`:`Ο Νότος`,`bonus`:3}]," &
        "`spaces`:[" &
        "{`id`:`frost`,`nameEn`:`Frostpeak`,`nameEl`:`Παγοκορφή`,`x`:0.2,`y`:0.1,`links`:[`wolf`,`pine`],`region`:`north`}," &
        "{`id`:`wolf`,`nameEn`:`Wolfden`,`nameEl`:`Λυκοφωλιά`,`x`:0.45,`y`:0.08,`links`:[`frost`,`pine`,`ice`],`region`:`north`}," &
        "{`id`:`ice`,`nameEn`:`Icefjord`,`nameEl`:`Παγόφιορδ`,`x`:0.75,`y`:0.1,`links`:[`wolf`,`pine`,`amber`],`region`:`north`}," &
        "{`id`:`pine`,`nameEn`:`Pinewood`,`nameEl`:`Πευκόδασος`,`x`:0.45,`y`:0.28,`links`:[`frost`,`wolf`,`ice`,`oak`,`stone`],`region`:`north`}," &
        "{`id`:`oak`,`nameEn`:`Oakvale`,`nameEl`:`Βελανιδιά`,`x`:0.12,`y`:0.4,`links`:[`pine`,`marsh`,`stone`],`region`:`west`}," &
        "{`id`:`marsh`,`nameEn`:`Greymarsh`,`nameEl`:`Γκρίζο Έλος`,`x`:0.1,`y`:0.65,`links`:[`oak`,`stone`,`dune`],`region`:`west`}," &
        "{`id`:`stone`,`nameEn`:`Stonebridge`,`nameEl`:`Πετρογέφυρα`,`x`:0.35,`y`:0.5,`links`:[`pine`,`oak`,`marsh`,`river`,`dune`],`region`:`west`}," &
        "{`id`:`amber`,`nameEn`:`Amberhold`,`nameEl`:`Κεχριμπάρι`,`x`:0.85,`y`:0.35,`links`:[`ice`,`river`,`spice`],`region`:`east`}," &
        "{`id`:`river`,`nameEn`:`Riverford`,`nameEl`:`Ποταμοπέρασμα`,`x`:0.62,`y`:0.48,`links`:[`stone`,`amber`,`spice`,`sun`],`region`:`east`}," &
        "{`id`:`spice`,`nameEn`:`Spicegate`,`nameEl`:`Πύλη Μπαχαρικών`,`x`:0.88,`y`:0.62,`links`:[`amber`,`river`,`sun`],`region`:`east`}," &
        "{`id`:`dune`,`nameEn`:`Dunehaven`,`nameEl`:`Αμμόλοφοι`,`x`:0.3,`y`:0.82,`links`:[`marsh`,`stone`,`sun`,`coral`],`region`:`south`}," &
        "{`id`:`sun`,`nameEn`:`Sunspire`,`nameEl`:`Ηλιόπυργος`,`x`:0.62,`y`:0.75,`links`:[`river`,`spice`,`dune`,`coral`],`region`:`south`}," &
        "{`id`:`coral`,`nameEn`:`Coral Bay`,`nameEl`:`Κοραλλένιος Κόλπος`,`x`:0.5,`y`:0.93,`links`:[`dune`,`sun`],`region`:`south`}]," &
        "`startArmies`:6,`reinforceMin`:3,`reinforcePer`:3,`attackDice`:3,`defendDice`:2,`defenderWinsTies`:true,`maxAttacks`:12,`goal`:`eliminate`,`controlCount`:10,`regionCount`:2,`maxTurns`:150}"

    Private Shared Sub AreaProblems(p As Dictionary(Of String, Object), r As List(Of String))
        Dim sp = Objs(p, "spaces")
        If sp.Count < 8 Then r.Add("Give at least 8 territories in 'spaces'.")
        If sp.Count > 42 Then r.Add("At most 42 territories.")
        Dim ids = sp.Select(Function(s) Slug(Str(s, "id", Str(s, "nameEn")), "")).ToList()
        For Each s In sp
            For Each l In Strs(s, "links")
                If Not ids.Contains(Slug(l, "")) Then r.Add("Territory '" & Str(s, "id") & "' links to unknown territory '" & l & "'.")
            Next
            If Strs(s, "links").Count = 0 Then r.Add("Territory '" & Str(s, "id") & "' has no links.")
        Next
        If Not {"eliminate", "control", "regions"}.Contains(Str(p, "goal", "eliminate")) Then r.Add("goal must be eliminate, control or regions.")
    End Sub

    Private Shared Function AreaNormalize(p As Dictionary(Of String, Object)) As Dictionary(Of String, Object)
        Dim o As New Dictionary(Of String, Object)
        Dim ex = JO(AreaExample)
        Dim pl = Players(p, 2, 6, 2, 4)
        o("music") = OneOf(p, "music", {"calm", "medieval", "war", "pirate", "mystery", "jazz", "tango", "epic"}, "war")
        o("image") = Str(p, "image")
        ' regions
        Dim regs As New List(Of Object)
        Dim rused As New HashSet(Of String)
        For Each r In Objs(p, "regions").Take(10)
            Dim id = Uniq(rused, Slug(Str(r, "id", Str(r, "nameEn")), "r" & regs.Count))
            regs.Add(Json.NewObj("id", id, "nameEn", Str(r, "nameEn", id), "nameEl", Str(r, "nameEl", Str(r, "nameEn", id)), "bonus", CDbl(Int(r, "bonus", 2, 0, 10))))
        Next
        ' spaces
        Dim sp As New List(Of Dictionary(Of String, Object))
        Dim used As New HashSet(Of String)
        Dim rawToId As New Dictionary(Of String, String)
        For Each s In Objs(p, "spaces").Take(42)
            Dim raw = Slug(Str(s, "id", Str(s, "nameEn")), "s" & sp.Count)
            Dim id = Uniq(used, raw)
            If Not rawToId.ContainsKey(raw) Then rawToId(raw) = id
            sp.Add(Json.NewObj("id", id, "nameEn", Str(s, "nameEn", id), "nameEl", Str(s, "nameEl", Str(s, "nameEn", id)), "x", Json.GetV(s, "x"), "y", Json.GetV(s, "y"),
                               "links", Strs(s, "links").Select(Function(l) CObj(Slug(l, ""))).ToList(), "region", Slug(Str(s, "region"), "")))
        Next
        If sp.Count < 8 Then
            sp = Objs(ex, "spaces") : regs = Json.Arr(ex("regions"))
            o("image") = ""
        End If
        Dim ids = sp.Select(Function(s) Str(s, "id")).ToList()
        ' links: only known, both ways, no self links
        Dim links As New Dictionary(Of String, HashSet(Of String))
        For Each id In ids : links(id) = New HashSet(Of String) : Next
        For Each s In sp
            For Each l In Strs(s, "links")
                Dim t = If(rawToId.ContainsKey(l), rawToId(l), l)
                If t <> Str(s, "id") AndAlso links.ContainsKey(t) Then links(Str(s, "id")).Add(t) : links(t).Add(Str(s, "id"))
            Next
        Next
        ' positions: missing ones go round a circle
        Dim k = 0
        For Each s In sp
            Dim x = AsNum(Json.GetV(s, "x"), Double.NaN), y = AsNum(Json.GetV(s, "y"), Double.NaN)
            If Double.IsNaN(x) OrElse Double.IsNaN(y) OrElse x < 0 OrElse x > 1 OrElse y < 0 OrElse y > 1 Then
                Dim a = 2 * Math.PI * k / sp.Count
                x = 0.5 + 0.42 * Math.Cos(a) : y = 0.5 + 0.42 * Math.Sin(a)
            End If
            s("x") = Math.Round(Math.Max(0.04, Math.Min(0.96, x)), 3) : s("y") = Math.Round(Math.Max(0.04, Math.Min(0.96, y)), 3)
            k += 1
        Next
        ' connect everything: join every separate group to its nearest space in the main group
        While True
            Dim seen As New HashSet(Of String) From {ids(0)}
            Dim q As New Queue(Of String) : q.Enqueue(ids(0))
            While q.Count > 0
                Dim c = q.Dequeue()
                For Each n In links(c)
                    If seen.Add(n) Then q.Enqueue(n)
                Next
            End While
            If seen.Count = ids.Count Then Exit While
            Dim bestA = "", bestB = "", bd = Double.MaxValue
            For Each a In sp.Where(Function(s) seen.Contains(Str(s, "id")))
                For Each b In sp.Where(Function(s) Not seen.Contains(Str(s, "id")))
                    Dim d = (Json.Num(a, "x") - Json.Num(b, "x")) ^ 2 + (Json.Num(a, "y") - Json.Num(b, "y")) ^ 2
                    If d < bd Then bd = d : bestA = Str(a, "id") : bestB = Str(b, "id")
                Next
            Next
            links(bestA).Add(bestB) : links(bestB).Add(bestA)
        End While
        Dim regIds = regs.Select(Function(r) Json.Str(Json.Obj(r), "id")).ToList()
        For Each s In sp
            s("links") = links(Str(s, "id")).OrderBy(Function(x) x).Cast(Of Object).ToList()
            If Not regIds.Contains(Str(s, "region")) Then s("region") = ""
        Next
        ' regions without spaces are dropped
        regs = regs.Where(Function(r) sp.Any(Function(s) Str(s, "region") = Json.Str(Json.Obj(r), "id"))).ToList()
        o("spaces") = sp.Cast(Of Object).ToList()
        o("regions") = regs
        Dim mx = Math.Min(pl.Item2, Math.Max(2, sp.Count \ 3))
        o("minPlayers") = CDbl(Math.Min(pl.Item1, mx)) : o("maxPlayers") = CDbl(mx)
        o("startArmies") = CDbl(Int(p, "startArmies", 6, 0, 30))
        o("reinforceMin") = CDbl(Int(p, "reinforceMin", 3, 1, 10))
        o("reinforcePer") = CDbl(Int(p, "reinforcePer", 3, 2, 6))
        o("attackDice") = CDbl(Int(p, "attackDice", 3, 1, 3))
        o("defendDice") = CDbl(Int(p, "defendDice", 2, 1, 3))
        o("defenderWinsTies") = Bool(p, "defenderWinsTies", True)
        o("maxAttacks") = CDbl(Int(p, "maxAttacks", 12, 1, 30))
        Dim goal = OneOf(p, "goal", {"eliminate", "control", "regions"}, "eliminate")
        If goal = "regions" AndAlso regs.Count < 2 Then goal = "control"
        o("goal") = goal
        o("controlCount") = CDbl(Int(p, "controlCount", CInt(Math.Ceiling(sp.Count * 0.6)), 2, sp.Count))
        o("regionCount") = CDbl(Int(p, "regionCount", Math.Max(1, regs.Count \ 2), 1, Math.Max(1, regs.Count)))
        o("maxTurns") = CDbl(Int(p, "maxTurns", 150, 30, 500))
        Return o
    End Function

    Private Shared Function AreaGenerate(p As Dictionary(Of String, Object)) As Dictionary(Of String, Object)
        Dim sp = Objs(p, "spaces"), regs = Objs(p, "regions")
        Dim g As New Dictionary(Of String, Object)
        g("players") = Json.NewObj("min", p("minPlayers"), "max", p("maxPlayers"))
        g("theme") = Json.NewObj("music", Str(p, "music", "war"), "bg", "#24301f", "accent", "#e0c068", "cardRatio", 1.4)
        Dim spaces As New List(Of Object)
        For Each s In sp
            spaces.Add(Json.NewObj("id", Str(s, "id"), "name", NameOf2(s, Str(s, "id")), "x", s("x"), "y", s("y"), "links", s("links"),
                                   "tags", Json.NewObj("region", Str(s, "region"), "owner", -1.0, "units", 0.0, "label", "0", "nm", Str(s, "nameEn"))))
        Next
        Dim board = Json.NewObj("type", "graph", "spaces", spaces, "aspect", 0.75)
        If Str(p, "image") <> "" Then board("image") = Str(p, "image")
        g("board") = board
        g("zones") = JL("[{`id`:`none`,`scope`:`shared`,`show`:`count`,`hidden`:true}]")
        g("cards") = New List(Of Object)
        Dim regList = regs.Select(Function(r) CObj(Json.NewObj("id", Str(r, "id"), "bonus", r("bonus"), "name", Str(r, "nameEn")))).ToList()
        g("vars") = Json.NewObj("pcol", Json.NewObj("start", NewList("#f2a65a", "#6fc2e8", "#9ad36a", "#e87a9b", "#c7a0f0", "#f3d35b"), "hidden", True),
                                "regs", Json.NewObj("start", regList, "hidden", True))
        g("playerVars") = JO("{`lands`:{`start`:0,`label`:{`en`:`Territories`,`el`:`Εδάφη`},`icon`:`🏳`},`armies`:{`start`:0,`label`:{`en`:`Armies`,`el`:`Στρατοί`},`icon`:`⚔`}}")
        Dim ad = Int(p, "attackDice", 3, 1, 3), dd = Int(p, "defendDice", 2, 1, 3), ties = Bool(p, "defenderWinsTies", True)
        g("procs") = JO("{" &
            "`paint`:[{`op`:`set`,`space`:`s`,`prop`:`color`,`value`:`s.owner >= 0 ? pcol[s.owner % len(pcol)] : '#777'`},{`op`:`set`,`space`:`s`,`prop`:`label`,`value`:`str(s.units)`}]," &
            "`stats`:[{`op`:`forEach`,`list`:`players()`,`as`:`p`,`do`:[{`op`:`set`,`pvar`:`lands`,`of`:`p`,`value`:`count(spaces(), s => s.owner == p)`}," &
            "   {`op`:`set`,`pvar`:`armies`,`of`:`p`,`value`:`sum(filter(spaces(), s => s.owner == p), s => s.units)`}]}]" &
            "}")
        g("setup") = JL("[{`op`:`let`,`name`:`order`,`value`:`sort(spaces(), s => rand(100000))`}," &
            "{`op`:`forEach`,`list`:`order`,`as`:`s`,`do`:[{`op`:`set`,`space`:`s`,`prop`:`owner`,`value`:`indexOf(order, s) % playerCount`},{`op`:`set`,`space`:`s`,`prop`:`units`,`value`:1}]}," &
            "{`op`:`repeat`,`times`:%sa%,`do`:[{`op`:`forEach`,`list`:`players()`,`as`:`p`,`do`:[{`op`:`let`,`name`:`mine`,`value`:`filter(spaces(), s => s.owner == p)`}," &
            "   {`op`:`if`,`cond`:`len(mine) > 0`,`then`:[{`op`:`add`,`space`:`mine[rand(len(mine))]`,`prop`:`units`,`value`:1}]}]}]}," &
            "{`op`:`forEach`,`list`:`spaces()`,`as`:`s`,`do`:[{`op`:`call`,`proc`:`paint`,`args`:{`s`:`s`}}]},{`op`:`call`,`proc`:`stats`}]", "sa", CDbl(Int(p, "startArmies", 6, 0, 30)))
        Dim bonusExpr = "sum(regs, r => all(filter(spaces(), s => s.region == r.id), s => s.owner == me) ? r.bonus : 0)"
        Dim cmp = If(ties, "a[i] <= b[i]", "a[i] < b[i]")
        g("turn") = JL("[" &
            "{`op`:`let`,`name`:`mine`,`value`:`filter(spaces(), s => s.owner == me)`}," &
            "{`op`:`if`,`cond`:`len(mine) == 0`,`then`:[{`op`:`eliminate`,`player`:`me`},{`op`:`endTurn`}]}," &
            "{`op`:`let`,`name`:`n`,`value`:%rx%}," &
            "{`op`:`log`,`text`:{`en`:`{p:me} gets {n} new armies`,`el`:`{p:me} παίρνει {n} νέους στρατούς`}}," &
            "{`op`:`repeat`,`times`:`n`,`as`:`k`,`do`:[" &
            "  {`op`:`choose`,`kind`:`space`,`list`:`filter(spaces(), s => s.owner == me)`,`as`:`s`,`prompt`:{`en`:`Place an army ({n - k} left)`,`el`:`Τοποθέτησε στρατό (μένουν {n - k})`}," &
            "    `bot`:`count(neighbors(it), x => x.owner != me) * 2 + (count(neighbors(it), x => x.owner != me && x.units < it.units + 2) > 0 ? 3 : 0) - it.units * 0.15`}," &
            "  {`op`:`add`,`space`:`s`,`prop`:`units`,`value`:1},{`op`:`call`,`proc`:`paint`,`args`:{`s`:`s`}}]}," &
            "{`op`:`let`,`name`:`go`,`value`:true},{`op`:`let`,`name`:`att`,`value`:0}," &
            "{`op`:`repeat`,`while`:`go`,`do`:[" &
            "  {`op`:`let`,`name`:`froms`,`value`:`filter(spaces(), s => s.owner == me && s.units >= 2 && any(neighbors(s), x => x.owner != me))`}," &
            "  {`op`:`if`,`cond`:`len(froms) == 0 || att >= %ma% || turnNo <= playerCount`,`then`:[{`op`:`set`,`local`:`go`,`value`:false}],`else`:[" &
            "    {`op`:`choose`,`kind`:`space`,`list`:`froms`,`as`:`a0`,`optional`:true,`passLabel`:{`en`:`Stop attacking`,`el`:`Τέλος επιθέσεων`}," &
            "      `prompt`:{`en`:`Attack from which territory?`,`el`:`Από ποιο έδαφος επιτίθεσαι;`},`bot`:`it.units - (min(map(filter(neighbors(it), x => x.owner != me), x => x.units)) ?? 99)`,`botPass`:`1.5`}," &
            "    {`op`:`if`,`cond`:`a0 == null`,`then`:[{`op`:`set`,`local`:`go`,`value`:false}],`else`:[" &
            "      {`op`:`choose`,`kind`:`space`,`list`:`filter(neighbors(a0), x => x.owner != me)`,`as`:`d0`,`prompt`:{`en`:`Attack which territory?`,`el`:`Ποιο έδαφος χτυπάς;`},`bot`:`-it.units`}," &
            "      {`op`:`let`,`name`:`na`,`value`:`min(%ad%, a0.units - 1)`},{`op`:`let`,`name`:`nd`,`value`:`min(%dd%, d0.units)`}," &
            "      {`op`:`roll`,`dice`:`na`,`as`:`ar`},{`op`:`roll`,`dice`:`nd`,`as`:`dr`},{`op`:`sound`,`name`:`dice`}," &
            "      {`op`:`let`,`name`:`a`,`value`:`reverse(sort(ar, x => x))`},{`op`:`let`,`name`:`b`,`value`:`reverse(sort(dr, x => x))`}," &
            "      {`op`:`let`,`name`:`pairs`,`value`:`min(len(a), len(b))`},{`op`:`let`,`name`:`al`,`value`:`count(range(0, pairs - 1), i => %%cmp%%)`}," &
            "      {`op`:`let`,`name`:`dl`,`value`:`pairs - al`},{`op`:`let`,`name`:`prev`,`value`:`d0.owner`}," &
            "      {`op`:`add`,`space`:`a0`,`prop`:`units`,`value`:`-al`},{`op`:`add`,`space`:`d0`,`prop`:`units`,`value`:`-dl`},{`op`:`add`,`local`:`att`,`value`:1}," &
            "      {`op`:`log`,`text`:{`en`:`{p:me} attacks {d0.nm}: rolls {a} against {b} — loses {al}, kills {dl}`,`el`:`{p:me} επιτίθεται στο {d0.nm}: {a} κατά {b} — χάνει {al}, σκοτώνει {dl}`}}," &
            "      {`op`:`if`,`cond`:`d0.units <= 0`,`then`:[" &
            "        {`op`:`let`,`name`:`mv`,`value`:`max(1, min(a0.units - 1, na - al))`}," &
            "        {`op`:`set`,`space`:`d0`,`prop`:`owner`,`value`:`me`},{`op`:`set`,`space`:`d0`,`prop`:`units`,`value`:`mv`},{`op`:`add`,`space`:`a0`,`prop`:`units`,`value`:`-mv`}," &
            "        {`op`:`log`,`text`:{`en`:`{p:me} conquers {d0.nm}!`,`el`:`{p:me} κατακτά {d0.nm}!`}},{`op`:`sound`,`name`:`good`}," &
            "        {`op`:`if`,`cond`:`prev >= 0 && count(spaces(), s => s.owner == prev) == 0`,`then`:[{`op`:`eliminate`,`player`:`prev`},{`op`:`log`,`text`:{`en`:`{p:prev} is out!`,`el`:`{p:prev} αποκλείστηκε!`}},{`op`:`sound`,`name`:`out`}]}]}," &
            "      {`op`:`call`,`proc`:`paint`,`args`:{`s`:`a0`}},{`op`:`call`,`proc`:`paint`,`args`:{`s`:`d0`}},{`op`:`call`,`proc`:`stats`}]}]}]}," &
            "{`op`:`call`,`proc`:`stats`}]",
            "rx", "max(" & Int(p, "reinforceMin", 3, 1, 10) & ", floor(len(mine) / " & Int(p, "reinforcePer", 3, 2, 6) & ")) + " & bonusExpr,
            "ma", CDbl(Int(p, "maxAttacks", 12, 1, 30)), "ad", CDbl(ad), "dd", CDbl(dd), "cmp", cmp)
        Dim goal = Str(p, "goal", "eliminate"), maxT = Int(p, "maxTurns", 150, 30, 500)
        Dim lands = "count(spaces(), s => s.owner == p)"
        Dim winBy As String
        Select Case goal
            Case "control" : winBy = "any(players(), p => " & lands & " >= " & Int(p, "controlCount", 10, 2, 42) & ")"
            Case "regions" : winBy = "any(players(), p => count(regs, r => all(filter(spaces(), s => s.region == r.id), s => s.owner == p)) >= " & Int(p, "regionCount", 2, 1, 10) & ")"
            Case Else : winBy = "false"
        End Select
        g("end") = Json.NewObj("when", "len(active()) <= 1 || " & winBy & " || turnNo >= " & maxT,
                               "winners", "best(active(), p => " & lands & " * 100 + sum(filter(spaces(), s => s.owner == p), s => s.units))")
        g("bot") = Json.NewObj("eval", "(count(spaces(), s => s.owner == me) + sum(filter(spaces(), s => s.owner == me), s => s.units) * 0.1) / " & (sp.Count * 2), "maxOps", 4000.0)
        Dim goalEn = If(goal = "control", "Own " & Int(p, "controlCount", 10, 2, 42) & " territories to win", If(goal = "regions", "Own " & Int(p, "regionCount", 2, 1, 10) & " whole regions to win", "Be the last player standing"))
        Dim goalEl = If(goal = "control", "Κατέκτησε " & Int(p, "controlCount", 10, 2, 42) & " εδάφη για να νικήσεις", If(goal = "regions", "Κατέκτησε " & Int(p, "regionCount", 2, 1, 10) & " ολόκληρες περιοχές για να νικήσεις", "Μείνε τελευταίος στο παιχνίδι"))
        g("rulesText") = Tx(
            "The territories are shared out at random. On your turn you get new armies (at least " & Int(p, "reinforceMin", 3, 1, 10) & ", +1 for every " & Int(p, "reinforcePer", 3, 2, 6) & " territories, plus bonuses for whole regions) and place them one by one. " &
            "Then attack neighbouring enemy territories: you roll up to " & ad & " dice (one fewer than your armies), the defender up to " & dd & "; the highest dice are compared in pairs" & If(ties, " and ties go to the defender", "") & ". " &
            "Empty a territory to conquer it (nobody attacks in the first round). " & goalEn & ".",
            "Τα εδάφη μοιράζονται τυχαία. Στη σειρά σου παίρνεις νέους στρατούς (τουλάχιστον " & Int(p, "reinforceMin", 3, 1, 10) & ", +1 για κάθε " & Int(p, "reinforcePer", 3, 2, 6) & " εδάφη, και μπόνους για ολόκληρες περιοχές) και τους τοποθετείς έναν έναν. " &
            "Μετά επιτίθεσαι σε γειτονικά εχθρικά εδάφη: ρίχνεις έως " & ad & " ζάρια (ένα λιγότερο από τους στρατούς σου), ο αμυνόμενος έως " & dd & "· τα μεγαλύτερα ζάρια συγκρίνονται ανά ζεύγη" & If(ties, " και οι ισοπαλίες πάνε στον αμυνόμενο", "") & ". " &
            "Άδειασε ένα έδαφος για να το κατακτήσεις (στον πρώτο γύρο δεν επιτίθεται κανείς). " & goalEl & ".")
        Return g
    End Function
End Class
