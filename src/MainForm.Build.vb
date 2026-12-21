Option Strict On
Option Infer On
Imports System.Drawing
Imports System.IO
Imports System.Threading
Imports System.Windows.Forms

Partial Public Class MainForm
    Private bStatus As TextBox
    Private bLast As String = ""

    Private Function BuildBuildTab() As TabPage
        Dim tp As New TabPage("6 · Make the app") With {.Padding = New Padding(10)}
        bStatus = New TextBox() With {.Dock = DockStyle.Fill, .Multiline = True, .ReadOnly = True, .ScrollBars = ScrollBars.Vertical, .Font = New Font("Consolas", 10)}
        tp.Controls.Add(bStatus)
        tp.Controls.Add(Row(MkBtn("📱 Send to my phone (Wi-Fi)", AddressOf SendToPhone, 230), MkBtn("🔌 Install with USB cable", AddressOf InstallUsb)))
        tp.Controls.Add(Row(MkBtn("Make the app", AddressOf BuildApk, 160), MkBtn("New version + make the app", AddressOf BumpAndBuild),
                            MkBtn("Open output folder", Sub() If proj IsNot Nothing Then Directory.CreateDirectory(proj.OutDir) : OpenPath(proj.OutDir)),
                            MkBtn("Check tools", AddressOf RefreshBuildTab), MkBtn("Back up the signing key…", Sub() BackupKeystore(False)), MkBtn("Settings…", Sub() GoTo1(tabSettings))))
        tp.Controls.Add(New Label() With {.Dock = DockStyle.Top, .Height = 58, .ForeColor = Color.DimGray, .Text =
            "Builds a signed APK with the plain Android command-line tools (no Android Studio needed). The first build creates release.keystore in the project folder:" & vbLf &
            "keep it safe — every update of the app must be signed with the same key. Copy the APK to the phone and open it (allow installing from this source)."})
        Return tp
    End Function

    Private Sub RefreshBuildTab()
        If proj Is Nothing Then Return
        Dim t = New AndroidBuilder(S, proj).FindTools()
        Dim sb As New System.Text.StringBuilder()
        sb.AppendLine("App:      " & proj.Name & "   (" & proj.PackageId & ", version " & proj.VersionName & " / code " & proj.VersionCode & ")")
        sb.AppendLine("Key:      " & Path.Combine(proj.Folder, proj.KeystoreFile) & If(File.Exists(Path.Combine(proj.Folder, proj.KeystoreFile)), "  (exists)", "  (created on the first build)") &
                      "  alias " & proj.KeyAlias & ", password in project.json (keep it with the key)")
        sb.AppendLine()
        sb.AppendLine("Java:         " & If(t.Java = "", "✖ missing", t.Java))
        sb.AppendLine("keytool:      " & If(t.Keytool = "", "✖ missing", t.Keytool))
        sb.AppendLine("android.jar:  " & If(t.AndroidJar, "✖ missing"))
        sb.AppendLine("aapt:         " & If(Not String.IsNullOrEmpty(t.Aapt), t.Aapt, If(Not String.IsNullOrEmpty(t.Aapt2), t.Aapt2, "✖ missing")))
        Dim dex = Path.Combine(AppSettings.AppDir, "Runtime", "android", "classes.dex")
        sb.AppendLine("app code:     " & If(File.Exists(dex), dex & " (precompiled)", "✖ missing"))
        sb.AppendLine("zipalign:     " & If(String.IsNullOrEmpty(t.Zipalign), "✖ missing", t.Zipalign))
        sb.AppendLine("apksigner:    " & If(t.ApksignerJar, "✖ missing"))
        sb.AppendLine()
        If t.Ready Then sb.AppendLine("✔ Ready to build.") Else sb.AppendLine("Missing tools — open Settings and press 'Install tools' (or 'Repair tools'):" & vbLf & "  " & String.Join(vbLf & "  ", t.Problems))
        If bLast <> "" Then sb.AppendLine().AppendLine("Last APK: " & bLast)
        bStatus.Text = sb.ToString().Replace(vbLf, vbCrLf)
    End Sub

    Private Sub BumpAndBuild()
        If proj Is Nothing Then Return
        ReadProjectFields()
        proj.VersionCode += 1
        Dim parts = proj.VersionName.Split("."c)
        Dim last As Integer
        If parts.Length >= 2 AndAlso Integer.TryParse(parts(parts.Length - 1), last) Then parts(parts.Length - 1) = (last + 1).ToString() : proj.VersionName = String.Join(".", parts)
        LoadProjectFieldsVersion()
        BuildApk()
    End Sub

    Private Sub LoadProjectFieldsVersion()
        pVersion.Text = proj.VersionName : pCode.Value = proj.VersionCode
        proj.Save()
    End Sub

    Private Async Sub BuildApk()
        If proj Is Nothing Then Return
        SaveAll(False)
        Dim errs = ValidateRules().Where(Function(i) i.IsError).ToList()
        If errs.Count > 0 Then MessageBox.Show(Me, "The game is not ready: " & errs.Count & " problem(s) in the rules. Open '4 · Make your game' and press 'Save and make the rules'.") : GoTo1(If(S.Advanced, tabRules, tabMaker)) : Return
        If Not ToolsReady() Then
            If MessageBox.Show(Me, "The tools for making apps are not installed yet. Install them now (Start → step 1)?", "Make the app", MessageBoxButtons.YesNo) = DialogResult.Yes Then SetupAll()
            Return
        End If
        Dim apk As String = Nothing
        Dim b As New AndroidBuilder(S, proj) With {.Log = AddressOf Log}
        If Await Busy("Building the APK", Sub() apk = b.Build()) Then
            bLast = apk
            RefreshBuildTab()
            RefreshStart()
            RefreshHome()
            OfferKeystoreBackup()
            If MessageBox.Show(Me, "The app is ready:" & vbLf & apk & vbLf & vbLf & "Put it on your phone now?", "Make the app", MessageBoxButtons.YesNo, MessageBoxIcon.Information) = DialogResult.Yes Then SendToPhone()
        End If
    End Sub

    ' ================= Settings and Tools =================
End Class
