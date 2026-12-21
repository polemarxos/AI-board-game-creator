Option Strict On
Option Infer On
Imports System.Drawing
Imports System.IO
Imports System.IO.Compression
Imports System.Text.RegularExpressions
Imports System.Windows.Forms

Partial Public Class MainForm
    Private srcList As ListBox
    Private srcText As TextBox
    Private srcPic As PictureBox
    Private srcDpi As NumericUpDown
    Private srcFind As TextBox
    Private srcInfo As Label

    Private Function BuildSourcesTab() As TabPage
        Dim tp As New TabPage("2 · Rulebook and pictures") With {.Padding = New Padding(8)}
        Dim split As New SplitContainer() With {.Dock = DockStyle.Fill, .FixedPanel = FixedPanel.Panel1}
        ' the list's width can only be set once the page has its real size (before that it is cut to the small default size)
        Dim sized = False
        AddHandler split.SizeChanged, Sub()
                                          If sized OrElse split.Width < 700 Then Return
                                          sized = True
                                          Try : split.SplitterDistance = 300 : Catch : End Try
                                      End Sub
        srcList = New ListBox() With {.Dock = DockStyle.Fill, .IntegralHeight = False, .HorizontalScrollbar = True}
        AddHandler srcList.SelectedIndexChanged, Sub() ShowSource()
        AddHandler srcList.DoubleClick, Sub() If SelSource() IsNot Nothing Then OpenPath(SelSource())
        Dim left As New Panel() With {.Dock = DockStyle.Fill}
        left.Controls.Add(srcList)
        left.Controls.Add(Row(MkBtn("Add files…", AddressOf AddSources), MkBtn("Remove", AddressOf RemoveSource), MkBtn("Folder", Sub() OpenPath(proj.SourcesDir))))
        left.Controls.Add(New Label() With {.Text = "Rulebooks (PDF, DOCX, TXT), card sheets, photos, ZIP files:", .Dock = DockStyle.Top, .Height = 40})
        split.Panel1.Controls.Add(left)

        srcDpi = New NumericUpDown() With {.Minimum = 72, .Maximum = 600, .Value = 200, .Width = 70}
        srcText = New TextBox() With {.Multiline = True, .ScrollBars = ScrollBars.Both, .WordWrap = False, .Dock = DockStyle.Fill, .Font = New Font("Consolas", 9.5F), .HideSelection = False}
        srcPic = New PictureBox() With {.Dock = DockStyle.Fill, .SizeMode = PictureBoxSizeMode.Zoom, .BackColor = Color.FromArgb(40, 40, 46), .Visible = False}
        srcFind = New TextBox() With {.Width = 200}
        AddHandler srcFind.KeyDown, Sub(o, e) If e.KeyCode = Keys.Enter Then e.SuppressKeyPress = True : FindNext()
        srcInfo = New Label() With {.Dock = DockStyle.Top, .Height = 22, .ForeColor = Color.DimGray}
        Dim right As New Panel() With {.Dock = DockStyle.Fill}
        right.Controls.Add(srcText) : right.Controls.Add(srcPic)
        right.Controls.Add(srcInfo)
        right.Controls.Add(Row(Lbl("Find:"), srcFind, MkBtn("Next", AddressOf FindNext), MkBtn("Save text", AddressOf SaveSrcText), Lbl("   "),
                               MkBtn("Open in Card cutter", AddressOf SourceToCutter), MkBtn("Open file", Sub() If SelSource() IsNot Nothing Then OpenPath(SelSource()))))
        right.Controls.Add(Row(MkBtn("Extract text", AddressOf ExtractTextSel), Lbl("Page images at"), srcDpi, Lbl("dpi"), MkBtn("Render pages", AddressOf RenderPagesSel),
                               MkBtn("Extract embedded images", AddressOf ExtractImagesSel), MkBtn("OCR pages (scans)", AddressOf OcrSel),
                               MkBtn("Use pages as the in-app rulebook", AddressOf PagesToRulebook)))
        split.Panel2.Controls.Add(right)
        tp.Controls.Add(split)
        Return tp
    End Function

    Private Function SelSource() As String
        If proj Is Nothing OrElse srcList.SelectedItem Is Nothing Then Return Nothing
        Return Path.Combine(proj.SourcesDir, CStr(srcList.SelectedItem))
    End Function

    Private Sub RefreshSources()
        If proj Is Nothing Then Return
        Dim cur = srcList.SelectedItem
        srcList.Items.Clear()
        Dim root = proj.SourcesDir.TrimEnd(Path.DirectorySeparatorChar) & Path.DirectorySeparatorChar
        For Each f In proj.Sources()
            srcList.Items.Add(f.Substring(root.Length))
        Next
        If cur IsNot Nothing AndAlso srcList.Items.Contains(cur) Then srcList.SelectedItem = cur
    End Sub

    Private Sub AddSources()
        Using od As New OpenFileDialog() With {.Multiselect = True, .Title = "Add rulebooks, card sheets and photos",
            .Filter = "Rulebooks and images|*.pdf;*.docx;*.txt;*.md;*.png;*.jpg;*.jpeg;*.bmp;*.gif;*.tif;*.tiff;*.webp;*.zip|All files|*.*"}
            If od.ShowDialog(Me) <> DialogResult.OK Then Return
            For Each f In od.FileNames
                Try
                    proj.AddSource(f) : Log("Added " & Path.GetFileName(f))
                Catch ex As Exception
                    Log("Could not add " & f & ": " & ex.Message)
                End Try
            Next
        End Using
        RefreshSources()
    End Sub

    Private Sub RemoveSource()
        Dim f = SelSource() : If f Is Nothing Then Return
        If MessageBox.Show(Me, "Remove " & Path.GetFileName(f) & " from the project (the copy in sources\ is deleted)?", "Remove", MessageBoxButtons.YesNo) <> DialogResult.Yes Then Return
        Try : File.Delete(f) : Catch ex As Exception : Log(ex.Message) : End Try
        RefreshSources()
    End Sub

    Private Function Base(f As String) As String
        Return Regex.Replace(Path.GetFileNameWithoutExtension(f), "[^\w\-]+", "_")
    End Function
    Private Function TextFileFor(f As String) As String
        Return Path.Combine(proj.ExtractedDir, Base(f) & ".txt")
    End Function

    Private Sub ShowSource()
        Dim f = SelSource()
        If f Is Nothing Then Return
        Dim ext = Path.GetExtension(f).ToLowerInvariant()
        If {".png", ".jpg", ".jpeg", ".bmp", ".gif", ".tif", ".tiff", ".webp"}.Contains(ext) Then
            srcText.Visible = False : srcPic.Visible = True
            Try
                Dim old = srcPic.Image
                srcPic.Image = ImageTools.Load(f)
                If old IsNot Nothing Then old.Dispose()
                srcInfo.Text = Path.GetFileName(f) & " — " & srcPic.Image.Width & "×" & srcPic.Image.Height & " px. Use 'Open in Card cutter' to cut cards out of it."
            Catch ex As Exception
                srcInfo.Text = "Cannot show this image here (" & ex.Message & ")"
            End Try
            Return
        End If
        srcPic.Visible = False : srcText.Visible = True
        Dim tf = TextFileFor(f)
        If ext = ".txt" OrElse ext = ".md" Then
            srcText.Text = File.ReadAllText(f).Replace(vbLf, vbCrLf).Replace(vbCr & vbCrLf, vbCrLf)
            srcInfo.Text = Path.GetFileName(f) & " — plain text (used as rulebook text as it is)"
        ElseIf File.Exists(tf) Then
            srcText.Text = File.ReadAllText(tf).Replace(vbLf, vbCrLf).Replace(vbCr & vbCrLf, vbCrLf)
            srcInfo.Text = "Extracted text: " & tf & "  (you can edit it here — it is saved when you extract again or press Save text)"
        Else
            srcText.Text = ""
            srcInfo.Text = Path.GetFileName(f) & " — press 'Extract text' to read it."
        End If
    End Sub

    Private Sub SaveSrcText()
        Dim f = SelSource()
        If f Is Nothing OrElse Not srcText.Visible Then Return
        Dim ext = Path.GetExtension(f).ToLowerInvariant()
        Dim target = If(ext = ".txt" OrElse ext = ".md", f, TextFileFor(f))
        File.WriteAllText(target, srcText.Text.Replace(vbCrLf, vbLf))
        Log("Text saved: " & target)
    End Sub

    Private Sub FindNext()
        Dim q = srcFind.Text : If q = "" OrElse Not srcText.Visible Then Return
        Dim start = srcText.SelectionStart + srcText.SelectionLength
        Dim i = srcText.Text.IndexOf(q, start, StringComparison.CurrentCultureIgnoreCase)
        If i < 0 Then i = srcText.Text.IndexOf(q, 0, StringComparison.CurrentCultureIgnoreCase)
        If i >= 0 Then srcText.Select(i, q.Length) : srcText.ScrollToCaret() : srcText.Focus()
    End Sub

    Private Async Sub ExtractTextSel()
        Dim f = SelSource() : If f Is Nothing Then Return
        Dim ext = Path.GetExtension(f).ToLowerInvariant()
        Dim tf = TextFileFor(f)
        Dim ok = Await Busy("Extracting text from " & Path.GetFileName(f), Sub()
                                                                                Dim txt As String
                                                                                If ext = ".pdf" Then
                                                                                    Dim pt As New PdfTools(S) With {.Log = AddressOf Log}
                                                                                    txt = PdfTools.CleanText(pt.ExtractText(f, tf))
                                                                                    If txt.Replace("=== page ===", "").Trim().Length < 50 Then Log("Almost no text found — this PDF is probably scanned. Use 'OCR pages'.")
                                                                                ElseIf ext = ".docx" Then
                                                                                    txt = DocxTools.ExtractText(f)
                                                                                    Dim n = DocxTools.ExtractImages(f, Path.Combine(proj.ExtractedDir, Base(f) & "-images"))
                                                                                    Log(n & " images saved from the document.")
                                                                                ElseIf ext = ".txt" OrElse ext = ".md" Then
                                                                                    txt = File.ReadAllText(f)
                                                                                Else
                                                                                    Throw New Exception("Text can be extracted from PDF, DOCX and TXT files.")
                                                                                End If
                                                                                File.WriteAllText(tf, txt)
                                                                                Log("Text saved to " & tf & " (" & txt.Length & " characters)")
                                                                            End Sub)
        If ok Then ShowSource()
    End Sub

    Private Async Sub RenderPagesSel()
        Dim f = SelSource() : If f Is Nothing OrElse Path.GetExtension(f).ToLowerInvariant() <> ".pdf" Then MessageBox.Show(Me, "Choose a PDF first.") : Return
        Dim dpi = CInt(srcDpi.Value)
        Dim outDir = Path.Combine(proj.ExtractedDir, Base(f) & "-pages")
        Await Busy("Rendering pages of " & Path.GetFileName(f) & " at " & dpi & " dpi", Sub()
                                                                                               Dim pt As New PdfTools(S) With {.Log = AddressOf Log}
                                                                                               Dim pages = pt.RenderPages(f, outDir, dpi)
                                                                                               Log(pages.Count & " page images in " & outDir & " — they are listed in the Card cutter.")
                                                                                           End Sub)
    End Sub

    Private Async Sub ExtractImagesSel()
        Dim f = SelSource() : If f Is Nothing Then Return
        Dim ext = Path.GetExtension(f).ToLowerInvariant()
        Dim outDir = Path.Combine(proj.ExtractedDir, Base(f) & "-images")
        Await Busy("Extracting embedded images", Sub()
                                                     Dim n As Integer
                                                     If ext = ".pdf" Then
                                                         n = New PdfTools(S) With {.Log = AddressOf Log}.ExtractImages(f, outDir).Count
                                                     ElseIf ext = ".docx" Then
                                                         n = DocxTools.ExtractImages(f, outDir)
                                                     Else
                                                         Throw New Exception("Embedded images can be taken from PDF and DOCX files.")
                                                     End If
                                                     Log(n & " images saved in " & outDir & " — they are listed in the Card cutter.")
                                                 End Sub)
    End Sub

    Private Async Sub OcrSel()
        Dim f = SelSource() : If f Is Nothing Then Return
        Dim langs = Ask("OCR", "Tesseract languages (eng, ell = Greek, deu, fra, spa… joined with +):", "eng+ell")
        If langs = "" Then Return
        Dim ext = Path.GetExtension(f).ToLowerInvariant()
        Dim tf = TextFileFor(f)
        Dim ok = Await Busy("OCR of " & Path.GetFileName(f), Sub()
                                                                  Dim pt As New PdfTools(S) With {.Log = AddressOf Log}
                                                                  Dim images As List(Of String)
                                                                  If ext = ".pdf" Then
                                                                      images = pt.RenderPages(f, Path.Combine(proj.ExtractedDir, Base(f) & "-ocr"), 300)
                                                                  Else
                                                                      images = New List(Of String) From {f}
                                                                  End If
                                                                  Dim sb As New System.Text.StringBuilder()
                                                                  For i = 0 To images.Count - 1
                                                                      Log("  page " & (i + 1) & "/" & images.Count)
                                                                      sb.AppendLine(pt.Ocr(images(i), langs)).AppendLine("=== page ===")
                                                                  Next
                                                                  File.WriteAllText(tf, PdfTools.CleanText(sb.ToString()))
                                                                  Log("OCR text saved to " & tf)
                                                              End Sub)
        If ok Then ShowSource()
    End Sub

    Private Async Sub PagesToRulebook()
        Dim f = SelSource() : If f Is Nothing OrElse Path.GetExtension(f).ToLowerInvariant() <> ".pdf" Then MessageBox.Show(Me, "Choose the rulebook PDF first.") : Return
        Dim files As New List(Of String)
        Dim rulesDir = Path.Combine(proj.GameDir, "rules")
        Dim ok = Await Busy("Making the in-app rulebook pages", Sub()
                                                                    Dim tmp = Path.Combine(proj.ExtractedDir, Base(f) & "-app-pages")
                                                                    Dim pages = New PdfTools(S) With {.Log = AddressOf Log}.RenderPages(f, tmp, 130)
                                                                    Directory.CreateDirectory(rulesDir)
                                                                    For Each old In Directory.GetFiles(rulesDir, Base(f) & "-p*.jpg") : File.Delete(old) : Next
                                                                    For i = 0 To pages.Count - 1
                                                                        Using b = ImageTools.Load(pages(i)), fit = ImageTools.Fit(b, 1400, 2200)
                                                                            Dim dst = Path.Combine(rulesDir, Base(f) & "-p" & (i + 1).ToString("000") & ".jpg")
                                                                            ImageTools.Save(fit, dst, 82)
                                                                            files.Add(proj.GameRel(dst))
                                                                        End Using
                                                                    Next
                                                                End Sub)
        If Not ok Then Return
        UpdateGame(Sub(g) g("rulebook") = files.Cast(Of Object).ToList())
        Log(files.Count & " rulebook pages added to the app (game.json → rulebook).")
    End Sub

    Private Sub SourceToCutter()
        Dim f = SelSource() : If f Is Nothing Then Return
        GoTo1(tabCards)
        OpenInCutter(f)
    End Sub
