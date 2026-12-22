Option Strict On
Option Infer On
Imports System.IO

''' <summary>Studio settings. Portable: everything (settings, tools, AI models, games, builds) lives in one folder —
''' the Studio's own folder, or C:\BoardGameStudio when that folder cannot be used (read-only, or a path with
''' Greek letters or spaces, which the Android tools cannot handle).</summary>
Public Class AppSettings
    Public Property JdkPath As String = ""          ' Java runtime folder (has bin\java.exe and bin\keytool.exe)
    Public Property AndroidSdkPath As String = ""   ' Android build files (android.jar, aapt2, zipalign, apksigner.jar) — tools\android
    Public Property PopplerPath As String = ""
    Public Property RealEsrganPath As String = ""
    Public Property TesseractPath As String = ""
    ' ---- AI ----
    ''' <summary>"local" = built-in AI (default), "ollama", "online" (API key), "off".</summary>
    Public Property AiMode As String = "local"
    Public Property LocalModelId As String = ""      ' id from ModelCatalog; "" = choose by this PC; "custom" = LocalModelFile
    Public Property LocalModelFile As String = ""
    Public Property LocalBackend As String = "auto"  ' auto | gpu | cpu
    Public Property OllamaUrl As String = "http://localhost:11434"
    Public Property OllamaModel As String = ""
    Public Property OllamaContext As Integer = 32768
    Public Property OnlineProvider As String = "anthropic"   ' anthropic | openai (any OpenAI-compatible server)
    Public Property OnlineUrl As String = ""
    Public Property OnlineModel As String = ""
    Public Property OnlineKeyProtected As String = ""        ' encrypted for this Windows user
    ' ---- other ----
    Public Property LastProject As String = ""
    Public Property PlaytestPort As Integer = 8790
    Public Property Recent As New List(Of String)
    Public Property Advanced As Boolean = False
    Public Property FirstRunDone As Boolean = False
    Public Property CheckUpdates As Boolean = True
    ' when the rulebook is unclear: True = the Studio asks (when someone is there), False = the AI decides and goes on
    Public Property AskWhenUnclear As Boolean = True
    ''' <summary>"online": the rule-by-rule check and the rule tests are done by the online AI (an independent checker); "same" = the main AI.</summary>
    Public Property CheckAi As String = "same"
    ''' <summary>Smaller AI working memory and no guessing ahead: turned on after the Studio closed by itself while the AI used the graphics card.</summary>
    Public Property AiSafeMemory As Boolean
    ''' <summary>"online": the rules are written and fixed by the online AI (its key below), everything else by the main AI.</summary>
    Public Property RulesAi As String = "same"
    ' phone app updates: off | github (releases of a repository) | server (your own web server, uploaded with scp)
    Public Property AppUpdates As String = "off"
    Public Property UpdRepo As String = ""          ' owner/repo
    Public Property UpdTokenProtected As String = "" ' GitHub token, encrypted for this Windows user
    Public Property UpdSsh As String = ""           ' user@host
    Public Property UpdPort As Integer = 22
    Public Property UpdDir As String = ""           ' folder on the server
    Public Property UpdUrl As String = ""           ' the same folder on the web, e.g. https://example.com/games
    Public Property UpdAuto As Boolean = False      ' publish after every new app
    Public Property SkipVersion As String = ""

    Public Shared Function IsAscii(s As String) As Boolean
        Return s.All(Function(ch) AscW(ch) < 128)
    End Function

    Public Shared ReadOnly Property AppDir As String
        Get
            Return AppDomain.CurrentDomain.BaseDirectory
        End Get
    End Property

    Private Shared rootCache As String
    ''' <summary>The one folder where the Studio keeps everything.</summary>
    Public Shared ReadOnly Property Root As String
        Get
            If rootCache IsNot Nothing Then Return rootCache
            Dim own = AppDir.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)
            Dim env = Environment.GetEnvironmentVariable("BGS_ROOT")
            If Not String.IsNullOrEmpty(env) Then
                rootCache = env
            ElseIf IsAscii(own) AndAlso Not own.Contains(" ") AndAlso CanWrite(own) Then
                rootCache = own
            Else
                Dim drive = Path.GetPathRoot(Environment.GetFolderPath(Environment.SpecialFolder.System))
                If String.IsNullOrEmpty(drive) Then drive = Path.GetPathRoot(Path.GetTempPath())
                rootCache = Path.Combine(drive, "BoardGameStudio")
            End If
            Directory.CreateDirectory(rootCache)
            Return rootCache
        End Get
    End Property

    ''' <summary>True when the Studio could not use its own folder (explained once in the log).</summary>
    Public Shared ReadOnly Property UsesFallbackRoot As Boolean
        Get
            If Not String.IsNullOrEmpty(Environment.GetEnvironmentVariable("BGS_ROOT")) Then Return False
            Return Not String.Equals(Root.TrimEnd(Path.DirectorySeparatorChar), AppDir.TrimEnd(Path.DirectorySeparatorChar), StringComparison.OrdinalIgnoreCase)
        End Get
    End Property

    Private Shared Function CanWrite(dir As String) As Boolean
        Try
            Dim f = Path.Combine(dir, ".write-test-" & Guid.NewGuid().ToString("N"))
            File.WriteAllText(f, "ok")
            File.Delete(f)
            Return True
        Catch
            Return False
        End Try
    End Function

    ''' <summary>Old name kept for the build code: the plain-ASCII folder.</summary>
    Public Shared ReadOnly Property SafeRoot As String
        Get
            Return Root
        End Get
    End Property

    Private Shared Function Sub1(name As String) As String
        Dim d = Path.Combine(Root, name)
        Directory.CreateDirectory(d)
        Return d
    End Function
    Public Shared ReadOnly Property DataDir As String
        Get
            Return Sub1("data")
        End Get
    End Property
    Public Shared ReadOnly Property ToolsDir As String
        Get
            Return Sub1("tools")
        End Get
    End Property
    Public Shared ReadOnly Property ModelsDir As String
        Get
            Return Sub1("models")
        End Get
    End Property
    Public Shared ReadOnly Property GamesDir As String
        Get
            Return Sub1("Games")
        End Get
    End Property
    Private Shared ReadOnly Property FilePath As String
        Get
            Return Path.Combine(DataDir, "settings.json")
        End Get
    End Property

    Public Shared Function Load() As AppSettings
        Dim s As New AppSettings()
        Try
            If File.Exists(FilePath) Then
                Dim d = Json.Obj(Json.Parse(File.ReadAllText(FilePath)))
                s.JdkPath = Json.Str(d, "jdk")
                s.AndroidSdkPath = Json.Str(d, "androidSdk")
                s.PopplerPath = Json.Str(d, "poppler")
                s.RealEsrganPath = Json.Str(d, "realesrgan")
                s.TesseractPath = Json.Str(d, "tesseract")
                s.AiMode = Json.Str(d, "aiMode", s.AiMode)
                s.LocalModelId = Json.Str(d, "localModel")
                s.LocalModelFile = Json.Str(d, "localModelFile")
                s.LocalBackend = Json.Str(d, "localBackend", s.LocalBackend)
                s.OllamaUrl = Json.Str(d, "ollamaUrl", s.OllamaUrl)
                s.OllamaModel = Json.Str(d, "ollamaModel")
                s.OllamaContext = CInt(Json.Num(d, "ollamaContext", 32768))
                s.OnlineProvider = Json.Str(d, "onlineProvider", s.OnlineProvider)
                s.OnlineUrl = Json.Str(d, "onlineUrl")
                s.OnlineModel = Json.Str(d, "onlineModel")
                s.OnlineKeyProtected = Json.Str(d, "onlineKey")
                s.LastProject = Json.Str(d, "lastProject")
                s.PlaytestPort = CInt(Json.Num(d, "playtestPort", 8790))
                s.Advanced = Bool(d, "advanced", False)
                s.FirstRunDone = Bool(d, "firstRunDone", False)
                s.CheckUpdates = Bool(d, "checkUpdates", True)
                s.AskWhenUnclear = Bool(d, "askWhenUnclear", True)
                s.CheckAi = Json.Str(d, "checkAi", "same")
                s.AiSafeMemory = Bool(d, "aiSafeMemory", False)
                s.RulesAi = Json.Str(d, "rulesAi", "same")
                s.AppUpdates = Json.Str(d, "appUpdates", "off") : s.UpdRepo = Json.Str(d, "updRepo") : s.UpdTokenProtected = Json.Str(d, "updToken")
                s.UpdSsh = Json.Str(d, "updSsh") : s.UpdPort = CInt(Json.Num(d, "updPort", 22)) : s.UpdDir = Json.Str(d, "updDir") : s.UpdUrl = Json.Str(d, "updUrl")
                s.UpdAuto = Bool(d, "updAuto", False)
                s.SkipVersion = Json.Str(d, "skipVersion")
                Dim r = Json.Arr(Json.GetV(d, "recent"))
                If r IsNot Nothing Then s.Recent = r.Select(Function(x) CStr(x)).Where(Function(x) Directory.Exists(x)).ToList()
            End If
        Catch
        End Try
        s.AutoDetect()
        Return s
    End Function

    Private Shared Function Bool(d As Dictionary(Of String, Object), key As String, def As Boolean) As Boolean
        Dim v = Json.GetV(d, key)
        Return If(TypeOf v Is Boolean, CBool(v), def)
    End Function

    Public Sub Save()
        Dim d = Json.NewObj("jdk", JdkPath, "androidSdk", AndroidSdkPath, "poppler", PopplerPath, "realesrgan", RealEsrganPath,
                            "tesseract", TesseractPath, "aiMode", AiMode, "localModel", LocalModelId, "localModelFile", LocalModelFile, "localBackend", LocalBackend,
                            "ollamaUrl", OllamaUrl, "ollamaModel", OllamaModel, "ollamaContext", CDbl(OllamaContext),
                            "onlineProvider", OnlineProvider, "onlineUrl", OnlineUrl, "onlineModel", OnlineModel, "onlineKey", OnlineKeyProtected,
                            "lastProject", LastProject, "playtestPort", CDbl(PlaytestPort), "advanced", Advanced, "firstRunDone", FirstRunDone,
                            "checkUpdates", CheckUpdates, "askWhenUnclear", AskWhenUnclear, "checkAi", CheckAi, "aiSafeMemory", AiSafeMemory, "rulesAi", RulesAi, "appUpdates", AppUpdates, "updRepo", UpdRepo, "updToken", UpdTokenProtected,
                            "updSsh", UpdSsh, "updPort", CDbl(UpdPort), "updDir", UpdDir, "updUrl", UpdUrl, "updAuto", UpdAuto, "skipVersion", SkipVersion, "recent", Recent.Cast(Of Object).ToList())
        File.WriteAllText(FilePath, Json.Stringify(d))
    End Sub

    Public Property UpdToken As String
        Get
            Return SecretBox.Unprotect(UpdTokenProtected)
        End Get
        Set(value As String)
            UpdTokenProtected = SecretBox.Protect(value)
        End Set
    End Property

    ''' <summary>Where the phone apps look for a newer version (written into each app; empty = they don't look).</summary>
    Public Function UpdateSourceFor(gameId As String) As String
        Select Case AppUpdates
            Case "github" : Return If(UpdRepo.Contains("/"), "github:" & UpdRepo.Trim().Trim("/"c), "")
            Case "server" : Return If(UpdUrl.StartsWith("http"), UpdUrl.Trim().TrimEnd("/"c) & "/" & gameId & ".json", "")
        End Select
        Return ""
    End Function

    ''' <summary>The online AI key, decrypted (Windows keeps it locked to this user account).</summary>
    Public Property OnlineKey As String
        Get
            Return SecretBox.Unprotect(OnlineKeyProtected)
        End Get
        Set(value As String)
            OnlineKeyProtected = SecretBox.Protect(value)
        End Set
    End Property

    ''' <summary>Fill empty paths from the portable tools folder (and, for developers, the usual install places).</summary>
    Public Sub AutoDetect()
        Dim t = ToolsDir
        If String.IsNullOrEmpty(JdkPath) OrElse Not Directory.Exists(JdkPath) Then
            Dim j = FindSub(Path.Combine(t, "java"), "bin")
            If j = "" Then j = FindSub(Path.Combine(t, "jdk"), "bin")
            JdkPath = FirstDir(j, Environment.GetEnvironmentVariable("JAVA_HOME"))
#If MONOCHECK Then
            If JdkPath = "" AndAlso File.Exists("/usr/bin/java") Then JdkPath = "/usr"
#End If
        End If
        If String.IsNullOrEmpty(AndroidSdkPath) OrElse Not Directory.Exists(AndroidSdkPath) Then
            AndroidSdkPath = FirstDir(Path.Combine(t, "android"), Path.Combine(t, "android-sdk"), Environment.GetEnvironmentVariable("ANDROID_HOME"))
        End If
        If String.IsNullOrEmpty(PopplerPath) OrElse Not Directory.Exists(PopplerPath) Then
            PopplerPath = FindSub(Path.Combine(t, "poppler"), "pdftotext.exe")
#If MONOCHECK Then
            If PopplerPath = "" AndAlso File.Exists("/usr/bin/pdftotext") Then PopplerPath = "/usr/bin"
#End If
        End If
        If String.IsNullOrEmpty(RealEsrganPath) OrElse Not File.Exists(RealEsrganPath) Then
            Dim d = FindSub(Path.Combine(t, "realesrgan"), "realesrgan-ncnn-vulkan.exe")
            RealEsrganPath = If(d = "", "", Path.Combine(d, "realesrgan-ncnn-vulkan.exe"))
        End If
        If String.IsNullOrEmpty(TesseractPath) OrElse Not File.Exists(TesseractPath) Then
            Dim cands As New List(Of String) From {Path.Combine(t, "tesseract", "tesseract.exe"),
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Tesseract-OCR", "tesseract.exe")}
#If MONOCHECK Then
            cands.Add("/usr/local/bin/tesseract") : cands.Add("/usr/bin/tesseract")
#End If
            TesseractPath = If(cands.FirstOrDefault(Function(c) File.Exists(c)), "")
        End If
    End Sub

    Private Shared Function FirstDir(ParamArray c() As String) As String
        For Each d In c
            If Not String.IsNullOrEmpty(d) AndAlso Directory.Exists(d) Then Return d
        Next
        Return ""
    End Function

    ''' <summary>Finds the folder (at any depth up to 4) that directly contains the given file or folder name.</summary>
    Public Shared Function FindSub(root As String, name As String) As String
        If Not Directory.Exists(root) Then Return ""
        Dim q As New Queue(Of Tuple(Of String, Integer))
        q.Enqueue(Tuple.Create(root, 0))
        While q.Count > 0
            Dim cur = q.Dequeue()
            If File.Exists(Path.Combine(cur.Item1, name)) OrElse Directory.Exists(Path.Combine(cur.Item1, name)) Then Return cur.Item1
            If cur.Item2 < 4 Then
                Try
                    For Each d In Directory.GetDirectories(cur.Item1) : q.Enqueue(Tuple.Create(d, cur.Item2 + 1)) : Next
                Catch
                End Try
            End If
        End While
        Return ""
    End Function

    Public Sub AddRecent(p As String)
        Recent.RemoveAll(Function(x) String.Equals(x, p, StringComparison.OrdinalIgnoreCase))
        Recent.Insert(0, p)
        If Recent.Count > 10 Then Recent.RemoveRange(10, Recent.Count - 10)
        LastProject = p
    End Sub
