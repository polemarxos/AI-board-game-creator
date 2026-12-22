Option Strict On
Option Infer On
Imports System.IO
Imports System.Net.Http
Imports System.Text
Imports System.Threading
Imports System.Threading.Tasks

''' <summary>Talks to a local Ollama server (http://localhost:11434). Nothing leaves your computer.</summary>
Public Class OllamaClient
    Private ReadOnly http As HttpClient
    Public BaseUrl As String

    Public Sub New(url As String)
        BaseUrl = url.TrimEnd("/"c)
        http = New HttpClient() With {.Timeout = Timeout.InfiniteTimeSpan}
    End Sub

    Public Async Function Models() As Task(Of List(Of String))
        Using cts As New CancellationTokenSource(TimeSpan.FromSeconds(6))
            Dim r = Await http.GetAsync(BaseUrl & "/api/tags", cts.Token)
            r.EnsureSuccessStatusCode()
            Dim d = Json.Obj(Json.Parse(Await r.Content.ReadAsStringAsync()))
            Return Json.Arr(Json.GetV(d, "models")).Select(Function(m) Json.Str(Json.Obj(m), "name")).Where(Function(n) n <> "").OrderBy(Function(n) n).ToList()
        End Using
    End Function

    ''' <summary>Streams a chat answer. onToken gets each piece of text as it arrives. jsonMode asks Ollama for valid JSON.</summary>
    Public Async Function Chat(model As String, system As String, user As String, numCtx As Integer, jsonMode As Boolean,
                               onToken As Action(Of String), ct As CancellationToken) As Task(Of String)
        Dim msgs As New List(Of Object) From {Json.NewObj("role", "system", "content", system), Json.NewObj("role", "user", "content", user)}
        Dim body = Json.NewObj("model", model, "messages", msgs, "stream", True,
                               "options", Json.NewObj("num_ctx", CDbl(numCtx), "temperature", 0.2))
        If jsonMode Then body("format") = "json"
        Using req As New HttpRequestMessage(HttpMethod.Post, BaseUrl & "/api/chat")
            req.Content = New StringContent(Json.Stringify(body, False), Encoding.UTF8, "application/json")
            Using resp = Await http.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, ct)
                If Not resp.IsSuccessStatusCode Then Throw New Exception("Ollama answered " & CInt(resp.StatusCode) & ": " & Await resp.Content.ReadAsStringAsync())
                Dim sb As New StringBuilder()
                Using st = Await resp.Content.ReadAsStreamAsync(), rd As New StreamReader(st, Encoding.UTF8)
                    While True
                        ct.ThrowIfCancellationRequested()
                        Dim line = Await rd.ReadLineAsync()
                        If line Is Nothing Then Exit While
                        If line.Trim() = "" Then Continue While
                        Dim d = Json.Obj(Json.Parse(line))
                        Dim err = Json.Str(d, "error")
                        If err <> "" Then Throw New Exception("Ollama: " & err)
                        Dim m = Json.Obj(Json.GetV(d, "message"))
                        Dim piece = Json.Str(m, "content")
                        If piece <> "" Then sb.Append(piece) : onToken?.Invoke(piece)
                        If TypeOf Json.GetV(d, "done") Is Boolean AndAlso CBool(Json.GetV(d, "done")) Then Exit While
                    End While
                End Using
                Return sb.ToString()
            End Using
        End Using
    End Function

    ''' <summary>Asks a vision model about a picture (images as base64 PNG/JPEG). Returns the whole answer.</summary>
    Public Async Function Look(model As String, question As String, imageFile As String, jsonMode As Boolean, ct As CancellationToken) As Task(Of String)
        Dim b64 = Convert.ToBase64String(File.ReadAllBytes(imageFile))
        Dim msg = Json.NewObj("role", "user", "content", question, "images", New List(Of Object) From {b64})
        Dim body = Json.NewObj("model", model, "messages", New List(Of Object) From {msg}, "stream", False, "options", Json.NewObj("temperature", 0.1, "num_ctx", 4096.0))
        If jsonMode Then body("format") = "json"
        Using req As New HttpRequestMessage(HttpMethod.Post, BaseUrl & "/api/chat")
            req.Content = New StringContent(Json.Stringify(body, False), Encoding.UTF8, "application/json")
            Using resp = Await http.SendAsync(req, ct)
                Dim txt = Await resp.Content.ReadAsStringAsync()
                If Not resp.IsSuccessStatusCode Then Throw New Exception("Ollama answered " & CInt(resp.StatusCode) & ": " & txt)
                Return Json.Str(Json.Obj(Json.GetV(Json.Obj(Json.Parse(txt)), "message")), "content")
            End Using
        End Using
    End Function

    ''' <summary>True when the model can look at pictures (asks Ollama; falls back to the model name).</summary>
    Public Async Function CanSee(model As String) As Task(Of Boolean)
        Try
            Using req As New HttpRequestMessage(HttpMethod.Post, BaseUrl & "/api/show")
                req.Content = New StringContent(Json.Stringify(Json.NewObj("model", model), False), Encoding.UTF8, "application/json")
                Using cts As New CancellationTokenSource(TimeSpan.FromSeconds(10))
                    Using resp = Await http.SendAsync(req, cts.Token)
                        Dim d = Json.Obj(Json.Parse(Await resp.Content.ReadAsStringAsync()))
                        Dim caps = Json.Arr(Json.GetV(d, "capabilities"))
                        If caps IsNot Nothing Then Return caps.Any(Function(c) CStr(c) = "vision")
                    End Using
                End Using
            End Using
        Catch
        End Try
        Dim n = model.ToLowerInvariant()
        Return {"llava", "vision", "-vl", "vl:", "gemma3", "minicpm-v", "moondream", "bakllava", "qwen2.5vl", "llama4", "mistral-small3.1", "granite3.2-vision"}.Any(Function(k) n.Contains(k))
    End Function

    ''' <summary>Pulls the JSON object out of a model answer (removes ``` fences and text around it).</summary>
    Public Shared Function ExtractJson(answer As String) As String
        Dim s = answer.Trim()
        Dim fence = s.IndexOf("```")
        If fence >= 0 Then
            Dim nl = s.IndexOf(vbLf, fence)
            Dim close = s.IndexOf("```", Math.Max(nl, fence + 3))
            If nl > 0 AndAlso close > nl Then s = s.Substring(nl + 1, close - nl - 1)
        End If
        Dim a = s.IndexOf("{"c), b = s.LastIndexOf("}"c)
        If a >= 0 AndAlso b > a Then s = s.Substring(a, b - a + 1)
        Return s
    End Function
End Class

''' <summary>Builds the prompts that turn a rulebook into a game definition.</summary>
Public NotInheritable Class RulesPrompt
    Private Sub New()
    End Sub

    Public Shared Function FormatReference() As String
        Dim f = Path.Combine(AppSettings.AppDir, "docs", "RULES-FORMAT.md")
        If Not File.Exists(f) Then Return "(RULES-FORMAT.md is missing next to the program)"
        ' the rule-test section is for people editing rule-tests.json; the AI that writes rules does not need it
        Return Text.RegularExpressions.Regex.Replace(File.ReadAllText(f), "(?ms)^## Rule tests\r?\n.*?(?=^## )", "")
    End Function

    Public Shared Function Example() As String
        Dim f = Path.Combine(AppSettings.AppDir, "Samples", "love-letter-classic.json")
        If Not File.Exists(f) Then Return ""
        ' without the spaces of the pretty file: about a third shorter for the AI
        Try
            Return Json.Stringify(Json.Parse(File.ReadAllText(f)), False)
        Catch
            Return File.ReadAllText(f)
        End Try
    End Function

    ''' <summary>The instructions and the format reference; withExample = also the complete Love Letter game (left out where
    ''' smaller, better-matched examples are given, to keep the question short).</summary>
    Public Shared Function SystemPrompt(Optional withExample As Boolean = True) As String
        Return "You are an expert board game designer and programmer. You turn board game rulebooks into game definitions " &
               "for a rules engine. The definition is ONE JSON object in the format described below. Follow the format exactly: " &
               "only the ops, fields and expression functions it lists exist. Use short lower-case ids. Give every text both " &
               "English (""en"") and Greek (""el""). Model every rule from the rulebook that can be played on a phone: setup, " &
               "turn structure, every card effect, scoring, end of game, player-count differences. Where the rulebook is silent, " &
               "choose the most common interpretation and add a log message or keep it simple. Add ""bot"" hints to choices where " &
               "a simple score helps the computer players. Output only the JSON, no explanations." & vbLf & vbLf &
               "=== FORMAT REFERENCE ===" & vbLf & FormatReference() &
               If(withExample, vbLf & vbLf & "=== COMPLETE EXAMPLE (Love Letter) ===" & vbLf & Example(), "")
    End Function

    ''' <summary>Rulebook text, trimmed to fit the model's context (about 3.5 characters per token, leaving room for the answer).</summary>
    Public Shared Function Draft(gameName As String, rulebook As String, cardHints As String, notes As String, numCtx As Integer) As String
        Dim budget = Math.Max(6000, CInt(numCtx * 3.5) - SystemPrompt().Length - 24000)
        Dim rb = rulebook
        Dim cut = False
        If rb.Length > budget Then rb = rb.Substring(0, budget) : cut = True
        Dim sb As New StringBuilder()
        sb.AppendLine("Write the complete game definition for the board game """ & gameName & """.")
        If notes <> "" Then sb.AppendLine().AppendLine("Notes from the designer (follow them):").AppendLine(notes)
        If cardHints <> "" Then sb.AppendLine().AppendLine("Card images already prepared (use these ids and image paths when they match):").AppendLine(cardHints)
        sb.AppendLine().AppendLine("=== RULEBOOK TEXT ===").AppendLine(rb)
        If cut Then sb.AppendLine("[… the rulebook was cut here to fit the model; model the rules above and keep the rest simple]")
        sb.AppendLine().AppendLine("Now output the JSON game definition.")
        Return sb.ToString()
    End Function

    Public Shared Function Fix(current As String, problems As String, notes As String) As String
        Return "This game definition has problems. Fix all of them and output the complete corrected JSON (only the JSON)." & vbLf &
               If(notes <> "", vbLf & "Designer notes: " & notes & vbLf, "") &
               vbLf & "=== PROBLEMS ===" & vbLf & problems & vbLf & vbLf & "=== CURRENT DEFINITION ===" & vbLf & current
    End Function

    Public Shared Function Change(current As String, request As String) As String
        Return "Change this game definition as requested and output the complete new JSON (only the JSON)." & vbLf & vbLf &
               "=== REQUEST ===" & vbLf & request & vbLf & vbLf & "=== CURRENT DEFINITION ===" & vbLf & current
    End Function
End Class