End Class

''' <summary>Reads Word .docx files without Word: the text from word/document.xml and the pictures from word/media.</summary>
Public NotInheritable Class DocxTools
    Private Sub New()
    End Sub
    Public Shared Function ExtractText(file As String) As String
        Using z = ZipFile.OpenRead(file)
            Dim e = z.GetEntry("word/document.xml")
            If e Is Nothing Then Throw New Exception("Not a Word document")
            Dim xml As String
            Using r As New StreamReader(e.Open()) : xml = r.ReadToEnd() : End Using
            xml = Regex.Replace(xml, "</w:p>", vbLf)
            xml = Regex.Replace(xml, "<w:tab/>", vbTab)
            xml = Regex.Replace(xml, "<w:br[^>]*/>", vbLf)
            xml = Regex.Replace(xml, "<[^>]+>", "")
            xml = Net.WebUtility.HtmlDecode(xml)
            Return Regex.Replace(xml, "\n{3,}", vbLf & vbLf).Trim()
        End Using
    End Function
    Public Shared Function ExtractImages(file As String, outDir As String) As Integer
        Directory.CreateDirectory(outDir)
        Dim n = 0
        Using z = ZipFile.OpenRead(file)
            For Each e In z.Entries
                If Not e.FullName.StartsWith("word/media/") OrElse e.Length = 0 Then Continue For
                e.ExtractToFile(Path.Combine(outDir, e.Name), True) : n += 1
            Next
        End Using
        Return n
    End Function
End Class
