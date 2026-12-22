Option Strict On
Option Infer On
Imports System.IO
Imports System.Text.RegularExpressions

''' <summary>Checks a game definition (format bgs-1) for structural mistakes before it is played.
''' Expressions are only checked lightly here; the automatic playtest runs the real engine.</summary>
Public NotInheritable Class RulesValidator
    Private Sub New()
    End Sub

    Public Class Issue
        Public IsError As Boolean
        Public Where As String
        Public Text As String
        Public Overrides Function ToString() As String
            Return If(IsError, "ERROR  ", "warning ") & Where & ": " & Text
        End Function
    End Class

    Public Shared ReadOnly KnownOps As String() = {"shuffle", "move", "deal", "set", "add", "let", "if", "switch", "forEach", "repeat", "call", "trigger", "choose",
        "roll", "reveal", "log", "eliminate", "revive", "win", "endTurn", "endRound", "nextPlayer", "extraTurn", "setTurnPlayer", "sound", "pause", "error",
        "place", "movePiece", "removePiece", "cancel"}
    Public Shared ReadOnly ChoiceKinds As String() = {"card", "cards", "player", "option", "action", "value", "number", "type", "space", "piece", "players"}
    Public Shared ReadOnly KnownFunctions As String() = {"zone", "cards", "count", "top", "bottom", "players", "active", "others", "opponents", "next", "prev", "left", "right",
        "filter", "map", "any", "all", "none", "find", "sum", "max", "min", "best", "worst", "sort", "reverse", "first", "last", "len", "contains", "includes", "indexOf",
        "range", "concat", "unique", "slice", "without", "ofType", "typeOf", "owner", "zoneOf", "isCard", "name", "pv", "gv", "prop", "rand", "abs", "floor", "ceil", "round",
        "str", "num", "not", "if", "countOf", "groups", "keys", "values", "get",
        "isSpace", "isPiece", "spaces", "space", "neighbors", "adjacent", "distance", "blocked", "piecesAt", "pieceAt", "spaceOf", "pieces", "onBoard", "piecesOf", "reach", "los", "lineOfSight",
        "ray", "dirs", "path", "connected", "towards", "takeWhile", "logged", "plays"}

    ''' <summary>The bare names an expression may use (see NamesOf); Nothing = do not check names.</summary>
    <ThreadStatic> Private Shared knownNames As HashSet(Of String)
    <ThreadStatic> Private Shared namesAreErrors As Boolean
    <ThreadStatic> Private Shared knownZones As HashSet(Of String)
    <ThreadStatic> Private Shared knownTypes As HashSet(Of String)
    ' names saved with as/local/let: in the block being checked, and anywhere (for a clearer message)
    <ThreadStatic> Private Shared blockNames As HashSet(Of String)
    <ThreadStatic> Private Shared anyLocalNames As HashSet(Of String)

    ''' <summary>Every bare name the engine can know at some point: built-in names, game variables (also ones made by
    ''' "set var"), zones, and the names ops store values under (as / name / local / args). Over-generous on purpose,
    ''' so a name reported as unknown really cannot work.</summary>
    Public Shared Function NamesOf(g As Dictionary(Of String, Object)) As HashSet(Of String)
        Dim N As New HashSet(Of String)(StringComparer.Ordinal) From {"me", "turnPlayer", "round", "turnNo", "playerCount", "card", "it", "roll", "choice", "true", "false", "null"}
        For Each k In If(Json.Obj(Json.GetV(g, "vars")), New Dictionary(Of String, Object)).Keys : N.Add(k) : Next
        For Each z In If(Json.Arr(Json.GetV(g, "zones")), New List(Of Object))
            Dim id = Json.Str(Json.Obj(z), "id")
            If id <> "" Then N.Add(id)
        Next
        Dim walk As Action(Of Object) = Nothing
        walk = Sub(v As Object)
                   Dim d = Json.Obj(v)
                   If d IsNot Nothing Then
                       For Each kv In d
                           If (kv.Key = "as" OrElse kv.Key = "local" OrElse kv.Key = "var" OrElse (kv.Key = "name" AndAlso Json.Str(d, "op") = "let")) AndAlso TypeOf kv.Value Is String Then N.Add(CStr(kv.Value))
                           If kv.Key = "args" AndAlso Json.Obj(kv.Value) IsNot Nothing Then
                               For Each a In Json.Obj(kv.Value).Keys : N.Add(a) : Next
                           End If
                           walk(kv.Value)
                       Next
                       Return
                   End If
                   Dim l = Json.Arr(v)
                   If l IsNot Nothing Then
                       For Each x In l : walk(x) : Next
                   End If
               End Sub
        walk(g)
        Return N
    End Function

    ''' <summary>Names usable everywhere: built-in names, game variables (also ones made by "set var"), zones and the
    ''' values passed with "args" (to procs and card events).</summary>
    Public Shared Function GlobalNamesOf(g As Dictionary(Of String, Object)) As HashSet(Of String)
        Dim N As New HashSet(Of String)(StringComparer.Ordinal) From {"me", "turnPlayer", "round", "turnNo", "playerCount", "card", "it", "chooser", "by", "roll", "choice", "true", "false", "null"}
        For Each k In If(Json.Obj(Json.GetV(g, "vars")), New Dictionary(Of String, Object)).Keys : N.Add(k) : Next
        For Each z In If(Json.Arr(Json.GetV(g, "zones")), New List(Of Object))
            Dim id = Json.Str(Json.Obj(z), "id")
            If id <> "" Then N.Add(id)
        Next
        Dim walk As Action(Of Object) = Nothing
        walk = Sub(v As Object)
                   Dim d = Json.Obj(v)
                   If d IsNot Nothing Then
                       For Each kv In d
                           If kv.Key = "var" AndAlso TypeOf kv.Value Is String Then N.Add(CStr(kv.Value))
                           If kv.Key = "args" AndAlso Json.Obj(kv.Value) IsNot Nothing Then
                               For Each a In Json.Obj(kv.Value).Keys : N.Add(a) : Next
                           End If
                           walk(kv.Value)
                       Next
                       Return
                   End If
                   Dim l = Json.Arr(v)
                   If l IsNot Nothing Then
                       For Each x In l : walk(x) : Next
                   End If
               End Sub
        walk(g)
        Return N
    End Function

    ''' <summary>Names a block of ops saves for itself (as / local / let). The engine starts every block — setup, a turn,
    ''' round.after, a proc, a card's onPlay… — with its own empty set of these, so they cannot be read in another block.</summary>
    Public Shared Function LocalNamesOf(block As Object) As HashSet(Of String)
        Dim N As New HashSet(Of String)(StringComparer.Ordinal)
        Dim walk As Action(Of Object) = Nothing
        walk = Sub(v As Object)
                   Dim d = Json.Obj(v)
                   If d IsNot Nothing Then
                       For Each kv In d
                           If (kv.Key = "as" OrElse kv.Key = "local" OrElse (kv.Key = "name" AndAlso Json.Str(d, "op") = "let")) AndAlso TypeOf kv.Value Is String Then N.Add(CStr(kv.Value))
                           walk(kv.Value)
                       Next
                       Return
                   End If
                   Dim l = Json.Arr(v)
                   If l IsNot Nothing Then
                       For Each x In l : walk(x) : Next
                   End If
               End Sub
        walk(block)
        Return N
    End Function

    ''' <summary>The bare names an expression uses (not member names after a dot, not functions, not its own p => … names).</summary>
    Public Shared Function BareNames(expr As String) As List(Of String)
        Dim s = Regex.Replace(expr, "'[^']*'|""[^""]*""", "''")
        Dim params As New HashSet(Of String)(StringComparer.Ordinal)
        For Each m As Match In Regex.Matches(s, "([A-Za-z_$][\w$]*)\s*=>") : params.Add(m.Groups(1).Value) : Next
        For Each m As Match In Regex.Matches(s, "\(([^()]*)\)\s*=>")
            For Each p In m.Groups(1).Value.Split(","c) : params.Add(p.Trim()) : Next
        Next
        Dim R As New List(Of String)
        For Each m As Match In Regex.Matches(s, "(?<![\w$.\u0370-\u03FF])([A-Za-z_$\u0370-\u03FF][\w$\u0370-\u03FF]*)(?![\w$\u0370-\u03FF])(?!\s*\()")
            Dim n = m.Groups(1).Value
            If params.Contains(n) OrElse R.Contains(n) Then Continue For
            ' a number like 1e5 is not a name; keys of { a: 1 } style objects are not names either
            If m.Index > 0 AndAlso Char.IsDigit(s(m.Index - 1)) Then Continue For
            If Regex.IsMatch(s.Substring(m.Index + n.Length), "^\s*:(?!:)") AndAlso Regex.IsMatch(s.Substring(0, m.Index), "[{,]\s*$") Then Continue For
            R.Add(n)
        Next
        Return R
    End Function

    Public Shared Function Check(text As String, Optional gameDir As String = Nothing) As List(Of Issue)
        Dim L As New List(Of Issue)
        knownNames = Nothing
        Dim Err = Sub(w As String, t As String) L.Add(New Issue With {.IsError = True, .Where = w, .Text = t})
        Dim Warn = Sub(w As String, t As String) L.Add(New Issue With {.IsError = False, .Where = w, .Text = t})
        Dim g As Dictionary(Of String, Object)
        Try
            g = Json.Obj(Json.Parse(text))
        Catch ex As Exception
            Err("JSON", ex.Message) : Return L
        End Try
        If g Is Nothing Then Err("JSON", "The file must be one { … } object.") : Return L
        If Json.Str(g, "format") <> "bgs-1" Then Warn("format", "should be ""bgs-1""")
        knownNames = GlobalNamesOf(g)
        anyLocalNames = LocalNamesOf(g)
        blockNames = New HashSet(Of String)(StringComparer.Ordinal)
        knownZones = New HashSet(Of String)(If(Json.Arr(Json.GetV(g, "zones")), New List(Of Object)).Select(Function(z) Json.Str(Json.Obj(z), "id")), StringComparer.Ordinal)
        ' card ids and piece types (x.type is the type of a card or of a piece)
        knownTypes = New HashSet(Of String)(If(Json.Arr(Json.GetV(g, "cards")), New List(Of Object)).Concat(If(Json.Arr(Json.GetV(g, "pieces")), New List(Of Object))).
                                            Select(Function(c) Json.Str(Json.Obj(c), "id")).Where(Function(x) x <> ""), StringComparer.Ordinal)
        namesAreErrors = Json.Str(g, "script") = "" AndAlso (gameDir Is Nothing OrElse Not File.Exists(Path.Combine(gameDir, "custom.js")))
        Dim id = Json.Str(g, "id")
        If id = "" OrElse Not Regex.IsMatch(id, "^[a-z][a-z0-9_]*$") Then Err("id", "needs a short lower-case id like ""loveletter""")
        If Json.GetV(g, "title") Is Nothing Then Err("title", "missing")
        Dim pl = Json.Obj(Json.GetV(g, "players"))
        If pl Is Nothing Then
            Err("players", "missing — use {""min"": 2, ""max"": 4}")
        Else
            Dim mn = Json.Num(pl, "min", 0), mx = Json.Num(pl, "max", 0)
            If mn < 1 OrElse mx < mn OrElse mx > 16 Then Err("players", "min/max must be 1…16 and min ≤ max")
        End If
        ' zones
        Dim zones As New Dictionary(Of String, String)(StringComparer.Ordinal)
        Dim zl = Json.Arr(Json.GetV(g, "zones"))
        If (zl Is Nothing OrElse zl.Count = 0) AndAlso Json.GetV(g, "board") Is Nothing Then Err("zones", "at least one zone is needed (for example a deck), or a board")
        If zl IsNot Nothing Then
            For i = 0 To zl.Count - 1
                Dim z = Json.Obj(zl(i)) : Dim w = "zones[" & i & "]"
                If z Is Nothing Then Err(w, "must be an object") : Continue For
                Dim zid = Json.Str(z, "id")
                If zid = "" Then Err(w, "missing id") : Continue For
                If zid.Contains("/") Then Err(w, "zone ids cannot contain /")
                If zones.ContainsKey(zid) Then Err(w, "duplicate zone id '" & zid & "'")
                Dim sc = Json.Str(z, "scope", "shared")
                If sc <> "shared" AndAlso sc <> "player" Then Err(w, "scope must be ""shared"" or ""player""")
                Dim sh = Json.Str(z, "show", "")
                If sh <> "" AndAlso Not {"all", "owner", "count", "top"}.Contains(sh) Then Err(w, "show must be all, owner, count or top")
                zones(zid) = sc
            Next
            For i = 0 To zl.Count - 1
                Dim z = Json.Obj(zl(i)) : If z Is Nothing Then Continue For
                Dim rf = Json.Str(z, "refillFrom")
                If rf <> "" AndAlso Not zones.ContainsKey(rf) Then Err("zones[" & i & "].refillFrom", "unknown zone '" & rf & "'")
            Next
        End If
        ' cards
        Dim cardIds As New HashSet(Of String)(StringComparer.Ordinal)
        Dim cl = Json.Arr(Json.GetV(g, "cards"))
        Dim procs = Json.Obj(Json.GetV(g, "procs"))
        Dim startZone = Json.Str(g, "startZone")
        If startZone <> "" AndAlso Not zones.ContainsKey(startZone) Then Err("startZone", "unknown zone '" & startZone & "'")
        If cl IsNot Nothing Then
            For i = 0 To cl.Count - 1
                Dim c = Json.Obj(cl(i)) : Dim w = "cards[" & i & "]"
                If c Is Nothing Then Err(w, "must be an object") : Continue For
                Dim cid = Json.Str(c, "id")
                If cid = "" Then Err(w, "missing id") : Continue For
                w = "card '" & cid & "'"
                If Not cardIds.Add(cid) Then Err(w, "duplicate card id")
                If Json.GetV(c, "name") Is Nothing Then Warn(w, "has no name")
                Dim cz = Json.Str(c, "zone")
                If cz <> "" Then
                    If Not zones.ContainsKey(cz) Then Err(w, "unknown start zone '" & cz & "'") Else If zones(cz) = "player" Then Err(w, "cards cannot start in a player zone — deal them in setup")
                End If
                Dim img = Json.Str(c, "image")
                If img <> "" AndAlso gameDir IsNot Nothing AndAlso Not File.Exists(Path.Combine(gameDir, img.Replace("/"c, Path.DirectorySeparatorChar))) Then Warn(w, "image not found: " & img)
                For Each ev In c.Keys.Where(Function(k) k.StartsWith("on"))
                    blockNames = LocalNamesOf(Json.GetV(c, ev))
                    Ops(Json.GetV(c, ev), w & "." & ev, zones, procs, L)
                Next
                blockNames = New HashSet(Of String)(StringComparer.Ordinal)
            Next
        End If
        If (cl Is Nothing OrElse cl.Count = 0) AndAlso zones.Count > 0 Then Warn("cards", "there are no cards (fine for dice games and board-only games)")
        If cl IsNot Nothing AndAlso cl.Count > 0 AndAlso startZone = "" AndAlso Not zones.Values.Contains("shared") Then Err("zones", "cards need a shared zone to start in")
        ' board and pieces
        Dim bd = Json.Obj(Json.GetV(g, "board"))
        If bd IsNot Nothing Then
            Dim bt = Json.Str(bd, "type", "grid")
            If Not {"grid", "hex", "graph"}.Contains(bt) Then Err("board.type", "must be grid, hex or graph")
            If bt = "graph" Then
                Dim sp = Json.Arr(Json.GetV(bd, "spaces"))
                If sp Is Nothing OrElse sp.Count = 0 Then
                    Err("board.spaces", "a graph board needs spaces: [{""id"": ""a"", ""x"": 0.1, ""y"": 0.2, ""links"": [""b""]}]")
                Else
                    Dim ids = New HashSet(Of String)(sp.Select(Function(x) Json.Str(Json.Obj(x), "id")))
                    For Each x In sp
                        For Each lk In If(Json.Arr(Json.GetV(Json.Obj(x), "links")), New List(Of Object))
                            If Not ids.Contains(CStr(lk)) Then Err("board.spaces", "space '" & Json.Str(Json.Obj(x), "id") & "' links to unknown space '" & CStr(lk) & "'")
                        Next
                    Next
                End If
            Else
                Dim rows = Json.Arr(Json.GetV(bd, "cells"))
                If rows Is Nothing AndAlso (Json.Num(bd, "width") < 1 OrElse Json.Num(bd, "height") < 1) Then Err("board", "give width and height, or cells (one text row per board row)")
                If rows IsNot Nothing AndAlso rows.Select(Function(r) CStr(r).Length).Distinct().Count() > 1 Then Warn("board.cells", "the rows have different lengths (missing squares count as outside the board)")
            End If
            Dim img = Json.Str(bd, "image")
            If img <> "" AndAlso gameDir IsNot Nothing AndAlso Not File.Exists(Path.Combine(gameDir, img.Replace("/"c, Path.DirectorySeparatorChar))) Then Warn("board.image", "file not found: " & img)
        End If
        Dim pcs = Json.Arr(Json.GetV(g, "pieces"))
        If pcs IsNot Nothing Then
            Dim seenP As New HashSet(Of String)
            For i = 0 To pcs.Count - 1
                Dim p = Json.Obj(pcs(i))
                Dim pid = Json.Str(p, "id")
                If pid = "" Then Err("pieces[" & i & "]", "missing id") : Continue For
                If Not seenP.Add(pid) Then Err("piece '" & pid & "'", "duplicate piece id")
                If bd Is Nothing AndAlso Json.GetV(p, "at") IsNot Nothing Then Err("piece '" & pid & "'", "has a start square but the game has no board")
            Next
        End If

        ' flow
        blockNames = LocalNamesOf(Json.GetV(g, "setup"))
        Ops(Json.GetV(g, "setup"), "setup", zones, procs, L)
        Dim rnd = Json.Obj(Json.GetV(g, "round"))
        If rnd IsNot Nothing Then
            blockNames = LocalNamesOf(Json.GetV(rnd, "setup"))
            Ops(Json.GetV(rnd, "setup"), "round.setup", zones, procs, L)
            blockNames = LocalNamesOf(Json.GetV(rnd, "after"))
            Ops(Json.GetV(rnd, "after"), "round.after", zones, procs, L)
            If Json.GetV(rnd, "end") Is Nothing Then Err("round.end", "a round needs an end condition")
            blockNames = New HashSet(Of String)(StringComparer.Ordinal)
            Expr(Json.GetV(rnd, "end"), "round.end", L)
        End If
        If Json.GetV(g, "turn") Is Nothing Then Err("turn", "missing — what does a player do on their turn?")
        blockNames = LocalNamesOf(Json.GetV(g, "turn"))
        Ops(Json.GetV(g, "turn"), "turn", zones, procs, L)
        If procs IsNot Nothing Then
            For Each kv In procs
                blockNames = LocalNamesOf(kv.Value)
                Ops(kv.Value, "procs." & kv.Key, zones, procs, L)
            Next
        End If
        blockNames = New HashSet(Of String)(StringComparer.Ordinal)
        Dim en = Json.Obj(Json.GetV(g, "end"))
        If en Is Nothing Then
            Warn("end", "no end condition — the game can only end with a 'win' op")
        Else
            Expr(Json.GetV(en, "when"), "end.when", L)
            Expr(Json.GetV(en, "winners"), "end.winners", L)
        End If
        Dim th = Json.Obj(Json.GetV(g, "theme"))
        If th IsNot Nothing AndAlso gameDir IsNot Nothing Then
            For Each k In {"cover", "cardBack", "background"}
                Dim f = Json.Str(th, k)
                If f <> "" AndAlso Not File.Exists(Path.Combine(gameDir, f.Replace("/"c, Path.DirectorySeparatorChar))) Then Warn("theme." & k, "file not found: " & f)
            Next
        End If
        Return L
    End Function

    Private Shared Sub Ops(v As Object, where As String, zones As Dictionary(Of String, String), procs As Dictionary(Of String, Object), L As List(Of Issue))
        If v Is Nothing Then Return
        Dim list = Json.Arr(v)
        If list Is Nothing Then
            If Json.Obj(v) IsNot Nothing Then list = New List(Of Object) From {v} Else L.Add(New Issue With {.IsError = True, .Where = where, .Text = "must be a list of ops"}) : Return
        End If
        For i = 0 To list.Count - 1
            Dim o = Json.Obj(list(i)) : Dim w = where & "[" & i & "]"
            If o Is Nothing Then L.Add(New Issue With {.IsError = True, .Where = w, .Text = "each step must be an object with ""op"""}) : Continue For
            Dim op = Json.Str(o, "op")
            w &= " (" & op & ")"
            If op = "" Then L.Add(New Issue With {.IsError = True, .Where = w, .Text = "missing ""op"""}) : Continue For
            If Not KnownOps.Contains(op) Then L.Add(New Issue With {.IsError = False, .Where = w, .Text = "unknown op '" & op & "' (fine only if custom.js defines it)"})
            Dim zoneKeys = If(op = "move" OrElse op = "deal", {"from", "to"}, If(op = "shuffle", {"zone"}, If(op = "choose", {"from"}, New String() {})))
            For Each zk In zoneKeys
                Dim zv = Json.Str(o, zk)
                If zv <> "" AndAlso Not zones.ContainsKey(zv) Then L.Add(New Issue With {.IsError = True, .Where = w, .Text = zk & ": unknown zone '" & zv & "'"})
            Next
            Select Case op
                Case "move"
                    If Json.GetV(o, "to") Is Nothing Then L.Add(New Issue With {.IsError = True, .Where = w, .Text = "move needs ""to"""})
                    If Json.GetV(o, "from") Is Nothing AndAlso Json.GetV(o, "cards") Is Nothing Then L.Add(New Issue With {.IsError = True, .Where = w, .Text = "move needs ""from"" or ""cards"""})
                Case "deal"
                    If Json.GetV(o, "from") Is Nothing OrElse Json.GetV(o, "to") Is Nothing Then L.Add(New Issue With {.IsError = True, .Where = w, .Text = "deal needs from and to"})
                Case "set", "add"
                    If Json.GetV(o, "var") Is Nothing AndAlso Json.GetV(o, "pvar") Is Nothing AndAlso Json.GetV(o, "local") Is Nothing AndAlso Json.GetV(o, "name") Is Nothing AndAlso Json.GetV(o, "card") Is Nothing AndAlso Json.GetV(o, "space") Is Nothing AndAlso Json.GetV(o, "piece") Is Nothing Then
                        L.Add(New Issue With {.IsError = True, .Where = w, .Text = op & " needs var, pvar, local, card, space or piece"})
                    End If
                    If (Json.GetV(o, "card") IsNot Nothing OrElse Json.GetV(o, "space") IsNot Nothing OrElse Json.GetV(o, "piece") IsNot Nothing) AndAlso Json.Str(o, "prop") = "" Then
                        L.Add(New Issue With {.IsError = True, .Where = w, .Text = op & " on a card, space or piece needs ""prop"""})
                    End If
                Case "let" : If Json.Str(o, "name") = "" Then L.Add(New Issue With {.IsError = True, .Where = w, .Text = "let needs a name"})
                Case "place", "movePiece"
                    If Json.GetV(o, "piece") Is Nothing Then L.Add(New Issue With {.IsError = True, .Where = w, .Text = op & " needs ""piece"""})
                    If Json.GetV(o, "to") Is Nothing AndAlso Json.GetV(o, "at") Is Nothing Then L.Add(New Issue With {.IsError = True, .Where = w, .Text = op & " needs ""to"" (a space)"})
                Case "removePiece"
                    If Json.GetV(o, "piece") Is Nothing Then L.Add(New Issue With {.IsError = True, .Where = w, .Text = "removePiece needs ""piece"""})
                Case "if"
                    Expr(Json.GetV(o, "cond"), w & ".cond", L)
                    Ops(Json.GetV(o, "then"), w & ".then", zones, procs, L) : Ops(Json.GetV(o, "else"), w & ".else", zones, procs, L)
                Case "switch"
                    Dim cs = Json.Obj(Json.GetV(o, "cases"))
                    If cs IsNot Nothing Then
                        For Each kv In cs : Ops(kv.Value, w & ".cases." & kv.Key, zones, procs, L) : Next
                    End If
                    Ops(Json.GetV(o, "default"), w & ".default", zones, procs, L)
                Case "forEach"
                    If Json.GetV(o, "list") Is Nothing AndAlso Json.GetV(o, "players") Is Nothing Then L.Add(New Issue With {.IsError = True, .Where = w, .Text = "forEach needs ""list"""})
                    Ops(Json.GetV(o, "do"), w & ".do", zones, procs, L)
                Case "repeat"
                    If Json.GetV(o, "times") Is Nothing AndAlso Json.GetV(o, "while") Is Nothing Then L.Add(New Issue With {.IsError = True, .Where = w, .Text = "repeat needs ""times"" or ""while"""})
                    Ops(Json.GetV(o, "do"), w & ".do", zones, procs, L)
                Case "call"
                    Dim pn = Json.Str(o, "proc")
                    If procs Is Nothing OrElse Not procs.ContainsKey(pn) Then L.Add(New Issue With {.IsError = True, .Where = w, .Text = "unknown proc '" & pn & "'"})
                Case "choose"
                    Dim k = Json.Str(o, "kind")
                    If k <> "" AndAlso Not ChoiceKinds.Contains(k) Then L.Add(New Issue With {.IsError = True, .Where = w, .Text = "kind must be one of " & String.Join(", ", ChoiceKinds)})
                    If (k = "option" OrElse k = "action") Then
                        Dim opts = Json.Arr(Json.GetV(o, "options"))
                        If opts Is Nothing OrElse opts.Count = 0 Then
                            L.Add(New Issue With {.IsError = True, .Where = w, .Text = "needs ""options"""})
                        Else
                            For j = 0 To opts.Count - 1
                                Ops(Json.GetV(Json.Obj(opts(j)), "do"), w & ".options[" & j & "].do", zones, procs, L)
                            Next
                        End If
                    End If
                    If (k = "card" OrElse k = "cards") AndAlso Json.GetV(o, "from") Is Nothing AndAlso Json.GetV(o, "list") Is Nothing AndAlso Json.GetV(o, "cards") Is Nothing Then
                        L.Add(New Issue With {.IsError = True, .Where = w, .Text = "a card choice needs ""from"" (zone) or ""list"""})
                    End If
                    If k = "value" AndAlso Json.GetV(o, "list") Is Nothing Then L.Add(New Issue With {.IsError = True, .Where = w, .Text = "a value choice needs ""list"""})
                    Ops(Json.GetV(o, "ifNone"), w & ".ifNone", zones, procs, L)
                    If Json.Str(o, "as") = "" Then L.Add(New Issue With {.IsError = False, .Where = w, .Text = "no ""as"" — the answer is stored in 'choice'"})
            End Select
            For Each ek In {"cond", "value", "list", "filter", "count", "of", "fromOf", "toOf", "player", "players", "cards", "while", "times", "card", "bot"}
                Expr(Json.GetV(o, ek), w & "." & ek, L)
            Next
        Next
    End Sub

    ''' <summary>Light syntax check: balanced brackets and quotes, known function names.</summary>
    Private Shared Sub Expr(v As Object, where As String, L As List(Of Issue))
        Dim s = TryCast(v, String)
        If s Is Nothing Then Return
        Dim depth = 0, q As Char = Nothing
        For Each c In s
            If q <> Nothing Then
                If c = q Then q = Nothing
                Continue For
            End If
            If c = "'"c OrElse c = """"c Then q = c : Continue For
            If "([".IndexOf(c) >= 0 Then depth += 1
            If ")]".IndexOf(c) >= 0 Then depth -= 1
            If depth < 0 Then Exit For
        Next
        If q <> Nothing Then L.Add(New Issue With {.IsError = True, .Where = where, .Text = "unclosed quote in: " & s})
        If depth <> 0 Then L.Add(New Issue With {.IsError = True, .Where = where, .Text = "brackets do not match in: " & s})
        If Regex.IsMatch(s, "(?<![=!<>])=(?![=>])") Then L.Add(New Issue With {.IsError = True, .Where = where, .Text = "use == to compare (a single = is not allowed): " & s})
        For Each m As Match In Regex.Matches(Regex.Replace(s, "'[^']*'|""[^""]*""", "''"), "([A-Za-z_][A-Za-z0-9_]*)\s*\(")
            Dim f = m.Groups(1).Value
            If Not KnownFunctions.Contains(f) Then L.Add(New Issue With {.IsError = False, .Where = where, .Text = "unknown function '" & f & "' (fine only if custom.js defines it)"})
        Next
        ' a zone written as text in zone('…'), cards('…'), count('…'), top('…'), bottom('…') must exist
        If knownZones IsNot Nothing AndAlso knownZones.Count > 0 Then
            For Each m As Match In Regex.Matches(s, "(?<![\w$.])(zone|cards|count|top|bottom)\(\s*'([^']*)'")
                If Not knownZones.Contains(m.Groups(2).Value) Then L.Add(New Issue With {.IsError = True, .Where = where, .Text = "unknown zone '" & m.Groups(2).Value & "' in: " & s})
            Next
        End If
        ' a card type written as text must be a card id ('c1_guard'), not its name ('guard')
        If knownTypes IsNot Nothing AndAlso knownTypes.Count > 0 Then
            For Each m As Match In Regex.Matches(s, "(?:\.type|\.t|typeOf\([^()]*\))\s*(?:==|!=)\s*'([^']*)'|'([^']*)'\s*(?:==|!=)\s*(?:[A-Za-z_$][\w$]*\.type\b|typeOf\()")
                Dim lit = If(m.Groups(1).Success, m.Groups(1).Value, m.Groups(2).Value)
                If Not knownTypes.Contains(lit) Then L.Add(New Issue With {.IsError = True, .Where = where, .Text = "unknown card or piece type '" & lit & "' — use an id (" & String.Join(", ", knownTypes.Take(6)) & If(knownTypes.Count > 6, ", …", "") & ") in: " & s})
            Next
        End If
        If knownNames IsNot Nothing Then
            For Each n In BareNames(s)
                If (n = "chooser" OrElse n = "by") AndAlso Not where.Contains(".onChosen") Then
                    L.Add(New Issue With {.IsError = namesAreErrors, .Where = where, .Text = "Unknown name '" & n & "': it exists only in a card's reaction ""onChosen"" (when another player chooses its holder) — in: " & s})
                    Continue For
                End If
                If knownNames.Contains(n) OrElse (blockNames IsNot Nothing AndAlso blockNames.Contains(n)) Then Continue For
                If anyLocalNames IsNot Nothing AndAlso anyLocalNames.Contains(n) Then
                    L.Add(New Issue With {.IsError = namesAreErrors, .Where = where, .Text = "Unknown name '" & n & "' here: it is saved with as/local in another part of the rules and only exists there. " &
                                          "To use it here, save it in a game variable (set var) or a player variable — in: " & s})
                Else
                    L.Add(New Issue With {.IsError = namesAreErrors, .Where = where, .Text = "Unknown name '" & n & "' (not a game variable, zone or saved value) in: " & s})
                End If
            Next
        End If
    End Sub
End Class
