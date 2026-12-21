Option Strict On
Option Infer On
Imports System.Globalization
Imports System.Text
Imports System.Text.RegularExpressions

' The four game types added in 1.4: auction, worker placement, cooperative against the game, bluffing with hidden roles.
Partial Public NotInheritable Class Blueprints

    ' =====================================================================================
    ' AUCTION
    ' =====================================================================================
    Private Const AuctionDescribe As String =
"Auction game (For Sale, High Society, Modern Art-like). Everyone starts with the same money. On each turn the top item of the deck is auctioned; " &
"the winner pays their bid to the bank and keeps the item. When the deck is empty, the player whose items are worth the most wins (money left breaks ties)." & vbLf &
"Parameters:" & vbLf &
"- minPlayers, maxPlayers (2-6)." & vbLf &
"- money: start money of every player (5-200)." & vbLf &
"- hiddenMoney: true = players keep their money secret (High Society), false = everyone sees it." & vbLf &
"- mode: 'open' (players raise the bid in turn or drop out until one is left), 'onceAround' (every player bids once, higher than the last bid, or passes; the highest wins), " &
"'sealed' (everyone writes a secret bid at the same time; the highest wins)." & vbLf &
"- noBid: what happens when nobody bids: 'auctioneer' (the player whose turn it is gets it free) or 'discard' (it is thrown away)." & vbLf &
"- poorestOut: true = the player with the least money at the end cannot win (High Society)." & vbLf &
"- items: list of item types {nameEn, nameEl, image (picture file or ''), color, value (points it is worth, 0-50), count (copies, 1-20)}." & vbLf &
"- maxItems: how many items are auctioned in a game (5-60; the deck is cut to this size)."

    Private Const AuctionSchema As String = "{`type`:`object`,`properties`:{`minPlayers`:{`type`:`integer`},`maxPlayers`:{`type`:`integer`},`money`:{`type`:`integer`}," &
        "`hiddenMoney`:{`type`:`boolean`},`mode`:{`type`:`string`,`enum`:[`open`,`onceAround`,`sealed`]},`noBid`:{`type`:`string`,`enum`:[`auctioneer`,`discard`]},`poorestOut`:{`type`:`boolean`}," &
        "`items`:{`type`:`array`,`maxItems`:30,`items`:{`type`:`object`,`properties`:{`nameEn`:{`type`:`string`},`nameEl`:{`type`:`string`},`image`:{`type`:`string`},`color`:{`type`:`string`},`value`:{`type`:`integer`},`count`:{`type`:`integer`}},`required`:[`nameEn`,`value`,`count`]}}," &
        "`maxItems`:{`type`:`integer`}},`required`:[`minPlayers`,`maxPlayers`,`money`,`mode`,`items`]}"

    Private Const AuctionExample As String = "{`minPlayers`:3,`maxPlayers`:6,`money`:40,`hiddenMoney`:false,`mode`:`open`,`noBid`:`auctioneer`,`poorestOut`:false,`music`:`jazz`,`items`:[" &
        "{`nameEn`:`Cardboard Box`,`nameEl`:`Χαρτόκουτο`,`image`:``,`color`:`#a0825a`,`value`:1,`count`:3}," &
        "{`nameEn`:`Tent`,`nameEl`:`Σκηνή`,`image`:``,`color`:`#6b8e4e`,`value`:3,`count`:3}," &
        "{`nameEn`:`Cabin`,`nameEl`:`Καλύβα`,`image`:``,`color`:`#8b5a2b`,`value`:5,`count`:3}," &
        "{`nameEn`:`Apartment`,`nameEl`:`Διαμέρισμα`,`image`:``,`color`:`#5a7fa8`,`value`:8,`count`:3}," &
        "{`nameEn`:`House`,`nameEl`:`Σπίτι`,`image`:``,`color`:`#b5654a`,`value`:11,`count`:2}," &
        "{`nameEn`:`Villa`,`nameEl`:`Βίλα`,`image`:``,`color`:`#c9a227`,`value`:15,`count`:2}," &
        "{`nameEn`:`Castle`,`nameEl`:`Κάστρο`,`image`:``,`color`:`#7d4fa8`,`value`:20,`count`:1}," &
        "{`nameEn`:`Space Station`,`nameEl`:`Διαστημικός σταθμός`,`image`:``,`color`:`#3a6d8c`,`value`:25,`count`:1}],`maxItems`:18}"

    Private Shared Sub AuctionProblems(p As Dictionary(Of String, Object), r As List(Of String))
        Dim items = Objs(p, "items")
        If items.Count = 0 Then r.Add("Give at least one item type in 'items'.")
        If items.Sum(Function(i) Int(i, "count", 1, 0, 100)) < 4 Then r.Add("There must be at least 4 items to auction.")
        If Int(p, "money", 0, 0, 100000) < 5 Then r.Add("money must be at least 5.")
        If Not {"open", "onceAround", "sealed"}.Contains(Str(p, "mode", "open")) Then r.Add("mode must be open, onceAround or sealed.")
    End Sub

    Private Shared Function AuctionNormalize(p As Dictionary(Of String, Object)) As Dictionary(Of String, Object)
        Dim o As New Dictionary(Of String, Object)
        Dim pl = Players(p, 2, 6, 3, 6)
        o("minPlayers") = CDbl(pl.Item1) : o("maxPlayers") = CDbl(pl.Item2)
        o("money") = CDbl(Int(p, "money", 40, 5, 200))
        o("hiddenMoney") = Bool(p, "hiddenMoney", False)
        o("mode") = OneOf(p, "mode", {"open", "onceAround", "sealed"}, "open")
        o("noBid") = OneOf(p, "noBid", {"auctioneer", "discard"}, "auctioneer")
        o("poorestOut") = Bool(p, "poorestOut", False)
        o("music") = OneOf(p, "music", {"calm", "medieval", "war", "pirate", "mystery", "jazz", "tango", "epic"}, "jazz")
        Dim items As New List(Of Object)
        Dim cols = {"#a0825a", "#6b8e4e", "#8b5a2b", "#5a7fa8", "#b5654a", "#c9a227", "#7d4fa8", "#3a6d8c"}
        Dim k = 0
        For Each it In Objs(p, "items").Take(30)
            items.Add(Json.NewObj("nameEn", Str(it, "nameEn", Str(it, "name", "Item " & (k + 1))), "nameEl", Str(it, "nameEl", Str(it, "nameEn", "Αντικείμενο " & (k + 1))),
                                  "image", Str(it, "image"), "color", Str(it, "color", cols(k Mod cols.Length)),
                                  "value", CDbl(Int(it, "value", k + 1, 0, 50)), "count", CDbl(Int(it, "count", 1, 1, 20))))
            k += 1
        Next
        If items.Sum(Function(x) CDbl(Json.Obj(x)("count"))) < 4 Then items = Json.Arr(JO(AuctionExample)("items"))
        o("items") = items
        Dim total = CInt(items.Sum(Function(x) CDbl(Json.Obj(x)("count"))))
        o("maxItems") = CDbl(Math.Min(total, Int(p, "maxItems", Math.Min(total, 18), 5, 60)))
        Return o
    End Function

    Private Shared Function AuctionGenerate(p As Dictionary(Of String, Object)) As Dictionary(Of String, Object)
        Dim g As New Dictionary(Of String, Object)
        g("players") = Json.NewObj("min", p("minPlayers"), "max", p("maxPlayers"))
        g("theme") = Json.NewObj("music", Str(p, "music", "jazz"), "bg", "#2b2430", "accent", "#e8b84a", "cardRatio", 1.4)
        Dim used As New HashSet(Of String)
        Dim cards As New List(Of Object)
        Dim totalValue = 0.0, totalCount = 0
        For Each it In Objs(p, "items")
            Dim id = Uniq(used, Slug(Str(it, "nameEn"), "item"))
            Dim v = Int(it, "value", 1, 0, 50)
            Dim cd = Json.NewObj("id", id, "name", NameOf2(it, "Item"), "count", it("count"), "color", Str(it, "color", "#888"),
                                 "props", Json.NewObj("value", CDbl(v)), "text", Tx("Worth " & v & " point" & If(v = 1, "", "s") & ".", "Αξίζει " & v & If(v = 1, " πόντο.", " πόντους.")))
            If Str(it, "image") <> "" Then cd("image") = Str(it, "image")
            cards.Add(cd)
            totalValue += v * Int(it, "count", 1, 1, 20) : totalCount += Int(it, "count", 1, 1, 20)
        Next
        g("cards") = cards
        Dim maxItems = Int(p, "maxItems", 18, 5, 60)
        g("zones") = JL("[{`id`:`deck`,`scope`:`shared`,`show`:`count`,`layout`:`pile`,`label`:{`en`:`Items`,`el`:`Αντικείμενα`}}," &
                        "{`id`:`block`,`scope`:`shared`,`show`:`all`,`layout`:`always`,`label`:{`en`:`Up for auction`,`el`:`Σε δημοπρασία`}}," &
                        "{`id`:`won`,`scope`:`player`,`show`:`all`,`layout`:`row`,`label`:{`en`:`Bought`,`el`:`Αγορές`}}," &
                        "{`id`:`gone`,`scope`:`shared`,`show`:`count`,`hidden`:true}]")
        g("startZone") = "deck"
        Dim money = Int(p, "money", 40, 5, 200)
        Dim hidden = Bool(p, "hiddenMoney", False)
        g("playerVars") = JO("{`money`:{`start`:%m%,`label`:{`en`:`Money`,`el`:`Χρήματα`},`icon`:`🪙`,`hidden`:%h%},`score`:{`start`:0,`label`:{`en`:`Value`,`el`:`Αξία`},`icon`:`★`}}",
                             "m", CDbl(money), "h", hidden)
        ' fair = how much money one point of value is worth (bots use it to judge bids)
        g("vars") = JO("{`fair`:{`start`:1,`hidden`:true},`bid`:{`start`:0,`hidden`:true},`lead`:{`start`:-1,`hidden`:true}}")
        g("setup") = JL("[{`op`:`shuffle`,`zone`:`deck`},{`op`:`if`,`cond`:`count('deck') > %mi%`,`then`:[{`op`:`move`,`from`:`deck`,`to`:`gone`,`count`:`count('deck') - %mi%`}]}," &
                        "{`op`:`set`,`var`:`fair`,`value`:`max(0.2, %m% * playerCount / max(1, sum(zone('deck'), c => c.value)))`}]", "mi", CDbl(maxItems), "m", CDbl(money))
        Dim mode = Str(p, "mode", "open")
        Dim worth = "first(zone('block')).value * fair * 0.8"
        Dim auction As String
        Select Case mode
            Case "sealed"
                auction =
                "{`op`:`let`,`name`:`ins`,`value`:`filter(active(), q => q.money > 0)`}," &
                "{`op`:`choose`,`players`:`ins`,`kind`:`value`,`list`:`concat(range(0, min(me.money, 9)), filter([12, 15, 20, 25, 30, 40, 50, 60, 80, 100, 150, 200], x => x <= me.money && x > 9), me.money > 9 && !contains([12, 15, 20, 25, 30, 40, 50, 60, 80, 100, 150, 200], me.money) ? [me.money] : [])`,`as`:`bids`,`prompt`:{`en`:`Your secret bid for {c:first(zone('block'))}`,`el`:`Η κρυφή σου προσφορά για {c:first(zone('block'))}`}," &
                "  `bot`:`-abs(it - floor(%%w%% * 0.75))`}," &
                "{`op`:`let`,`name`:`bidders`,`value`:`filter(ins, q => (get(bids, str(q)) ?? 0) > 0)`}," &
                "{`op`:`if`,`cond`:`len(bidders) > 0`,`then`:[{`op`:`let`,`name`:`top`,`value`:`max(map(bidders, q => get(bids, str(q))))`}," &
                "  {`op`:`set`,`var`:`bid`,`value`:`top`},{`op`:`set`,`var`:`lead`,`value`:`first(filter(bidders, q => get(bids, str(q)) == top))`}]}"
            Case "onceAround"
                auction =
                "{`op`:`forEach`,`list`:`filter(map(range(1, playerCount), k => left(me, k)), q => !q.out)`,`as`:`cur`,`do`:[" &
                "  {`op`:`choose`,`player`:`cur`,`kind`:`value`,`list`:`concat(range(bid + 1, min(cur.money, bid + 8)), cur.money > bid + 8 ? [cur.money] : [])`,`optional`:true,`as`:`b`,`passLabel`:{`en`:`Pass`,`el`:`Πάσο`}," &
                "    `prompt`:{`en`:`Bid more than {bid} for {c:first(zone('block'))}, or pass`,`el`:`Πρόσφερε πάνω από {bid} για {c:first(zone('block'))}, ή πάσο`},`bot`:`%%w%% - it`,`botPass`:`0`}," &
                "  {`op`:`if`,`cond`:`b != null`,`then`:[{`op`:`set`,`var`:`bid`,`value`:`b`},{`op`:`set`,`var`:`lead`,`value`:`cur`},{`op`:`log`,`text`:{`en`:`{p:cur} bids {b}`,`el`:`{p:cur} προσφέρει {b}`}}]," &
                "    `else`:[{`op`:`log`,`text`:{`en`:`{p:cur} passes`,`el`:`{p:cur} πάσο`}}]}]}"
            Case Else ' open
                auction =
                "{`op`:`let`,`name`:`ins`,`value`:`filter(map(range(1, playerCount), k => left(me, k)), q => !q.out)`}," &
                "{`op`:`let`,`name`:`cur`,`value`:`first(ins)`},{`op`:`let`,`name`:`go`,`value`:true}," &
                "{`op`:`repeat`,`while`:`go`,`do`:[" &
                "  {`op`:`if`,`cond`:`len(ins) == 0 || (len(ins) == 1 && lead == ins[0])`,`then`:[{`op`:`set`,`local`:`go`,`value`:false}],`else`:[" &
                "    {`op`:`let`,`name`:`i`,`value`:`indexOf(ins, cur)`}," &
                "    {`op`:`if`,`cond`:`cur == lead`,`then`:[{`op`:`set`,`local`:`cur`,`value`:`ins[(i + 1) % len(ins)]`}],`else`:[" &
                "      {`op`:`choose`,`player`:`cur`,`kind`:`value`,`list`:`concat(range(bid + 1, min(cur.money, bid + 8)), cur.money > bid + 8 ? [cur.money] : [])`,`optional`:true,`as`:`b`,`passLabel`:{`en`:`Drop out`,`el`:`Αποσύρομαι`}," &
                "        `prompt`:{`en`:`Raise above {bid} for {c:first(zone('block'))}, or drop out`,`el`:`Ανέβασε πάνω από {bid} για {c:first(zone('block'))}, ή αποσύρσου`},`bot`:`%%w%% - it`,`botPass`:`0`}," &
                "      {`op`:`if`,`cond`:`b != null`,`then`:[{`op`:`set`,`var`:`bid`,`value`:`b`},{`op`:`set`,`var`:`lead`,`value`:`cur`},{`op`:`log`,`text`:{`en`:`{p:cur} bids {b}`,`el`:`{p:cur} προσφέρει {b}`}}," &
                "          {`op`:`set`,`local`:`cur`,`value`:`ins[(i + 1) % len(ins)]`}]," &
                "        `else`:[{`op`:`log`,`text`:{`en`:`{p:cur} drops out`,`el`:`{p:cur} αποσύρεται`}},{`op`:`set`,`local`:`ins`,`value`:`without(ins, [cur])`}," &
                "          {`op`:`if`,`cond`:`len(ins) > 0`,`then`:[{`op`:`set`,`local`:`cur`,`value`:`ins[i % len(ins)]`}]}]}]}]}]}"
        End Select
        Dim noBid = If(Str(p, "noBid", "auctioneer") = "auctioneer",
            "{`op`:`move`,`from`:`block`,`to`:`won`,`toOf`:`me`},{`op`:`add`,`pvar`:`score`,`value`:`v`},{`op`:`log`,`text`:{`en`:`Nobody bids: {p:me} gets {c:it} for free`,`el`:`Καμία προσφορά: {p:me} παίρνει {c:it} δωρεάν`}}",
            "{`op`:`move`,`from`:`block`,`to`:`gone`},{`op`:`log`,`text`:{`en`:`Nobody bids: {c:it} is thrown away`,`el`:`Καμία προσφορά: {c:it} πετιέται`}}")
        g("turn") = JL("[{`op`:`if`,`cond`:`count('deck') == 0`,`then`:[{`op`:`endTurn`}]}," &
            "{`op`:`set`,`var`:`bid`,`value`:0},{`op`:`set`,`var`:`lead`,`value`:-1}," &
            "{`op`:`move`,`from`:`deck`,`to`:`block`,`as`:`it`},{`op`:`let`,`name`:`v`,`value`:`it.value`},{`op`:`sound`,`name`:`card`}," &
            "{`op`:`set`,`var`:`fair`,`value`:`max(0.05, sum(players(), q => q.money) / max(1, sum(zone('deck'), c => c.value) + v))`}," &
            "{`op`:`log`,`text`:{`en`:`{p:me} puts {c:it} up for auction`,`el`:`{p:me} βγάζει σε δημοπρασία {c:it}`}}," &
            auction & "," &
            "{`op`:`if`,`cond`:`lead >= 0`,`then`:[{`op`:`add`,`pvar`:`money`,`of`:`lead`,`value`:`-bid`},{`op`:`move`,`from`:`block`,`to`:`won`,`toOf`:`lead`}," &
            "   {`op`:`add`,`pvar`:`score`,`of`:`lead`,`value`:`v`},{`op`:`sound`,`name`:`coin`},{`op`:`log`,`text`:{`en`:`{p:lead} buys {c:it} for {bid}`,`el`:`{p:lead} αγοράζει {c:it} για {bid}`}}]," &
            "  `else`:[" & noBid & "]}]", "w", worth)
        Dim poorest = Bool(p, "poorestOut", False)
        Dim elig = If(poorest, "(len(filter(players(), q => q.money > min(map(players(), r => r.money)))) > 0 ? filter(players(), q => q.money > min(map(players(), r => r.money))) : players())", "players()")
        g("end") = Json.NewObj("when", "count('deck') == 0 && count('block') == 0", "winners", "best(" & elig & ", q => q.score * 1000 + q.money)")
        g("bot") = Json.NewObj("eval", "(me.score * fair + me.money) / " & NumStr(money * 2.0), "maxOps", 5000.0)
        Dim modeEn = If(mode = "sealed", "Everyone writes a secret bid at the same time; the highest bid wins (on a tie, the first player in turn order)",
                     If(mode = "onceAround", "Going round the table once, every player bids more than the last bid or passes; the highest bid wins",
                        "Going round the table, players raise the bid or drop out until only the highest bidder is left"))
        Dim modeEl = If(mode = "sealed", "Όλοι γράφουν κρυφά μια προσφορά ταυτόχρονα· κερδίζει η μεγαλύτερη (σε ισοπαλία ο πρώτος στη σειρά)",
                     If(mode = "onceAround", "Γύρω από το τραπέζι μία φορά, ο καθένας προσφέρει περισσότερα από την τελευταία προσφορά ή πάει πάσο· κερδίζει η μεγαλύτερη",
                        "Γύρω από το τραπέζι, οι παίκτες ανεβάζουν την προσφορά ή αποσύρονται μέχρι να μείνει μόνο ο μεγαλύτερος πλειοδότης"))
        g("rulesText") = Tx("Everyone starts with " & money & " money" & If(hidden, " (kept secret)", "") & ". On each turn the top item is auctioned. " & modeEn & "; the winner pays the bank. " &
                            If(Str(p, "noBid", "auctioneer") = "auctioneer", "If nobody bids, the player whose turn it is gets it free. ", "If nobody bids, the item is thrown away. ") &
                            "When the items run out, the highest total value wins" & If(poorest, ", but the player with the least money left cannot win", "") & ".",
                            "Όλοι ξεκινούν με " & money & " χρήματα" & If(hidden, " (κρυφά)", "") & ". Σε κάθε σειρά βγαίνει σε δημοπρασία το πάνω αντικείμενο. " & modeEl & "· ο νικητής πληρώνει την τράπεζα. " &
                            If(Str(p, "noBid", "auctioneer") = "auctioneer", "Αν δεν προσφέρει κανείς, το παίρνει δωρεάν όποιος έχει σειρά. ", "Αν δεν προσφέρει κανείς, το αντικείμενο πετιέται. ") &
                            "Όταν τελειώσουν τα αντικείμενα, νικά η μεγαλύτερη συνολική αξία" & If(poorest, ", αλλά όποιος έχει τα λιγότερα χρήματα δεν μπορεί να νικήσει", "") & ".")
        Return g
    End Function

    ' =====================================================================================
    ' WORKER PLACEMENT
    ' =====================================================================================
    Private Const WorkersDescribe As String =
