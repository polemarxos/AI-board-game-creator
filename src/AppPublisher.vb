Option Strict On
Option Infer On
Imports System.IO
Imports System.Net.Http
Imports System.Text

''' <summary>Puts a game's newest app where the phone apps look for updates: a GitHub release (tag &lt;game&gt;-v&lt;versionCode&gt;,
''' asset &lt;game&gt;.apk) or your own web server (&lt;game&gt;.json + &lt;game&gt;-&lt;versionCode&gt;.apk, uploaded with scp).
''' The apps check that place when they start and offer the new version.</summary>
Public NotInheritable Class AppPublisher
    Private ReadOnly s As AppSettings
    Private ReadOnly p As GameProject
    Public Log As Action(Of String) = Sub(m) Debug.WriteLine(m)

    Public Sub New(settings As AppSettings, project As GameProject)
        s = settings : p = project
    End Sub

    Public ReadOnly Property GameId As String
        Get
            Return GameProject.Slug(p.Name)
        End Get
    End Property

    ''' <summary>Empty when publishing is set up; otherwise what is missing.</summary>
    Public Function Problem() As String
        Select Case s.AppUpdates
            Case "github"
                If Not s.UpdRepo.Contains("/") Then Return "Settings → Phone app updates: enter the GitHub repository as owner/name."
                If s.UpdToken = "" Then Return "Settings → Phone app updates: enter a GitHub token that may create releases in " & s.UpdRepo & "."
            Case "server"
                If Not s.UpdSsh.Contains("@") Then Return "Settings → Phone app updates: enter the server login as user@host."
                If Not s.UpdUrl.StartsWith("http") Then Return "Settings → Phone app updates: enter the web address of the folder (https://…)."
            Case Else
                Return "Phone app updates are off (Settings → Phone app updates)."
        End Select
        Return ""
    End Function

    ''' <summary>Uploads the app and returns the download link (for friends' first install).</summary>
    Public Async Function PublishAsync(apk As String, notes As String) As Threading.Tasks.Task(Of String)
        Dim pr = Problem()
        If pr <> "" Then Throw New InvalidOperationException(pr)
        If s.AppUpdates = "github" Then Return Await GitHubAsync(apk, notes)
        Return Await Threading.Tasks.Task.Run(Function() ServerUpload(apk, notes))
    End Function

    ' ---------------- GitHub releases ----------------
    Private Async Function GitHubAsync(apk As String, notes As String) As Threading.Tasks.Task(Of String)
        Dim repo = s.UpdRepo.Trim().Trim("/"c)
        Dim tag = GameId & "-v" & p.VersionCode
        Using http As New HttpClient() With {.Timeout = TimeSpan.FromMinutes(15)}
            http.DefaultRequestHeaders.UserAgent.ParseAdd("BoardGameStudio")
            http.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json")
            http.DefaultRequestHeaders.Authorization = New Headers.AuthenticationHeaderValue("Bearer", s.UpdToken)
            ' the release for this version (made now, or found from an earlier try)
            Dim rel As Dictionary(Of String, Object) = Nothing
            Dim get1 = Await http.GetAsync("https://api.github.com/repos/" & repo & "/releases/tags/" & tag)
            If get1.IsSuccessStatusCode Then
                rel = Json.Obj(Json.Parse(Await get1.Content.ReadAsStringAsync()))
            Else
                Dim body = Json.Stringify(Json.NewObj("tag_name", tag, "name", p.Name & " " & p.VersionName,
                                                      "body", If(notes, "") & vbLf & vbLf & "Made with Board Game Studio. Install " & GameId & ".apk on Android."), False)
                Dim cr = Await http.PostAsync("https://api.github.com/repos/" & repo & "/releases", New StringContent(body, Encoding.UTF8, "application/json"))
                Dim txt = Await cr.Content.ReadAsStringAsync()
                If Not cr.IsSuccessStatusCode Then Throw New Exception("GitHub refused the release (" & CInt(cr.StatusCode) & "): " & Json.Str(Json.Obj(Json.Parse(txt)), "message", txt) &
                    If(CInt(cr.StatusCode) = 404 OrElse CInt(cr.StatusCode) = 403, " — check the repository name and that the token may write to it (Contents: read and write).", ""))
                rel = Json.Obj(Json.Parse(txt))
            End If
            Dim assetName = GameId & ".apk"
            Dim existing = If(Json.Arr(Json.GetV(rel, "assets")), New List(Of Object)).Select(Function(o) Json.Obj(o)).FirstOrDefault(Function(a) Json.Str(a, "name") = assetName)
            If existing Is Nothing Then
                Log?.Invoke("Uploading " & assetName & " (" & (New FileInfo(apk).Length / 1048576.0).ToString("0.0") & " MB) to GitHub…")
                Dim up = Json.Str(rel, "upload_url").Split("{"c)(0) & "?name=" & Uri.EscapeDataString(assetName)
                Using content As New StreamContent(File.OpenRead(apk))
                    content.Headers.ContentType = New Headers.MediaTypeHeaderValue("application/vnd.android.package-archive")
                    Dim ur = Await http.PostAsync(up, content)
                    If Not ur.IsSuccessStatusCode Then Throw New Exception("The upload to GitHub failed (" & CInt(ur.StatusCode) & "): " & Await ur.Content.ReadAsStringAsync())
                End Using
            Else
                Log?.Invoke("This version is already on GitHub.")
            End If
            Return "https://github.com/" & repo & "/releases/download/" & tag & "/" & assetName
        End Using
    End Function

    ' ---------------- own server (scp) ----------------
    Private Function ServerUpload(apk As String, notes As String) As String
        Dim apkName = GameId & "-" & p.VersionCode & ".apk"
        Dim baseUrl = s.UpdUrl.Trim().TrimEnd("/"c)
        Dim tmp = Path.Combine(Path.GetTempPath(), "bgs-publish-" & Guid.NewGuid().ToString("N"))
        Directory.CreateDirectory(tmp)
        Try
            File.Copy(apk, Path.Combine(tmp, apkName))
            File.WriteAllText(Path.Combine(tmp, GameId & ".json"),
                Json.Stringify(Json.NewObj("game", GameId, "name", p.Name, "versionCode", CDbl(p.VersionCode), "versionName", p.VersionName,
                                           "apk", baseUrl & "/" & apkName, "notes", If(notes, ""), "date", Date.UtcNow.ToString("s") & "Z")), New UTF8Encoding(False))
            Dim scp = FindScp()
            If scp Is Nothing Then Throw New Exception("scp (OpenSSH client) was not found. Windows: Settings → Apps → Optional features → OpenSSH Client.")
            Dim remote = s.UpdSsh.Trim() & ":" & If(s.UpdDir.Trim() = "", "", s.UpdDir.Trim().TrimEnd("/"c) & "/")
            ' the app first, the json last: a phone never sees a version whose file is not there yet
            For Each f In {apkName, GameId & ".json"}
                Log?.Invoke("Uploading " & f & " to " & s.UpdSsh & "…")
                Dim r = ToolRunner.Run(scp, "-B -o BatchMode=yes -o StrictHostKeyChecking=accept-new -o ConnectTimeout=20 -P " & s.UpdPort & " " &
                                       ToolRunner.Q(Path.Combine(tmp, f)) & " " & ToolRunner.Q(remote), tmp, Nothing, 900000)
                If Not r.Ok Then Throw New Exception("The upload failed: " & r.Output.Trim() & vbLf &
                    "The Studio logs in with your SSH key (no password prompt). Make sure 'ssh " & s.UpdSsh & "' works in a terminal without a password and the folder exists.")
            Next
            Return baseUrl & "/" & apkName
        Finally
            Try : Directory.Delete(tmp, True) : Catch : End Try
        End Try
    End Function

    Private Shared Function FindScp() As String
        If ToolRunner.IsWindows Then
            Dim sys = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "OpenSSH", "scp.exe")
            If File.Exists(sys) Then Return sys
        End If
        For Each d In If(Environment.GetEnvironmentVariable("PATH"), "").Split(Path.PathSeparator)
            For Each n In {"scp.exe", "scp"}
                Try
                    Dim f = Path.Combine(d.Trim(), n)
                    If File.Exists(f) Then Return f
                Catch
                End Try
            Next
        Next
        Return Nothing
    End Function
End Class
