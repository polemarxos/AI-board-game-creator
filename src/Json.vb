Option Strict On
Option Infer On
Imports System.Globalization
Imports System.Text

''' <summary>Small JSON reader/writer. Objects are Dictionary(Of String, Object) (insertion order kept),
''' arrays are List(Of Object), numbers are Double, plus String, Boolean and Nothing.</summary>
Public NotInheritable Class Json
    Private Sub New()
    End Sub

    Public Class JsonError
        Inherits Exception
        Public ReadOnly Property Line As Integer
        Public ReadOnly Property Column As Integer
        Public Sub New(msg As String, line As Integer, col As Integer)
            MyBase.New(msg & " (line " & line & ", column " & col & ")")
            Me.Line = line : Me.Column = col
        End Sub
    End Class

    Public Shared Function Parse(text As String) As Object
        Dim p As New Parser(text)
        p.Ws()
        Dim v = p.Value()
        p.Ws()
        If p.Pos < text.Length Then p.Fail("Unexpected text after the end")
        Return v
    End Function

    Private Class Parser
        Private ReadOnly s As String
        Public Pos As Integer
        Public Sub New(t As String)
            s = If(t, "")
            If s.Length > 0 AndAlso s(0) = ChrW(&HFEFF) Then Pos = 1
        End Sub
        Public Sub Fail(msg As String)
            Dim line = 1, col = 1
            For i = 0 To Math.Min(Pos, s.Length) - 1
                If s(i) = vbLf(0) Then line += 1 : col = 1 Else col += 1
            Next
            Throw New JsonError(msg, line, col)
        End Sub
        Public Sub Ws()
            While Pos < s.Length
                Dim c = s(Pos)
                If c = " "c OrElse c = vbTab(0) OrElse c = vbCr(0) OrElse c = vbLf(0) Then
                    Pos += 1
                ElseIf c = "/"c AndAlso Pos + 1 < s.Length AndAlso s(Pos + 1) = "/"c Then
                    While Pos < s.Length AndAlso s(Pos) <> vbLf(0) : Pos += 1 : End While
                Else
                    Exit While
                End If
            End While
        End Sub
        Public Function Value() As Object
            If Pos >= s.Length Then Fail("Unexpected end of text")
            Dim c = s(Pos)
            Select Case c
                Case "{"c : Return Obj()
                Case "["c : Return Arr()
                Case """"c : Return Str()
                Case "t"c : Word("true") : Return True
                Case "f"c : Word("false") : Return False
                Case "n"c : Word("null") : Return Nothing
                Case Else
                    If c = "-"c OrElse Char.IsDigit(c) Then Return Num()
                    Fail("Unexpected character '" & c & "'")
            End Select
            Return Nothing
        End Function
        Private Sub Word(w As String)
            If String.CompareOrdinal(s, Pos, w, 0, w.Length) <> 0 Then Fail("Expected " & w)
            Pos += w.Length
        End Sub
        Private Function Num() As Object
            Dim st = Pos
            If s(Pos) = "-"c Then Pos += 1
            While Pos < s.Length AndAlso ("0123456789.eE+-".IndexOf(s(Pos)) >= 0) : Pos += 1 : End While
            Dim d As Double
            If Not Double.TryParse(s.Substring(st, Pos - st), NumberStyles.Float, CultureInfo.InvariantCulture, d) Then Fail("Bad number")
            Return d
        End Function
        Private Function Str() As String
            Pos += 1
            Dim sb As New StringBuilder()
            While True
                If Pos >= s.Length Then Fail("Unclosed string")
                Dim c = s(Pos) : Pos += 1
                If c = """"c Then Exit While
                If c = "\"c Then
                    If Pos >= s.Length Then Fail("Bad escape")
                    Dim e = s(Pos) : Pos += 1
                    Select Case e
                        Case "n"c : sb.Append(vbLf)
                        Case "r"c : sb.Append(vbCr)
                        Case "t"c : sb.Append(vbTab)
                        Case "b"c : sb.Append(ChrW(8))
                        Case "f"c : sb.Append(ChrW(12))
                        Case "u"c
                            If Pos + 4 > s.Length Then Fail("Bad \u escape")
                            sb.Append(ChrW(Integer.Parse(s.Substring(Pos, 4), NumberStyles.HexNumber)))
                            Pos += 4
                        Case Else : sb.Append(e)
                    End Select
                ElseIf c = vbLf(0) Then
                    Fail("Line break inside a string")
                Else
                    sb.Append(c)
                End If
            End While
            Return sb.ToString()
        End Function
        Private Function Arr() As List(Of Object)
            Pos += 1
            Dim L As New List(Of Object)
            Ws()
            If Pos < s.Length AndAlso s(Pos) = "]"c Then Pos += 1 : Return L
            While True
                Ws() : L.Add(Value()) : Ws()
                If Pos >= s.Length Then Fail("Unclosed array")
                If s(Pos) = ","c Then
                    Pos += 1 : Ws()
                    If Pos < s.Length AndAlso s(Pos) = "]"c Then Pos += 1 : Return L ' trailing comma
                    Continue While
                End If
                If s(Pos) = "]"c Then Pos += 1 : Return L
                Fail("Expected , or ]")
            End While
            Return L
        End Function
        Private Function Obj() As Dictionary(Of String, Object)
            Pos += 1
            Dim D As New Dictionary(Of String, Object)
            Ws()
            If Pos < s.Length AndAlso s(Pos) = "}"c Then Pos += 1 : Return D
            While True
                Ws()
                If Pos >= s.Length OrElse s(Pos) <> """"c Then Fail("Expected a property name in quotes")
                Dim k = Str() : Ws()
                If Pos >= s.Length OrElse s(Pos) <> ":"c Then Fail("Expected :")
                Pos += 1 : Ws()
                D(k) = Value() : Ws()
                If Pos >= s.Length Then Fail("Unclosed object")
                If s(Pos) = ","c Then
                    Pos += 1 : Ws()
                    If Pos < s.Length AndAlso s(Pos) = "}"c Then Pos += 1 : Return D
                    Continue While
                End If
                If s(Pos) = "}"c Then Pos += 1 : Return D
                Fail("Expected , or }")
            End While
            Return D
        End Function
    End Class

    Public Shared Function Stringify(v As Object, Optional indent As Boolean = True) As String
        Dim sb As New StringBuilder()
        Write(sb, v, If(indent, 0, -1))
        Return sb.ToString()
    End Function

    Private Shared Sub Write(sb As StringBuilder, v As Object, lvl As Integer)
        If v Is Nothing Then sb.Append("null") : Return
        If TypeOf v Is String Then Quote(sb, DirectCast(v, String)) : Return
        If TypeOf v Is Boolean Then sb.Append(If(DirectCast(v, Boolean), "true", "false")) : Return
        If TypeOf v Is Double OrElse TypeOf v Is Integer OrElse TypeOf v Is Long OrElse TypeOf v Is Single OrElse TypeOf v Is Decimal Then
            Dim d = Convert.ToDouble(v, CultureInfo.InvariantCulture)
            If Double.IsNaN(d) OrElse Double.IsInfinity(d) Then sb.Append("0") Else sb.Append(d.ToString("R", CultureInfo.InvariantCulture))
            Return
        End If
        Dim nl = lvl >= 0
        If TypeOf v Is Dictionary(Of String, Object) Then
            Dim d = DirectCast(v, Dictionary(Of String, Object))
            If d.Count = 0 Then sb.Append("{}") : Return
            ' short objects on one line
            If nl AndAlso IsSimple(d) Then Write(sb, v, -1) : Return
            sb.Append("{")
            Dim first = True
            For Each kv In d
                If Not first Then sb.Append(",")
                first = False
                If nl Then sb.Append(vbLf).Append(New String(" "c, (lvl + 1) * 2))
                Quote(sb, kv.Key) : sb.Append(If(nl, ": ", ":"))
                Write(sb, kv.Value, If(nl, lvl + 1, -1))
            Next
            If nl Then sb.Append(vbLf).Append(New String(" "c, lvl * 2))
            sb.Append("}")
            Return
        End If
        If TypeOf v Is IEnumerable(Of Object) Then
            Dim L = DirectCast(v, IEnumerable(Of Object)).ToList()
            If L.Count = 0 Then sb.Append("[]") : Return
            Dim simple = L.All(Function(x) x Is Nothing OrElse TypeOf x Is String OrElse TypeOf x Is Double OrElse TypeOf x Is Boolean)
            sb.Append("[")
            For i = 0 To L.Count - 1
                If i > 0 Then sb.Append(If(simple AndAlso nl, ", ", ","))
                If nl AndAlso Not simple Then sb.Append(vbLf).Append(New String(" "c, (lvl + 1) * 2))
                Write(sb, L(i), If(nl, lvl + 1, -1))
            Next
            If nl AndAlso Not simple Then sb.Append(vbLf).Append(New String(" "c, lvl * 2))
            sb.Append("]")
            Return
        End If
        Quote(sb, v.ToString())
    End Sub

    Private Shared Function IsSimple(d As Dictionary(Of String, Object)) As Boolean
        If d.Count > 4 Then Return False
        Dim len = 0
        For Each kv In d
            If kv.Value IsNot Nothing AndAlso Not (TypeOf kv.Value Is String OrElse TypeOf kv.Value Is Double OrElse TypeOf kv.Value Is Boolean) Then Return False
            len += kv.Key.Length + If(kv.Value Is Nothing, 4, kv.Value.ToString().Length) + 6
        Next
        Return len < 90
    End Function

    Public Shared Sub Quote(sb As StringBuilder, s As String)
        sb.Append(""""c)
        For Each c In s
            Select Case c
                Case """"c : sb.Append("\""")
                Case "\"c : sb.Append("\\")
                Case vbLf(0) : sb.Append("\n")
                Case vbCr(0) : sb.Append("\r")
                Case vbTab(0) : sb.Append("\t")
                Case Else
                    If AscW(c) < 32 Then sb.Append("\u").Append(AscW(c).ToString("x4")) Else sb.Append(c)
            End Select
        Next
        sb.Append(""""c)
    End Sub

    Public Shared Function QuoteStr(s As String) As String
        Dim sb As New StringBuilder() : Quote(sb, s) : Return sb.ToString()
    End Function

    ' ---- convenient access ----
    Public Shared Function Obj(v As Object) As Dictionary(Of String, Object)
        Return TryCast(v, Dictionary(Of String, Object))
    End Function
    Public Shared Function Arr(v As Object) As List(Of Object)
        Return TryCast(v, List(Of Object))
    End Function
    Public Shared Function GetV(d As Dictionary(Of String, Object), key As String) As Object
        If d Is Nothing Then Return Nothing
        Dim v As Object = Nothing
        If d.TryGetValue(key, v) Then Return v
        Return Nothing
    End Function
    Public Shared Function Str(d As Dictionary(Of String, Object), key As String, Optional def As String = "") As String
        Dim v = GetV(d, key)
        If v Is Nothing Then Return def
        If TypeOf v Is Dictionary(Of String, Object) Then
            ' a translated text: take English or the first language
            Dim t = DirectCast(v, Dictionary(Of String, Object))
            Dim en = GetV(t, "en")
            If en IsNot Nothing Then Return en.ToString()
            Return If(t.Values.FirstOrDefault()?.ToString(), def)
        End If
        If TypeOf v Is Double Then Return DirectCast(v, Double).ToString(CultureInfo.InvariantCulture)
        Return v.ToString()
    End Function
    Public Shared Function Num(d As Dictionary(Of String, Object), key As String, Optional def As Double = 0) As Double
        Dim v = GetV(d, key)
        If TypeOf v Is Double Then Return DirectCast(v, Double)
        Dim r As Double
        If v IsNot Nothing AndAlso Double.TryParse(v.ToString(), NumberStyles.Float, CultureInfo.InvariantCulture, r) Then Return r
        Return def
    End Function
    Public Shared Function NewObj(ParamArray kv() As Object) As Dictionary(Of String, Object)
        Dim d As New Dictionary(Of String, Object)
        For i = 0 To kv.Length - 2 Step 2
            d(CStr(kv(i))) = kv(i + 1)
        Next
        Return d
    End Function
End Class