End Class

''' <summary>Keeps the online AI key unreadable for other Windows users (DPAPI).</summary>
Public NotInheritable Class SecretBox
    Private Sub New()
    End Sub
    Public Shared Function Protect(plain As String) As String
        If String.IsNullOrEmpty(plain) Then Return ""
        Dim b = Text.Encoding.UTF8.GetBytes(plain)
#If NETCOREAPP Then
        If OperatingSystem.IsWindows() Then
            Return "dp:" & Convert.ToBase64String(Security.Cryptography.ProtectedData.Protect(b, Nothing, Security.Cryptography.DataProtectionScope.CurrentUser))
        End If
#End If
        Return "b64:" & Convert.ToBase64String(b)
    End Function
    Public Shared Function Unprotect(stored As String) As String
        If String.IsNullOrEmpty(stored) Then Return ""
        Try
#If NETCOREAPP Then
            If stored.StartsWith("dp:") AndAlso OperatingSystem.IsWindows() Then
                Return Text.Encoding.UTF8.GetString(Security.Cryptography.ProtectedData.Unprotect(Convert.FromBase64String(stored.Substring(3)), Nothing, Security.Cryptography.DataProtectionScope.CurrentUser))
            End If
#End If
            If stored.StartsWith("b64:") Then Return Text.Encoding.UTF8.GetString(Convert.FromBase64String(stored.Substring(4)))
        Catch
        End Try
        Return ""
    End Function
End Class
