Option Strict On
Option Infer On
Imports System.IO
Imports System.IO.Compression
Imports System.Net.Http
Imports System.Threading
Imports System.Threading.Tasks

''' <summary>Downloads the free tools into the Studio's own "tools" folder (portable, nothing is installed in Windows).
''' Only the files that are really needed: a Java runtime (for signing), the Android packaging files
''' (android.jar, aapt2, zipalign, apksigner) straight from Google, Poppler for PDFs, and adb for USB installs.</summary>
Public Class ToolSetup
    Public Event Progress(msg As String)
    Private ReadOnly http As HttpClient

    ' Google's own files (checked with their published SHA-1)
    Public Const BuildToolsUrl As String = "https://dl.google.com/android/repository/build-tools_r35_windows.zip"
    Public Const BuildToolsSha1 As String = "af059bb67cf7786f45ee0db85e2d24985df1b4b6"
    Public Const PlatformUrl As String = "https://dl.google.com/android/repository/platform-35_r02.zip"
    Public Const PlatformSha1 As String = "0bb560a90a7a2cbd0dd8348224d518b638fe7949"
    Public Const PlatformToolsUrl As String = "https://dl.google.com/android/repository/platform-tools-latest-windows.zip"
    Public Const JavaUrl As String = "https://api.adoptium.net/v3/binary/latest/21/ga/windows/x64/jre/hotspot/normal/eclipse"

    Public Const PopplerName As String = "PDF reader (Poppler)"
    Public Const JavaName As String = "Java"
    Public Const AndroidName As String = "Android packaging files"

    Public Sub New()
        http = New HttpClient() With {.Timeout = TimeSpan.FromMinutes(30)}
        http.DefaultRequestHeaders.UserAgent.ParseAdd("BoardGameStudio/1.3")
    End Sub

    Private Sub Say(m As String)
        RaiseEvent Progress(m)
    End Sub

    ''' <summary>Asks GitHub for the newest release of a repository and returns the first asset URL whose name contains all the parts.</summary>
    Public Async Function GitHubAsset(repo As String, ParamArray nameParts() As String) As Task(Of String)
        Dim txt = Await http.GetStringAsync("https://api.github.com/repos/" & repo & "/releases/latest")
        Dim d = Json.Obj(Json.Parse(txt))
        For Each a In Json.Arr(Json.GetV(d, "assets"))
            Dim o = Json.Obj(a)
            Dim n = Json.Str(o, "name").ToLowerInvariant()
            If nameParts.All(Function(p) n.Contains(p.ToLowerInvariant())) Then Return Json.Str(o, "browser_download_url")
        Next
        Throw New Exception("No matching download found in " & repo & " (" & String.Join(", ", nameParts) & ")")
    End Function

    Public Async Function Download(url As String, file As String, ct As CancellationToken, Optional sha1 As String = Nothing) As Task
        Say("Downloading " & url)
        Dim lastPct = -1
        If IO.File.Exists(file) Then IO.File.Delete(file)
        Await FileDownloader.GetAsync(url, file, Sub(f)
                                                     Dim pct = CInt(f * 100)
                                                     If pct \ 10 <> lastPct \ 10 Then lastPct = pct : Say("  " & pct & "%")
                                                 End Sub, ct)
        If Not IO.File.Exists(file) Then Throw New Exception("The download did not finish: " & url)
        If sha1 IsNot Nothing Then
            Using f = IO.File.OpenRead(file), h = Security.Cryptography.SHA1.Create()
                Dim got = BitConverter.ToString(h.ComputeHash(f)).Replace("-", "").ToLowerInvariant()
                If got <> sha1 Then
                    f.Close()
                    IO.File.Delete(file)
                    Throw New Exception("The downloaded file is damaged (checksum does not match). Try again.")
                End If
            End Using
        End If
    End Function

    Private Shared Function TempZip() As String
        Return Path.Combine(AppSettings.ToolsDir, "download-" & Guid.NewGuid().ToString("N").Substring(0, 8) & ".zip")
    End Function

    Public Async Function DownloadAndUnzip(url As String, target As String, ct As CancellationToken) As Task
        Dim tmp = TempZip()
        Try
            Await Download(url, tmp, ct)
            Say("Unpacking into " & target)
            If Directory.Exists(target) Then Directory.Delete(target, True)
            Directory.CreateDirectory(target)
            Await Task.Run(Sub() ZipFile.ExtractToDirectory(tmp, target))
        Finally
            If IO.File.Exists(tmp) Then IO.File.Delete(tmp)
        End Try
    End Function

    Public Async Function SetupPoppler(s As AppSettings, ct As CancellationToken) As Task
        Dim url = Await GitHubAsset("oschwartz10612/poppler-windows", ".zip")
        Dim dir = Path.Combine(AppSettings.ToolsDir, "poppler")
        Await DownloadAndUnzip(url, dir, ct)
        s.PopplerPath = AppSettings.FindSub(dir, "pdftotext.exe")
        Say("PDF reader (Poppler) ready.")
    End Function

    Public Async Function SetupRealEsrgan(s As AppSettings, ct As CancellationToken) As Task
        Dim url = Await GitHubAsset("xinntao/Real-ESRGAN", "ncnn-vulkan", "windows")
        Dim dir = Path.Combine(AppSettings.ToolsDir, "realesrgan")
        Await DownloadAndUnzip(url, dir, ct)
        Dim d = AppSettings.FindSub(dir, "realesrgan-ncnn-vulkan.exe")
        s.RealEsrganPath = If(d = "", "", Path.Combine(d, "realesrgan-ncnn-vulkan.exe"))
        Say("Real-ESRGAN ready.")
    End Function

    ''' <summary>A Java runtime (only for signing the app and making the signing key).</summary>
    Public Async Function SetupJava(s As AppSettings, ct As CancellationToken) As Task
        Dim dir = Path.Combine(AppSettings.ToolsDir, "java")
        Await DownloadAndUnzip(JavaUrl, dir, ct)
        s.JdkPath = AppSettings.FindSub(dir, "bin")
        If s.JdkPath = "" Then Throw New Exception("Java was downloaded but java.exe was not found.")
        Say("Java ready.")
    End Function

    ''' <summary>Only the Android files needed to package an app, into tools\android (about 120 MB of downloads, 60 MB kept).</summary>
    Public Async Function SetupAndroid(s As AppSettings, ct As CancellationToken) As Task
        Dim dir = Path.Combine(AppSettings.ToolsDir, "android")
        Directory.CreateDirectory(dir)
        Dim tmp = TempZip()
        Try
            Await Download(PlatformUrl, tmp, ct, PlatformSha1)
            Say("Taking android.jar…")
            Await Task.Run(Sub()
                               Using z = ZipFile.OpenRead(tmp)
                                   Dim e = z.Entries.First(Function(x) x.Name = "android.jar")
                                   e.ExtractToFile(Path.Combine(dir, "android.jar"), True)
                               End Using
                           End Sub)
            IO.File.Delete(tmp)
            Await Download(BuildToolsUrl, tmp, ct, BuildToolsSha1)
            Say("Taking aapt2, zipalign and apksigner…")
            Await Task.Run(Sub() ExtractBuildTools(tmp, dir))
        Finally
            If IO.File.Exists(tmp) Then IO.File.Delete(tmp)
        End Try
        s.AndroidSdkPath = dir
        Say("Android packaging files ready.")
    End Function

    ''' <summary>From Google's build-tools zip keep only aapt, aapt2, zipalign, apksigner.jar and the DLLs they need.</summary>
    Public Shared Sub ExtractBuildTools(zipFile As String, dir As String)
        Using z = IO.Compression.ZipFile.OpenRead(zipFile)
            For Each e In z.Entries
                Dim n = e.Name.ToLowerInvariant()
                If n = "" Then Continue For
                Dim isTool = {"aapt", "aapt.exe", "aapt2", "aapt2.exe", "zipalign", "zipalign.exe"}.Contains(n)
                Dim keep = isTool OrElse n = "apksigner.jar" OrElse (n.EndsWith(".dll") AndAlso Not e.FullName.ToLowerInvariant().Contains("renderscript"))
                ' on Linux test builds aapt2 and zipalign need the lib64 .so files
                If Not keep AndAlso e.FullName.Contains("/lib64/") AndAlso n.EndsWith(".so") Then keep = True
                If Not keep Then Continue For
                Dim target = If(n = "apksigner.jar", Path.Combine(dir, "lib", e.Name), If(n.EndsWith(".so"), Path.Combine(dir, "lib64", e.Name), Path.Combine(dir, e.Name)))
                Directory.CreateDirectory(Path.GetDirectoryName(target))
                e.ExtractToFile(target, True)
            Next
        End Using
    End Sub

    ''' <summary>adb, for installing on a phone with a USB cable.</summary>
    Public Async Function SetupPlatformTools(s As AppSettings, ct As CancellationToken) As Task
        Dim dir = Path.Combine(AppSettings.ToolsDir, "platform-tools")
        Await DownloadAndUnzip(PlatformToolsUrl, dir, ct)
        Say("USB tools (adb) ready.")
    End Function

    Public Shared Function AdbPath(s As AppSettings) As String
        Dim d = AppSettings.FindSub(Path.Combine(AppSettings.ToolsDir, "platform-tools"), "adb.exe")
        If d <> "" Then Return Path.Combine(d, "adb.exe")
        If s.AndroidSdkPath <> "" Then Return ToolRunner.Exe(Path.Combine(s.AndroidSdkPath, "platform-tools"), "adb")
        Return ""
    End Function

    ''' <summary>What is missing or broken (empty = everything needed to make apps is there).</summary>
    Public Shared Function Check(s As AppSettings) As List(Of String)
        s.AutoDetect()
        Dim L As New List(Of String)
        If s.PopplerPath = "" OrElse ToolRunner.Exe(s.PopplerPath, "pdftotext") = "" Then L.Add(PopplerName)
        Dim t = New AndroidBuilder(s, New GameProject()).FindTools()
        If t.Java = "" OrElse t.Keytool = "" Then L.Add(JavaName)
        If t.AndroidJar Is Nothing OrElse (String.IsNullOrEmpty(t.Aapt) AndAlso String.IsNullOrEmpty(t.Aapt2)) OrElse String.IsNullOrEmpty(t.Zipalign) OrElse t.ApksignerJar Is Nothing Then L.Add(AndroidName)
        Return L
    End Function

    ''' <summary>Installs what is missing; with force (Repair), downloads everything again.</summary>
    Public Async Function InstallOrRepair(s As AppSettings, force As Boolean, ct As CancellationToken) As Task
        Dim missing = If(force, New List(Of String) From {PopplerName, JavaName, AndroidName}, Check(s))
        If missing.Count = 0 Then Say("All tools are fine.") : Return
        Say("Installing: " & String.Join(", ", missing))
        If missing.Contains(PopplerName) Then s.PopplerPath = "" : Await SetupPoppler(s, ct)
        If missing.Contains(JavaName) Then s.JdkPath = "" : Await SetupJava(s, ct)
        If missing.Contains(AndroidName) Then s.AndroidSdkPath = "" : Await SetupAndroid(s, ct)
        s.Save()
        Dim still = Check(s)
        If still.Count > 0 Then Throw New Exception("Still missing after the download: " & String.Join(", ", still))
        Say("✔ All tools are ready.")
    End Function
End Class