"Worker placement (Stone Age, Lords of Waterdeep, Agricola-lite). Every round each player has the same number of workers. Players take turns placing one worker " &
"on an action space; a space holds only so many workers per round. Spaces give resources, turn resources into points, or both. " &
"At the end of a round workers come back (and may need food). After the last round the most points wins." & vbLf &
"Parameters:" & vbLf &
"- minPlayers, maxPlayers (1-5)." & vbLf &
"- workers: workers per player (2-5). rounds: number of rounds (3-12)." & vbLf &
"- resources: list {id (short), nameEn, nameEl, icon (one emoji), start (how many each player has at the start)} — up to 6." & vbLf &
"- spaces: list of action spaces {id, nameEn, nameEl, capacity (workers per round, 1-4), costs: [{res (resource id), n}], gains: [{res, n}], points (points gained, 0-30)} — 3 to 16 spaces." & vbLf &
"- feedRes: id of the resource workers must eat at the end of every round ('' = no feeding); feedPer: how many per worker; feedPenalty: points lost for each missing one." & vbLf &
"- leftoverRate: at the end, every this many left-over resources give 1 point (0 = none)."

    Private Const WorkersSchema As String = "{`type`:`object`,`properties`:{`minPlayers`:{`type`:`integer`},`maxPlayers`:{`type`:`integer`},`workers`:{`type`:`integer`},`rounds`:{`type`:`integer`}," &
        "`resources`:{`type`:`array`,`maxItems`:6,`items`:{`type`:`object`,`properties`:{`id`:{`type`:`string`},`nameEn`:{`type`:`string`},`nameEl`:{`type`:`string`},`icon`:{`type`:`string`},`start`:{`type`:`integer`}},`required`:[`id`,`nameEn`]}}," &
        "`spaces`:{`type`:`array`,`maxItems`:16,`items`:{`type`:`object`,`properties`:{`id`:{`type`:`string`},`nameEn`:{`type`:`string`},`nameEl`:{`type`:`string`},`capacity`:{`type`:`integer`}," &
        "`costs`:{`type`:`array`,`maxItems`:4,`items`:{`type`:`object`,`properties`:{`res`:{`type`:`string`},`n`:{`type`:`integer`}}}}," &
        "`gains`:{`type`:`array`,`maxItems`:4,`items`:{`type`:`object`,`properties`:{`res`:{`type`:`string`},`n`:{`type`:`integer`}}}},`points`:{`type`:`integer`}},`required`:[`id`,`nameEn`,`capacity`]}}," &
        "`feedRes`:{`type`:`string`},`feedPer`:{`type`:`integer`},`feedPenalty`:{`type`:`integer`},`leftoverRate`:{`type`:`integer`}},`required`:[`minPlayers`,`maxPlayers`,`workers`,`rounds`,`resources`,`spaces`]}"

    Private Const WorkersExample As String = "{`minPlayers`:2,`maxPlayers`:4,`workers`:3,`rounds`:6,`music`:`medieval`,`resources`:[" &
        "{`id`:`food`,`nameEn`:`Food`,`nameEl`:`Τροφή`,`icon`:`🍖`,`start`:3},{`id`:`wood`,`nameEn`:`Wood`,`nameEl`:`Ξύλο`,`icon`:`🪵`,`start`:1}," &
        "{`id`:`stone`,`nameEn`:`Stone`,`nameEl`:`Πέτρα`,`icon`:`🪨`,`start`:0},{`id`:`gold`,`nameEn`:`Gold`,`nameEl`:`Χρυσός`,`icon`:`🪙`,`start`:0}],`spaces`:[" &
        "{`id`:`hunt`,`nameEn`:`Hunting grounds`,`nameEl`:`Κυνήγι`,`capacity`:4,`costs`:[],`gains`:[{`res`:`food`,`n`:2}],`points`:0}," &
        "{`id`:`forest`,`nameEn`:`Forest`,`nameEl`:`Δάσος`,`capacity`:3,`costs`:[],`gains`:[{`res`:`wood`,`n`:2}],`points`:0}," &
        "{`id`:`quarry`,`nameEn`:`Quarry`,`nameEl`:`Λατομείο`,`capacity`:2,`costs`:[],`gains`:[{`res`:`stone`,`n`:1}],`points`:0}," &
        "{`id`:`river`,`nameEn`:`Gold river`,`nameEl`:`Ποτάμι με χρυσό`,`capacity`:1,`costs`:[],`gains`:[{`res`:`gold`,`n`:1}],`points`:0}," &
        "{`id`:`market`,`nameEn`:`Market`,`nameEl`:`Αγορά`,`capacity`:1,`costs`:[{`res`:`food`,`n`:2}],`gains`:[{`res`:`gold`,`n`:1}],`points`:0}," &
        "{`id`:`hut`,`nameEn`:`Build a hut`,`nameEl`:`Χτίσε καλύβα`,`capacity`:2,`costs`:[{`res`:`wood`,`n`:2},{`res`:`stone`,`n`:1}],`gains`:[],`points`:5}," &
        "{`id`:`temple`,`nameEn`:`Build a temple`,`nameEl`:`Χτίσε ναό`,`capacity`:1,`costs`:[{`res`:`stone`,`n`:2},{`res`:`gold`,`n`:1}],`gains`:[],`points`:9}," &
        "{`id`:`carver`,`nameEn`:`Wood carver`,`nameEl`:`Ξυλογλύπτης`,`capacity`:2,`costs`:[{`res`:`wood`,`n`:1}],`gains`:[],`points`:2}]," &
        "`feedRes`:`food`,`feedPer`:1,`feedPenalty`:2,`leftoverRate`:3}"

    Private Shared Sub WorkersProblems(p As Dictionary(Of String, Object), r As List(Of String))
        Dim res = Objs(p, "resources").Select(Function(x) Slug(Str(x, "id", Str(x, "nameEn")), "")).ToList()
        If res.Count = 0 Then r.Add("Give at least one resource.")
        Dim sp = Objs(p, "spaces")
        If sp.Count < 3 Then r.Add("Give at least 3 action spaces.")
        For Each s In sp
            For Each c In Objs(s, "costs").Concat(Objs(s, "gains"))
                If Not res.Contains(Slug(Str(c, "res"), "")) Then r.Add("Space '" & Str(s, "nameEn") & "' uses unknown resource '" & Str(c, "res") & "'.")
            Next
        Next
        If Not sp.Any(Function(s) Int(s, "points", 0, 0, 100) > 0) Then r.Add("At least one space must give points.")
        If Not sp.Any(Function(s) Objs(s, "costs").Count = 0) Then r.Add("At least one space must be free (no costs).")
        If Str(p, "feedRes") <> "" AndAlso Not res.Contains(Slug(Str(p, "feedRes"), "")) Then r.Add("feedRes must be one of the resource ids.")
    End Sub

    Private Shared Function WorkersNormalize(p As Dictionary(Of String, Object)) As Dictionary(Of String, Object)
        Dim o As New Dictionary(Of String, Object)
        Dim ex = JO(WorkersExample)
        Dim pl = Players(p, 1, 5, 2, 4)
        o("minPlayers") = CDbl(pl.Item1) : o("maxPlayers") = CDbl(pl.Item2)
        o("workers") = CDbl(Int(p, "workers", 3, 2, 5)) : o("rounds") = CDbl(Int(p, "rounds", 6, 3, 12))
        o("music") = OneOf(p, "music", {"calm", "medieval", "war", "pirate", "mystery", "jazz", "tango", "epic"}, "medieval")
        Dim icons = {"🍖", "🪵", "🪨", "🪙", "🧱", "💎"}
        Dim used As New HashSet(Of String)
        Dim res As New List(Of Object)
        For Each x In Objs(p, "resources").Take(6)
            Dim id = Uniq(used, Slug(Str(x, "id", Str(x, "nameEn")), "res" & res.Count))
            res.Add(Json.NewObj("id", id, "nameEn", Str(x, "nameEn", id), "nameEl", Str(x, "nameEl", Str(x, "nameEn", id)), "icon", Str(x, "icon", icons(res.Count Mod icons.Length)),
                                "start", CDbl(Int(x, "start", 0, 0, 20))))
        Next
        If res.Count = 0 Then res = Json.Arr(ex("resources"))
        Dim ids = res.Select(Function(x) Json.Str(Json.Obj(x), "id")).ToList()
        Dim fix = Function(L As List(Of Dictionary(Of String, Object))) As List(Of Object)
                      Dim out As New List(Of Object)
                      For Each c In L.Take(4)
                          Dim rid = Slug(Str(c, "res"), "")
                          If Not ids.Contains(rid) Then Continue For
                          Dim n = Int(c, "n", 1, 1, 10)
                          Dim prev = out.Select(Function(z) Json.Obj(z)).FirstOrDefault(Function(z) Json.Str(z, "res") = rid)
                          If prev IsNot Nothing Then prev("n") = CDbl(Math.Min(10, CInt(Json.Num(prev, "n")) + n)) Else out.Add(Json.NewObj("res", rid, "n", CDbl(n)))
                      Next
                      Return out
                  End Function
        Dim sused As New HashSet(Of String)
        Dim spaces As New List(Of Object)
        For Each s In Objs(p, "spaces").Take(16)
            Dim id = Uniq(sused, Slug(Str(s, "id", Str(s, "nameEn")), "sp" & spaces.Count))
            Dim costs = fix(Objs(s, "costs")), gains = fix(Objs(s, "gains"))
            Dim pts = Int(s, "points", 0, 0, 30)
            If costs.Count = 0 AndAlso gains.Count = 0 AndAlso pts = 0 Then Continue For
            spaces.Add(Json.NewObj("id", id, "nameEn", Str(s, "nameEn", id), "nameEl", Str(s, "nameEl", Str(s, "nameEn", id)), "capacity", CDbl(Int(s, "capacity", 1, 1, 4)),
                                   "costs", costs, "gains", gains, "points", CDbl(pts)))
        Next
        Dim spo = spaces.Select(Function(x) Json.Obj(x)).ToList()
        If spaces.Count < 3 OrElse Not spo.Any(Function(x) Json.Num(x, "points") > 0) OrElse Not spo.Any(Function(x) Json.Arr(x("costs")).Count = 0) Then
            res = Json.Arr(ex("resources")) : spaces = Json.Arr(ex("spaces")) : ids = res.Select(Function(x) Json.Str(Json.Obj(x), "id")).ToList()
        End If
        ' enough room for everybody's workers (free spaces always take more)
        Dim cap = spaces.Sum(Function(x) Json.Num(Json.Obj(x), "capacity"))
        Dim need = Int(p, "workers", 3, 2, 5) * pl.Item2
        If cap < need Then
            For Each x In spaces.Select(Function(z) Json.Obj(z)).Where(Function(z) Json.Arr(z("costs")).Count = 0)
                x("capacity") = 4.0
            Next
        End If
        o("resources") = res : o("spaces") = spaces
        Dim fr = Slug(Str(p, "feedRes"), "")
        o("feedRes") = If(ids.Contains(fr), fr, "")
        o("feedPer") = CDbl(Int(p, "feedPer", 1, 1, 3)) : o("feedPenalty") = CDbl(Int(p, "feedPenalty", 2, 0, 10))
        o("leftoverRate") = CDbl(Int(p, "leftoverRate", 3, 0, 10))
        Return o
    End Function

    Private Shared Function WorkersGenerate(p As Dictionary(Of String, Object)) As Dictionary(Of String, Object)
        Dim g As New Dictionary(Of String, Object)
        g("players") = Json.NewObj("min", p("minPlayers"), "max", p("maxPlayers"))
        g("theme") = Json.NewObj("music", Str(p, "music", "medieval"), "bg", "#2a2a1e", "accent", "#d9b65a", "cardRatio", 1.4)
        g("zones") = JL("[{`id`:`none`,`scope`:`shared`,`show`:`count`,`hidden`:true}]")
        g("cards") = New List(Of Object)
        Dim res = Objs(p, "resources"), spaces = Objs(p, "spaces")
        Dim W = Int(p, "workers", 3, 2, 5), R = Int(p, "rounds", 6, 3, 12)
        Dim pv As New Dictionary(Of String, Object)
        pv("points") = JO("{`start`:0,`label`:{`en`:`Points`,`el`:`Πόντοι`},`icon`:`★`}")
        pv("left") = JO("{`start`:0,`label`:{`en`:`Workers`,`el`:`Εργάτες`},`icon`:`👷`}")
        Dim icon As New Dictionary(Of String, String)
        For Each x In res
            icon(Str(x, "id")) = Str(x, "icon", "●")
            pv("r_" & Str(x, "id")) = Json.NewObj("start", x("start"), "label", Tx(Str(x, "nameEn"), Str(x, "nameEl")), "icon", Str(x, "icon", "●"))
        Next
        g("playerVars") = pv
        Dim vars As New Dictionary(Of String, Object)
        vars("done") = JO("{`start`:false,`hidden`:true}")
        For Each s In spaces : vars("occ_" & Str(s, "id")) = JO("{`start`:0,`hidden`:true}") : Next
        g("vars") = vars
        ' one option per action space
        Dim opts As New List(Of Object)
        Dim botExpr As New StringBuilder()
        Dim feed = Str(p, "feedRes")
        For Each s In spaces
            Dim id = Str(s, "id"), cap = Int(s, "capacity", 1, 1, 4), pts = Int(s, "points", 0, 0, 30)
            Dim conds As New List(Of String) From {"occ_" & id & " < " & cap}
            Dim ops As New List(Of Object)
            Dim partsEn As New List(Of String), worth As Double = pts * 1.6
            For Each c In Objs(s, "costs")
                conds.Add("me.r_" & Str(c, "res") & " >= " & Int(c, "n", 1, 1, 10))
                ops.Add(J("{`op`:`add`,`pvar`:%v%,`value`:%n%}", "v", "r_" & Str(c, "res"), "n", CDbl(-Int(c, "n", 1, 1, 10))))
                partsEn.Add("−" & Int(c, "n", 1, 1, 10) & icon(Str(c, "res")))
                worth -= Int(c, "n", 1, 1, 10) * 0.9
            Next
            For Each c In Objs(s, "gains")
                ops.Add(J("{`op`:`add`,`pvar`:%v%,`value`:%n%}", "v", "r_" & Str(c, "res"), "n", CDbl(Int(c, "n", 1, 1, 10))))
                partsEn.Add("+" & Int(c, "n", 1, 1, 10) & icon(Str(c, "res")))
                worth += Int(c, "n", 1, 1, 10) * If(Str(c, "res") = feed, 1.1, 1.0)
            Next
            If pts > 0 Then ops.Add(J("{`op`:`add`,`pvar`:`points`,`value`:%n%}", "n", CDbl(pts))) : partsEn.Add("+" & pts & "★")
            ops.Add(J("{`op`:`add`,`var`:%v%,`value`:1}", "v", "occ_" & id))
            ops.Add(J("{`op`:`log`,`text`:{`en`:%en%,`el`:%el%}}", "en", "{p:me} → " & Str(s, "nameEn") & " (" & String.Join(" ", partsEn) & ")", "el", "{p:me} → " & Str(s, "nameEl") & " (" & String.Join(" ", partsEn) & ")"))
            Dim capTxt = If(cap = 1, " [1 worker]", " [" & cap & " workers]")
            opts.Add(Json.NewObj("id", id, "label", Tx(Str(s, "nameEn") & ": " & String.Join(" ", partsEn) & capTxt, Str(s, "nameEl") & ": " & String.Join(" ", partsEn) & If(cap = 1, " [1 εργάτης]", " [" & cap & " εργάτες]")),
                                 "if", String.Join(" && ", conds), "do", ops))
            Dim feedsWorkers = feed <> "" AndAlso Objs(s, "gains").Any(Function(c) Str(c, "res") = feed)
            Dim hungry = If(feedsWorkers, " + (me.r_" & feed & " < " & (Int(p, "workers", 3, 2, 5) * Int(p, "feedPer", 1, 1, 3)) & " ? 4 : 0)", "")
            botExpr.Append("it == '" & id & "' ? " & NumStr(Math.Round(worth, 2)) & hungry & " : ")
        Next
        botExpr.Append("0")
        Dim resetOcc = spaces.Select(Function(s) J("{`op`:`set`,`var`:%v%,`value`:0}", "v", "occ_" & Str(s, "id"))).ToList()
        g("round") = JO("{`setup`:%reset%,`end`:`all(players(), p => p.left <= 0)`,`after`:%after%}",
            "reset", resetOcc.Concat(JL("[{`op`:`forEach`,`list`:`players()`,`as`:`p`,`do`:[{`op`:`set`,`pvar`:`left`,`of`:`p`,`value`:%w%}]},{`op`:`log`,`text`:{`en`:`Round {round}`,`el`:`Γύρος {round}`}}]", "w", CDbl(W))).ToList(),
            "after", WorkersAfter(p, R))
        g("turn") = JL("[{`op`:`if`,`cond`:`me.left <= 0`,`then`:[{`op`:`endTurn`}]}," &
            "{`op`:`choose`,`kind`:`action`,`as`:`a`,`prompt`:{`en`:`Place a worker ({me.left} left)`,`el`:`Βάλε έναν εργάτη (μένουν {me.left})`},`options`:%o%,`bot`:%b%}," &
            "{`op`:`if`,`cond`:`a == null`,`then`:[{`op`:`log`,`text`:{`en`:`{p:me} has nowhere to place a worker`,`el`:`{p:me} δεν έχει πού να βάλει εργάτη`}}]}," &
            "{`op`:`add`,`pvar`:`left`,`value`:-1},{`op`:`sound`,`name`:`card`}]", "o", opts, "b", botExpr.ToString())
        Dim lr = Int(p, "leftoverRate", 3, 0, 10)
        Dim resSum = If(res.Count = 0, "0", String.Join(" + ", res.Select(Function(x) "p.r_" & Str(x, "id"))))
        g("end") = Json.NewObj("when", "done || turnNo >= 3000", "winners", "best(players(), p => p.points * 1000 + " & resSum & ")")
        g("bot") = Json.NewObj("eval", "(me.points + " & resSum.Replace("p.", "me.") & " * 0.3) / " & NumStr(R * W * 3.0), "horizon", "round", "maxOps", 5000.0)
        Dim spacesEn = String.Join("; ", spaces.Select(Function(s) Str(s, "nameEn")))
        g("rulesText") = Tx("Every round each player has " & W & " workers. In turn, place one worker on an action space and do what it says (costs − and gains +). " &
                            "Each space holds only a few workers per round. " &
                            If(feed <> "", "At the end of every round each worker eats " & Int(p, "feedPer", 1, 1, 3) & " " & feed & "; every missing one costs " & Int(p, "feedPenalty", 2, 0, 10) & " points. ", "") &
                            If(lr > 0, "At the end every " & lr & " left-over resources give 1 point. ", "") & "After " & R & " rounds the most points wins.",
                            "Σε κάθε γύρο κάθε παίκτης έχει " & W & " εργάτες. Με τη σειρά, βάλε έναν εργάτη σε μια θέση δράσης και κάνε ό,τι γράφει (− κόστος, + κέρδος). " &
                            "Κάθε θέση χωράει λίγους εργάτες ανά γύρο. " &
                            If(feed <> "", "Στο τέλος κάθε γύρου κάθε εργάτης τρώει " & Int(p, "feedPer", 1, 1, 3) & "· για κάθε ένα που λείπει χάνεις " & Int(p, "feedPenalty", 2, 0, 10) & " πόντους. ", "") &
                            If(lr > 0, "Στο τέλος κάθε " & lr & " πόροι που περισσεύουν δίνουν 1 πόντο. ", "") & "Μετά από " & R & " γύρους νικούν οι περισσότεροι πόντοι.")
        Return g
    End Function

    Private Shared Function WorkersAfter(p As Dictionary(Of String, Object), rounds As Integer) As List(Of Object)
        Dim L As New List(Of Object)
        Dim feed = Str(p, "feedRes"), W = Int(p, "workers", 3, 2, 5)
        If feed <> "" Then
            Dim need = W * Int(p, "feedPer", 1, 1, 3)
            L.Add(J("{`op`:`forEach`,`list`:`players()`,`as`:`p`,`do`:[{`op`:`let`,`name`:`miss`,`value`:`%%m%%`}," &
                    "{`op`:`add`,`pvar`:%fv%,`of`:`p`,`value`:`%%e%%`}," &
                    "{`op`:`if`,`cond`:`miss > 0`,`then`:[{`op`:`add`,`pvar`:`points`,`of`:`p`,`value`:`%%pen%%`},{`op`:`log`,`text`:{`en`:`{p:p} is short of {miss} food`,`el`:`Στον {p:p} λείπουν {miss} τροφές`}}]}]}",
                    "m", "max(0, " & need & " - p.r_" & feed & ")", "fv", "r_" & feed, "e", "-min(" & need & ", p.r_" & feed & ")", "pen", "-miss * " & Int(p, "feedPenalty", 2, 0, 10)))
        End If
        Dim lr = Int(p, "leftoverRate", 3, 0, 10)
        Dim fin As New List(Of Object)
        If lr > 0 Then
            Dim resSum = String.Join(" + ", Objs(p, "resources").Select(Function(x) "p.r_" & Str(x, "id")))
            fin.Add(J("{`op`:`forEach`,`list`:`players()`,`as`:`p`,`do`:[{`op`:`add`,`pvar`:`points`,`of`:`p`,`value`:`%%v%%`}]}", "v", "floor((" & resSum & ") / " & lr & ")"))
        End If
        fin.Add(JO("{`op`:`set`,`var`:`done`,`value`:true}"))
        L.Add(J("{`op`:`if`,`cond`:`%%c%%`,`then`:%f%}", "c", "round >= " & rounds, "f", fin))
        Return L
    End Function

    ' =====================================================================================
    ' COOPERATIVE AGAINST THE GAME
    ' =====================================================================================
    Private Const CoopDescribe As String =
