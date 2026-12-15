Option Strict On
Option Infer On
Imports System.IO
Imports System.IO.Compression
Imports System.Net.Http
Imports System.Reflection
Imports System.Security.Cryptography
Imports System.Threading
Imports System.Threading.Tasks

''' <summary>Self-update from the GitHub releases of polemarxos/AI-board-game-creator. The new files are copied over
''' the program files only; tools, AI models, games and settings stay.</summary>
Public NotInheritable Class Updater
    Private Sub New()
    End Sub

    Public Const Repo As String = "polemarxos/AI-board-game-creator"
    Public Const AssetName As String = "BoardGameStudio-portable-win-x64.zip"
    Private Shared ReadOnly http As New HttpClient() With {.Timeout = TimeSpan.FromSeconds(30)}

    Shared Sub New()
        http.DefaultRequestHeaders.UserAgent.ParseAdd("BoardGameStudio-Updater")
        http.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json")
    End Sub

    Public Shared ReadOnly Property CurrentVersion As Version
        Get
            Dim v = Assembly.GetExecutingAssembly().GetName().Version
            Return If(v, New Version(1, 3, 0))
        End Get
    End Property

    Public Class Release
        Public Version As Version
        Public Tag, Notes, ZipUrl, SumsUrl, PageUrl As String
    End Class

    ''' <summary>The newest release, or Nothing when there is none newer than this copy.</summary>
    Public Shared Async Function CheckAsync(ct As CancellationToken) As Task(Of Release)
        Dim txt = Await http.GetStringAsync("https://api.github.com/repos/" & Repo & "/releases/latest")
        Dim d = Json.Obj(Json.Parse(txt))
        Dim tag = Json.Str(d, "tag_name").TrimStart("v"c, "V"c)
        Dim v As Version = Nothing
        If Not Version.TryParse(tag, v) Then Return Nothing
        Dim cur = CurrentVersion
        If New Version(v.Major, v.Minor, Math.Max(0, v.Build)) <= New Version(cur.Major, cur.Minor, Math.Max(0, cur.Build)) Then Return Nothing
        Dim r As New Release With {.Version = v, .Tag = tag, .Notes = Json.Str(d, "body"), .PageUrl = Json.Str(d, "html_url")}
        For Each a In Json.Arr(Json.GetV(d, "assets"))
            Dim o = Json.Obj(a)
            Dim n = Json.Str(o, "name")
            If n.Equals(AssetName, StringComparison.OrdinalIgnoreCase) Then r.ZipUrl = Json.Str(o, "browser_download_url")
            If n.Equals("SHA256SUMS.txt", StringComparison.OrdinalIgnoreCase) Then r.SumsUrl = Json.Str(o, "browser_download_url")
        Next
        Return If(r.ZipUrl Is Nothing, Nothing, r)
    End Function

    ''' <summary>Downloads and checks the new version, writes a small script that replaces the program files after the
    ''' Studio closes and starts it again. The caller must close the Studio right after this returns.</summary>
    Public Shared Async Function PrepareAsync(r As Release, progress As Action(Of Double), ct As CancellationToken) As Task
        Dim work = Path.Combine(AppSettings.DataDir, "update")
        If Directory.Exists(work) Then Directory.Delete(work, True)
        Directory.CreateDirectory(work)
        Dim zip = Path.Combine(work, AssetName)
        Await FileDownloader.GetAsync(r.ZipUrl, zip, progress, ct)
        If Not File.Exists(zip) Then Throw New Exception("The download did not finish.")
        If r.SumsUrl IsNot Nothing Then
            Dim sums = Await http.GetStringAsync(r.SumsUrl)
            Dim line = sums.Split({vbLf}, StringSplitOptions.RemoveEmptyEntries).FirstOrDefault(Function(l) l.TrimEnd().EndsWith(AssetName, StringComparison.OrdinalIgnoreCase))
            If line IsNot Nothing Then
                Dim want = line.Trim().Split({" "c, vbTab(0)}, StringSplitOptions.RemoveEmptyEntries)(0).ToLowerInvariant()
                Using f = File.OpenRead(zip), h = SHA256.Create()
                    Dim got = BitConverter.ToString(h.ComputeHash(f)).Replace("-", "").ToLowerInvariant()
                    If got <> want Then Throw New Exception("The downloaded update is damaged (checksum does not match).")
                End Using
            End If
        End If
        Dim files = Path.Combine(work, "files")
        ZipFile.ExtractToDirectory(zip, files)
        ' the zip has one top folder (BoardGameStudio\...)
        Dim top = Directory.GetDirectories(files)
        Dim src = If(top.Length = 1 AndAlso Directory.GetFiles(files).Length = 0, top(0), files)
        If Not File.Exists(Path.Combine(src, "BoardGameStudio.exe")) Then Throw New Exception("The update does not contain BoardGameStudio.exe.")
        Dim app = AppSettings.AppDir.TrimEnd("\"c)
        Dim exe = Path.Combine(app, "BoardGameStudio.exe")
        Dim cmd = Path.Combine(work, "apply-update.cmd")
        File.WriteAllText(cmd,
            "@echo off" & vbCrLf &
            "title Updating Board Game Studio" & vbCrLf &
            "echo Updating Board Game Studio to " & r.Tag & "..." & vbCrLf &
            ":wait" & vbCrLf &
            "tasklist /FI ""PID eq " & Process.GetCurrentProcess().Id & """ 2>nul | find """ & Process.GetCurrentProcess().Id & """ >nul && (timeout /t 1 /nobreak >nul & goto wait)" & vbCrLf &
            "robocopy """ & src & """ """ & app & """ /E /R:5 /W:1 /NFL /NDL /NJH /NJS >nul" & vbCrLf &
            "start """" """ & exe & """" & vbCrLf, Text.Encoding.ASCII)
        Process.Start(New ProcessStartInfo("cmd.exe", "/c """ & cmd & """") With {.WindowStyle = ProcessWindowStyle.Minimized, .UseShellExecute = False, .CreateNoWindow = True})
    End Function
End Class
