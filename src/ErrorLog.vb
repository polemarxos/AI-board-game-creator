Option Strict On
Option Infer On
Imports System.IO
Imports System.IO.Compression
Imports System.Text

''' <summary>Keeps a log file per day in data\logs (the last 14 days): everything the Studio writes in its log box,
''' plus every error with its details. "Report a problem" packs the logs and the PC details into one zip.</summary>
Public NotInheritable Class ErrorLog
    Private Sub New()
    End Sub
    Private Shared ReadOnly gate As New Object()

    Public Shared ReadOnly Property Folder As String
        Get
            Dim d = Path.Combine(AppSettings.DataDir, "logs")
            Directory.CreateDirectory(d)
            Return d
        End Get
    End Property

    Public Shared ReadOnly Property TodayFile As String
        Get
            Return Path.Combine(Folder, "studio-" & Date.Now.ToString("yyyy-MM-dd") & ".log")
        End Get
    End Property

    ''' <summary>Removes logs older than 14 days and writes the start line.</summary>
    Public Shared Sub Start()
        Try
            For Each f In Directory.GetFiles(Folder, "studio-*.log")
                If File.GetLastWriteTime(f) < Date.Now.AddDays(-14) Then File.Delete(f)
            Next
        Catch
        End Try
        Write("===== Board Game Studio " & Updater.CurrentVersion.ToString(3) & " started · " & Environment.OSVersion.VersionString & " · " & AppSettings.Root)
    End Sub

    Public Shared Sub Write(text As String)
        If String.IsNullOrEmpty(text) Then Return
        Try
            SyncLock gate
                File.AppendAllText(TodayFile, Date.Now.ToString("HH:mm:ss") & "  " & text.Replace(vbCrLf, vbLf).Replace(vbLf, vbLf & "          ") & Environment.NewLine, Encoding.UTF8)
            End SyncLock
        Catch
        End Try
    End Sub

    Public Shared Sub Problem(where As String, ex As Exception)
        If ex Is Nothing Then Return
        Write("ERROR in " & where & ": " & ex.ToString())
    End Sub

    ''' <summary>Facts about this PC that help to find a problem (no keys, no passwords, no personal files).</summary>
    Public Shared Function SystemReport(s As AppSettings) As String
        Dim sb As New StringBuilder()
        sb.AppendLine("Board Game Studio " & Updater.CurrentVersion.ToString(3))
        sb.AppendLine("Windows: " & Environment.OSVersion.VersionString & If(Environment.Is64BitOperatingSystem, " (64-bit)", ""))
        sb.AppendLine(".NET: " & Environment.Version.ToString())
        sb.AppendLine("Folder: " & AppSettings.Root & If(AppSettings.UsesFallbackRoot, " (fallback; program in " & AppSettings.AppDir & ")", ""))
        Try
            sb.AppendLine("Graphics card: " & Hardware.GpuName() & " · " & Hardware.VramGB().ToString("0.0") & " GB · Vulkan " & If(Hardware.HasVulkan(), "yes", "no"))
            sb.AppendLine("Memory: " & Hardware.RamGB().ToString("0.0") & " GB")
            sb.AppendLine("Free disk: " & (New DriveInfo(Path.GetPathRoot(AppSettings.Root)).AvailableFreeSpace / 1.0E9).ToString("0.0") & " GB")
        Catch
        End Try
        sb.AppendLine("AI: " & Ai.Describe(s) & " · runs on: " & s.LocalBackend)
        Try
            Dim missing = ToolSetup.Check(s)
            sb.AppendLine("Tools: " & If(missing.Count = 0, "all installed", "missing " & String.Join(", ", missing)))
        Catch ex As Exception
            sb.AppendLine("Tools: check failed (" & ex.Message & ")")
        End Try
        Return sb.ToString()
    End Function

    ''' <summary>Makes BoardGameStudio-report-….zip on the Desktop with the last logs, the PC details and (optionally)
    ''' the open game's rules. Returns the zip's path.</summary>
    Public Shared Function MakeReport(s As AppSettings, proj As GameProject) As String
        Dim desk = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory)
        If String.IsNullOrEmpty(desk) OrElse Not Directory.Exists(desk) Then desk = AppSettings.Root
        Dim zipPath = Path.Combine(desk, "BoardGameStudio-report-" & Date.Now.ToString("yyyyMMdd-HHmm") & ".zip")
        If File.Exists(zipPath) Then File.Delete(zipPath)
        Using z = IO.Compression.ZipFile.Open(zipPath, ZipArchiveMode.Create)
            Dim info = z.CreateEntry("pc-and-studio.txt")
            Using w As New StreamWriter(info.Open(), New UTF8Encoding(False))
                w.Write(SystemReport(s))
            End Using
            For Each f In Directory.GetFiles(Folder, "studio-*.log").OrderByDescending(Function(x) x).Take(3)
                ' the log file may be open for writing: copy it first
                Dim tmp = Path.GetTempFileName()
                SyncLock gate
                    File.Copy(f, tmp, True)
                End SyncLock
                z.CreateEntryFromFile(tmp, "logs/" & Path.GetFileName(f))
                File.Delete(tmp)
            Next
            If proj IsNot Nothing Then
                For Each f In {proj.GameFile, Path.Combine(proj.Folder, "design.json"), Path.Combine(proj.Folder, "blueprint.json"),
                               Path.Combine(proj.Folder, "autobuild", "analysis.json"), Path.Combine(proj.Folder, "autobuild", "last-test.json")}
                    If File.Exists(f) Then z.CreateEntryFromFile(f, "game/" & Path.GetFileName(f))
                Next
            End If
        End Using
        Return zipPath
    End Function
End Class