"Cooperative game against the game itself (Pandemic, Forbidden Island-lite). All players win or lose together. The map is a set of places joined by lines. " &
"Danger (disease, flood, fire…) appears on places from a threat deck. On a turn a player takes some actions (move, treat danger where they stand, fly by discarding the card of a place, " &
"give a card to a player on the same place, or collect a set of cards of one colour to win one of the goals), then draws cards, then the threat deck hits more places. " &
"A place that would get more danger than the maximum has an outbreak: its neighbours get danger instead. Epidemic cards make the threat faster." & vbLf &
"Parameters:" & vbLf &
"- minPlayers, maxPlayers (1-4)." & vbLf &
"- dangerEn, dangerEl: name of the danger (e.g. 'Infection' / 'Μόλυνση'); goalEn, goalEl: name of what you collect (e.g. 'Cure' / 'Θεραπεία')." & vbLf &
"- colors: the colour groups {id, nameEn, nameEl, color (#rrggbb)} — 2 to 4; you win when you have one goal of every colour." & vbLf &
"- spaces: the places {id, nameEn, nameEl, x, y (0-1 on the picture), color (a colour id), links (ids of joined places)} — 8 to 30." & vbLf &
"- image: picture of the map ('' = none). start: id of the place where everyone starts." & vbLf &
"- actions: actions per turn (2-5). cardsToGoal: cards of one colour needed for a goal (2-6). cardsPerSpace: player cards per place (1-2). drawPerTurn (1-3). handLimit (5-9)." & vbLf &
"- epidemics: epidemic cards in the player deck (2-6). rates: how many places the threat hits per turn, one number per epidemic level, e.g. [2,2,3,3,4]." & vbLf &
"- maxDanger: most danger one place can hold (2-4). outbreakLimit: the players lose at this many outbreaks (3-10). Running out of player cards also loses."

    Private Const CoopSchema As String = "{`type`:`object`,`properties`:{`minPlayers`:{`type`:`integer`},`maxPlayers`:{`type`:`integer`}," &
        "`dangerEn`:{`type`:`string`},`dangerEl`:{`type`:`string`},`goalEn`:{`type`:`string`},`goalEl`:{`type`:`string`}," &
        "`colors`:{`type`:`array`,`maxItems`:4,`items`:{`type`:`object`,`properties`:{`id`:{`type`:`string`},`nameEn`:{`type`:`string`},`nameEl`:{`type`:`string`},`color`:{`type`:`string`}},`required`:[`id`,`nameEn`]}}," &
        "`spaces`:{`type`:`array`,`maxItems`:30,`items`:{`type`:`object`,`properties`:{`id`:{`type`:`string`},`nameEn`:{`type`:`string`},`nameEl`:{`type`:`string`},`x`:{`type`:`number`},`y`:{`type`:`number`},`color`:{`type`:`string`}," &
        "`links`:{`type`:`array`,`maxItems`:8,`items`:{`type`:`string`}}},`required`:[`id`,`nameEn`,`color`,`links`]}}," &
        "`image`:{`type`:`string`},`start`:{`type`:`string`},`actions`:{`type`:`integer`},`cardsToGoal`:{`type`:`integer`},`cardsPerSpace`:{`type`:`integer`},`drawPerTurn`:{`type`:`integer`},`handLimit`:{`type`:`integer`}," &
        "`epidemics`:{`type`:`integer`},`rates`:{`type`:`array`,`maxItems`:8,`items`:{`type`:`integer`}},`maxDanger`:{`type`:`integer`},`outbreakLimit`:{`type`:`integer`}}," &
        "`required`:[`minPlayers`,`maxPlayers`,`colors`,`spaces`]}"

    Private Const CoopExample As String = "{`minPlayers`:1,`maxPlayers`:4,`music`:`mystery`,`dangerEn`:`Infection`,`dangerEl`:`Μόλυνση`,`goalEn`:`Cure`,`goalEl`:`Θεραπεία`," &
        "`colors`:[{`id`:`blue`,`nameEn`:`Blue fever`,`nameEl`:`Μπλε πυρετός`,`color`:`#3f7fd0`},{`id`:`yellow`,`nameEn`:`Yellow cough`,`nameEl`:`Κίτρινος βήχας`,`color`:`#d6b333`}," &
        "{`id`:`red`,`nameEn`:`Red plague`,`nameEl`:`Κόκκινη πανούκλα`,`color`:`#c8473d`}],`image`:``,`start`:`athens`,`spaces`:[" &
        "{`id`:`london`,`nameEn`:`London`,`nameEl`:`Λονδίνο`,`x`:0.15,`y`:0.2,`color`:`blue`,`links`:[`paris`,`berlin`,`madrid`]},{`id`:`paris`,`nameEn`:`Paris`,`nameEl`:`Παρίσι`,`x`:0.27,`y`:0.38,`color`:`blue`,`links`:[`london`,`berlin`,`madrid`,`rome`,`algiers`]},{`id`:`berlin`,`nameEn`:`Berlin`,`nameEl`:`Βερολίνο`,`x`:0.45,`y`:0.2,`color`:`blue`,`links`:[`london`,`paris`,`stockholm`,`warsaw`,`rome`]}," &
        "{`id`:`stockholm`,`nameEn`:`Stockholm`,`nameEl`:`Στοκχόλμη`,`x`:0.5,`y`:0.06,`color`:`blue`,`links`:[`berlin`,`warsaw`,`moscow`]},{`id`:`warsaw`,`nameEn`:`Warsaw`,`nameEl`:`Βαρσοβία`,`x`:0.6,`y`:0.25,`color`:`blue`,`links`:[`berlin`,`stockholm`,`kyiv`,`moscow`]},{`id`:`madrid`,`nameEn`:`Madrid`,`nameEl`:`Μαδρίτη`,`x`:0.12,`y`:0.58,`color`:`blue`,`links`:[`london`,`paris`,`lisbon`,`algiers`]}," &
        "{`id`:`rome`,`nameEn`:`Rome`,`nameEl`:`Ρώμη`,`x`:0.42,`y`:0.55,`color`:`yellow`,`links`:[`paris`,`berlin`,`athens`,`algiers`,`istanbul`]},{`id`:`athens`,`nameEn`:`Athens`,`nameEl`:`Αθήνα`,`x`:0.58,`y`:0.72,`color`:`yellow`,`links`:[`rome`,`istanbul`,`cairo`]},{`id`:`istanbul`,`nameEn`:`Istanbul`,`nameEl`:`Κωνσταντινούπολη`,`x`:0.7,`y`:0.55,`color`:`yellow`,`links`:[`rome`,`athens`,`kyiv`,`tehran`,`baghdad`]}," &
        "{`id`:`cairo`,`nameEn`:`Cairo`,`nameEl`:`Κάιρο`,`x`:0.68,`y`:0.92,`color`:`yellow`,`links`:[`athens`,`algiers`,`baghdad`,`riyadh`]},{`id`:`algiers`,`nameEn`:`Algiers`,`nameEl`:`Αλγέρι`,`x`:0.3,`y`:0.8,`color`:`yellow`,`links`:[`paris`,`madrid`,`lisbon`,`rome`,`cairo`]},{`id`:`lisbon`,`nameEn`:`Lisbon`,`nameEl`:`Λισαβόνα`,`x`:0.05,`y`:0.8,`color`:`yellow`,`links`:[`madrid`,`algiers`]}," &
        "{`id`:`moscow`,`nameEn`:`Moscow`,`nameEl`:`Μόσχα`,`x`:0.78,`y`:0.12,`color`:`red`,`links`:[`stockholm`,`warsaw`,`kyiv`,`kazan`]},{`id`:`kyiv`,`nameEn`:`Kyiv`,`nameEl`:`Κίεβο`,`x`:0.76,`y`:0.32,`color`:`red`,`links`:[`warsaw`,`moscow`,`istanbul`,`tehran`]},{`id`:`tehran`,`nameEn`:`Tehran`,`nameEl`:`Τεχεράνη`,`x`:0.93,`y`:0.48,`color`:`red`,`links`:[`kyiv`,`istanbul`,`baghdad`,`kazan`]}," &
        "{`id`:`baghdad`,`nameEn`:`Baghdad`,`nameEl`:`Βαγδάτη`,`x`:0.86,`y`:0.7,`color`:`red`,`links`:[`istanbul`,`tehran`,`cairo`,`riyadh`]},{`id`:`riyadh`,`nameEn`:`Riyadh`,`nameEl`:`Ριάντ`,`x`:0.95,`y`:0.9,`color`:`red`,`links`:[`baghdad`,`cairo`]},{`id`:`kazan`,`nameEn`:`Kazan`,`nameEl`:`Καζάν`,`x`:0.95,`y`:0.22,`color`:`red`,`links`:[`moscow`,`tehran`]}" &
        "],`actions`:4,`cardsToGoal`:4,`cardsPerSpace`:2,`drawPerTurn`:2,`handLimit`:7,`epidemics`:4,`rates`:[2,2,2,3,3],`maxDanger`:3,`outbreakLimit`:8}"

    Private Shared Sub CoopProblems(p As Dictionary(Of String, Object), r As List(Of String))
        Dim cols = Objs(p, "colors").Select(Function(c) Slug(Str(c, "id", Str(c, "nameEn")), "")).ToList()
        If cols.Count < 2 Then r.Add("Give 2 to 4 colours in 'colors'.")
        Dim sp = Objs(p, "spaces")
        If sp.Count < 8 Then r.Add("Give at least 8 places in 'spaces'.")
        For Each s In sp
            If Not cols.Contains(Slug(Str(s, "color"), "")) Then r.Add("Place '" & Str(s, "nameEn") & "' has an unknown colour '" & Str(s, "color") & "'.") : Exit For
        Next
        For Each c In cols
            Dim cc = c
            If sp.Where(Function(s) Slug(Str(s, "color"), "") = cc).Count() * Int(p, "cardsPerSpace", 2, 1, 2) < Int(p, "cardsToGoal", 4, 2, 6) Then r.Add("Colour '" & c & "' has too few places for cardsToGoal.")
        Next
    End Sub

    ''' <summary>Links both ways and only to known places, positions on a circle when missing, everything connected.</summary>
    Private Shared Sub FixGraph(sp As List(Of Dictionary(Of String, Object)), rawToId As Dictionary(Of String, String))
        Dim ids = sp.Select(Function(s) Str(s, "id")).ToList()
        Dim links As New Dictionary(Of String, HashSet(Of String))
        For Each id In ids : links(id) = New HashSet(Of String) : Next
        For Each s In sp
            For Each l In Strs(s, "links")
                Dim raw = Slug(l, "")
                Dim t = If(rawToId.ContainsKey(raw), rawToId(raw), raw)
                If t <> Str(s, "id") AndAlso links.ContainsKey(t) Then links(Str(s, "id")).Add(t) : links(t).Add(Str(s, "id"))
            Next
        Next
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
        For Each s In sp
            s("links") = links(Str(s, "id")).OrderBy(Function(x) x).Cast(Of Object).ToList()
        Next
    End Sub

    Private Shared Function CoopNormalize(p As Dictionary(Of String, Object)) As Dictionary(Of String, Object)
        Dim o As New Dictionary(Of String, Object)
        Dim ex = JO(CoopExample)
        Dim pl = Players(p, 1, 4, 1, 4)
        o("minPlayers") = CDbl(pl.Item1) : o("maxPlayers") = CDbl(pl.Item2)
        o("music") = OneOf(p, "music", {"calm", "medieval", "war", "pirate", "mystery", "jazz", "tango", "epic"}, "mystery")
        o("dangerEn") = Str(p, "dangerEn", "Danger") : o("dangerEl") = Str(p, "dangerEl", Str(p, "dangerEn", "Κίνδυνος"))
        o("goalEn") = Str(p, "goalEn", "Goal") : o("goalEl") = Str(p, "goalEl", Str(p, "goalEn", "Στόχος"))
        Dim palette = {"#3f7fd0", "#d6b333", "#c8473d", "#3c9a5f"}
        Dim cols As New List(Of Object)
        Dim cused As New HashSet(Of String)
        For Each c In Objs(p, "colors").Take(4)
            Dim id = Uniq(cused, Slug(Str(c, "id", Str(c, "nameEn")), "c" & cols.Count))
            Dim hex = Str(c, "color", palette(cols.Count))
            If Not Regex.IsMatch(hex, "^#[0-9a-fA-F]{6}$") Then hex = palette(cols.Count)
            cols.Add(Json.NewObj("id", id, "nameEn", Str(c, "nameEn", id), "nameEl", Str(c, "nameEl", Str(c, "nameEn", id)), "color", hex))
        Next
        Dim sp As New List(Of Dictionary(Of String, Object))
        Dim used As New HashSet(Of String)
        Dim rawToId As New Dictionary(Of String, String)
        Dim colIds = cols.Select(Function(c) Json.Str(Json.Obj(c), "id")).ToList()
        For Each s In Objs(p, "spaces").Take(30)
            Dim raw = Slug(Str(s, "id", Str(s, "nameEn")), "s" & sp.Count)
            Dim id = Uniq(used, raw)
            If Not rawToId.ContainsKey(raw) Then rawToId(raw) = id
            Dim col = Slug(Str(s, "color"), "")
            If Not colIds.Contains(col) AndAlso colIds.Count > 0 Then col = colIds(sp.Count Mod colIds.Count)
            sp.Add(Json.NewObj("id", id, "nameEn", Str(s, "nameEn", id), "nameEl", Str(s, "nameEl", Str(s, "nameEn", id)), "x", Json.GetV(s, "x"), "y", Json.GetV(s, "y"),
                               "color", col, "links", Strs(s, "links").Cast(Of Object).ToList()))
        Next
        Dim per = Int(p, "cardsPerSpace", 2, 1, 2), need = Int(p, "cardsToGoal", 4, 2, 6)
        Dim ok = cols.Count >= 2 AndAlso sp.Count >= 8
        If ok Then
            For Each c In colIds
                Dim cc = c
                If sp.Where(Function(s) Str(s, "color") = cc).Count() * per < need + 1 Then ok = False
            Next
        End If
        o("image") = Str(p, "image")
        If Not ok Then
            cols = Json.Arr(ex("colors")) : sp = Objs(ex, "spaces") : rawToId.Clear() : o("image") = ""
            colIds = cols.Select(Function(c) Json.Str(Json.Obj(c), "id")).ToList()
        End If
        FixGraph(sp, rawToId)
        o("colors") = cols
        o("spaces") = sp.Cast(Of Object).ToList()
        Dim st = Slug(Str(p, "start"), "")
        If rawToId.ContainsKey(st) Then st = rawToId(st)
        If Not sp.Any(Function(s) Str(s, "id") = st) Then st = Str(sp.OrderByDescending(Function(s) Strs(s, "links").Count).First(), "id")
        o("start") = st
        o("actions") = CDbl(Int(p, "actions", 4, 2, 5))
        o("cardsToGoal") = CDbl(need) : o("cardsPerSpace") = CDbl(per)
        o("drawPerTurn") = CDbl(Int(p, "drawPerTurn", 2, 1, 3)) : o("handLimit") = CDbl(Int(p, "handLimit", 7, 5, 9))
        o("epidemics") = CDbl(Int(p, "epidemics", 4, 2, 6))
        Dim rates = Strs(p, "rates").Select(Function(x) CInt(Math.Max(1, Math.Min(6, AsNum(x, 2))))).Take(8).ToList()
        While rates.Count < Int(p, "epidemics", 4, 2, 6) + 1
            rates.Add(If(rates.Count = 0, 2, Math.Min(6, rates.Last() + If(rates.Count Mod 2 = 0, 1, 0))))
        End While
        o("rates") = rates.Select(Function(x) CObj(CDbl(x))).ToList()
        o("maxDanger") = CDbl(Int(p, "maxDanger", 3, 2, 4))
        o("outbreakLimit") = CDbl(Int(p, "outbreakLimit", 8, 3, 10))
        Return o
    End Function

    Private Shared Function CoopGenerate(p As Dictionary(Of String, Object)) As Dictionary(Of String, Object)
        Dim g As New Dictionary(Of String, Object)
        g("players") = Json.NewObj("min", p("minPlayers"), "max", p("maxPlayers"))
        g("theme") = Json.NewObj("music", Str(p, "music", "mystery"), "bg", "#1c2630", "accent", "#7fd0c0", "cardRatio", 1.4)
        Dim cols = Objs(p, "colors"), sp = Objs(p, "spaces")
        Dim hexOf = cols.ToDictionary(Function(c) Str(c, "id"), Function(c) Str(c, "color"))
        Dim colIds = "[" & String.Join(", ", cols.Select(Function(c) Q(Str(c, "id")))) & "]"
        Dim spaces As New List(Of Object), cards As New List(Of Object)
        Dim per = Int(p, "cardsPerSpace", 2, 1, 2)
        For Each s In sp
            Dim id = Str(s, "id")
            spaces.Add(Json.NewObj("id", id, "name", NameOf2(s, id), "x", s("x"), "y", s("y"), "links", s("links"),
                                   "tags", Json.NewObj("danger", 0.0, "col", Str(s, "color"), "color", hexOf(Str(s, "color")), "label", "", "nm", Str(s, "nameEn"))))
            cards.Add(Json.NewObj("id", "pc_" & id, "name", NameOf2(s, id), "count", CDbl(per), "zone", "pdeck", "color", hexOf(Str(s, "color")),
                                  "props", Json.NewObj("sp", "#" & id, "col", Str(s, "color"), "epi", False)))
            cards.Add(Json.NewObj("id", "tc_" & id, "name", NameOf2(s, id), "count", 1.0, "zone", "tdeck", "color", "#55606e",
                                  "props", Json.NewObj("sp", "#" & id, "col", Str(s, "color"), "epi", False)))
        Next
        cards.Add(JO("{`id`:`epidemic`,`name`:{`en`:`Epidemic!`,`el`:`Επιδημία!`},`count`:%n%,`zone`:`epi`,`color`:`#7a1f1f`,`props`:{`sp`:``,`col`:``,`epi`:true}," &
                     "`text`:{`en`:`The threat gets faster; a new place is hit hard; the hit places come back on top of the threat deck.`,`el`:`Η απειλή επιταχύνεται· ένα νέο μέρος χτυπιέται δυνατά· τα χτυπημένα μέρη ξαναμπαίνουν πάνω στην τράπουλα απειλής.`}}",
                     "n", p("epidemics")))
        g("cards") = cards
        Dim board = Json.NewObj("type", "graph", "spaces", spaces, "aspect", 0.75)
        If Str(p, "image") <> "" Then board("image") = Str(p, "image")
        g("board") = board
        g("pieces") = New List(Of Object) From {Json.NewObj("id", "hero", "name", Tx("Hero", "Ήρωας"), "perPlayer", True, "count", 1.0,
                                                           "at", Enumerable.Repeat(CObj(Str(p, "start")), 4).ToList(), "icon", "🧑‍⚕️")}
        g("zones") = JL("[{`id`:`pdeck`,`scope`:`shared`,`show`:`count`,`layout`:`pile`,`label`:{`en`:`Player cards`,`el`:`Κάρτες παικτών`}}," &
                        "{`id`:`pdisc`,`scope`:`shared`,`show`:`top`,`layout`:`pile`,`label`:{`en`:`Used`,`el`:`Χρησιμοποιημένες`}}," &
                        "{`id`:`tdeck`,`scope`:`shared`,`show`:`count`,`layout`:`pile`,`label`:{`en`:`Threat`,`el`:`Απειλή`}}," &
                        "{`id`:`tdisc`,`scope`:`shared`,`show`:`top`,`layout`:`pile`,`label`:{`en`:`Last hit`,`el`:`Τελευταίο χτύπημα`}}," &
                        "{`id`:`hand`,`scope`:`player`,`show`:`all`,`layout`:`hand`,`label`:{`en`:`Cards`,`el`:`Κάρτες`}}," &
                        "{`id`:`epi`,`scope`:`shared`,`show`:`count`,`hidden`:true},{`id`:`gone`,`scope`:`shared`,`show`:`count`,`hidden`:true}]")
        g("startZone") = "pdeck"
        Dim rates = Json.Arr(p("rates"))
        Dim dEn = Str(p, "dangerEn", "Danger"), dEl = Str(p, "dangerEl", dEn), gEn = Str(p, "goalEn", "Goal"), gEl = Str(p, "goalEl", gEn)
        g("vars") = JO("{`outbreaks`:{`start`:0,`label`:{`en`:`Outbreaks`,`el`:`Εξάρσεις`},`show`:true,`icon`:`💥`},`found`:{`start`:0,`label`:{`en`:%ge%,`el`:%gl%},`show`:true,`icon`:`✅`}," &
                       "`rate`:{`start`:%r0%,`label`:{`en`:`Threat rate`,`el`:`Ρυθμός απειλής`},`show`:true,`icon`:`⚠`}," &
                       "`ri`:{`start`:0,`hidden`:true},`need`:{`start`:%need%,`label`:{`en`:`Cards per goal`,`el`:`Κάρτες ανά στόχο`},`show`:true,`icon`:`🃏`},`rates`:{`start`:%rates%,`hidden`:true},`cured`:{`start`:[],`hidden`:true},`won`:{`start`:false,`hidden`:true},`lost`:{`start`:false,`hidden`:true}}",
                       "ge", gEn & "s", "gl", gEl, "r0", rates(0), "rates", rates, "need", CDbl(Int(p, "cardsToGoal", 4, 2, 6)))
        Dim MX = Int(p, "maxDanger", 3, 2, 4), A = Int(p, "actions", 4, 2, 5), N = Int(p, "cardsToGoal", 4, 2, 6), L = Int(p, "handLimit", 7, 5, 9)
        Dim dots = "['', '●', '●●', '●●●', '●●●●']"
        g("procs") = JO("{" &
            "`paint`:[{`op`:`set`,`space`:`s`,`prop`:`label`,`value`:`%%dots%%[min(4, s.danger)]`}]," &
            "`infect`:[{`op`:`if`,`cond`:`s.danger >= %mx%`,`then`:[" &
            "    {`op`:`add`,`var`:`outbreaks`,`value`:1},{`op`:`sound`,`name`:`bad`},{`op`:`log`,`text`:{`en`:`Outbreak in {s.nm}!`,`el`:`Έξαρση στο {s.nm}!`}}," &
            "    {`op`:`forEach`,`list`:`neighbors(s)`,`as`:`n`,`do`:[{`op`:`if`,`cond`:`n.danger < %mx%`,`then`:[{`op`:`add`,`space`:`n`,`prop`:`danger`,`value`:1},{`op`:`call`,`proc`:`paint`,`args`:{`s`:`n`}}]}]}]," &
            "  `else`:[{`op`:`add`,`space`:`s`,`prop`:`danger`,`value`:1},{`op`:`call`,`proc`:`paint`,`args`:{`s`:`s`}}]}]," &
            "`threat`:[{`op`:`if`,`cond`:`count('tdeck') == 0`,`then`:[{`op`:`shuffle`,`zone`:`tdisc`},{`op`:`move`,`from`:`tdisc`,`to`:`tdeck`,`pick`:`all`}]}," &
            "  {`op`:`move`,`from`:`tdeck`,`to`:`tdisc`,`as`:`t`},{`op`:`call`,`proc`:`infect`,`args`:{`s`:`t.sp`}}]," &
            "`epidemic`:[{`op`:`set`,`var`:`ri`,`value`:`min(ri + 1, len(rates) - 1)`},{`op`:`set`,`var`:`rate`,`value`:`rates[ri]`}," &
            "  {`op`:`log`,`text`:{`en`:`Epidemic! The threat rate is now {rate}.`,`el`:`Επιδημία! Ο ρυθμός απειλής είναι τώρα {rate}.`}},{`op`:`sound`,`name`:`bad`}," &
            "  {`op`:`if`,`cond`:`count('tdeck') > 0`,`then`:[{`op`:`move`,`from`:`tdeck`,`to`:`tdisc`,`pick`:`bottom`,`as`:`eb`}," &
            "     {`op`:`repeat`,`times`:%mx%,`do`:[{`op`:`call`,`proc`:`infect`,`args`:{`s`:`eb.sp`}}]}]}," &
            "  {`op`:`shuffle`,`zone`:`tdisc`},{`op`:`move`,`from`:`tdisc`,`to`:`tdeck`,`pick`:`all`}]" &
            "}", "mx", CDbl(MX), "dots", dots)
        ' start: hands without epidemics, then epidemics shuffled in; 3 places get 3, 3 get 2, 3 get 1 danger
        g("setup") = JL("[{`op`:`shuffle`,`zone`:`pdeck`},{`op`:`shuffle`,`zone`:`tdeck`},{`op`:`set`,`var`:`need`,`value`:`max(2, need - floor((playerCount - 1) / 2))`}," &
            "{`op`:`deal`,`from`:`pdeck`,`to`:`hand`,`count`:`playerCount >= 4 ? 2 : (playerCount == 3 ? 3 : 4)`,`players`:`players()`}," &
            "{`op`:`move`,`from`:`epi`,`to`:`pdeck`,`pick`:`all`},{`op`:`shuffle`,`zone`:`pdeck`}," &
            "{`op`:`forEach`,`list`:`[3, 3, 2, 2, 1, 1]`,`as`:`k`,`do`:[{`op`:`move`,`from`:`tdeck`,`to`:`tdisc`,`as`:`t`}," &
            "   {`op`:`repeat`,`times`:`min(k, %mx%)`,`do`:[{`op`:`add`,`space`:`t.sp`,`prop`:`danger`,`value`:1}]},{`op`:`call`,`proc`:`paint`,`args`:{`s`:`t.sp`}}]}]", "mx", CDbl(MX))
        Dim here = "filter(others(me), q => first(piecesOf(q, 'hero')).at == h.at)"
        Dim canCure = "filter(" & colIds & ", c => !contains(cured, c) && count(zone('hand', me), x => x.col == c) >= need)"
        Dim hot = "(max(map(neighbors(h.at), n => n.danger)) ?? 0)"
        g("turn") = JL("[{`op`:`let`,`name`:`h`,`value`:`first(piecesOf(me, 'hero'))`}," &
            "{`op`:`repeat`,`times`:%a%,`as`:`k`,`do`:[{`op`:`if`,`cond`:`!won && !lost`,`then`:[" &
            "  {`op`:`choose`,`kind`:`action`,`as`:`act`,`prompt`:{`en`:`Action {k + 1} of %a%`,`el`:`Ενέργεια {k + 1} από %a%`},`bot`:%bot%,`options`:[" &
            "    {`id`:`cure`,`label`:{`en`:%cure%,`el`:%curel%},`if`:%cc%,`do`:[" &
            "      {`op`:`choose`,`kind`:`value`,`list`:%cc%,`as`:`c`,`prompt`:{`en`:`Which colour?`,`el`:`Ποιο χρώμα;`}}," &
            "      {`op`:`move`,`cards`:`slice(filter(zone('hand', me), x => x.col == c), 0, need)`,`to`:`pdisc`},{`op`:`set`,`var`:`cured`,`value`:`concat(cured, [c])`}," &
            "      {`op`:`set`,`var`:`found`,`value`:`len(cured)`},{`op`:`sound`,`name`:`good`},{`op`:`log`,`text`:{`en`:`{p:me} completes a goal: {c}!`,`el`:`{p:me} ολοκληρώνει έναν στόχο: {c}!`}}," &
            "      {`op`:`if`,`cond`:`len(cured) >= %nc%`,`then`:[{`op`:`set`,`var`:`won`,`value`:true}]}]}," &
            "    {`id`:`treat`,`label`:{`en`:%treat%,`el`:%treatl%},`if`:`h.at.danger > 0`,`do`:[" &
            "      {`op`:`set`,`space`:`h.at`,`prop`:`danger`,`value`:`contains(cured, h.at.col) ? 0 : h.at.danger - 1`},{`op`:`call`,`proc`:`paint`,`args`:{`s`:`h.at`}}]}," &
            "    {`id`:`move`,`label`:{`en`:`🚶 Move to a neighbouring place`,`el`:`🚶 Πήγαινε σε γειτονικό μέρος`},`do`:[" &
            "      {`op`:`choose`,`kind`:`space`,`list`:`neighbors(h.at)`,`as`:`d`,`prompt`:{`en`:`Move where?`,`el`:`Πού πηγαίνεις;`},`bot`:`it.danger * 3 + (max(map(neighbors(it), n => n.danger)) ?? 0)`}," &
            "      {`op`:`movePiece`,`piece`:`h`,`to`:`d`}]}," &
            "    {`id`:`fly`,`label`:{`en`:`✈ Fly: discard the card of a place to go there`,`el`:`✈ Πέτα: πέτα την κάρτα ενός μέρους για να πας εκεί`},`if`:`count(zone('hand', me), x => !x.epi) > 0`,`do`:[" &
            "      {`op`:`choose`,`kind`:`card`,`from`:`hand`,`as`:`fc`,`prompt`:{`en`:`Fly to which place?`,`el`:`Σε ποιο μέρος πετάς;`},`bot`:`it.sp.danger * 3 - count(zone('hand', me), x => x.col == it.col)`}," &
            "      {`op`:`movePiece`,`piece`:`h`,`to`:`fc.sp`},{`op`:`move`,`cards`:`fc`,`to`:`pdisc`}]}," &
            "    {`id`:`give`,`label`:{`en`:`🤝 Give a card to a player on this place`,`el`:`🤝 Δώσε μια κάρτα σε παίκτη στο ίδιο μέρος`},`if`:`len(%%here%%) > 0 && count(zone('hand', me)) > 0`,`do`:[" &
            "      {`op`:`choose`,`kind`:`player`,`list`:%here%,`as`:`q`,`prompt`:{`en`:`Give to whom?`,`el`:`Σε ποιον δίνεις;`}}," &
            "      {`op`:`choose`,`kind`:`card`,`from`:`hand`,`as`:`gc`,`prompt`:{`en`:`Which card?`,`el`:`Ποια κάρτα;`},`bot`:`count(zone('hand', q), x => x.col == it.col) - count(zone('hand', me), x => x.col == it.col)`}," &
            "      {`op`:`move`,`cards`:`gc`,`to`:`hand`,`toOf`:`q`},{`op`:`log`,`text`:{`en`:`{p:me} gives {c:gc} to {p:q}`,`el`:`{p:me} δίνει {c:gc} στον {p:q}`}}]}," &
            "    {`id`:`rest`,`label`:{`en`:`⏸ Do nothing`,`el`:`⏸ Τίποτα`}}]}]}]}," &
            "{`op`:`if`,`cond`:`won || lost`,`then`:[{`op`:`endTurn`}]}," &
            "{`op`:`repeat`,`times`:%dr%,`do`:[{`op`:`if`,`cond`:`!lost`,`then`:[" &
            "  {`op`:`if`,`cond`:`count('pdeck') == 0`,`then`:[{`op`:`set`,`var`:`lost`,`value`:true},{`op`:`log`,`text`:{`en`:`The player cards ran out!`,`el`:`Τελείωσαν οι κάρτες παικτών!`}}],`else`:[" &
            "    {`op`:`move`,`from`:`pdeck`,`to`:`hand`,`as`:`dc`},{`op`:`if`,`cond`:`dc.epi`,`then`:[{`op`:`move`,`cards`:`dc`,`to`:`gone`},{`op`:`call`,`proc`:`epidemic`}]}]}]}]}," &
            "{`op`:`repeat`,`while`:`count(zone('hand', me)) > %l%`,`do`:[{`op`:`choose`,`kind`:`card`,`from`:`hand`,`as`:`xc`,`prompt`:{`en`:`Too many cards: throw one away`,`el`:`Πολλές κάρτες: πέτα μία`}," &
            "   `bot`:`-count(zone('hand', me), x => x.col == it.col)`},{`op`:`move`,`cards`:`xc`,`to`:`pdisc`}]}," &
            "{`op`:`if`,`cond`:`!lost`,`then`:[{`op`:`repeat`,`times`:`rate`,`do`:[{`op`:`call`,`proc`:`threat`}]}]}," &
            "{`op`:`if`,`cond`:`outbreaks >= %ol%`,`then`:[{`op`:`set`,`var`:`lost`,`value`:true},{`op`:`log`,`text`:{`en`:`Too many outbreaks!`,`el`:`Πάρα πολλές εξάρσεις!`}}]}]",
            "a", CDbl(A), "n", CDbl(N), "nc", CDbl(cols.Count), "dr", p("drawPerTurn"), "l", CDbl(L), "ol", p("outbreakLimit"),
            "cc", canCure, "here", here,
            "cure", "✅ " & gEn & ": hand in cards of one colour", "curel", "✅ " & gEl & ": δώσε κάρτες ενός χρώματος",
            "treat", "🩹 Remove 1 " & dEn.ToLowerInvariant() & " here", "treatl", "🩹 Βγάλε 1 " & dEl.ToLowerInvariant() & " εδώ",
            "bot", "it == 'cure' ? 100 : it == 'treat' ? 4 + h.at.danger * 4 : it == 'move' ? 1 + " & hot & " * 3 : it == 'fly' ? (max(map(filter(zone('hand', me), x => !x.epi), x => x.sp.danger)) ?? 0) * 3 - 5 : it == 'give' ? 0.5 : 0")
        g("end") = Json.NewObj("when", "won || lost || turnNo >= 400", "winners", "won ? players() : []")
        g("bot") = Json.NewObj("eval", "won ? 1 : (lost ? 0 : 0.5 + len(cured) * 0.15 - outbreaks * 0.05 - sum(spaces(), s => s.danger) * 0.01)", "maxOps", 6000.0)
        Dim colNames = String.Join(", ", cols.Select(Function(c) Str(c, "nameEn")))
        g("rulesText") = Tx("Everybody plays together against the game. " & dEn & " appears on the map. On your turn you have " & A & " actions: move to a neighbouring place, " &
                            "remove 1 " & dEn.ToLowerInvariant() & " where you stand (all of it once that colour's " & gEn.ToLowerInvariant() & " is done), fly anywhere by throwing away that place's card, " &
                            "give a card to a player on the same place, or hand in {need} cards of one colour for a " & gEn.ToLowerInvariant() & ". Then draw " & Str(p, "drawPerTurn") & " cards (Epidemic! makes things worse) and the threat deck hits " &
                            "{rate} places. A place with " & MX & " " & dEn.ToLowerInvariant() & " that is hit again has an outbreak and its neighbours get " & dEn.ToLowerInvariant() & ". " &
                            "Complete every " & gEn.ToLowerInvariant() & " (" & colNames & ") to win. You all lose at " & Str(p, "outbreakLimit") & " outbreaks or when the player cards run out.",
                            "Όλοι παίζετε μαζί ενάντια στο παιχνίδι. " & dEl & " εμφανίζεται στον χάρτη. Στη σειρά σου έχεις " & A & " ενέργειες: πήγαινε σε γειτονικό μέρος, " &
                            "βγάλε 1 " & dEl.ToLowerInvariant() & " από εκεί που στέκεσαι (όλο, όταν το χρώμα του έχει ολοκληρωθεί), πέτα οπουδήποτε πετώντας την κάρτα του μέρους, " &
                            "δώσε μια κάρτα σε παίκτη στο ίδιο μέρος, ή δώσε {need} κάρτες ενός χρώματος για " & gEl.ToLowerInvariant() & ". Μετά τραβάς " & Str(p, "drawPerTurn") & " κάρτες (η Επιδημία χειροτερεύει τα πράγματα) και η τράπουλα απειλής χτυπά " &
                            "{rate} μέρη. Ένα μέρος με " & MX & " που χτυπιέται ξανά παθαίνει έξαρση και οι γείτονές του παίρνουν. " &
                            "Ολοκληρώστε όλους τους στόχους για να νικήσετε. Χάνετε όλοι με " & Str(p, "outbreakLimit") & " εξάρσεις ή αν τελειώσουν οι κάρτες παικτών.")
        Return g
    End Function

    ' =====================================================================================
    ' BLUFFING WITH HIDDEN ROLES
    ' =====================================================================================
    Private Const BluffDescribe As String =
"Bluffing with hidden roles (Coup-like). Every player has secret role cards (their 'influence') and some coins. On your turn you take one action: " &
"income (+1 coin), foreign aid (+2 coins, other players may block it), a coup (pay coins, a player loses an influence), or the special action of a role. " &
"You may claim any role, even one you don't have: any other player may challenge the claim. A player caught bluffing loses an influence; " &
"if the claim was true, the challenger loses one. Some roles can block actions (blocks can be bluffed and challenged too). Lose all influence and you are out; the last player left wins." & vbLf &
"Parameters:" & vbLf &
"- minPlayers, maxPlayers (2-6)." & vbLf &
"- influence: role cards per player (1-3). startCoins (0-5). coupCost (5-10). mustCoupAt: with this many coins you must coup (8-15)." & vbLf &
"- taxAmount (coins for 'tax', 2-4), stealAmount (1-3), assassinCost (2-5)." & vbLf &
"- roles: 3 to 6 roles {id, nameEn, nameEl, image, count (copies, 2-4), action, blocks, textEn, textEl}. " &
"action is one of: none, tax (take taxAmount coins), steal (take stealAmount coins from a player), assassinate (pay assassinCost: a player loses an influence), swap (draw 2 role cards, put back 2). " &
"blocks is a list of what this role can stop: foreignAid, steal, assassinate." & vbLf &
"- maxTurns: safety limit (60-300)."

    Private Const BluffSchema As String = "{`type`:`object`,`properties`:{`minPlayers`:{`type`:`integer`},`maxPlayers`:{`type`:`integer`},`influence`:{`type`:`integer`},`startCoins`:{`type`:`integer`}," &
        "`coupCost`:{`type`:`integer`},`mustCoupAt`:{`type`:`integer`},`taxAmount`:{`type`:`integer`},`stealAmount`:{`type`:`integer`},`assassinCost`:{`type`:`integer`}," &
        "`roles`:{`type`:`array`,`maxItems`:6,`items`:{`type`:`object`,`properties`:{`id`:{`type`:`string`},`nameEn`:{`type`:`string`},`nameEl`:{`type`:`string`},`image`:{`type`:`string`},`count`:{`type`:`integer`}," &
        "`action`:{`type`:`string`,`enum`:[`none`,`tax`,`steal`,`assassinate`,`swap`]},`blocks`:{`type`:`array`,`maxItems`:3,`items`:{`type`:`string`,`enum`:[`foreignAid`,`steal`,`assassinate`]}}," &
        "`textEn`:{`type`:`string`},`textEl`:{`type`:`string`}},`required`:[`id`,`nameEn`,`count`,`action`,`blocks`]}},`maxTurns`:{`type`:`integer`}},`required`:[`minPlayers`,`maxPlayers`,`roles`]}"

    Private Const BluffExample As String = "{`minPlayers`:2,`maxPlayers`:6,`influence`:2,`startCoins`:2,`coupCost`:7,`mustCoupAt`:10,`taxAmount`:3,`stealAmount`:2,`assassinCost`:3,`music`:`mystery`,`roles`:[" &
        "{`id`:`duke`,`nameEn`:`Duke`,`nameEl`:`Δούκας`,`image`:``,`count`:3,`action`:`tax`,`blocks`:[`foreignAid`],`textEn`:``,`textEl`:``}," &
        "{`id`:`assassin`,`nameEn`:`Assassin`,`nameEl`:`Δολοφόνος`,`image`:``,`count`:3,`action`:`assassinate`,`blocks`:[],`textEn`:``,`textEl`:``}," &
        "{`id`:`captain`,`nameEn`:`Captain`,`nameEl`:`Καπετάνιος`,`image`:``,`count`:3,`action`:`steal`,`blocks`:[`steal`],`textEn`:``,`textEl`:``}," &
        "{`id`:`ambassador`,`nameEn`:`Ambassador`,`nameEl`:`Πρέσβης`,`image`:``,`count`:3,`action`:`swap`,`blocks`:[`steal`],`textEn`:``,`textEl`:``}," &
        "{`id`:`contessa`,`nameEn`:`Contessa`,`nameEl`:`Κόμισσα`,`image`:``,`count`:3,`action`:`none`,`blocks`:[`assassinate`],`textEn`:``,`textEl`:``}],`maxTurns`:150}"

    Private Shared ReadOnly BluffActions As String() = {"none", "tax", "steal", "assassinate", "swap"}
    Private Shared ReadOnly BluffBlocks As String() = {"foreignAid", "steal", "assassinate"}

    Private Shared Sub BluffProblems(p As Dictionary(Of String, Object), r As List(Of String))
        Dim roles = Objs(p, "roles")
        If roles.Count < 3 Then r.Add("Give at least 3 roles.")
        For Each x In roles
            If Not BluffActions.Contains(Str(x, "action", "none")) Then r.Add("Role '" & Str(x, "nameEn") & "': action must be one of " & String.Join(", ", BluffActions) & ".")
            For Each b In Strs(x, "blocks")
                If Not BluffBlocks.Contains(b) Then r.Add("Role '" & Str(x, "nameEn") & "': blocks may only contain " & String.Join(", ", BluffBlocks) & ".")
            Next
        Next
        If Not roles.Any(Function(x) Str(x, "action", "none") <> "none") Then r.Add("At least one role needs an action.")
    End Sub

    Private Shared Function BluffNormalize(p As Dictionary(Of String, Object)) As Dictionary(Of String, Object)
        Dim o As New Dictionary(Of String, Object)
        Dim ex = JO(BluffExample)
        Dim pl = Players(p, 2, 6, 2, 6)
        o("minPlayers") = CDbl(pl.Item1) : o("maxPlayers") = CDbl(pl.Item2)
        o("music") = OneOf(p, "music", {"calm", "medieval", "war", "pirate", "mystery", "jazz", "tango", "epic"}, "mystery")
        o("influence") = CDbl(Int(p, "influence", 2, 1, 3)) : o("startCoins") = CDbl(Int(p, "startCoins", 2, 0, 5))
        Dim cc = Int(p, "coupCost", 7, 5, 10)
        o("coupCost") = CDbl(cc) : o("mustCoupAt") = CDbl(Math.Max(cc, Int(p, "mustCoupAt", 10, 8, 15)))
        o("taxAmount") = CDbl(Int(p, "taxAmount", 3, 2, 4)) : o("stealAmount") = CDbl(Int(p, "stealAmount", 2, 1, 3)) : o("assassinCost") = CDbl(Int(p, "assassinCost", 3, 2, 5))
        Dim used As New HashSet(Of String)
        Dim roles As New List(Of Object)
        For Each x In Objs(p, "roles").Take(6)
            Dim id = Uniq(used, Slug(Str(x, "id", Str(x, "nameEn")), "role" & roles.Count))
            Dim act = OneOf(x, "action", BluffActions, "none")
            Dim bl = Strs(x, "blocks").Select(Function(b) BluffBlocks.FirstOrDefault(Function(kk) String.Equals(kk, b, StringComparison.OrdinalIgnoreCase))).Where(Function(b) b IsNot Nothing).Distinct().Cast(Of Object).ToList()
            roles.Add(Json.NewObj("id", id, "nameEn", Str(x, "nameEn", id), "nameEl", Str(x, "nameEl", Str(x, "nameEn", id)), "image", Str(x, "image"),
                                  "count", CDbl(Int(x, "count", 3, 2, 4)), "action", act, "blocks", bl, "textEn", Str(x, "textEn"), "textEl", Str(x, "textEl")))
        Next
        If roles.Count < 3 OrElse Not roles.Any(Function(x) Json.Str(Json.Obj(x), "action") <> "none") Then roles = Json.Arr(ex("roles"))
        ' every player needs influence cards, plus some left in the court deck
        Dim total = roles.Sum(Function(x) Json.Num(Json.Obj(x), "count"))
        Dim need = pl.Item2 * Int(p, "influence", 2, 1, 3) + 3
        Dim k = 0
        While total < need
            Dim x = Json.Obj(roles(k Mod roles.Count))
            If Json.Num(x, "count") < 4 Then x("count") = Json.Num(x, "count") + 1 : total += 1
            k += 1
            If k > 100 Then Exit While
        End While
        If total < need Then o("maxPlayers") = CDbl(Math.Max(pl.Item1, CInt(Math.Floor((total - 3) / Int(p, "influence", 2, 1, 3)))))
        o("roles") = roles
        o("maxTurns") = CDbl(Int(p, "maxTurns", 150, 60, 300))
        Return o
    End Function

    Private Shared Function BluffActionText(act As String, p As Dictionary(Of String, Object)) As Dictionary(Of String, Object)
        Select Case act
            Case "tax" : Return Tx("Take " & Str(p, "taxAmount") & " coins.", "Πάρε " & Str(p, "taxAmount") & " νομίσματα.")
            Case "steal" : Return Tx("Take " & Str(p, "stealAmount") & " coins from a player.", "Πάρε " & Str(p, "stealAmount") & " νομίσματα από έναν παίκτη.")
            Case "assassinate" : Return Tx("Pay " & Str(p, "assassinCost") & ": a player loses an influence.", "Πλήρωσε " & Str(p, "assassinCost") & ": ένας παίκτης χάνει μια επιρροή.")
            Case "swap" : Return Tx("Draw 2 role cards, then put back 2.", "Τράβα 2 κάρτες ρόλων και επέστρεψε 2.")
            Case Else : Return Tx("", "")
        End Select
    End Function

    Private Shared Function BluffGenerate(p As Dictionary(Of String, Object)) As Dictionary(Of String, Object)
        Dim g As New Dictionary(Of String, Object)
        g("players") = Json.NewObj("min", p("minPlayers"), "max", p("maxPlayers"))
        g("theme") = Json.NewObj("music", Str(p, "music", "mystery"), "bg", "#251d2b", "accent", "#d7a64a", "cardRatio", 1.4)
        Dim roles = Objs(p, "roles")
        Dim cols = {"#6b4fa0", "#3d3d3d", "#2f6d8c", "#4f8a3c", "#b03a48", "#b58a2f"}
        Dim cards As New List(Of Object)
        Dim rnEn As New Dictionary(Of String, Object), rnEl As New Dictionary(Of String, Object), rc As New Dictionary(Of String, Object)
        Dim k = 0
        For Each x In roles
            Dim id = Str(x, "id"), act = Str(x, "action", "none"), bl = Strs(x, "blocks")
            Dim at = BluffActionText(act, p)
            Dim blEn = If(bl.Count = 0, "", " Blocks " & String.Join(" and ", bl.Select(Function(b) If(b = "foreignAid", "foreign aid", If(b = "steal", "stealing", "assassination")))) & ".")
            Dim blEl = If(bl.Count = 0, "", " Μπλοκάρει " & String.Join(" και ", bl.Select(Function(b) If(b = "foreignAid", "την ξένη βοήθεια", If(b = "steal", "την κλοπή", "τη δολοφονία")))) & ".")
            Dim txt = If(Str(x, "textEn") <> "", Tx(Str(x, "textEn"), Str(x, "textEl", Str(x, "textEn"))), Tx((Json.Str(at, "en") & blEn).Trim(), (Json.Str(at, "el") & blEl).Trim()))
            Dim cd = Json.NewObj("id", id, "name", NameOf2(x, id), "count", x("count"), "zone", "court", "color", cols(k Mod cols.Length), "text", txt,
                                 "props", Json.NewObj("act", act, "bf", bl.Contains("foreignAid"), "bs", bl.Contains("steal"), "ba", bl.Contains("assassinate"), "worth", CDbl(If(act = "tax", 3, If(act = "none", 1, 2)))))
            If Str(x, "image") <> "" Then cd("image") = Str(x, "image")
            cards.Add(cd)
            rnEn(id) = Str(x, "nameEn") : rnEl(id) = Str(x, "nameEl", Str(x, "nameEn")) : rc(id) = x("count")
            k += 1
        Next
        g("cards") = cards
        g("startZone") = "court"
        g("zones") = JL("[{`id`:`court`,`scope`:`shared`,`show`:`count`,`layout`:`pile`,`label`:{`en`:`Court`,`el`:`Αυλή`}}," &
                        "{`id`:`roles`,`scope`:`player`,`show`:`owner`,`layout`:`hand`,`label`:{`en`:`Influence`,`el`:`Επιρροή`}}," &
                        "{`id`:`lost`,`scope`:`player`,`show`:`all`,`layout`:`row`,`label`:{`en`:`Lost`,`el`:`Χαμένες`}}]")
        g("playerVars") = JO("{`coins`:{`start`:%c%,`label`:{`en`:`Coins`,`el`:`Νομίσματα`},`icon`:`🪙`}}", "c", p("startCoins"))
        g("vars") = Json.NewObj("ok", JO("{`start`:false,`hidden`:true}"), "blocked", JO("{`start`:false,`hidden`:true}"),
                                "rnEn", Json.NewObj("start", rnEn, "hidden", True), "rnEl", Json.NewObj("start", rnEl, "hidden", True), "rc", Json.NewObj("start", rc, "hidden", True))
        ' how sure a player is that a claim is false: all copies of that role are already visible to them
        Dim seen = "(count(zone('roles', me), x => x.type == role) + sum(players(), q => count(zone('lost', q), x => x.type == role)) >= get(rc, role))"
        Dim seenBr = seen.Replace("x.type == role", "x.type == br").Replace("get(rc, role)", "get(rc, br)")
        g("procs") = JO("{" &
            "`lose`:[{`op`:`if`,`cond`:`count(zone('roles', p)) > 0`,`then`:[" &
            "  {`op`:`choose`,`player`:`p`,`kind`:`card`,`from`:`roles`,`of`:`p`,`as`:`lc`,`prompt`:{`en`:`You lose an influence: turn over one of your cards`,`el`:`Χάνεις μια επιρροή: γύρισε μία κάρτα σου`},`bot`:`-it.worth`}," &
            "  {`op`:`move`,`cards`:`lc`,`to`:`lost`,`toOf`:`p`},{`op`:`log`,`text`:{`en`:`{p:p} loses an influence: {c:lc}`,`el`:`{p:p} χάνει μια επιρροή: {c:lc}`}},{`op`:`sound`,`name`:`bad`}," &
            "  {`op`:`if`,`cond`:`count(zone('roles', p)) == 0`,`then`:[{`op`:`eliminate`,`player`:`p`},{`op`:`log`,`text`:{`en`:`{p:p} is out!`,`el`:`{p:p} αποκλείστηκε!`}},{`op`:`sound`,`name`:`out`}]}]}]," &
            "`challenge`:[{`op`:`let`,`name`:`chs`,`value`:`filter(active(), q => q != cl)`},{`op`:`set`,`var`:`ok`,`value`:true}," &
            "  {`op`:`choose`,`players`:`chs`,`kind`:`value`,`list`:`['allow', 'challenge']`,`labels`:{`allow`:{`en`:`Believe it`,`el`:`Το πιστεύω`},`challenge`:{`en`:`Challenge!`,`el`:`Αμφισβητώ!`}},`as`:`ans`," &
            "    `prompt`:{`en`:`{p:cl} claims to be the {get(rnEn, role)}. Challenge?`,`el`:`{p:cl} λέει ότι είναι {get(rnEl, role)}. Αμφισβητείς;`},`bot`:`it == 'challenge' ? (%%seen%% ? 10 : -0.7) : 0`}," &
            "  {`op`:`let`,`name`:`who`,`value`:`filter(chs, q => get(ans, str(q)) == 'challenge')`}," &
            "  {`op`:`if`,`cond`:`len(who) > 0`,`then`:[{`op`:`let`,`name`:`cc`,`value`:`first(who)`}," &
            "    {`op`:`log`,`text`:{`en`:`{p:cc} challenges {p:cl}!`,`el`:`{p:cc} αμφισβητεί τον {p:cl}!`}}," &
            "    {`op`:`if`,`cond`:`count(zone('roles', cl), x => x.type == role) > 0`,`then`:[" &
            "      {`op`:`let`,`name`:`shown`,`value`:`first(filter(zone('roles', cl), x => x.type == role))`},{`op`:`reveal`,`cards`:`shown`,`text`:{`en`:`{p:cl} really has it!`,`el`:`{p:cl} το έχει πραγματικά!`}}," &
            "      {`op`:`move`,`cards`:`shown`,`to`:`court`},{`op`:`shuffle`,`zone`:`court`},{`op`:`move`,`from`:`court`,`to`:`roles`,`toOf`:`cl`}," &
            "      {`op`:`call`,`proc`:`lose`,`args`:{`p`:`cc`}}]," &
            "     `else`:[{`op`:`log`,`text`:{`en`:`{p:cl} was bluffing!`,`el`:`{p:cl} μπλόφαρε!`}},{`op`:`set`,`var`:`ok`,`value`:false},{`op`:`call`,`proc`:`lose`,`args`:{`p`:`cl`}}]}]}]," &
            "`block`:[{`op`:`set`,`var`:`blocked`,`value`:false},{`op`:`let`,`name`:`bls`,`value`:`filter(bk, q => !q.out)`}," &
            "  {`op`:`if`,`cond`:`len(bls) > 0 && len(can) > 0`,`then`:[" &
            "    {`op`:`choose`,`players`:`bls`,`kind`:`value`,`list`:`concat(['no'], can)`,`labels`:%labels%,`as`:`bl`," &
            "      `prompt`:{`en`:`Block {p:actor}? You may claim a role that blocks it.`,`el`:`Μπλοκάρεις τον {p:actor}; Μπορείς να πεις ότι έχεις ρόλο που το μπλοκάρει.`}," &
            "      `bot`:`it == 'no' ? 0.6 : (count(zone('roles', me), x => x.type == it) > 0 ? 5 : 0.2)`}," &
            "    {`op`:`let`,`name`:`bs`,`value`:`filter(bls, q => get(bl, str(q)) != null && get(bl, str(q)) != 'no')`}," &
            "    {`op`:`if`,`cond`:`len(bs) > 0`,`then`:[{`op`:`let`,`name`:`b`,`value`:`first(bs)`},{`op`:`let`,`name`:`br`,`value`:`get(bl, str(b))`}," &
            "      {`op`:`log`,`text`:{`en`:`{p:b} blocks, claiming the {get(rnEn, br)}`,`el`:`{p:b} μπλοκάρει, λέγοντας ότι είναι {get(rnEl, br)}`}},{`op`:`set`,`var`:`blocked`,`value`:true}," &
            "      {`op`:`if`,`cond`:`!actor.out`,`then`:[" &
            "        {`op`:`choose`,`player`:`actor`,`kind`:`value`,`list`:`['accept', 'challenge']`,`labels`:{`accept`:{`en`:`Accept the block`,`el`:`Δέχομαι`},`challenge`:{`en`:`Challenge!`,`el`:`Αμφισβητώ!`}},`as`:`ca`," &
            "          `prompt`:{`en`:`{p:b} says they are the {get(rnEn, br)}. Challenge?`,`el`:`{p:b} λέει ότι είναι {get(rnEl, br)}. Αμφισβητείς;`},`bot`:`it == 'challenge' ? (%%seenBr%% ? 10 : -0.6) : 0`}," &
            "        {`op`:`if`,`cond`:`ca == 'challenge'`,`then`:[{`op`:`if`,`cond`:`count(zone('roles', b), x => x.type == br) > 0`,`then`:[" &
            "            {`op`:`let`,`name`:`shown`,`value`:`first(filter(zone('roles', b), x => x.type == br))`},{`op`:`reveal`,`cards`:`shown`,`text`:{`en`:`{p:b} really has it!`,`el`:`{p:b} το έχει πραγματικά!`}}," &
            "            {`op`:`move`,`cards`:`shown`,`to`:`court`},{`op`:`shuffle`,`zone`:`court`},{`op`:`move`,`from`:`court`,`to`:`roles`,`toOf`:`b`},{`op`:`call`,`proc`:`lose`,`args`:{`p`:`actor`}}]," &
            "          `else`:[{`op`:`log`,`text`:{`en`:`{p:b} was bluffing!`,`el`:`{p:b} μπλόφαρε!`}},{`op`:`set`,`var`:`blocked`,`value`:false},{`op`:`call`,`proc`:`lose`,`args`:{`p`:`b`}}]}]}]}]}]}]" &
            "}", "seen", seen, "seenBr", seenBr, "labels", BluffBlockLabels(roles))
        Dim tax = Int(p, "taxAmount", 3, 2, 4), stealN = Int(p, "stealAmount", 2, 1, 3), aCost = Int(p, "assassinCost", 3, 2, 5)
        Dim coup = Int(p, "coupCost", 7, 5, 10), must = Int(p, "mustCoupAt", 10, 8, 15)
        Dim canOf = Function(kind As String) "[" & String.Join(", ", roles.Where(Function(x) Strs(x, "blocks").Contains(kind)).Select(Function(x) Q(Str(x, "id")))) & "]"
        Dim opts As New List(Of Object)
        opts.Add(JO("{`id`:`income`,`label`:{`en`:`🪙 Income: take 1 coin`,`el`:`🪙 Εισόδημα: πάρε 1 νόμισμα`},`if`:`!must`,`do`:[{`op`:`add`,`pvar`:`coins`,`value`:1},{`op`:`log`,`text`:{`en`:`{p:me} takes income`,`el`:`{p:me} παίρνει εισόδημα`}}]}"))
        opts.Add(JO("{`id`:`aid`,`label`:{`en`:`🤲 Foreign aid: take 2 coins (can be blocked)`,`el`:`🤲 Ξένη βοήθεια: πάρε 2 νομίσματα (μπλοκάρεται)`},`if`:`!must`,`do`:[" &
                    "{`op`:`log`,`text`:{`en`:`{p:me} asks for foreign aid`,`el`:`{p:me} ζητά ξένη βοήθεια`}}," &
                    "{`op`:`call`,`proc`:`block`,`args`:{`actor`:`me`,`bk`:`filter(active(), q => q != me)`,`can`:`%%can%%`}},{`op`:`if`,`cond`:`!blocked`,`then`:[{`op`:`add`,`pvar`:`coins`,`value`:2}]}]}", "can", canOf("foreignAid")))
        opts.Add(JO("{`id`:`coup`,`label`:{`en`:`⚔ Coup: pay %c% coins, a player loses an influence`,`el`:`⚔ Πραξικόπημα: πλήρωσε %c%, ένας παίκτης χάνει μια επιρροή`},`if`:`me.coins >= %c%`,`do`:[" &
                    "{`op`:`choose`,`kind`:`player`,`list`:`filter(active(), q => q != me)`,`as`:`t`,`prompt`:{`en`:`Coup against whom?`,`el`:`Πραξικόπημα σε ποιον;`},`bot`:`count(zone('roles', it)) * 3 + it.coins * 0.3`}," &
                    "{`op`:`add`,`pvar`:`coins`,`value`:-%c%},{`op`:`log`,`text`:{`en`:`{p:me} launches a coup against {p:t}`,`el`:`{p:me} κάνει πραξικόπημα στον {p:t}`}},{`op`:`sound`,`name`:`bad`},{`op`:`call`,`proc`:`lose`,`args`:{`p`:`t`}}]}", "c", CDbl(coup)))
        Dim botParts As New StringBuilder("it == 'coup' ? 20 : it == 'income' ? 1 : it == 'aid' ? 1.4 : ")
        For Each x In roles
            Dim id = Str(x, "id"), act = Str(x, "action", "none")
            If act = "none" Then Continue For
            Dim nm = Str(x, "nameEn"), nl = Str(x, "nameEl", nm)
            Dim claim = "{`op`:`call`,`proc`:`challenge`,`args`:{`cl`:`me`,`role`:%%rq%%}}"
            Dim body As String, cond As String = "!must", lblEn As String, lblEl As String
            Select Case act
                Case "tax"
                    lblEn = "👑 " & nm & ": take " & tax & " coins" : lblEl = "👑 " & nl & ": πάρε " & tax & " νομίσματα"
                    body = "{`op`:`log`,`text`:{`en`:%%len%%,`el`:%%lel%%}}," & claim & ",{`op`:`if`,`cond`:`ok && !me.out`,`then`:[{`op`:`add`,`pvar`:`coins`,`value`:" & tax & "},{`op`:`sound`,`name`:`coin`}]}"
                Case "steal"
                    cond = "!must && any(filter(active(), q => q != me), q => q.coins > 0)"
                    lblEn = "🗝 " & nm & ": take " & stealN & " coins from a player" : lblEl = "🗝 " & nl & ": πάρε " & stealN & " νομίσματα από παίκτη"
                    body = "{`op`:`choose`,`kind`:`player`,`list`:`filter(active(), q => q != me && q.coins > 0)`,`as`:`t`,`prompt`:{`en`:`Steal from whom?`,`el`:`Από ποιον κλέβεις;`},`bot`:`it.coins`}," &
                           "{`op`:`log`,`text`:{`en`:%%len%%,`el`:%%lel%%}}," & claim & "," &
                           "{`op`:`if`,`cond`:`ok && !me.out && !t.out`,`then`:[{`op`:`call`,`proc`:`block`,`args`:{`actor`:`me`,`bk`:`[t]`,`can`:%%cs%%}}," &
                           "  {`op`:`if`,`cond`:`!blocked && !me.out`,`then`:[{`op`:`let`,`name`:`n`,`value`:`min(" & stealN & ", t.coins)`},{`op`:`add`,`pvar`:`coins`,`of`:`t`,`value`:`-n`},{`op`:`add`,`pvar`:`coins`,`value`:`n`},{`op`:`sound`,`name`:`coin`}]}]}"
                Case "assassinate"
                    cond = "!must && me.coins >= " & aCost
                    lblEn = "🗡 " & nm & ": pay " & aCost & ", a player loses an influence" : lblEl = "🗡 " & nl & ": πλήρωσε " & aCost & ", ένας παίκτης χάνει επιρροή"
                    body = "{`op`:`choose`,`kind`:`player`,`list`:`filter(active(), q => q != me)`,`as`:`t`,`prompt`:{`en`:`Whom?`,`el`:`Ποιον;`},`bot`:`count(zone('roles', it)) * 3 + it.coins * 0.3`}," &
                           "{`op`:`add`,`pvar`:`coins`,`value`:-" & aCost & "},{`op`:`log`,`text`:{`en`:%%len%%,`el`:%%lel%%}}," & claim & "," &
                           "{`op`:`if`,`cond`:`ok && !me.out && !t.out`,`then`:[{`op`:`call`,`proc`:`block`,`args`:{`actor`:`me`,`bk`:`[t]`,`can`:%%ca%%}}," &
                           "  {`op`:`if`,`cond`:`!blocked && !t.out`,`then`:[{`op`:`call`,`proc`:`lose`,`args`:{`p`:`t`}}]}]}"
                Case Else ' swap
                    lblEn = "🔄 " & nm & ": draw 2 roles, put back 2" : lblEl = "🔄 " & nl & ": τράβα 2 ρόλους, επέστρεψε 2"
                    body = "{`op`:`log`,`text`:{`en`:%%len%%,`el`:%%lel%%}}," & claim & "," &
                           "{`op`:`if`,`cond`:`ok && !me.out`,`then`:[{`op`:`move`,`from`:`court`,`to`:`roles`,`count`:`min(2, count('court'))`,`as`:`drawn`}," &
                           "  {`op`:`choose`,`kind`:`cards`,`from`:`roles`,`min`:`len(drawn)`,`max`:`len(drawn)`,`as`:`back`,`prompt`:{`en`:`Put back {len(drawn)} card(s)`,`el`:`Επέστρεψε {len(drawn)} κάρτα(ες)`},`bot`:`-sum(it, x => x.worth)`}," &
                           "  {`op`:`move`,`cards`:`back`,`to`:`court`},{`op`:`shuffle`,`zone`:`court`}]}"
            End Select
            body = body.Replace("%%len%%", Json.QuoteStr("{p:me} claims the " & nm)).Replace("%%lel%%", Json.QuoteStr("{p:me} λέει ότι είναι " & nl)).Replace("`", """")
            body = body.Replace("%%rq%%", Json.QuoteStr(Q(id))).Replace("%%cs%%", Json.QuoteStr(canOf("steal"))).Replace("%%ca%%", Json.QuoteStr(canOf("assassinate")))
            opts.Add(Json.NewObj("id", "r_" & id, "label", Tx(lblEn, lblEl), "if", cond, "do", Json.Arr(Json.Parse("[" & body & "]"))))
            botParts.Append("it == 'r_" & id & "' ? (count(zone('roles', me), x => x.type == '" & id & "') > 0 ? " & If(act = "assassinate", "6", If(act = "tax", "4", "3")) & " : 0.9) : ")
        Next
        botParts.Append("0")
        g("turn") = JL("[{`op`:`let`,`name`:`must`,`value`:`me.coins >= %m%`}," &
            "{`op`:`choose`,`kind`:`action`,`as`:`a`,`prompt`:{`en`:`Your action`,`el`:`Η ενέργειά σου`},`options`:%o%,`bot`:%b%}]",
            "m", CDbl(must), "o", opts, "b", botParts.ToString())
        g("setup") = JL("[{`op`:`shuffle`,`zone`:`court`},{`op`:`deal`,`from`:`court`,`to`:`roles`,`count`:%i%,`players`:`players()`}]", "i", p("influence"))
        g("end") = Json.NewObj("when", "len(active()) <= 1 || turnNo >= " & Str(p, "maxTurns", "150"), "winners", "best(active(), q => count(zone('roles', q)) * 100 + q.coins)")
        g("bot") = Json.NewObj("eval", "(count(zone('roles', me)) * 2 + me.coins * 0.15) / " & NumStr(Int(p, "influence", 2, 1, 3) * 2 + 1.5) & " - sum(filter(active(), q => q != me), q => count(zone('roles', q))) * 0.05", "maxOps", 5000.0)
        g("rulesText") = Tx("Your role cards are secret. On your turn: take 1 coin, take 2 coins (foreign aid — can be blocked), pay " & coup & " for a coup (a player loses an influence; with " & must & " coins you must), " &
                            "or claim a role and use its power (see the cards) — even if you don't have it. Anyone may challenge a claim: a bluffer loses an influence, otherwise the challenger does (and the shown card is swapped). " &
                            "Some roles can block; blocks can be challenged too. Lose all your cards and you are out. The last player left wins.",
                            "Οι κάρτες ρόλων σου είναι κρυφές. Στη σειρά σου: πάρε 1 νόμισμα, πάρε 2 νομίσματα (ξένη βοήθεια — μπλοκάρεται), πλήρωσε " & coup & " για πραξικόπημα (ένας παίκτης χάνει επιρροή· με " & must & " νομίσματα είναι υποχρεωτικό), " &
                            "ή πες ότι έχεις έναν ρόλο και χρησιμοποίησε τη δύναμή του (δες τις κάρτες) — ακόμα κι αν δεν τον έχεις. Όποιος θέλει μπορεί να αμφισβητήσει: όποιος μπλοφάρει χάνει επιρροή, αλλιώς τη χάνει αυτός που αμφισβήτησε. " &
                            "Κάποιοι ρόλοι μπλοκάρουν· και τα μπλοκ αμφισβητούνται. Όποιος χάσει όλες τις κάρτες του βγαίνει. Νικά ο τελευταίος που μένει.")
        Return g
    End Function

    Private Shared Function BluffBlockLabels(roles As List(Of Dictionary(Of String, Object))) As Dictionary(Of String, Object)
        Dim d As New Dictionary(Of String, Object)
        d("no") = Tx("Don't block", "Δεν μπλοκάρω")
        For Each x In roles
            d(Str(x, "id")) = Tx("Block: I am the " & Str(x, "nameEn"), "Μπλοκ: είμαι " & Str(x, "nameEl", Str(x, "nameEn")))
        Next
        Return d
    End Function
End Class
