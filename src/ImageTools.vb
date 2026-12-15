Option Strict On
Option Infer On
Imports System.Drawing
Imports System.Drawing.Drawing2D
Imports System.Drawing.Imaging
Imports System.IO
Imports System.Runtime.InteropServices

''' <summary>A region to cut: 4 corners (top-left, top-right, bottom-right, bottom-left) in image pixels.</summary>
Public Class CutRegion
    Public Name As String = ""
    Public P(3) As PointF
    Public Shared Function FromRect(r As RectangleF, Optional name As String = "") As CutRegion
        Dim c As New CutRegion With {.Name = name}
        c.P(0) = New PointF(r.Left, r.Top) : c.P(1) = New PointF(r.Right, r.Top)
        c.P(2) = New PointF(r.Right, r.Bottom) : c.P(3) = New PointF(r.Left, r.Bottom)
        Return c
    End Function
    Public ReadOnly Property Bounds As RectangleF
        Get
            Dim x0 = P.Min(Function(q) q.X), y0 = P.Min(Function(q) q.Y)
            Return RectangleF.FromLTRB(x0, y0, P.Max(Function(q) q.X), P.Max(Function(q) q.Y))
        End Get
    End Property
    Public ReadOnly Property IsRect As Boolean
        Get
            Return Math.Abs(P(0).Y - P(1).Y) < 0.5 AndAlso Math.Abs(P(0).X - P(3).X) < 0.5 AndAlso Math.Abs(P(1).X - P(2).X) < 0.5 AndAlso Math.Abs(P(2).Y - P(3).Y) < 0.5
        End Get
    End Property
    ''' <summary>Average width and height of the quad.</summary>
    Public ReadOnly Property Size As SizeF
        Get
            Dim d = Function(a As PointF, b As PointF) CSng(Math.Sqrt((a.X - b.X) ^ 2 + (a.Y - b.Y) ^ 2))
            Return New SizeF((d(P(0), P(1)) + d(P(3), P(2))) / 2, (d(P(0), P(3)) + d(P(1), P(2))) / 2)
        End Get
    End Property
End Class

