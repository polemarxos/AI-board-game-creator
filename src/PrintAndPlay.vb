Option Strict On
Option Infer On
Imports System.Drawing
Imports System.Drawing.Drawing2D
Imports System.Drawing.Imaging
Imports System.IO
Imports System.Text

''' <summary>A print-and-play PDF of a game: every card (each copy) at real size with cut marks, 9 to an A4 page, a back
''' page after every front page (mirrored, for double-sided printing), the board and the quick rules.
''' Pages are drawn as 300 dpi pictures, so any language and font prints as on screen.</summary>
Public NotInheritable Class PrintAndPlay
    Private Const Dpi As Integer = 300
    Private Const PageW As Integer = 2480, PageH As Integer = 3508 ' A4 at 300 dpi
    Private ReadOnly p As GameProject
    Private ReadOnly lang As String
    Private ReadOnly g As Dictionary(Of String, Object)
    Public Log As Action(Of String) = Sub(m) Debug.WriteLine(m)

    Public Sub New(project As GameProject, language As String)
        p = project : lang = If(language = "el", "el", "en")
        g = Json.Obj(Json.Parse(File.ReadAllText(p.GameFile)))
    End Sub

    Private Shared Function Mm(v As Double) As Integer
        Return CInt(Math.Round(v / 25.4 * Dpi))
    End Function

    Private Function Tx(v As Object) As String
        If v Is Nothing Then Return ""
        If TypeOf v Is String Then Return CStr(v)
        Dim d = Json.Obj(v)
        If d Is Nothing Then Return ""
        Return If(Json.Str(d, lang) <> "", Json.Str(d, lang), Json.Str(d, "en"))
    End Function

    Private Function Img(rel As String) As Bitmap
        If String.IsNullOrEmpty(rel) Then Return Nothing
        Dim f = Path.Combine(p.GameDir, rel.Replace("/"c, Path.DirectorySeparatorChar))
        If Not File.Exists(f) Then Return Nothing
        Try
            Return ImageTools.Load(f)
        Catch
            Return Nothing
        End Try
    End Function

    ''' <summary>Makes the PDF and returns the number of pages.</summary>
    Public Function Make(pdfFile As String) As Integer
        Dim th = If(Json.Obj(Json.GetV(g, "theme")), New Dictionary(Of String, Object))
        Dim ratio = Json.Num(th, "cardRatio", 1.4)
        If ratio < 0.5 OrElse ratio > 2.5 Then ratio = 1.4
        Dim cw = Mm(63), ch = CInt(cw * ratio)
        If ch > Mm(95) Then ch = Mm(95) : cw = CInt(ch / ratio)
        Dim margin = Mm(10)
        Dim cols = Math.Max(1, (PageW - 2 * margin) \ cw), rows = Math.Max(1, (PageH - 2 * margin) \ ch)
        Dim ox = (PageW - cols * cw) \ 2, oy = (PageH - rows * ch) \ 2
        Dim maxPlayers = CInt(Json.Num(Json.Obj(Json.GetV(g, "players")), "max", 4))
        Dim accent = ParseColour(Json.Str(th, "accent"), Color.FromArgb(227, 176, 75))
        Dim bg = ParseColour(Json.Str(th, "bg"), Color.FromArgb(32, 38, 58))
        ' every copy of every card
        Dim deck As New List(Of Dictionary(Of String, Object))
        For Each o In If(Json.Arr(Json.GetV(g, "cards")), New List(Of Object))
            Dim c = Json.Obj(o)
            If c Is Nothing Then Continue For
            Dim cnt = Json.GetV(c, "count")
            Dim n = If(TypeOf cnt Is Double, CInt(CDbl(cnt)), If(Json.Obj(cnt) IsNot Nothing, Json.Obj(cnt).Values.Where(Function(x) TypeOf x Is Double).Select(Function(x) CInt(CDbl(x))).DefaultIfEmpty(1).Max(), 1))
            If TypeOf Json.GetV(c, "perPlayer") Is Boolean AndAlso CBool(Json.GetV(c, "perPlayer")) Then n *= maxPlayers
            For k = 1 To Math.Max(1, Math.Min(n, 200)) : deck.Add(c) : Next
        Next
        Dim pages As New List(Of Bitmap)
        Dim back = Img(Json.Str(th, "cardBack"))
        Dim title = Tx(Json.GetV(g, "title"))
        Try
            Dim perPage = cols * rows
            For start = 0 To deck.Count - 1 Step perPage
                Dim chunk = deck.Skip(start).Take(perPage).ToList()
                ' front
                Dim front = NewPage()
                Using gr = Graphics.FromImage(front)
                    Prep(gr)
                    For i = 0 To chunk.Count - 1
                        Dim r As New Rectangle(ox + (i Mod cols) * cw, oy + (i \ cols) * ch, cw, ch)
                        DrawFace(gr, chunk(i), r, accent)
                    Next
                    CutMarks(gr, ox, oy, cols, rows, cw, ch)
                    Footer(gr, title & " — " & (start \ perPage + 1))
                End Using
                pages.Add(front)
                ' back, mirrored left-right so it lines up when printed on both sides (flip on the long edge)
                Dim bp = NewPage()
                Using gr = Graphics.FromImage(bp)
                    Prep(gr)
                    For i = 0 To chunk.Count - 1
                        Dim col = cols - 1 - (i Mod cols)
                        Dim r As New Rectangle(ox + col * cw, oy + (i \ cols) * ch, cw, ch)
                        DrawBack(gr, r, back, title, accent, bg)
                    Next
                    CutMarks(gr, ox, oy, cols, rows, cw, ch)
                End Using
                pages.Add(bp)
            Next
            ' the board, as large as the page allows
            Using board = Img("img/board.jpg")
                If board IsNot Nothing Then
                    Dim pg = NewPage()
                    Using gr = Graphics.FromImage(pg)
                        Prep(gr)
                        Dim landscape = board.Width > board.Height
                        If landscape Then gr.TranslateTransform(PageW, 0) : gr.RotateTransform(90)
                        Dim aw = If(landscape, PageH, PageW) - 2 * margin, ah = If(landscape, PageW, PageH) - 2 * margin
                        Dim sc = Math.Min(aw / board.Width, ah / board.Height)
                        Dim w = CInt(board.Width * sc), h = CInt(board.Height * sc)
                        gr.DrawImage(board, margin + (aw - w) \ 2, margin + (ah - h) \ 2, w, h)
                    End Using
                    pages.Add(pg)
                End If
            End Using
            ' the quick rules
            Dim rules = Tx(Json.GetV(g, "rulesText"))
            If rules.Trim() <> "" Then pages.AddRange(TextPages(title, rules, margin))
            If pages.Count = 0 Then Throw New InvalidOperationException("The game has no cards and no rules yet.")
            WritePdf(pdfFile, pages)
            Return pages.Count
        Finally
            For Each b In pages : b.Dispose() : Next
            back?.Dispose()
        End Try
    End Function

    ''' <summary>A font of this many points at 300 dpi (in pixels, so it prints the same size everywhere).</summary>
    Private Shared Function Fnt(points As Single, style As FontStyle) As Font
        Return New Font("Segoe UI", points * Dpi / 72.0F, style, GraphicsUnit.Pixel)
    End Function

    Private Shared Function NewPage() As Bitmap
        Dim b As New Bitmap(PageW, PageH, PixelFormat.Format24bppRgb)
        b.SetResolution(Dpi, Dpi)
        Using gr = Graphics.FromImage(b) : gr.Clear(Color.White) : End Using
        Return b
    End Function

    Private Shared Sub Prep(gr As Graphics)
        gr.SmoothingMode = SmoothingMode.AntiAlias
        gr.InterpolationMode = InterpolationMode.HighQualityBicubic
        gr.TextRenderingHint = Text.TextRenderingHint.AntiAliasGridFit
    End Sub

    Private Sub DrawFace(gr As Graphics, c As Dictionary(Of String, Object), r As Rectangle, accent As Color)
        Using im = Img(Json.Str(c, "image"))
            If im IsNot Nothing Then
                ' fill the card (cut a little off the longer side instead of leaving white bars)
                Dim sc = Math.Max(r.Width / im.Width, r.Height / im.Height)
                Dim w = CInt(r.Width / sc), h = CInt(r.Height / sc)
                gr.DrawImage(im, r, New Rectangle((im.Width - w) \ 2, (im.Height - h) \ 2, w, h), GraphicsUnit.Pixel)
                Using pen As New Pen(Color.FromArgb(120, 120, 120), 2) : gr.DrawRectangle(pen, r) : End Using
                Return
            End If
        End Using
        ' a text card, like in the app
        Dim col = ParseColour(Json.Str(c, "color"), Color.FromArgb(250, 244, 228))
        Using b As New SolidBrush(col) : gr.FillRectangle(b, r) : End Using
        Using pen As New Pen(Color.FromArgb(90, 70, 50), 4) : gr.DrawRectangle(pen, Rectangle.Inflate(r, -Mm(1.5), -Mm(1.5))) : End Using
        Dim pad = Mm(4)
        Dim y = r.Top + pad
        Dim props = Json.Obj(Json.GetV(c, "props"))
        If props IsNot Nothing AndAlso Json.GetV(props, "value") IsNot Nothing Then
            Using f = Fnt(30, FontStyle.Bold), b As New SolidBrush(Color.FromArgb(120, 60, 30))
                gr.DrawString(Json.Num(props, "value").ToString(), f, b, r.Left + pad, y)
                y += CInt(gr.MeasureString("0", f).Height * 0.95)
            End Using
        End If
        Dim lay As New RectangleF(r.Left + pad, y, r.Width - 2 * pad, r.Bottom - pad - y)
        Using f = Fnt(13, FontStyle.Bold), b As New SolidBrush(Color.FromArgb(40, 30, 20)),
              sf As New StringFormat() With {.Alignment = StringAlignment.Center}
            Dim name = Tx(Json.GetV(c, "name"))
            gr.DrawString(name, f, b, lay, sf)
            Dim nh = gr.MeasureString(name, f, CInt(lay.Width)).Height + Mm(3)
            lay = New RectangleF(lay.X, lay.Y + nh, lay.Width, Math.Max(10, lay.Height - nh))
        End Using
        Dim text = Tx(Json.GetV(c, "text"))
        If text = "" Then text = Tx(Json.GetV(c, "rule"))
        If text <> "" Then
            ' shrink the text until it fits the card
            For size = 10.0F To 5.5F Step -0.5F
                Using f = Fnt(size, FontStyle.Regular)
                    If gr.MeasureString(text, f, CInt(lay.Width)).Height <= lay.Height OrElse size <= 5.5F Then
                        Using b As New SolidBrush(Color.FromArgb(50, 40, 30)), sf As New StringFormat() With {.Alignment = StringAlignment.Center}
                            gr.DrawString(text, f, b, lay, sf)
                        End Using
                        Exit For
                    End If
                End Using
            Next
        End If
    End Sub

    Private Shared Sub DrawBack(gr As Graphics, r As Rectangle, back As Bitmap, title As String, accent As Color, bg As Color)
        If back IsNot Nothing Then
            Dim sc = Math.Max(r.Width / back.Width, r.Height / back.Height)
            Dim w = CInt(r.Width / sc), h = CInt(r.Height / sc)
            gr.DrawImage(back, r, New Rectangle((back.Width - w) \ 2, (back.Height - h) \ 2, w, h), GraphicsUnit.Pixel)
            Return
        End If
        Using b As New LinearGradientBrush(r, bg, ControlPaint.Dark(bg, 0.3F), 60.0F) : gr.FillRectangle(b, r) : End Using
        Using pen As New Pen(accent, Mm(1)) : gr.DrawRectangle(pen, Rectangle.Inflate(r, -Mm(3), -Mm(3))) : End Using
        Using f = Fnt(14, FontStyle.Bold), b As New SolidBrush(accent),
              sf As New StringFormat() With {.Alignment = StringAlignment.Center, .LineAlignment = StringAlignment.Center}
            gr.DrawString(title, f, b, New RectangleF(r.X + Mm(5), r.Y, r.Width - Mm(10), r.Height), sf)
        End Using
    End Sub

    Private Shared Sub CutMarks(gr As Graphics, ox As Integer, oy As Integer, cols As Integer, rows As Integer, cw As Integer, ch As Integer)
        Using pen As New Pen(Color.FromArgb(150, 150, 150), 2)
            Dim len = Mm(5)
            For c = 0 To cols
                Dim x = ox + c * cw
                gr.DrawLine(pen, x, oy - len - Mm(1), x, oy - Mm(1))
                gr.DrawLine(pen, x, oy + rows * ch + Mm(1), x, oy + rows * ch + len + Mm(1))
            Next
            For r = 0 To rows
                Dim y = oy + r * ch
                gr.DrawLine(pen, ox - len - Mm(1), y, ox - Mm(1), y)
                gr.DrawLine(pen, ox + cols * cw + Mm(1), y, ox + cols * cw + len + Mm(1), y)
            Next
        End Using
    End Sub

    Private Shared Sub Footer(gr As Graphics, text As String)
        Using f = Fnt(7, FontStyle.Regular), b As New SolidBrush(Color.Gray)
            gr.DrawString(text & " · Board Game Studio", f, b, Mm(10), PageH - Mm(8))
        End Using
    End Sub

    Private Shared Function TextPages(title As String, text As String, margin As Integer) As List(Of Bitmap)
        Dim L As New List(Of Bitmap)
        Dim paras = text.Replace(vbCr, "").Split({vbLf}, StringSplitOptions.None).ToList()
        Dim i = 0
        While i < paras.Count
            Dim pg = NewPage()
            Using gr = Graphics.FromImage(pg)
                Prep(gr)
                Dim y = CSng(margin)
                Dim w = PageW - 2 * margin
                If L.Count = 0 Then
                    Using f = Fnt(20, FontStyle.Bold)
                        gr.DrawString(title, f, Brushes.Black, margin, y)
                        y += gr.MeasureString(title, f).Height + Mm(4)
                    End Using
                End If
                Using f = Fnt(11, FontStyle.Regular)
                    While i < paras.Count
                        Dim t = If(paras(i).Trim() = "", " ", paras(i))
                        Dim h = gr.MeasureString(t, f, w).Height
                        If y + h > PageH - margin AndAlso y > margin + Mm(30) Then Exit While
                        gr.DrawString(t, f, Brushes.Black, New RectangleF(margin, y, w, h + 4))
                        y += h + Mm(1)
                        i += 1
                    End While
                End Using
            End Using
            L.Add(pg)
        End While
        Return L
    End Function

    Private Shared Function ParseColour(s As String, def As Color) As Color
        Try
            If s IsNot Nothing AndAlso s.StartsWith("#") AndAlso (s.Length = 7 OrElse s.Length = 4) Then
                If s.Length = 4 Then s = "#" & s(1) & s(1) & s(2) & s(2) & s(3) & s(3)
                Return Color.FromArgb(Convert.ToInt32(s.Substring(1, 2), 16), Convert.ToInt32(s.Substring(3, 2), 16), Convert.ToInt32(s.Substring(5, 2), 16))
            End If
        Catch
        End Try
        Return def
    End Function

    ''' <summary>A small PDF with one JPEG picture per A4 page.</summary>
    Private Shared Sub WritePdf(file As String, pages As List(Of Bitmap))
        Dim enc = ImageCodecInfo.GetImageEncoders().First(Function(e) e.MimeType = "image/jpeg")
        Dim ep As New EncoderParameters(1)
        ep.Param(0) = New EncoderParameter(Imaging.Encoder.Quality, 88L)
        Using fs = IO.File.Create(file)
            Dim offsets As New List(Of Long)
            Dim w = Sub(t As String)
                        Dim b = Encoding.ASCII.GetBytes(t)
                        fs.Write(b, 0, b.Length)
                    End Sub
            w("%PDF-1.4" & vbLf & "%" & ChrW(226) & vbLf)
            Dim n = pages.Count
            ' objects: 1 catalog, 2 pages, then per page: page, image, contents
            offsets.Add(fs.Position) : w("1 0 obj << /Type /Catalog /Pages 2 0 R >> endobj" & vbLf)
            offsets.Add(fs.Position)
            w("2 0 obj << /Type /Pages /Count " & n & " /Kids [" & String.Join(" ", Enumerable.Range(0, n).Select(Function(k) (3 + k * 3) & " 0 R")) & "] >> endobj" & vbLf)
            For k = 0 To n - 1
                Dim pid = 3 + k * 3, iid = pid + 1, cid = pid + 2
                Dim jpg As Byte()
                Using ms As New MemoryStream()
                    pages(k).Save(ms, enc, ep)
                    jpg = ms.ToArray()
                End Using
                offsets.Add(fs.Position)
                w(pid & " 0 obj << /Type /Page /Parent 2 0 R /MediaBox [0 0 595.28 841.89] /Resources << /XObject << /Im0 " & iid & " 0 R >> >> /Contents " & cid & " 0 R >> endobj" & vbLf)
                offsets.Add(fs.Position)
                w(iid & " 0 obj << /Type /XObject /Subtype /Image /Width " & pages(k).Width & " /Height " & pages(k).Height &
                  " /ColorSpace /DeviceRGB /BitsPerComponent 8 /Filter /DCTDecode /Length " & jpg.Length & " >> stream" & vbLf)
                fs.Write(jpg, 0, jpg.Length)
                w(vbLf & "endstream endobj" & vbLf)
                Dim content = "q 595.28 0 0 841.89 0 0 cm /Im0 Do Q"
                offsets.Add(fs.Position)
                w(cid & " 0 obj << /Length " & content.Length & " >> stream" & vbLf & content & vbLf & "endstream endobj" & vbLf)
            Next
            Dim xref = fs.Position
            w("xref" & vbLf & "0 " & (offsets.Count + 1) & vbLf & "0000000000 65535 f " & vbLf)
            For Each o In offsets : w(o.ToString("0000000000") & " 00000 n " & vbLf) : Next
            w("trailer << /Size " & (offsets.Count + 1) & " /Root 1 0 R >>" & vbLf & "startxref" & vbLf & xref & vbLf & "%%EOF" & vbLf)
        End Using
    End Sub
End Class
