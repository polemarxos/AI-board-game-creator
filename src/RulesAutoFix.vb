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
        Dim pvars = If(Json.Obj(Json.GetV(g, "playerVars")), New Dictionary(Of String, Object)).Keys.ToList()
        Dim changed = 0

        ' 1. unknown bare names in expressions
        For Each m As Match In Regex.Matches(problems, "Unknown name '([^']+)'", RegexOptions.IgnoreCase)
            Dim bad = m.Groups(1).Value
            If names.Contains(bad) Then Continue For
            ' a player value used without a player: "tokens" → "me.tokens"
            Dim target = Closest(bad, names.Where(Function(x) Not {"true", "false", "null"}.Contains(x)))
            Dim repl As String = target
            If target Is Nothing Then
                Dim pv = Closest(bad, pvars)
                If pv IsNot Nothing Then repl = "me." & pv
            End If
            If repl Is Nothing Then Continue For
            Dim n = ReplaceInExpressions(g, bad, repl)
            If n > 0 Then changed += n : done.Add("'" & bad & "' → '" & repl & "' (" & n & " place" & If(n = 1, "", "s") & ")")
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
