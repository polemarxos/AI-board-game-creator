Option Strict On
Option Infer On
Imports System.IO
Imports System.Net.Http
Imports System.Text

''' <summary>The web version of a game: the same phone app pages (Runtime\www + the game folder) as a website that plays
''' in any browser — iPhone and PC too. Goes to GitHub Pages (branch gh-pages of the repository in Settings → Phone app
''' updates, folder &lt;game&gt;/) or to the own server (scp into &lt;folder&gt;/&lt;game&gt;/).</summary>
Public NotInheritable Class WebPublisher
    Private ReadOnly s As AppSettings
    Private ReadOnly p As GameProject
    Public Log As Action(Of String) = Sub(m) Debug.WriteLine(m)

    Public Sub New(settings As AppSettings, project As GameProject)
        s = settings : p = project
    End Sub

    Private ReadOnly Property GameId As String
        Get
            Return GameProject.Slug(p.Name)
        End Get
    End Property

    Private tempSite As String

    ''' <summary>The files of the website: (path inside the site folder, file on this PC). The game part is a copy whose
    ''' pictures are made smaller (see AppImages); it is deleted after publishing.</summary>
    Public Function Files() As List(Of Tuple(Of String, String))
        Dim gd = p.GameDir.TrimEnd(Path.DirectorySeparatorChar)
        If tempSite Is Nothing Then
            tempSite = Path.Combine(Path.GetTempPath(), "bgs-site-" & Guid.NewGuid().ToString("N"))
            For Each f In Directory.GetFiles(gd, "*", SearchOption.AllDirectories)
                Dim dst = Path.Combine(tempSite, f.Substring(gd.Length + 1))
                Directory.CreateDirectory(Path.GetDirectoryName(dst))
                File.Copy(f, dst, True)
            Next
            Log?.Invoke(AppImages.Optimize(tempSite))
        End If
        Dim L As New List(Of Tuple(Of String, String))
        Dim www = Path.Combine(AppSettings.AppDir, "Runtime", "www")
        For Each f In Directory.GetFiles(www, "*", SearchOption.AllDirectories)
            Dim rel = f.Substring(www.TrimEnd(Path.DirectorySeparatorChar).Length + 1).Replace("\"c, "/"c)
            If rel.StartsWith("game/") Then Continue For
            L.Add(Tuple.Create(rel, f))
        Next
        For Each f In Directory.GetFiles(tempSite, "*", SearchOption.AllDirectories)
            L.Add(Tuple.Create("game/" & f.Substring(tempSite.Length + 1).Replace("\"c, "/"c), f))
        Next
        Return L
    End Function

    Public Sub Cleanup()
        If tempSite IsNot Nothing Then
            Try : Directory.Delete(tempSite, True) : Catch : End Try
            tempSite = Nothing
        End If
    End Sub

    Public Async Function PublishAsync() As Threading.Tasks.Task(Of String)
        Dim pr = New AppPublisher(s, p).Problem()
        If pr <> "" Then Throw New InvalidOperationException(pr.Replace("Phone app updates are off", "Choose where to publish first"))
        Try
            If s.AppUpdates = "github" Then Return Await GitHubPagesAsync()
            Return Await Threading.Tasks.Task.Run(Function() ServerUpload())
        Finally
            Cleanup()
        End Try
    End Function

    ' ---------------- own server ----------------
    Private Function ServerUpload() As String
        Dim tmp = Path.Combine(Path.GetTempPath(), "bgs-web-" & Guid.NewGuid().ToString("N"))
        Dim site = Path.Combine(tmp, GameId)
        Try
            For Each f In Files()
                Dim dst = Path.Combine(site, f.Item1.Replace("/"c, Path.DirectorySeparatorChar))
                Directory.CreateDirectory(Path.GetDirectoryName(dst))
                File.Copy(f.Item2, dst, True)
            Next
            Dim scp = AppPublisher.FindScp()
            If scp Is Nothing Then Throw New Exception("scp (OpenSSH client) was not found. Windows: Settings → Apps → Optional features → OpenSSH Client.")
            Dim remote = s.UpdSsh.Trim() & ":" & If(s.UpdDir.Trim() = "", ".", s.UpdDir.Trim().TrimEnd("/"c))
            Log?.Invoke("Uploading the web version to " & s.UpdSsh & "…")
            Dim r = ToolRunner.Run(scp, "-r -B -o BatchMode=yes -o StrictHostKeyChecking=accept-new -o ConnectTimeout=20 -P " & s.UpdPort & " " &
                                   ToolRunner.Q(site) & " " & ToolRunner.Q(remote), tmp, Nothing, 1800000)
            If Not r.Ok Then Throw New Exception("The upload failed: " & r.Output.Trim())
            Return s.UpdUrl.Trim().TrimEnd("/"c) & "/" & GameId & "/"
        Finally
            Try : Directory.Delete(tmp, True) : Catch : End Try
        End Try
    End Function

    ' ---------------- GitHub Pages (branch gh-pages) ----------------
    Private Async Function GitHubPagesAsync() As Threading.Tasks.Task(Of String)
        Dim repo = s.UpdRepo.Trim().Trim("/"c)
        Dim api = "https://api.github.com/repos/" & repo
        Using http As New HttpClient() With {.Timeout = TimeSpan.FromMinutes(10)}
            http.DefaultRequestHeaders.UserAgent.ParseAdd("BoardGameStudio")
            http.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json")
            http.DefaultRequestHeaders.Authorization = New Headers.AuthenticationHeaderValue("Bearer", s.UpdToken)
            Dim call1 = Async Function(method As HttpMethod, url As String, body As Object) As Threading.Tasks.Task(Of Dictionary(Of String, Object))
                            Using req As New HttpRequestMessage(method, url)
                                If body IsNot Nothing Then req.Content = New StringContent(Json.Stringify(body, False), Encoding.UTF8, "application/json")
                                Dim res = Await http.SendAsync(req)
                                Dim txt = Await res.Content.ReadAsStringAsync()
                                If Not res.IsSuccessStatusCode Then
                                    Dim msg = txt
                                    Try : msg = Json.Str(Json.Obj(Json.Parse(txt)), "message", txt) : Catch : End Try
                                    Throw New HttpRequestException(CInt(res.StatusCode) & ": " & msg)
                                End If
                                Return If(txt.TrimStart().StartsWith("{"), Json.Obj(Json.Parse(txt)), New Dictionary(Of String, Object))
                            End Using
                        End Function
            ' the current gh-pages branch (if any)
            Dim parent As String = Nothing, baseTree As String = Nothing
            Dim existing As New HashSet(Of String)
            Try
                Dim ref = Await call1(HttpMethod.Get, api & "/git/ref/heads/gh-pages", Nothing)
                parent = Json.Str(Json.Obj(Json.GetV(ref, "object")), "sha")
                Dim cm = Await call1(HttpMethod.Get, api & "/git/commits/" & parent, Nothing)
                baseTree = Json.Str(Json.Obj(Json.GetV(cm, "tree")), "sha")
                Dim tr = Await call1(HttpMethod.Get, api & "/git/trees/" & baseTree & "?recursive=1", Nothing)
                For Each o In If(Json.Arr(Json.GetV(tr, "tree")), New List(Of Object))
                    Dim e = Json.Obj(o)
                    If Json.Str(e, "type") = "blob" Then existing.Add(Json.Str(e, "path"))
                Next
            Catch ex As HttpRequestException When ex.Message.StartsWith("404")
                parent = Nothing ' no gh-pages branch yet
            End Try
            ' upload the files
            Dim entries As New List(Of Object)
            Dim siteFiles = Files()
            Dim k = 0
            Dim newPaths As New HashSet(Of String)
            For Each f In siteFiles
                k += 1
                If k Mod 10 = 1 Then Log?.Invoke("Uploading the web version to GitHub… " & k & " of " & siteFiles.Count)
                Dim blob = Await call1(HttpMethod.Post, api & "/git/blobs", Json.NewObj("content", Convert.ToBase64String(File.ReadAllBytes(f.Item2)), "encoding", "base64"))
                Dim pth = GameId & "/" & f.Item1
                newPaths.Add(pth)
                entries.Add(Json.NewObj("path", pth, "mode", "100644", "type", "blob", "sha", Json.Str(blob, "sha")))
            Next
            If Not existing.Contains(".nojekyll") Then
                Dim nj = Await call1(HttpMethod.Post, api & "/git/blobs", Json.NewObj("content", "", "encoding", "utf-8"))
                entries.Add(Json.NewObj("path", ".nojekyll", "mode", "100644", "type", "blob", "sha", Json.Str(nj, "sha")))
            End If
            ' files of an older web version of this game that are gone now
            For Each old In existing.Where(Function(x) x.StartsWith(GameId & "/") AndAlso Not newPaths.Contains(x))
                entries.Add(Json.NewObj("path", old, "mode", "100644", "type", "blob", "sha", Nothing))
            Next
            Dim treeBody = Json.NewObj("tree", entries)
            If baseTree IsNot Nothing Then treeBody("base_tree") = baseTree
            Dim tree = Await call1(HttpMethod.Post, api & "/git/trees", treeBody)
            Dim commitBody = Json.NewObj("message", "Web version of " & p.Name & " " & p.VersionName & " (Board Game Studio)", "tree", Json.Str(tree, "sha"))
            If parent IsNot Nothing Then commitBody("parents") = New List(Of Object) From {parent} Else commitBody("parents") = New List(Of Object)
            Dim commit = Await call1(HttpMethod.Post, api & "/git/commits", commitBody)
            If parent IsNot Nothing Then
                Await call1(New HttpMethod("PATCH"), api & "/git/refs/heads/gh-pages", Json.NewObj("sha", Json.Str(commit, "sha"), "force", True))
            Else
                Await call1(HttpMethod.Post, api & "/git/refs", Json.NewObj("ref", "refs/heads/gh-pages", "sha", Json.Str(commit, "sha")))
            End If
            ' switch GitHub Pages on for gh-pages (already on: fine)
            Try
                Await call1(HttpMethod.Post, api & "/pages", Json.NewObj("source", Json.NewObj("branch", "gh-pages", "path", "/")))
                Log?.Invoke("GitHub Pages switched on (the first time it takes a minute or two before the page opens).")
            Catch ex As HttpRequestException
                If Not (ex.Message.StartsWith("409") OrElse ex.Message.StartsWith("422")) Then
                    Log?.Invoke("GitHub Pages could not be switched on by the Studio (" & ex.Message & "): in the repository → Settings → Pages choose the branch gh-pages.")
                End If
            End Try
            Dim parts = repo.Split("/"c)
            Dim host = parts(0).ToLowerInvariant() & ".github.io"
            Return "https://" & host & If(parts(1).ToLowerInvariant() = host, "", "/" & parts(1)) & "/" & GameId & "/"
        End Using
    End Function
End Class
