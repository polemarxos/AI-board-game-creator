Option Strict On
Option Infer On
Imports System.IO

''' <summary>Small tested rule examples, one per mechanic (docs/patterns.json, each taken from a sample game that passes the
''' computer tests). The AI gets the 2–3 that fit the card or rule it is writing: a small model copies a well-matched
''' example much better than it follows a long format description.</summary>
Public NotInheritable Class Patterns
    Private Sub New()
    End Sub

    Public Class Pattern
        Public Id, Title, From, Note As String
        Public Words As New List(Of String)
        Public Ops As String
        ''' <summary>Learned from one of the designer's own games (not shipped with the Studio).</summary>
        Public Learned As Boolean
    End Class

    Private Shared ReadOnly Property LearnedFile As String
        Get
            Return Path.Combine(AppSettings.DataDir, "learned-patterns.json")
        End Get
    End Property

    ''' <summary>Keeps a card rule that passed the computer tests as an example for later games (newest first, at most 150).</summary>
    Public Shared Sub Learn(title As String, words As IEnumerable(Of String), ops As Object, fromGame As String)
        Try
            Dim L As List(Of Object) = Nothing
            If File.Exists(LearnedFile) Then L = Json.Arr(Json.Parse(File.ReadAllText(LearnedFile)))
            If L Is Nothing Then L = New List(Of Object)
            L = L.Where(Function(o) Not (Json.Str(Json.Obj(o), "title") = title AndAlso Json.Str(Json.Obj(o), "from") = fromGame)).ToList()
            L.Insert(0, Json.NewObj("id", "learned-" & Guid.NewGuid().ToString("N").Substring(0, 8), "title", title, "from", fromGame,
                                    "words", words.Select(Function(w) CObj(w)).ToList(), "ops", ops, "learned", True))
            If L.Count > 150 Then L = L.Take(150).ToList()
            File.WriteAllText(LearnedFile, Json.Stringify(L, False))
            cache = Nothing
        Catch
        End Try
    End Sub

    ''' <summary>How many examples were learned so far.</summary>
    Public Shared Function LearnedCount() As Integer
        Return All().Where(Function(p) p.Learned).Count()
    End Function

    Private Shared cache As List(Of Pattern)

    Public Shared Function All() As List(Of Pattern)
        If cache IsNot Nothing Then Return cache
        Dim L As New List(Of Pattern)
        For Each f In {Path.Combine(AppSettings.AppDir, "docs", "patterns.json"), LearnedFile}
        Try
            If File.Exists(f) Then
                For Each o In If(Json.Arr(Json.Parse(File.ReadAllText(f))), New List(Of Object))
                    Dim d = Json.Obj(o)
                    If d Is Nothing Then Continue For
                    L.Add(New Pattern With {.Id = Json.Str(d, "id"), .Title = Json.Str(d, "title"), .From = Json.Str(d, "from"), .Note = Json.Str(d, "note"),
                          .Words = If(Json.Arr(Json.GetV(d, "words")), New List(Of Object)).Select(Function(x) Convert.ToString(x).ToLowerInvariant()).ToList(),
                          .Ops = Json.Stringify(Json.GetV(d, "ops"), False), .Learned = Json.GetV(d, "learned") IsNot Nothing})
                Next
            End If
        Catch
        End Try
        Next
        cache = L
        Return L
    End Function

    ''' <summary>The patterns that fit a text best (words of the pattern found in the text), at most n and about maxChars of ops.</summary>
    Public Shared Function ForText(text As String, Optional n As Integer = 3, Optional maxChars As Integer = 6000) As List(Of Pattern)
        Dim t = " " & If(text, "").ToLowerInvariant() & " "
        Dim scored = All().Select(Function(p) Tuple.Create(p, p.Words.Sum(Function(w) If(AutoBuilder.CountWord(t, w, 1) > 0, If(w.Contains(" "), 3, 2), 0)))).
            Where(Function(x) x.Item2 >= 2).OrderByDescending(Function(x) x.Item2).ToList()
        Dim res As New List(Of Pattern)
        Dim used = 0
        For Each x In scored
            If res.Count >= n Then Exit For
            If used + x.Item1.Ops.Length > maxChars AndAlso res.Count > 0 Then Continue For
            res.Add(x.Item1) : used += x.Item1.Ops.Length
        Next
        Return res
    End Function

    ''' <summary>The fitting patterns as a block for a prompt ("" when none fits).</summary>
    Public Shared Function Block(text As String, Optional n As Integer = 3, Optional maxChars As Integer = 6000) As String
        Dim ps = ForText(text, n, maxChars)
        If ps.Count = 0 Then Return ""
        Dim sb As New Text.StringBuilder()
        sb.AppendLine().AppendLine("=== TESTED EXAMPLES OF SIMILAR RULES (from working games: copy the way they are written, use this game's own names) ===")
        For Each p In ps
            sb.AppendLine("• " & p.Title & If(p.Note <> "", " — " & p.Note, "") & ":")
            sb.AppendLine(p.Ops)
        Next
        Return sb.ToString()
    End Function
End Class
