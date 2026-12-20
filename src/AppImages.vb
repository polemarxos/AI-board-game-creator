Option Strict On
Option Infer On
Imports System.Drawing
Imports System.IO

''' <summary>Makes the pictures of a game copy (in an app or the web version) smaller: card pictures are at most 1000
''' pixels, rulebook pages 1800, the board 2400, and they are saved as WebP (Google's cwebp, next to the Studio) —
''' usually 5–10 times smaller, so the app downloads and opens faster. game.json in the copy is changed to match.
''' The game folder itself is never changed.</summary>
Public NotInheritable Class AppImages
    Private Sub New()
    End Sub

    Public Shared Function CwebpTool() As String
        For Each c In {Path.Combine(AppSettings.AppDir, "helpers", "cwebp.exe"), Path.Combine(AppSettings.ToolsDir, "webp", "cwebp.exe"), "/usr/bin/cwebp", "/usr/local/bin/cwebp"}
            If File.Exists(c) Then Return c
        Next
        Return ""
    End Function

    ''' <summary>gameDir = the copy (with game.json). Returns a line for the log.</summary>
    Public Shared Function Optimize(gameDir As String) As String
        Dim exts = {".jpg", ".jpeg", ".png", ".bmp"}
        Dim cwebp = CwebpTool()
        Dim root = gameDir.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)
        Dim before = 0L, after = 0L, n = 0
        Dim renamed As New Dictionary(Of String, String)
        For Each f In Directory.GetFiles(root, "*", SearchOption.AllDirectories)
            If Not exts.Contains(Path.GetExtension(f).ToLowerInvariant()) Then Continue For
            Dim rel = f.Substring(root.Length + 1).Replace("\"c, "/"c)
            Dim old = New FileInfo(f).Length
            Dim maxSide = If(rel.StartsWith("rules/"), 1800, If(Path.GetFileNameWithoutExtension(f).ToLowerInvariant().StartsWith("board"), 2400,
                          If(Path.GetFileNameWithoutExtension(f).ToLowerInvariant().StartsWith("cover"), 1400, 1000)))
            Try
                Dim tmp = f & ".tmp.png"
                Dim hasAlpha As Boolean
                Using b = ImageTools.Load(f)
                    hasAlpha = Image.IsAlphaPixelFormat(b.PixelFormat)
                    Using fit = If(Math.Max(b.Width, b.Height) > maxSide, ImageTools.Fit(b, maxSide, maxSide), New Bitmap(b))
                        If cwebp <> "" Then
                            fit.Save(tmp, Imaging.ImageFormat.Png)
                        ElseIf Path.GetExtension(f).ToLowerInvariant() = ".png" AndAlso hasAlpha Then
                            fit.Save(tmp, Imaging.ImageFormat.Png)
                        Else
                            ImageTools.Save(fit, tmp & ".jpg", 82) : tmp &= ".jpg"
                        End If
                    End Using
                End Using
                Dim result As String = Nothing
                If cwebp <> "" Then
                    Dim webp = Path.ChangeExtension(f, ".webp")
                    Dim r = ToolRunner.Run(cwebp, "-quiet -q 82 -alpha_q 90 -m 4 " & ToolRunner.Q(tmp) & " -o " & ToolRunner.Q(webp), Nothing, Nothing, 120000)
                    File.Delete(tmp)
                    If r.Ok AndAlso File.Exists(webp) AndAlso New FileInfo(webp).Length < old Then
                        File.Delete(f) : result = webp
                        renamed(rel) = Path.ChangeExtension(rel, ".webp")
                    ElseIf File.Exists(webp) Then
                        File.Delete(webp)
                    End If
                Else
                    ' no cwebp: same file name, smaller picture (a JPEG stays JPEG, a PNG stays PNG)
                    Dim isJpg = {".jpg", ".jpeg"}.Contains(Path.GetExtension(f).ToLowerInvariant())
                    If (isJpg AndAlso tmp.EndsWith(".jpg")) OrElse tmp.EndsWith(".png") AndAlso Not isJpg Then
                        If New FileInfo(tmp).Length < old Then File.Copy(tmp, f, True) : result = f
                    End If
                    File.Delete(tmp)
                End If
                before += old
                after += If(result IsNot Nothing, New FileInfo(result).Length, old)
                If result IsNot Nothing Then n += 1
            Catch
                before += old : after += old ' a picture that cannot be read stays as it is
            End Try
        Next
        ' the copy's game.json points to the new names
        Dim gj = Path.Combine(root, "game.json")
        If renamed.Count > 0 AndAlso File.Exists(gj) Then
            Dim text = File.ReadAllText(gj)
            For Each kv In renamed
                text = text.Replace("""" & kv.Key & """", """" & kv.Value & """")
            Next
            File.WriteAllText(gj, text, New System.Text.UTF8Encoding(False))
        End If
        If before = 0 Then Return "No pictures to make smaller."
        Return "Pictures made smaller: " & (before / 1048576.0).ToString("0.0") & " MB → " & (after / 1048576.0).ToString("0.0") & " MB (" & n & " picture(s)" & If(cwebp <> "", ", WebP", "") & ")."
    End Function
End Class
