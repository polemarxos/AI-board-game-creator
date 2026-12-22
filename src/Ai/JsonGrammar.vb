Option Strict On
Option Infer On
Imports System.Text

''' <summary>Makes GBNF grammars for llama.cpp so the built-in AI can only answer with valid JSON
''' (any JSON object, or one that follows a simple JSON Schema: object/array/string/number/integer/boolean/enum).</summary>
Public NotInheritable Class JsonGrammar
    Private Sub New()
    End Sub

    Private Const Base As String =
        "ws ::= [ \t\n]{0,20}" & vbLf &
        "char ::= [^""\\\x7F\x00-\x1F] | ""\\"" ( [""\\/bfnrt] | ""u"" [0-9a-fA-F]{4} )" & vbLf &
        "string ::= ""\"""" char* ""\"""" ws" & vbLf &
        "number ::= ""-""? ( [0-9] | [1-9] [0-9]{1,15} ) ( ""."" [0-9]{1,10} )? ( [eE] [-+]? [0-9]{1,4} )? ws" & vbLf &
        "integer ::= ""-""? ( [0-9] | [1-9] [0-9]{1,15} ) ws" & vbLf &
        "boolean ::= ( ""true"" | ""false"" ) ws" & vbLf &
        "null ::= ""null"" ws" & vbLf &
        "value ::= object | array | string | number | boolean | null" & vbLf &
        "object ::= ""{"" ws ( string "":"" ws value ( "","" ws string "":"" ws value )* )? ""}"" ws" & vbLf &
        "array ::= ""["" ws ( value ( "","" ws value )* )? ""]"" ws" & vbLf

    ''' <summary>Any JSON object.</summary>
    Public Shared ReadOnly Property AnyObject As String
        Get
            Return "root ::= object" & vbLf & Base
        End Get
    End Property

    ''' <summary>A grammar for a JSON Schema (subset). Unknown parts fall back to "any value".</summary>
    Public Shared Function FromSchema(schemaJson As String) As String
        Dim schema = Json.Obj(Json.Parse(schemaJson))
        Dim rules As New List(Of String)
        Dim counter = 0
        Dim root = RuleFor(schema, rules, counter)
        Dim sb As New StringBuilder()
        sb.Append("root ::= ").Append(root).Append(vbLf)
        For Each r In rules : sb.Append(r).Append(vbLf) : Next
        sb.Append(Base)
        Return sb.ToString()
    End Function

    Private Shared Function Lit(s As String) As String
        ' a quoted GBNF literal of the JSON text s
        Return """" & s.Replace("\", "\\").Replace("""", "\""") & """"
    End Function

    Private Shared Function RuleFor(s As Dictionary(Of String, Object), rules As List(Of String), ByRef counter As Integer) As String
        If s Is Nothing Then Return "value"
        Dim en = Json.Arr(Json.GetV(s, "enum"))
        If en IsNot Nothing AndAlso en.Count > 0 Then
            Return "( " & String.Join(" | ", en.Select(Function(v) Lit(Json.Stringify(v, False)))) & " ) ws"
        End If
        Dim t = TryCast(Json.GetV(s, "type"), String)
        Select Case t
            Case "string"
                ' a length limit stops small models from writing on and on
                Dim ml = CInt(Json.Num(s, "maxLength", 0))
                If ml > 0 Then Return """\"""" char{0," & Math.Min(1000, ml) & "} ""\"""" ws"
                Return "string"
            Case "number" : Return "number"
            Case "integer" : Return "integer"
            Case "boolean" : Return "boolean"
            Case "array"
                Dim item = RuleFor(Json.Obj(Json.GetV(s, "items")), rules, counter)
                counter += 1
                Dim name = "arr" & counter
                ' a limit stops small models from repeating list items forever
                Dim maxItems = CInt(Json.Num(s, "maxItems", 80))
                rules.Add(name & " ::= ""["" ws ( " & item & " ( "","" ws " & item & " ){0," & Math.Max(0, Math.Min(150, maxItems - 1)) & "} )? ""]"" ws")
                Return name
            Case "object"
                Dim props = Json.Obj(Json.GetV(s, "properties"))
                If props Is Nothing OrElse props.Count = 0 Then Return "object"
                ' every listed property, in order (the AI fills all of them; that is what we want)
                Dim parts As New List(Of String)
                For Each kv In props
                    Dim r = RuleFor(Json.Obj(kv.Value), rules, counter)
                    parts.Add(Lit(Json.QuoteStr(kv.Key)) & " ws "":"" ws " & r)
                Next
                counter += 1
                Dim name = "obj" & counter
                rules.Add(name & " ::= ""{"" ws " & String.Join(" "","" ws ", parts) & " ""}"" ws")
                Return name
            Case Else
                Return "value"
        End Select
    End Function
End Class
