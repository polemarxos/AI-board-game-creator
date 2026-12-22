Option Strict On
Option Infer On
Imports System.Text.RegularExpressions

''' <summary>Fixes simple mistakes in the rules at once, without asking the AI: a misspelt name ("goalz" → "goal"),
''' a misspelt zone, proc or op, and "=" written for "==". Only safe, clear cases are fixed: the right word must be
''' the one close match. Everything else is left for the AI.</summary>
Public NotInheritable Class RulesAutoFix
    Private Sub New()
    End Sub

    ''' <summary>Tries to fix the problems (validator lines or test-game errors). Returns the new rules text, or Nothing
    ''' when nothing could be fixed; done = what was changed, in plain words.</summary>
    Public Shared Function TryFix(text As String, problems As String, done As List(Of String)) As String
        Dim g As Dictionary(Of String, Object)
        Try
            g = Json.Obj(Json.Parse(text))
        Catch
            Return Nothing
        End Try
        If g Is Nothing Then Return Nothing
        Dim names = RulesValidator.NamesOf(g)
        Dim zones = If(Json.Arr(Json.GetV(g, "zones")), New List(Of Object)).Select(Function(z) Json.Str(Json.Obj(z), "id")).Where(Function(z) z <> "").ToList()
        Dim procs = If(Json.Obj(Json.GetV(g, "procs")), New Dictionary(Of String, Object)).Keys.ToList()
        Dim changed = 0

        ' 0. a card effect that reads chooser/by is a reaction: it belongs in "onChosen" (run when another player chooses its holder)
        If Regex.IsMatch(problems, "Unknown name '(chooser|by)'") Then
            For Each o In If(Json.Arr(Json.GetV(g, "cards")), New List(Of Object))
                Dim c = Json.Obj(o)
                If c Is Nothing OrElse c.ContainsKey("onChosen") Then Continue For
                Dim ops = Json.Arr(Json.GetV(c, "onPlay"))
                If ops Is Nothing OrElse Not GameDesign.IsReaction(ops) Then Continue For
                c.Remove("onPlay") : c("onChosen") = ops
                changed += 1 : done.Add("card '" & Json.Str(c, "id") & "': its effect uses chooser/by, so it is now a reaction (onChosen)")
            Next
        End If
        ' 0b. card types written by name instead of id
        Dim tn = FixCardTypeNames(g)
        If tn.Count > 0 Then changed += tn.Count : done.Add("card type names → ids: " & String.Join(", ", tn))
        ' 1. unknown bare names in expressions
        For Each m As Match In Regex.Matches(problems, "Unknown name '([^']+)'", RegexOptions.IgnoreCase)
            Dim bad = m.Groups(1).Value
            If names.Contains(bad) Then Continue For
            ' a player value used without a player: "tokens" → "me.tokens"
            Dim target = Closest(bad, names.Where(Function(x) Not {"true", "false", "null"}.Contains(x)))
            ' (a player value written without its player is left for the AI: "me." would be wrong inside p => …)
            Dim repl As String = target
            If repl Is Nothing Then Continue For
            Dim n = ReplaceInExpressions(g, bad, repl)
            If n > 0 Then changed += n : done.Add("'" & bad & "' → '" & repl & "' (" & n & " place" & If(n = 1, "", "s") & ")")
        Next
        ' 1b. a value saved with as/local in one part (e.g. a card) but read in another part (e.g. at the round's end):
        '     it becomes a game variable — saved right after it is chosen, emptied when a new round starts
        Dim locals = RulesValidator.LocalNamesOf(g)
        Dim globals = RulesValidator.GlobalNamesOf(g)
        For Each m As Match In Regex.Matches(problems, "Unknown name '([^']+)'", RegexOptions.IgnoreCase)
            Dim nm = m.Groups(1).Value
            If globals.Contains(nm) OrElse Not locals.Contains(nm) Then Continue For
            Dim n = PromoteToGameVar(g, nm)
            If n > 0 Then
                changed += n : done.Add("'" & nm & "' is now kept as a game variable (it was only saved inside one part of the rules)")
                globals.Add(nm)
            End If
        Next
        ' 2. unknown zones and procs (exact text values)
        For Each m As Match In Regex.Matches(problems, "unknown (?:start )?zone '([^']+)'", RegexOptions.IgnoreCase)
            Dim bad = m.Groups(1).Value
            Dim t = Closest(bad, zones)
            If t Is Nothing Then Continue For
            Dim n = ReplaceValues(g, bad, t) + ReplaceInExpressions(g, bad, t) + ReplaceInExpressions(g, "'" & bad & "'", "'" & t & "'", literal:=True)
            If n > 0 Then changed += n : done.Add("zone '" & bad & "' → '" & t & "'")
        Next
        For Each m As Match In Regex.Matches(problems, "unknown proc '([^']+)'", RegexOptions.IgnoreCase)
            Dim bad = m.Groups(1).Value
            Dim t = Closest(bad, procs)
            If t Is Nothing Then Continue For
            Dim n = ReplaceValues(g, bad, t, "proc")
            If n > 0 Then changed += n : done.Add("proc '" & bad & "' → '" & t & "'")
        Next
        For Each m As Match In Regex.Matches(problems, "unknown op '([^']+)'", RegexOptions.IgnoreCase)
            Dim bad = m.Groups(1).Value
            Dim t = Closest(bad, RulesValidator.KnownOps)
            If t Is Nothing Then Continue For
            Dim n = ReplaceValues(g, bad, t, "op")
            If n > 0 Then changed += n : done.Add("op '" & bad & "' → '" & t & "'")
        Next
        ' 3. "=" written for "=="
        For Each m As Match In Regex.Matches(problems, "use == to compare \(a single = is not allowed\): (.+)")
            Dim expr = m.Groups(1).Value.Trim()
            Dim fixedExpr = Regex.Replace(expr, "(?<![=!<>])=(?![=>])", "==")
            Dim n = ReplaceValues(g, expr, fixedExpr)
            If n > 0 Then changed += n : done.Add("'=' → '==' in " & expr)
        Next
        Return If(changed > 0, Json.Stringify(g), Nothing)
    End Function

    ''' <summary>Makes a game variable of a name saved with as/local/let: declares it, saves it right after every op that
    ''' saves it locally (not inside forEach/repeat, whose names live only in their loop), and empties it at the start
    ''' of each round. Returns how many places changed.</summary>
    ''' <summary>Card types written by name in expressions ("typeOf(by) == 'guard'", "c.type == 'Guard'") become their
    ''' ids ('c1_guard'). Returns what changed, in words.</summary>
    Public Shared Function FixCardTypeNames(g As Dictionary(Of String, Object)) As List(Of String)
        Dim done As New List(Of String)
        Dim cards = If(Json.Arr(Json.GetV(g, "cards")), New List(Of Object)).Select(Function(o) Json.Obj(o)).Where(Function(c) c IsNot Nothing AndAlso Json.Str(c, "id") <> "").ToList()
        If cards.Count = 0 Then Return done
        ' piece types are types too: they are never changed into card ids
        Dim ids = New HashSet(Of String)(cards.Select(Function(c) Json.Str(c, "id")).Concat(If(Json.Arr(Json.GetV(g, "pieces")), New List(Of Object)).Select(Function(o) Json.Str(Json.Obj(o), "id"))), StringComparer.Ordinal)
        Dim norm = Function(x As String) Regex.Replace(If(x, "").ToLowerInvariant(), "[^a-z0-9]+", "")
        Dim resolve = Function(lit As String) As String
                          If ids.Contains(lit) Then Return Nothing
                          Dim n = norm(lit)
                          If n = "" Then Return Nothing
                          Dim hits = cards.Where(Function(c)
                                                     Dim nm = Json.GetV(c, "name")
                                                     Dim en = If(TypeOf nm Is String, CStr(nm), Json.Str(Json.Obj(nm), "en"))
                                                     Dim cid = Json.Str(c, "id")
                                                     Return norm(en) = n OrElse norm(Regex.Replace(cid, "^c\d+_", "")) = n OrElse norm(cid) = n
                                                 End Function).ToList()
                          Return If(hits.Count = 1, Json.Str(hits(0), "id"), Nothing)
                      End Function
        Dim pats = {"((?:\.type|\.t|typeOf\([^()]*\))\s*(?:==|!=)\s*)'([^']*)'", "'([^']*)'(\s*(?:==|!=)\s*(?:[A-Za-z_$][\w$]*\.type\b|typeOf\())"}
        Dim fixStr = Function(s As String) As String
                         Dim r = Regex.Replace(s, pats(0), Function(m)
                                                              Dim t = resolve(m.Groups(2).Value)
                                                              If t Is Nothing Then Return m.Value
                                                              done.Add("'" & m.Groups(2).Value & "' → '" & t & "'")
                                                              Return m.Groups(1).Value & "'" & t & "'"
                                                          End Function)
                         Return Regex.Replace(r, pats(1), Function(m)
                                                              Dim t = resolve(m.Groups(1).Value)
                                                              If t Is Nothing Then Return m.Value
                                                              done.Add("'" & m.Groups(1).Value & "' → '" & t & "'")
                                                              Return "'" & t & "'" & m.Groups(2).Value
                                                          End Function)
                     End Function
        Dim walk As Action(Of Object) = Nothing
        walk = Sub(node As Object)
                   Dim d = Json.Obj(node)
                   If d IsNot Nothing Then
                       For Each k In d.Keys.ToList()
                           If TypeOf d(k) Is String Then
                               If k <> "id" Then d(k) = fixStr(CStr(d(k)))
                           Else
                               walk(d(k))
                           End If
                       Next
                       Return
                   End If
                   Dim l = Json.Arr(node)
                   If l Is Nothing Then Return
                   For i = 0 To l.Count - 1
                       If TypeOf l(i) Is String Then l(i) = fixStr(CStr(l(i))) Else walk(l(i))
                   Next
               End Sub
        walk(g)
        Return done.Distinct().ToList()
    End Function

    Friend Shared Function PromoteToGameVar(g As Dictionary(Of String, Object), nm As String) As Integer
        Dim n = 0
        Dim walk As Action(Of Object) = Nothing
        walk = Sub(v As Object)
                   Dim l = Json.Arr(v)
                   If l IsNot Nothing Then
                       Dim i = 0
                       While i < l.Count
                           Dim d = Json.Obj(l(i))
                           If d IsNot Nothing Then
                               Dim op = Json.Str(d, "op")
                               Dim saves = (Json.Str(d, "as") = nm AndAlso op <> "forEach" AndAlso op <> "repeat") OrElse Json.Str(d, "local") = nm OrElse (op = "let" AndAlso Json.Str(d, "name") = nm)
                               If saves Then
                                   Dim nextD = If(i + 1 < l.Count, Json.Obj(l(i + 1)), Nothing)
                                   If Not (nextD IsNot Nothing AndAlso Json.Str(nextD, "op") = "set" AndAlso Json.Str(nextD, "var") = nm) Then
                                       l.Insert(i + 1, Json.NewObj("op", "set", "var", nm, "value", nm))
                                       n += 1
                                       i += 1
                                   End If
                               End If
                           End If
                           walk(l(i))
                           i += 1
                       End While
                       Return
                   End If
                   Dim dd = Json.Obj(v)
                   If dd IsNot Nothing Then
                       For Each k In dd.Keys.ToList() : walk(dd(k)) : Next
                   End If
               End Sub
        walk(g)
        If n = 0 Then Return 0
        Dim vars = Json.Obj(Json.GetV(g, "vars"))
        If vars Is Nothing Then vars = New Dictionary(Of String, Object) : g("vars") = vars
        If Not vars.ContainsKey(nm) Then vars(nm) = Nothing
        ' a choice belongs to its round: start every round without it
        Dim rnd = Json.Obj(Json.GetV(g, "round"))
        If rnd IsNot Nothing Then
            Dim rs = Json.Arr(Json.GetV(rnd, "setup"))
            If rs Is Nothing Then rs = New List(Of Object) : rnd("setup") = rs
            rs.Insert(0, Json.NewObj("op", "set", "var", nm, "value", "null"))
        End If
        Return n
    End Function

    ''' <summary>The one known word close to the wrong one (same apart from capitals, or 1–2 letters different for longer
    ''' words). Nothing when there is none or more than one.</summary>
    Public Shared Function Closest(bad As String, known As IEnumerable(Of String)) As String
        Dim k = known.Where(Function(x) x <> bad AndAlso x <> "").Distinct().ToList()
        Dim same = k.Where(Function(x) String.Equals(x, bad, StringComparison.OrdinalIgnoreCase)).ToList()
        If same.Count = 1 Then Return same(0)
        Dim maxD = If(bad.Length <= 3, 0, If(bad.Length <= 5, 1, 2))
        If maxD = 0 Then Return Nothing
        Dim scored = k.Select(Function(x) New With {.W = x, .D = Distance(bad.ToLowerInvariant(), x.ToLowerInvariant())}).Where(Function(x) x.D <= maxD).ToList()
        If scored.Count = 0 Then Return Nothing
        Dim best = scored.Min(Function(x) x.D)
        Dim top = scored.Where(Function(x) x.D = best).ToList()
        Return If(top.Count = 1, top(0).W, Nothing)
    End Function

    Friend Shared Function Distance(a As String, b As String) As Integer
        Dim d(a.Length, b.Length) As Integer
        For i = 0 To a.Length : d(i, 0) = i : Next
        For j = 0 To b.Length : d(0, j) = j : Next
        For i = 1 To a.Length
            For j = 1 To b.Length
                Dim c = If(a(i - 1) = b(j - 1), 0, 1)
                d(i, j) = Math.Min(Math.Min(d(i - 1, j) + 1, d(i, j - 1) + 1), d(i - 1, j - 1) + c)
                ' two letters swapped counts as one mistake
                If i > 1 AndAlso j > 1 AndAlso a(i - 1) = b(j - 2) AndAlso a(i - 2) = b(j - 1) Then d(i, j) = Math.Min(d(i, j), d(i - 2, j - 2) + 1)
            Next
        Next
        Return d(a.Length, b.Length)
    End Function

    ' keys whose text is never an expression (names shown to players, ids, files…)
    Private Shared ReadOnly NotExpr As String() = {"id", "op", "name", "label", "title", "text", "image", "rule", "el", "en", "format", "as", "local", "var",
                                                   "proc", "event", "kind", "scope", "show", "sound", "icon", "type", "cover", "cardBack", "background", "script", "rulebook", "rulesText", "theme"}

    ''' <summary>Replaces the bare name in expression texts (not inside quotes, not after a dot). Returns how many texts changed.</summary>
    Private Shared Function ReplaceInExpressions(node As Object, bad As String, good As String, Optional key As String = "", Optional literal As Boolean = False) As Integer
        Dim n = 0
        Dim d = Json.Obj(node)
        If d IsNot Nothing Then
            For Each k In d.Keys.ToList()
                Dim v = d(k)
                If TypeOf v Is String Then
                    If NotExpr.Contains(k) Then Continue For
                    Dim s = CStr(v)
                    Dim r = If(literal, s.Replace(bad, good), ReplaceName(s, bad, good))
                    If r <> s Then d(k) = r : n += 1
                Else
                    n += ReplaceInExpressions(v, bad, good, k, literal)
                End If
            Next
            Return n
        End If
        Dim l = Json.Arr(node)
        If l IsNot Nothing Then
            For i = 0 To l.Count - 1
                If TypeOf l(i) Is String Then
                    If NotExpr.Contains(key) Then Continue For
                    Dim s = CStr(l(i))
                    Dim r = If(literal, s.Replace(bad, good), ReplaceName(s, bad, good))
                    If r <> s Then l(i) = r : n += 1
                Else
                    n += ReplaceInExpressions(l(i), bad, good, key, literal)
                End If
            Next
        End If
        Return n
    End Function

    Private Shared Function ReplaceName(s As String, bad As String, good As String) As String
        ' split into quoted and unquoted parts; only the unquoted parts change
        Dim parts = Regex.Split(s, "('[^']*'|""[^""]*"")")
        For i = 0 To parts.Length - 1
            If parts(i).StartsWith("'") OrElse parts(i).StartsWith("""") Then Continue For
            parts(i) = Regex.Replace(parts(i), "(?<![\w$.])" & Regex.Escape(bad) & "(?![\w$])(?!\s*\()", good.Replace("$", "$$"))
        Next
        Return String.Concat(parts)
    End Function

    ''' <summary>Replaces text values that are exactly `bad` (optionally only under one key). Returns how many.</summary>
    Private Shared Function ReplaceValues(node As Object, bad As String, good As String, Optional onlyKey As String = Nothing) As Integer
        Dim n = 0
        Dim d = Json.Obj(node)
        If d IsNot Nothing Then
            For Each k In d.Keys.ToList()
                Dim v = d(k)
                If TypeOf v Is String Then
                    If CStr(v) = bad AndAlso (onlyKey Is Nothing OrElse k = onlyKey) AndAlso k <> "id" Then d(k) = good : n += 1
                Else
                    n += ReplaceValues(v, bad, good, onlyKey)
                End If
            Next
            Return n
        End If
        Dim l = Json.Arr(node)
        If l IsNot Nothing Then
            For i = 0 To l.Count - 1
                If TypeOf l(i) Is String Then
                    If onlyKey Is Nothing AndAlso CStr(l(i)) = bad Then l(i) = good : n += 1
                Else
                    n += ReplaceValues(l(i), bad, good, onlyKey)
                End If
            Next
        End If
        Return n
    End Function
End Class
