Option Strict On
Option Infer On
Imports System.IO
Imports System.Net
Imports System.Text
Imports System.Threading

''' <summary>Small web server for playtesting on this PC: /www/ = the app runtime, /www/game/ = the project's game folder.
''' Open http://localhost:PORT/ in Chrome or Edge (or on a phone with the PC's address). The automatic test posts its report to /api/report.</summary>
Public Class PlaytestServer
    Private listener As HttpListener
    Private th As Thread
    Public ReadOnly Property Port As Integer
    Public RuntimeDir As String
    Public GameDir As String
    Public Event Report(json As String)
    ''' <summary>A player pressed "This rule is wrong" in the game (PC playtest).</summary>
    Public Event RuleBug(json As String)
    ''' <summary>What the next automatic test should do (rule tests, which parts ran, logs, one game's state): served at /api/job.</summary>
    Public Job As String = "{}"
    Public Event Log(msg As String)

    Public Sub New(runtimeWww As String, gameDir As String, port As Integer)
        RuntimeDir = runtimeWww : Me.GameDir = gameDir : Me.Port = port
    End Sub

    Public ReadOnly Property Url As String
        Get
            Return "http://localhost:" & Port & "/www/index.html"
        End Get
    End Property

    Public ReadOnly Property Running As Boolean
        Get
            Return listener IsNot Nothing AndAlso listener.IsListening
        End Get
    End Property

    Public Sub Start()
        If Running Then Return
        listener = New HttpListener()
        listener.Prefixes.Add("http://localhost:" & Port & "/")
        listener.Start()
        th = New Thread(AddressOf Loop1) With {.IsBackground = True, .Name = "playtest"}
        th.Start()
    End Sub

    Public Sub [Stop]()
        Try
            If listener IsNot Nothing Then listener.Stop() : listener.Close()
        Catch
        End Try
        listener = Nothing
    End Sub

    Private Sub Loop1()
        While Running
            Dim ctx As HttpListenerContext
            Try
                ctx = listener.GetContext()
            Catch
                Exit While
            End Try
            ThreadPool.QueueUserWorkItem(Sub(o) Handle(ctx))
        End While
    End Sub

    Private Sub Handle(ctx As HttpListenerContext)
        Dim res = ctx.Response
        Try
            Dim p = Uri.UnescapeDataString(ctx.Request.Url.AbsolutePath)
            If p = "/" OrElse p = "" Then res.Redirect("/www/index.html") : res.Close() : Return
            If p = "/api/report" AndAlso ctx.Request.HttpMethod = "POST" Then
                Using rd As New StreamReader(ctx.Request.InputStream, Encoding.UTF8)
                    RaiseEvent Report(rd.ReadToEnd())
                End Using
                Send(res, 200, "text/plain", Encoding.UTF8.GetBytes("ok")) : Return
            End If
            If p = "/api/rulebug" AndAlso ctx.Request.HttpMethod = "POST" Then
                Using rd As New StreamReader(ctx.Request.InputStream, Encoding.UTF8)
                    RaiseEvent RuleBug(rd.ReadToEnd())
                End Using
                Send(res, 200, "text/plain", Encoding.UTF8.GetBytes("ok")) : Return
            End If
            If p = "/api/job" Then Send(res, 200, "application/json", Encoding.UTF8.GetBytes(If(Job, "{}"))) : Return
            Dim file As String = Nothing
            If p.StartsWith("/www/game/") Then
                file = SafeJoin(GameDir, p.Substring("/www/game/".Length))
            ElseIf p.StartsWith("/www/") Then
                file = SafeJoin(RuntimeDir, p.Substring("/www/".Length))
            End If
            If file Is Nothing OrElse Not IO.File.Exists(file) Then
                Send(res, 404, "text/plain", Encoding.UTF8.GetBytes("Not found: " & p)) : Return
            End If
            Send(res, 200, Mime(file), IO.File.ReadAllBytes(file))
        Catch ex As Exception
            RaiseEvent Log("Playtest server: " & ex.Message)
            Try : res.Abort() : Catch : End Try
        End Try
    End Sub

    Private Shared Function SafeJoin(root As String, rel As String) As String
        Dim full = Path.GetFullPath(Path.Combine(root, rel.Replace("/"c, Path.DirectorySeparatorChar)))
        Dim r = Path.GetFullPath(root).TrimEnd(Path.DirectorySeparatorChar) & Path.DirectorySeparatorChar
        Return If(full.StartsWith(r, StringComparison.OrdinalIgnoreCase), full, Nothing)
    End Function

    Private Shared Sub Send(res As HttpListenerResponse, code As Integer, type As String, data As Byte())
        res.StatusCode = code
        res.ContentType = type
        res.AddHeader("Cache-Control", "no-store")
        res.ContentLength64 = data.Length
        res.OutputStream.Write(data, 0, data.Length)
        res.OutputStream.Close()
    End Sub

    Public Shared Function Mime(f As String) As String
        Select Case Path.GetExtension(f).ToLowerInvariant()
            Case ".html" : Return "text/html; charset=utf-8"
            Case ".js" : Return "application/javascript; charset=utf-8"
            Case ".css" : Return "text/css; charset=utf-8"
            Case ".json" : Return "application/json; charset=utf-8"
            Case ".png" : Return "image/png"
            Case ".jpg", ".jpeg" : Return "image/jpeg"
            Case ".webp" : Return "image/webp"
            Case ".svg" : Return "image/svg+xml"
            Case ".gif" : Return "image/gif"
            Case ".mp3" : Return "audio/mpeg"
            Case ".ogg" : Return "audio/ogg"
            Case ".woff2" : Return "font/woff2"
            Case ".ttf" : Return "font/ttf"
            Case ".pdf" : Return "application/pdf"
            Case Else : Return "application/octet-stream"
        End Select
    End Function
End Class