''' <summary>Image work without AI: crop, straighten (perspective), find cards on a photo or sheet, grid split, resize, save.</summary>
Public NotInheritable Class ImageTools
    Private Sub New()
    End Sub

    ''' <summary>Loads a bitmap without keeping the file locked.</summary>
    Public Shared Function Load(file As String) As Bitmap
        Using fs As New FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite)
            Using tmp = Image.FromStream(fs)
                Dim b As New Bitmap(tmp.Width, tmp.Height, PixelFormat.Format32bppArgb)
                Using g = Graphics.FromImage(b) : g.DrawImage(tmp, 0, 0, tmp.Width, tmp.Height) : End Using
                Return b
            End Using
        End Using
    End Function

    Public Shared Sub Save(bmp As Bitmap, file As String, Optional jpegQuality As Integer = 90)
        Directory.CreateDirectory(Path.GetDirectoryName(file))
        Dim ext = Path.GetExtension(file).ToLowerInvariant()
        If ext = ".jpg" OrElse ext = ".jpeg" Then
            Dim enc = ImageCodecInfo.GetImageEncoders().First(Function(c) c.FormatID = ImageFormat.Jpeg.Guid)
            Using ps As New EncoderParameters(1)
                ps.Param(0) = New EncoderParameter(Encoder.Quality, CLng(jpegQuality))
                Using flat = Flatten(bmp) : flat.Save(file, enc, ps) : End Using
            End Using
        Else
            bmp.Save(file, ImageFormat.Png)
        End If
    End Sub

    Private Shared Function Flatten(b As Bitmap) As Bitmap
        Dim o As New Bitmap(b.Width, b.Height, PixelFormat.Format24bppRgb)
        Using g = Graphics.FromImage(o) : g.Clear(Color.White) : g.DrawImage(b, 0, 0, b.Width, b.Height) : End Using
        Return o
    End Function

    Public Shared Function Resize(src As Bitmap, w As Integer, h As Integer) As Bitmap
        Dim o As New Bitmap(w, h, PixelFormat.Format32bppArgb)
        Using g = Graphics.FromImage(o)
            g.InterpolationMode = InterpolationMode.HighQualityBicubic
            g.PixelOffsetMode = PixelOffsetMode.HighQuality
            g.CompositingQuality = CompositingQuality.HighQuality
            g.SmoothingMode = SmoothingMode.HighQuality
            Using ia As New ImageAttributes()
                ia.SetWrapMode(WrapMode.TileFlipXY)
                g.DrawImage(src, New Rectangle(0, 0, w, h), 0, 0, src.Width, src.Height, GraphicsUnit.Pixel, ia)
            End Using
        End Using
        Return o
    End Function

    ''' <summary>Scales to fit inside maxW×maxH (never enlarges unless allowUp).</summary>
    Public Shared Function Fit(src As Bitmap, maxW As Integer, maxH As Integer, Optional allowUp As Boolean = False) As Bitmap
        Dim k = Math.Min(maxW / src.Width, maxH / src.Height)
        If k >= 1 AndAlso Not allowUp Then Return New Bitmap(src)
        Return Resize(src, Math.Max(1, CInt(src.Width * k)), Math.Max(1, CInt(src.Height * k)))
    End Function

    Public Shared Function Rotate(src As Bitmap, quarterTurns As Integer) As Bitmap
        Dim o = New Bitmap(src)
        Select Case ((quarterTurns Mod 4) + 4) Mod 4
            Case 1 : o.RotateFlip(RotateFlipType.Rotate90FlipNone)
            Case 2 : o.RotateFlip(RotateFlipType.Rotate180FlipNone)
            Case 3 : o.RotateFlip(RotateFlipType.Rotate270FlipNone)
        End Select
        Return o
    End Function

    ' ---------- raw pixel access ----------
    Private Shared Function Pixels(b As Bitmap) As Integer()
        Dim r As New Rectangle(0, 0, b.Width, b.Height)
        Dim d = b.LockBits(r, ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb)
        Dim a(b.Width * b.Height - 1) As Integer
        For y = 0 To b.Height - 1
            Marshal.Copy(IntPtr.Add(d.Scan0, y * d.Stride), a, y * b.Width, b.Width)
        Next
        b.UnlockBits(d)
        Return a
    End Function
    Private Shared Function FromPixels(a As Integer(), w As Integer, h As Integer) As Bitmap
        Dim b As New Bitmap(w, h, PixelFormat.Format32bppArgb)
        Dim d = b.LockBits(New Rectangle(0, 0, w, h), ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb)
        For y = 0 To h - 1
            Marshal.Copy(a, y * w, IntPtr.Add(d.Scan0, y * d.Stride), w)
        Next
        b.UnlockBits(d)
        Return b
    End Function

    ''' <summary>Cuts a region out and straightens it to outW×outH with bilinear sampling (perspective correct).</summary>
    Public Shared Function Warp(src As Bitmap, reg As CutRegion, outW As Integer, outH As Integer) As Bitmap
        If reg.IsRect Then
            Dim r = reg.Bounds
            Dim o As New Bitmap(outW, outH, PixelFormat.Format32bppArgb)
            Using g = Graphics.FromImage(o)
                g.InterpolationMode = InterpolationMode.HighQualityBicubic
                g.PixelOffsetMode = PixelOffsetMode.HighQuality
                Using ia As New ImageAttributes()
                    ia.SetWrapMode(WrapMode.TileFlipXY)
                    g.DrawImage(src, New Rectangle(0, 0, outW, outH), r.X, r.Y, r.Width, r.Height, GraphicsUnit.Pixel, ia)
                End Using
            End Using
            Return o
        End If
        ' homography that maps the output rectangle onto the quad
        Dim Hm = Homography({New PointF(0, 0), New PointF(outW, 0), New PointF(outW, outH), New PointF(0, outH)}, reg.P)
        ' when the output is much smaller than the source, pre-shrink the source to avoid aliasing
        Dim sz = reg.Size
        Dim shrink = Math.Min(1.0, Math.Max(outW / sz.Width, outH / sz.Height) * 1.5)
        Dim srcUse = src, k = 1.0
        If shrink < 0.7 Then
            k = shrink
            srcUse = Resize(src, Math.Max(1, CInt(src.Width * k)), Math.Max(1, CInt(src.Height * k)))
        End If
        Dim sw = srcUse.Width, sh = srcUse.Height
        Dim sp = Pixels(srcUse)
        Dim op(outW * outH - 1) As Integer
        For y = 0 To outH - 1
            For x = 0 To outW - 1
                Dim X0 = x + 0.5, Y0 = y + 0.5
                Dim wv = Hm(6) * X0 + Hm(7) * Y0 + 1
                Dim u = (Hm(0) * X0 + Hm(1) * Y0 + Hm(2)) / wv * k - 0.5
                Dim v = (Hm(3) * X0 + Hm(4) * Y0 + Hm(5)) / wv * k - 0.5
                op(y * outW + x) = Sample(sp, sw, sh, u, v)
            Next
        Next
        If srcUse IsNot src Then srcUse.Dispose()
        Return FromPixels(op, outW, outH)
    End Function

    Private Shared Function Sample(p As Integer(), w As Integer, h As Integer, u As Double, v As Double) As Integer
        If u < 0 Then u = 0
        If v < 0 Then v = 0
        If u > w - 1 Then u = w - 1
        If v > h - 1 Then v = h - 1
        Dim x0 = CInt(Math.Floor(u)), y0 = CInt(Math.Floor(v))
        Dim x1 = Math.Min(x0 + 1, w - 1), y1 = Math.Min(y0 + 1, h - 1)
        Dim fx = u - x0, fy = v - y0
        Dim c00 = p(y0 * w + x0), c10 = p(y0 * w + x1), c01 = p(y1 * w + x0), c11 = p(y1 * w + x1)
        Dim res = 0
        For sh = 0 To 24 Step 8
            Dim a = (c00 >> sh) And 255, b = (c10 >> sh) And 255, c = (c01 >> sh) And 255, d = (c11 >> sh) And 255
            Dim val = (a * (1 - fx) + b * fx) * (1 - fy) + (c * (1 - fx) + d * fx) * fy
            res = res Or (Math.Min(255, Math.Max(0, CInt(Math.Round(val)))) << sh)
        Next
        Return res
    End Function

    ''' <summary>3×3 homography (h33 = 1) mapping 4 source points to 4 destination points. Returns 8 values.</summary>
    Public Shared Function Homography(srcP As PointF(), dstP As PointF()) As Double()
        Dim A(7, 8) As Double
        For i = 0 To 3
            Dim x = srcP(i).X, y = srcP(i).Y, u = dstP(i).X, v = dstP(i).Y
            Dim r1 = {x, y, 1.0, 0.0, 0.0, 0.0, -u * x, -u * y, u}
            Dim r2 = {0.0, 0.0, 0.0, x, y, 1.0, -v * x, -v * y, v}
            For j = 0 To 8 : A(2 * i, j) = r1(j) : A(2 * i + 1, j) = r2(j) : Next
        Next
        ' Gaussian elimination with partial pivoting
        For c = 0 To 7
            Dim piv = c
            For r = c + 1 To 7
                If Math.Abs(A(r, c)) > Math.Abs(A(piv, c)) Then piv = r
            Next
            If Math.Abs(A(piv, c)) < 0.000000001 Then Throw New Exception("The four corners do not make a usable shape.")
            If piv <> c Then
                For j = 0 To 8 : Dim t = A(c, j) : A(c, j) = A(piv, j) : A(piv, j) = t : Next
            End If
            For r = 0 To 7
                If r = c Then Continue For
                Dim f = A(r, c) / A(c, c)
                If f = 0 Then Continue For
                For j = c To 8 : A(r, j) -= f * A(c, j) : Next
            Next
        Next
        Dim h(7) As Double
        For i = 0 To 7 : h(i) = A(i, 8) / A(i, i) : Next
        Return h
    End Function

    ''' <summary>Finds cards on a photo or a print sheet: separates them from the background colour (estimated from the image border),
    ''' groups touching pixels and returns boxes that look like cards. sensitivity 1..100.</summary>
    Public Shared Function DetectCards(src As Bitmap, sensitivity As Integer, Optional minAreaPct As Double = 0.4, Optional tight As Boolean = True) As List(Of CutRegion)
        Dim maxSide = 900
        Dim k = Math.Min(1.0, maxSide / Math.Max(src.Width, src.Height))
        Using small = If(k < 1, Resize(src, Math.Max(1, CInt(src.Width * k)), Math.Max(1, CInt(src.Height * k))), New Bitmap(src))
            Dim w = small.Width, h = small.Height
            Dim p = Pixels(small)
            ' background colour = median of the border pixels
            Dim border As New List(Of Integer)
            For x = 0 To w - 1 Step Math.Max(1, w \ 200) : border.Add(p(x)) : border.Add(p((h - 1) * w + x)) : Next
            For y = 0 To h - 1 Step Math.Max(1, h \ 200) : border.Add(p(y * w)) : border.Add(p(y * w + w - 1)) : Next
            Dim med = Function(sh As Integer) border.Select(Function(c) (c >> sh) And 255).OrderBy(Function(v) v).ElementAt(border.Count \ 2)
            Dim br = med(16), bg = med(8), bb = med(0)
            Dim thr = 18 + (100 - Math.Max(1, Math.Min(100, sensitivity))) * 1.2
            Dim mask(w * h - 1) As Boolean
            For i = 0 To p.Length - 1
                Dim c = p(i)
                Dim dr = ((c >> 16) And 255) - br, dg = ((c >> 8) And 255) - bg, db = (c And 255) - bb
                mask(i) = Math.Sqrt(dr * dr + dg * dg + db * db) > thr
            Next
            ' close small gaps (cards with white edges next to a white table): dilate then erode once
            mask = Morph(Morph(mask, w, h, True), w, h, False)
            ' connected components (4-neighbour) with an explicit stack
            Dim lab(w * h - 1) As Integer
            Dim res As New List(Of CutRegion)
            Dim nextLab = 0
            Dim stack As New Stack(Of Integer)
            For i = 0 To mask.Length - 1
                If Not mask(i) OrElse lab(i) <> 0 Then Continue For
                nextLab += 1
                Dim minX = w, minY = h, maxX = 0, maxY = 0, cnt = 0
                stack.Push(i) : lab(i) = nextLab
                While stack.Count > 0
                    Dim j = stack.Pop()
                    Dim x = j Mod w, y = j \ w
                    cnt += 1
                    If x < minX Then minX = x
                    If x > maxX Then maxX = x
                    If y < minY Then minY = y
                    If y > maxY Then maxY = y
                    If x > 0 AndAlso mask(j - 1) AndAlso lab(j - 1) = 0 Then lab(j - 1) = nextLab : stack.Push(j - 1)
                    If x < w - 1 AndAlso mask(j + 1) AndAlso lab(j + 1) = 0 Then lab(j + 1) = nextLab : stack.Push(j + 1)
                    If y > 0 AndAlso mask(j - w) AndAlso lab(j - w) = 0 Then lab(j - w) = nextLab : stack.Push(j - w)
                    If y < h - 1 AndAlso mask(j + w) AndAlso lab(j + w) = 0 Then lab(j + w) = nextLab : stack.Push(j + w)
                End While
                Dim bw = maxX - minX + 1, bh = maxY - minY + 1
                If bw * bh < w * h * minAreaPct / 100 Then Continue For
                If bw > w * 0.98 AndAlso bh > h * 0.98 Then Continue For
                Dim fill = cnt / (bw * bh)
                If fill < 0.45 Then
                    ' maybe a card drawn as an outline (white card with a thin border): measure the area inside the outline
                    Dim inside = 0
                    For y = minY To maxY
                        Dim a = -1, b = -1
                        For x = minX To maxX
                            If lab(y * w + x) = nextLab Then
                                If a < 0 Then a = x
                                b = x
                            End If
                        Next
                        If a >= 0 Then inside += b - a + 1
                    Next
                    If inside / (bw * bh) < 0.85 OrElse cnt < (bw + bh) * 1.6 Then Continue For ' lines, text, scribbles
                End If
                Dim ar = Math.Max(bw, bh) / Math.Min(bw, bh)
                If ar > 4 Then Continue For
                Dim q = If(tight, FitQuad(lab, nextLab, w, minX, minY, maxX, maxY), Nothing)
                Dim reg = If(q, CutRegion.FromRect(RectangleF.FromLTRB(minX, minY, maxX + 1, maxY + 1)))
                For n = 0 To 3 : reg.P(n) = New PointF(CSng(reg.P(n).X / k), CSng(reg.P(n).Y / k)) : Next
                res.Add(reg)
            Next
            ' outlines around one picture (card frame + its art): keep the outer card; frames around many cards: keep the cards
            Dim inside2 = Function(a As RectangleF, b As RectangleF) a.Left >= b.Left - 2 AndAlso a.Top >= b.Top - 2 AndAlso a.Right <= b.Right + 2 AndAlso a.Bottom <= b.Bottom + 2 AndAlso Not a.Equals(b)
            Dim drop As New HashSet(Of CutRegion)
            For Each outer In res
                Dim inner = res.Where(Function(r) r IsNot outer AndAlso inside2(r.Bounds, outer.Bounds)).ToList()
                If inner.Count = 1 Then
                    drop.Add(inner(0))
                ElseIf inner.Count >= 2 Then
                    drop.Add(outer)
                End If
            Next
            res = res.Where(Function(r) Not drop.Contains(r)).ToList()
            ' reading order: rows top to bottom, then left to right
            Dim half = If(res.Count > 0, res.Average(Function(r) r.Bounds.Height) * 0.5, 1)
            Dim rows As New List(Of List(Of CutRegion))
            For Each r In res.OrderBy(Function(x) x.Bounds.Top + x.Bounds.Height / 2)
                Dim cy = r.Bounds.Top + r.Bounds.Height / 2
                Dim rowL = rows.FirstOrDefault(Function(L) Math.Abs(L(0).Bounds.Top + L(0).Bounds.Height / 2 - cy) < half)
                If rowL Is Nothing Then rows.Add(New List(Of CutRegion) From {r}) Else rowL.Add(r)
            Next
            res = rows.SelectMany(Function(L) L.OrderBy(Function(x) x.Bounds.Left)).ToList()
            For n = 0 To res.Count - 1 : res(n).Name = "card" & (n + 1).ToString("00") : Next
            Return res
        End Using
    End Function

    Private Shared Function Morph(m As Boolean(), w As Integer, h As Integer, dilate As Boolean) As Boolean()
        Dim o(m.Length - 1) As Boolean
        For y = 0 To h - 1
            For x = 0 To w - 1
                Dim i = y * w + x
                Dim v = m(i)
                If dilate Then
                    v = v OrElse (x > 0 AndAlso m(i - 1)) OrElse (x < w - 1 AndAlso m(i + 1)) OrElse (y > 0 AndAlso m(i - w)) OrElse (y < h - 1 AndAlso m(i + w))
                Else
                    v = v AndAlso (x = 0 OrElse m(i - 1)) AndAlso (x = w - 1 OrElse m(i + 1)) AndAlso (y = 0 OrElse m(i - w)) AndAlso (y = h - 1 OrElse m(i + w))
                End If
                o(i) = v
            Next
        Next
        Return o
    End Function

    ''' <summary>Smallest rotated rectangle around the blob (convex hull + rotating edges). Works for tilted cards with rounded corners.</summary>
    Private Shared Function FitQuad(lab As Integer(), id As Integer, w As Integer, x0 As Integer, y0 As Integer, x1 As Integer, y1 As Integer) As CutRegion
        Dim pts As New List(Of PointF)
        For y = y0 To y1
            Dim a = -1, b = -1
            For x = x0 To x1
                If lab(y * w + x) = id Then
                    If a < 0 Then a = x
                    b = x
                End If
            Next
            If a >= 0 Then pts.Add(New PointF(a, y)) : pts.Add(New PointF(a, y + 1)) : pts.Add(New PointF(b + 1, y)) : pts.Add(New PointF(b + 1, y + 1))
        Next
        If pts.Count < 4 Then Return Nothing
        Dim hull = ConvexHull(pts)
        Dim bestA = Double.MaxValue, bestAng = 0.0, bx0 = 0.0, by0 = 0.0, bx1 = 0.0, by1 = 0.0
        For i = 0 To hull.Count - 1
            Dim p1 = hull(i), p2 = hull((i + 1) Mod hull.Count)
            Dim ang = Math.Atan2(p2.Y - p1.Y, p2.X - p1.X)
            Dim c = Math.Cos(-ang), sn = Math.Sin(-ang)
            Dim mnx = Double.MaxValue, mny = Double.MaxValue, mxx = Double.MinValue, mxy = Double.MinValue
            For Each q In hull
                Dim rx = q.X * c - q.Y * sn, ry = q.X * sn + q.Y * c
                If rx < mnx Then mnx = rx
                If rx > mxx Then mxx = rx
                If ry < mny Then mny = ry
                If ry > mxy Then mxy = ry
            Next
            Dim area = (mxx - mnx) * (mxy - mny)
            If area < bestA Then bestA = area : bestAng = ang : bx0 = mnx : by0 = mny : bx1 = mxx : by1 = mxy
        Next
        Dim cc = Math.Cos(bestAng), ss = Math.Sin(bestAng)
        Dim corners = {New PointF(CSng(bx0 * cc - by0 * ss), CSng(bx0 * ss + by0 * cc)), New PointF(CSng(bx1 * cc - by0 * ss), CSng(bx1 * ss + by0 * cc)),
                       New PointF(CSng(bx1 * cc - by1 * ss), CSng(bx1 * ss + by1 * cc)), New PointF(CSng(bx0 * cc - by1 * ss), CSng(bx0 * ss + by1 * cc))}
        Dim cx = corners.Average(Function(q) q.X), cy = corners.Average(Function(q) q.Y)
        ' clockwise (screen) order; start with the corner closest to the top-left direction
        Dim ordered = corners.OrderBy(Function(q) Math.Atan2(q.Y - cy, q.X - cx)).ToList()
        Dim startIdx = 0, bestScore = Double.MaxValue
        For i = 0 To 3
            Dim sc = Math.Abs(Math.Atan2(ordered(i).Y - cy, ordered(i).X - cx) - (-3 * Math.PI / 4))
            If sc < bestScore Then bestScore = sc : startIdx = i
        Next
        Dim r As New CutRegion()
        For i = 0 To 3 : r.P(i) = ordered((startIdx + i) Mod 4) : Next
        Dim sz = r.Size
        If sz.Width < 8 OrElse sz.Height < 8 Then Return Nothing
        Dim deg = Math.Abs(Math.Atan2(r.P(1).Y - r.P(0).Y, r.P(1).X - r.P(0).X) * 180 / Math.PI)
        If deg < 0.6 Then Return CutRegion.FromRect(RectangleF.FromLTRB(x0, y0, x1 + 1, y1 + 1))
        Return r
    End Function

    Private Shared Function ConvexHull(p As List(Of PointF)) As List(Of PointF)
        Dim s1 = p.Distinct().OrderBy(Function(q) q.X).ThenBy(Function(q) q.Y).ToList()
        If s1.Count < 3 Then Return s1
        Dim cross = Function(o As PointF, a As PointF, b As PointF) CDbl(a.X - o.X) * (b.Y - o.Y) - CDbl(a.Y - o.Y) * (b.X - o.X)
        Dim H As New List(Of PointF)
        For Each q In s1
            While H.Count >= 2 AndAlso cross(H(H.Count - 2), H(H.Count - 1), q) <= 0 : H.RemoveAt(H.Count - 1) : End While
            H.Add(q)
        Next
        Dim lower = H.Count + 1
        For i = s1.Count - 2 To 0 Step -1
            Dim q = s1(i)
            While H.Count >= lower AndAlso cross(H(H.Count - 2), H(H.Count - 1), q) <= 0 : H.RemoveAt(H.Count - 1) : End While
            H.Add(q)
        Next
        H.RemoveAt(H.Count - 1)
        Return H
    End Function

    ''' <summary>Splits a rectangle into rows×cols cells (print-and-play sheets). Margins and gaps in pixels.</summary>
    Public Shared Function Grid(area As RectangleF, rows As Integer, cols As Integer, gapX As Single, gapY As Single) As List(Of CutRegion)
        Dim L As New List(Of CutRegion)
        Dim cw = (area.Width - gapX * (cols - 1)) / cols, ch = (area.Height - gapY * (rows - 1)) / rows
        For r = 0 To rows - 1
            For c = 0 To cols - 1
                L.Add(CutRegion.FromRect(New RectangleF(area.X + c * (cw + gapX), area.Y + r * (ch + gapY), cw, ch), "card" & (L.Count + 1).ToString("00")))
            Next
        Next
        Return L
    End Function

    ''' <summary>Upscales with Real-ESRGAN (ncnn-vulkan). Falls back to high-quality bicubic if the tool is missing or fails.</summary>
    Public Shared Function Upscale(src As Bitmap, factor As Integer, esrganExe As String, model As String, Optional log As Action(Of String) = Nothing) As Bitmap
        If Not String.IsNullOrEmpty(esrganExe) AndAlso File.Exists(esrganExe) Then
            Dim tin = Path.Combine(Path.GetTempPath(), "bgs_in_" & Guid.NewGuid().ToString("N") & ".png")
            Dim tout = Path.Combine(Path.GetTempPath(), "bgs_out_" & Guid.NewGuid().ToString("N") & ".png")
            Try
                Flatten(src).Save(tin, ImageFormat.Png)
                Dim r = ToolRunner.Run(esrganExe, "-i " & ToolRunner.Q(tin) & " -o " & ToolRunner.Q(tout) & " -n " & model & " -s " & factor,
                                       Path.GetDirectoryName(esrganExe), log, 900000)
                If File.Exists(tout) Then Return Load(tout)
                If log IsNot Nothing Then log("Real-ESRGAN did not produce an image; using normal resizing.")
            Finally
                Try : File.Delete(tin) : Catch : End Try
                Try : File.Delete(tout) : Catch : End Try
            End Try
        End If
        Return Resize(src, src.Width * factor, src.Height * factor)
    End Function

    ''' <summary>Square launcher icon with rounded corners, the picture covering it.</summary>
    Public Shared Function Icon(src As Bitmap, size As Integer, bg As Color) As Bitmap
        Dim o As New Bitmap(size, size, PixelFormat.Format32bppArgb)
        Using g = Graphics.FromImage(o)
            g.SmoothingMode = SmoothingMode.AntiAlias
            g.InterpolationMode = InterpolationMode.HighQualityBicubic
            Dim r = size * 0.18F
            Using path As New GraphicsPath()
                path.AddArc(0, 0, r * 2, r * 2, 180, 90) : path.AddArc(size - r * 2 - 1, 0, r * 2, r * 2, 270, 90)
                path.AddArc(size - r * 2 - 1, size - r * 2 - 1, r * 2, r * 2, 0, 90) : path.AddArc(0, size - r * 2 - 1, r * 2, r * 2, 90, 90)
                path.CloseFigure()
                Using br As New SolidBrush(bg) : g.FillPath(br, path) : End Using
                g.SetClip(path)
                Dim k = Math.Max(size / src.Width, size / src.Height)
                Dim w = CSng(src.Width * k), h = CSng(src.Height * k)
                g.DrawImage(src, (size - w) / 2, (size - h) / 2, w, h)
            End Using
        End Using
        Return o
    End Function

    ''' <summary>Icon made from text (when there is no picture): first letters on the theme colour.</summary>
    Public Shared Function TextIcon(text As String, size As Integer, bg As Color, fg As Color) As Bitmap
        Dim o As New Bitmap(size, size, PixelFormat.Format32bppArgb)
        Using g = Graphics.FromImage(o)
            g.SmoothingMode = SmoothingMode.AntiAlias
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAlias
            Using br As New SolidBrush(bg) : g.FillEllipse(br, 0, 0, size - 1, size - 1) : End Using
            Dim letters = String.Concat(text.Split(" "c).Where(Function(w) w.Length > 0).Take(2).Select(Function(w) Char.ToUpper(w(0))))
            Using f As New Font(FontFamily.GenericSansSerif, size * 0.38F, FontStyle.Bold, GraphicsUnit.Pixel), fb As New SolidBrush(fg)
                Dim sz = g.MeasureString(letters, f)
                g.DrawString(letters, f, fb, (size - sz.Width) / 2, (size - sz.Height) / 2)
            End Using
        End Using
        Return o
    End Function
End Class
