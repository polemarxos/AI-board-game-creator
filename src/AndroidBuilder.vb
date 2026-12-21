Option Strict On
Option Infer On
Imports System.Drawing
Imports System.IO
Imports System.IO.Compression
Imports System.Text
Imports System.Text.RegularExpressions

''' <summary>Builds and signs the APK with the plain Android command-line tools (no Gradle, no Android Studio):
''' the app code is precompiled (Runtime\android\classes.dex), so only aapt2 → zipalign → apksigner (Java) run.</summary>
Public Class AndroidBuilder
    Private ReadOnly s As AppSettings
    Private ReadOnly p As GameProject
    Public Log As Action(Of String) = Sub(m) Debug.WriteLine(m)

    Public Sub New(settings As AppSettings, project As GameProject)
        s = settings : p = project
    End Sub

    Public Class ToolSet
        Public Java, Javac, Keytool, AndroidJar, Aapt, Aapt2, Zipalign, D8Jar, Dx, ApksignerJar, ApksignerExe As String
        Public Problems As New List(Of String)
        Public ReadOnly Property Ready As Boolean
            Get
                Return Problems.Count = 0
            End Get
        End Property
    End Class

    Public Function FindTools() As ToolSet
        Dim t As New ToolSet()
        Dim jbin = Path.Combine(s.JdkPath, "bin")
        t.Java = ToolRunner.Exe(jbin, "java") : t.Keytool = ToolRunner.Exe(jbin, "keytool")
        If t.Java = "" Then t.Problems.Add("Java not found. Press 'Install tools' (or 'Repair tools').")
        If t.Keytool = "" Then t.Problems.Add("keytool not found in the Java folder. Press 'Repair tools'.")
        Dim sdk = s.AndroidSdkPath
        If sdk <> "" AndAlso Directory.Exists(sdk) Then
            ' portable layout: tools\android has the files directly
            If File.Exists(Path.Combine(sdk, "android.jar")) Then t.AndroidJar = Path.Combine(sdk, "android.jar")
            Dim dirs As New List(Of String) From {sdk}
            ' full Android SDK layout (platforms\android-NN, build-tools\NN)
            If Directory.Exists(Path.Combine(sdk, "platforms")) AndAlso t.AndroidJar Is Nothing Then
                Dim plats = Directory.GetDirectories(Path.Combine(sdk, "platforms")).Where(Function(d) File.Exists(Path.Combine(d, "android.jar"))).
                    OrderByDescending(Function(d) VerNum(Path.GetFileName(d))).ToList()
                If plats.Count > 0 Then t.AndroidJar = Path.Combine(plats(0), "android.jar")
            End If
            If Directory.Exists(Path.Combine(sdk, "build-tools")) Then dirs.AddRange(Directory.GetDirectories(Path.Combine(sdk, "build-tools")).OrderByDescending(Function(d) VerNum(Path.GetFileName(d))))
            For Each bt In dirs
                Dim a = ToolRunner.Exe(bt, "aapt"), a2 = ToolRunner.Exe(bt, "aapt2")
                If a = "" AndAlso a2 = "" Then Continue For
                t.Aapt = a : t.Aapt2 = a2
                t.Zipalign = ToolRunner.Exe(bt, "zipalign")
                For Each j In {Path.Combine(bt, "lib", "apksigner.jar"), Path.Combine(bt, "apksigner.jar")}
                    If File.Exists(j) Then t.ApksignerJar = j : Exit For
                Next
                Exit For
            Next
        End If
        If t.AndroidJar Is Nothing Then t.Problems.Add("android.jar not found. Press 'Install tools' (or 'Repair tools').")
        If String.IsNullOrEmpty(t.Aapt) AndAlso String.IsNullOrEmpty(t.Aapt2) Then t.Problems.Add("aapt2 not found. Press 'Repair tools'.")
        If String.IsNullOrEmpty(t.Zipalign) Then t.Problems.Add("zipalign not found. Press 'Repair tools'.")
        If t.ApksignerJar Is Nothing Then t.Problems.Add("apksigner not found. Press 'Repair tools'.")
        If Not File.Exists(Path.Combine(AppSettings.AppDir, "Runtime", "android", "classes.dex")) Then t.Problems.Add("Runtime\android\classes.dex is missing — reinstall the Studio.")
        Return t
    End Function

    Private Shared Function VerNum(name As String) As Double
        Dim m = Regex.Match(name, "(\d+)(?:\.(\d+))?(?:\.(\d+))?")
        If Not m.Success Then Return 0
        Return CDbl(m.Groups(1).Value) * 1000000 + If(m.Groups(2).Success, CDbl(m.Groups(2).Value) * 1000, 0) + If(m.Groups(3).Success, CDbl(m.Groups(3).Value), 0)
    End Function

    Private Sub Say(m As String)
        Log?.Invoke(m)
    End Sub

    Private Sub Need(r As ToolRunner.Result, what As String)
        If Not r.Ok Then Throw New Exception(what & " failed (exit " & r.ExitCode & "):" & vbLf & r.Output)
    End Sub

    Public Shared Function Ports(gameId As String) As Tuple(Of Integer, Integer)
        Dim h As UInteger = 2166136261UI
        For Each c In gameId
            h = CUInt((CULng(h Xor CUInt(AscW(c))) * 16777619UL) And &HFFFFFFFFUL)
        Next
        Return Tuple.Create(42000 + CInt(h Mod 1000UI), 44000 + CInt(h Mod 100UI) * 20)
    End Function

    ''' <summary>Builds the signed APK and returns its path.</summary>
    Public Function Build() As String
        Dim t = FindTools()
        If Not t.Ready Then Throw New Exception("Some build tools are missing:" & vbLf & String.Join(vbLf, t.Problems))
        Say("Checking the rules…")
        Dim text = File.ReadAllText(p.GameFile)
        Dim issues = RulesValidator.Check(text, p.GameDir)
        Dim errs = issues.Where(Function(i) i.IsError).ToList()
        If errs.Count > 0 Then Throw New Exception("game.json has errors — fix them first:" & vbLf & String.Join(vbLf, errs.Take(20)))
        Dim g = Json.Obj(Json.Parse(text))
        Dim gameId = Json.Str(g, "id")
        Dim theme = Json.Obj(Json.GetV(g, "theme"))
        Dim bg = Json.Str(theme, "bg", "#20263a")
        If Not Regex.IsMatch(bg, "^#[0-9a-fA-F]{6}$") Then bg = "#20263a"
        If Not Regex.IsMatch(p.PackageId, "^[a-z][a-z0-9_]*(\.[a-z][a-z0-9_]*)+$") Then Throw New Exception("The package name '" & p.PackageId & "' is not valid (example: com.boardgames.mygame).")

        ' build in a folder without Greek letters or spaces (the Android tools need that)
        Dim b = If(AppSettings.IsAscii(p.Folder) AndAlso Not p.Folder.Contains(" "), Path.Combine(p.Folder, "build"), Path.Combine(AppSettings.SafeRoot, "build", GameProject.Slug(p.Name)))
        If Directory.Exists(b) Then Directory.Delete(b, True)
        Dim resDir = Path.Combine(b, "res"), assetsDir = Path.Combine(b, "assets")
        For Each d In {resDir, assetsDir} : Directory.CreateDirectory(d) : Next

        ' ---- the app code is the same for every game (Runtime\android\classes.dex); per-game values go in assets\bgs.cfg ----
        Dim rt = Path.Combine(AppSettings.AppDir, "Runtime")
        Dim ports = AndroidBuilder.Ports(gameId)
        Dim fill = Function(s1 As String) s1.Replace("__PKG__", p.PackageId)
        File.WriteAllText(Path.Combine(assetsDir, "bgs.cfg"), "game=" & gameId & vbLf & "bg=" & bg & vbLf & "udp=" & ports.Item1 & vbLf & "tcp=" & ports.Item2 & vbLf &
                          "update=" & s.UpdateSourceFor(gameId) & vbLf, New UTF8Encoding(False))
        Dim orient = If({"portrait", "landscape", "sensorLandscape", "sensorPortrait", "fullSensor", "unspecified"}.Contains(p.Orientation), p.Orientation, "portrait")
        Dim manifest = fill(File.ReadAllText(Path.Combine(rt, "android", "AndroidManifest.xml"))).
            Replace("__VCODE__", p.VersionCode.ToString()).Replace("__VNAME__", Xml(p.VersionName)).Replace("__ORIENT__", orient)
        Dim manifestFile = Path.Combine(b, "AndroidManifest.xml")
        File.WriteAllText(manifestFile, manifest, New UTF8Encoding(False))

        ' ---- resources: app name and icons ----
        Dim title = Json.Obj(Json.GetV(g, "title"))
        Dim nameEn = If(title IsNot Nothing, Json.Str(title, "en", p.Name), Json.Str(g, "title", p.Name))
        WriteStrings(Path.Combine(resDir, "values"), nameEn)
        If title IsNot Nothing Then
            For Each kv In title
                If kv.Key <> "en" AndAlso TypeOf kv.Value Is String AndAlso Regex.IsMatch(kv.Key, "^[a-z]{2}$") AndAlso CStr(kv.Value) <> nameEn Then WriteStrings(Path.Combine(resDir, "values-" & kv.Key), CStr(kv.Value))
            Next
        End If
        MakeIcons(resDir, g, nameEn, bg)

        ' ---- assets: the runtime + this game ----
        Say("Copying the game files…")
        CopyDir(Path.Combine(rt, "www"), Path.Combine(assetsDir, "www"), "game")
        CopyDir(p.GameDir, Path.Combine(assetsDir, "www", "game"), Nothing)
        Say(AppImages.Optimize(Path.Combine(assetsDir, "www", "game")))

        Dim dex = Path.Combine(rt, "android", "classes.dex")

        ' ---- package ----
        Say("Packaging…")
        Dim unsigned = Path.Combine(b, "unsigned.apk")
        If Not String.IsNullOrEmpty(t.Aapt) Then
            Need(ToolRunner.Run(t.Aapt, "package -f -M " & ToolRunner.Q(manifestFile) & " -S " & ToolRunner.Q(resDir) & " -A " & ToolRunner.Q(assetsDir) &
                                " -I " & ToolRunner.Q(t.AndroidJar) & " -F " & ToolRunner.Q(unsigned), b, AddressOf Say, 900000), "aapt package")
        Else
            Dim flat = Path.Combine(b, "res.zip")
            Need(ToolRunner.Run(t.Aapt2, "compile --dir " & ToolRunner.Q(resDir) & " -o " & ToolRunner.Q(flat), b, AddressOf Say), "aapt2 compile")
            Need(ToolRunner.Run(t.Aapt2, "link -o " & ToolRunner.Q(unsigned) & " -I " & ToolRunner.Q(t.AndroidJar) & " --manifest " & ToolRunner.Q(manifestFile) &
                                " -A " & ToolRunner.Q(assetsDir) & " " & ToolRunner.Q(flat), b, AddressOf Say, 900000), "aapt2 link")
        End If
        Using z = ZipFile.Open(unsigned, ZipArchiveMode.Update)
            Dim old = z.GetEntry("classes.dex")
            If old IsNot Nothing Then old.Delete()
            z.CreateEntryFromFile(dex, "classes.dex", CompressionLevel.Optimal)
        End Using
        Dim aligned = Path.Combine(b, "aligned.apk")
        Need(ToolRunner.Run(t.Zipalign, "-f -p 4 " & ToolRunner.Q(unsigned) & " " & ToolRunner.Q(aligned), b, AddressOf Say), "zipalign")

        ' ---- sign ----
        Dim ksReal = If(Path.IsPathRooted(p.KeystoreFile), p.KeystoreFile, Path.Combine(p.Folder, p.KeystoreFile))
        Dim ks = Path.Combine(b, "release.keystore")
        If File.Exists(ksReal) Then File.Copy(ksReal, ks, True)
        If p.KeyPass = "" Then p.KeyPass = If(File.Exists(ks), GameProject.Slug(p.Name) & Date.Now.Year.ToString(), GameProject.NewKeyPass()) : p.Save()
        If Not File.Exists(ks) Then
            If t.Keytool = "" Then Throw New Exception("keytool not found in the Java folder.")
            Say("Creating the signing key " & Path.GetFileName(ks) & " — keep it: updates must be signed with the same key.")
            Dim dn = "CN=" & Regex.Replace(p.Name, "[^A-Za-z0-9 ]", "").Trim() & ", O=Board Game Studio, C=GR"
            Need(ToolRunner.Run(t.Keytool, "-genkeypair -keystore " & ToolRunner.Q(ks) & " -alias " & ToolRunner.Q(p.KeyAlias) & " -keyalg RSA -keysize 2048 -validity 10000" &
                                " -storepass " & ToolRunner.Q(p.KeyPass) & " -keypass " & ToolRunner.Q(p.KeyPass) & " -dname " & ToolRunner.Q(dn), b, AddressOf Say), "keytool")
        End If
        If Not File.Exists(ksReal) Then File.Copy(ks, ksReal)
        Directory.CreateDirectory(p.OutDir)
        Dim signedTmp = Path.Combine(b, "signed.apk")
        Dim outApk = Path.Combine(p.OutDir, GameProject.Slug(p.Name) & "-" & Regex.Replace(p.VersionName, "[^0-9A-Za-z._-]", "") & ".apk")
        If File.Exists(outApk) Then File.Delete(outApk)
        Say("Signing…")
        Dim signArgs = "sign --ks " & ToolRunner.Q(ks) & " --ks-key-alias " & ToolRunner.Q(p.KeyAlias) & " --ks-pass pass:" & p.KeyPass & " --key-pass pass:" & p.KeyPass &
                       " --min-sdk-version 21 --out " & ToolRunner.Q(signedTmp) & " " & ToolRunner.Q(aligned)
        If t.ApksignerJar IsNot Nothing Then
            Need(ToolRunner.Run(t.Java, "-jar " & ToolRunner.Q(t.ApksignerJar) & " " & signArgs, b, AddressOf Say), "apksigner")
        Else
            Need(ToolRunner.Run(t.ApksignerExe, signArgs, b, AddressOf Say), "apksigner")
        End If
        File.Copy(signedTmp, outApk, True)
        ' remembers which rules this app was made from (the Home screen makes a new app only when they changed)
        File.WriteAllText(outApk & ".rules", RulesHash(p))
        Dim mb = New FileInfo(outApk).Length / 1048576.0
        Say("Done: " & outApk & " (" & mb.ToString("0.0") & " MB)")
        Return outApk
    End Function

    Public Shared Function RulesHash(pr As GameProject) As String
        If Not File.Exists(pr.GameFile) Then Return ""
        Using h = Security.Cryptography.SHA256.Create()
            Return BitConverter.ToString(h.ComputeHash(File.ReadAllBytes(pr.GameFile))).Replace("-", "")
        End Using
    End Function

    Private Shared Function Xml(s1 As String) As String
        Return s1.Replace("&", "&amp;").Replace("<", "&lt;").Replace(">", "&gt;").Replace("""", "&quot;")
    End Function

    Private Shared Sub WriteStrings(dir As String, appName As String)
        Directory.CreateDirectory(dir)
        Dim esc = Xml(appName).Replace("'", "\'")
        File.WriteAllText(Path.Combine(dir, "strings.xml"), "<?xml version=""1.0"" encoding=""utf-8""?>" & vbLf & "<resources><string name=""app_name"">" & esc & "</string></resources>" & vbLf, New UTF8Encoding(False))
    End Sub

    Private Sub MakeIcons(resDir As String, g As Dictionary(Of String, Object), name As String, bg As String)
        Dim srcFile As String = Nothing
        Dim theme = Json.Obj(Json.GetV(g, "theme"))
        Dim candidates As New List(Of String)
        If p.Icon <> "" Then candidates.Add(p.Icon)
        candidates.Add(Json.Str(theme, "icon")) : candidates.Add(Json.Str(theme, "cover"))
        Dim cl = Json.Arr(Json.GetV(g, "cards"))
        If cl IsNot Nothing Then candidates.AddRange(cl.Select(Function(c) Json.Str(Json.Obj(c), "image")))
        For Each c In candidates
            If c = "" Then Continue For
            Dim f = If(Path.IsPathRooted(c), c, Path.Combine(p.GameDir, c.Replace("/"c, Path.DirectorySeparatorChar)))
            If File.Exists(f) Then srcFile = f : Exit For
        Next
        Dim bgc = ColorTranslator.FromHtml(bg)
        Dim accent = Color.FromArgb(227, 176, 75)
        Try
            Dim a = Json.Str(theme, "accent")
            If Regex.IsMatch(a, "^#[0-9a-fA-F]{6}$") Then accent = ColorTranslator.FromHtml(a)
        Catch
        End Try
        Dim src As Bitmap = If(srcFile IsNot Nothing, ImageTools.Load(srcFile), Nothing)
        Try
            For Each kv In {Tuple.Create("mdpi", 48), Tuple.Create("hdpi", 72), Tuple.Create("xhdpi", 96), Tuple.Create("xxhdpi", 144), Tuple.Create("xxxhdpi", 192)}
                Dim d = Path.Combine(resDir, "mipmap-" & kv.Item1)
                Directory.CreateDirectory(d)
                Using ic = If(src IsNot Nothing, ImageTools.Icon(src, kv.Item2, bgc), ImageTools.TextIcon(name, kv.Item2, accent, bgc))
                    ic.Save(Path.Combine(d, "ic_launcher.png"), Imaging.ImageFormat.Png)
                End Using
            Next
        Finally
            If src IsNot Nothing Then src.Dispose()
        End Try
    End Sub

    Private Shared Sub CopyDir(src As String, dst As String, skipTop As String)
        Directory.CreateDirectory(dst)
        For Each f In Directory.GetFiles(src)
            Dim n = Path.GetFileName(f)
            If n.StartsWith(".") OrElse n.EndsWith("~") OrElse n.Equals("thumbs.db", StringComparison.OrdinalIgnoreCase) Then Continue For
            File.Copy(f, Path.Combine(dst, n), True)
        Next
        For Each d In Directory.GetDirectories(src)
            Dim n = Path.GetFileName(d)
            If skipTop IsNot Nothing AndAlso n.Equals(skipTop, StringComparison.OrdinalIgnoreCase) Then Continue For
            If n.StartsWith(".") OrElse n.StartsWith("_") Then Continue For
            CopyDir(d, Path.Combine(dst, n), Nothing)
        Next
    End Sub
End Class
