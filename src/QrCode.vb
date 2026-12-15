Option Strict On
Option Infer On
Imports System.Drawing
Imports System.Text

''' <summary>Small QR code maker (byte mode, error correction level M, versions 1–15). Used to send the APK to a phone:
''' the phone's camera reads the address. Follows the QR Code standard (ISO/IEC 18004).</summary>
Public Class QrCode
    Public ReadOnly Size As Integer
    Private ReadOnly m(,) As Boolean
    Private ReadOnly fn(,) As Boolean

    Private Shared ReadOnly EccPerBlock As Integer() = {-1, 10, 16, 26, 18, 24, 16, 18, 22, 22, 26, 30, 22, 22, 24, 24}
    Private Shared ReadOnly NumBlocks As Integer() = {-1, 1, 1, 1, 2, 2, 4, 4, 4, 5, 5, 5, 8, 9, 9, 10}

    Public Function Dark(x As Integer, y As Integer) As Boolean
        Return m(y, x)
    End Function

    Public Shared Function Encode(text As String) As QrCode
        Dim data = Encoding.UTF8.GetBytes(text)
        For ver = 1 To 10
            Dim capBits = DataCodewords(ver) * 8
            Dim used = 4 + If(ver <= 9, 8, 16) + data.Length * 8
            If used <= capBits Then Return New QrCode(ver, data)
        Next
        Throw New ArgumentException("Text too long for a QR code")
    End Function

    Private Shared Function RawModules(ver As Integer) As Integer
        Dim r = (16 * ver + 128) * ver + 64
        If ver >= 2 Then
            Dim na = ver \ 7 + 2
            r -= (25 * na - 10) * na - 55
            If ver >= 7 Then r -= 36
        End If
        Return r
    End Function
    Private Shared Function DataCodewords(ver As Integer) As Integer
        Return RawModules(ver) \ 8 - EccPerBlock(ver) * NumBlocks(ver)
    End Function

    Private Sub New(ver As Integer, data As Byte())
        Size = ver * 4 + 17
        ReDim m(Size - 1, Size - 1)
        ReDim fn(Size - 1, Size - 1)
        ' --- bit stream ---
        Dim bits As New List(Of Boolean)
        Dim add = Sub(v As Integer, n As Integer)
                      For i = n - 1 To 0 Step -1 : bits.Add(((v >> i) And 1) <> 0) : Next
                  End Sub
        add(4, 4)
        add(data.Length, If(ver <= 9, 8, 16))
        For Each b In data : add(b, 8) : Next
        Dim cap = DataCodewords(ver) * 8
        add(0, Math.Min(4, cap - bits.Count))
        add(0, (8 - bits.Count Mod 8) Mod 8)
        Dim pad = 0
        While bits.Count < cap
            add(If(pad Mod 2 = 0, &HEC, &H11), 8) : pad += 1
        End While
        Dim cw(bits.Count \ 8 - 1) As Byte
        For i = 0 To bits.Count - 1
            If bits(i) Then cw(i >> 3) = CByte(cw(i >> 3) Or (1 << (7 - (i And 7))))
        Next
        Dim allCw = AddEcc(ver, cw)
        ' --- modules ---
        DrawFunctionPatterns(ver)
        DrawCodewords(allCw)
        Dim best = 0, bestPen = Integer.MaxValue
        For k = 0 To 7
            ApplyMask(k) : DrawFormat(k)
            Dim pen = Penalty()
            If pen < bestPen Then bestPen = pen : best = k
            ApplyMask(k)
        Next
        ApplyMask(best) : DrawFormat(best)
    End Sub

    ' ----- Reed-Solomon -----
    Private Shared Function Mul(x As Integer, y As Integer) As Integer
        Dim z = 0
        For i = 7 To 0 Step -1
            z = (z << 1) Xor ((z >> 7) * &H11D)
            z = z Xor (((y >> i) And 1) * x)
        Next
        Return z And 255
    End Function
    Private Shared Function Divisor(degree As Integer) As Integer()
        Dim r(degree - 1) As Integer
        r(degree - 1) = 1
        Dim root = 1
        For i = 0 To degree - 1
            For j = 0 To degree - 1
                r(j) = Mul(r(j), root)
                If j + 1 < degree Then r(j) = r(j) Xor r(j + 1)
            Next
            root = Mul(root, 2)
        Next
        Return r
    End Function
    Private Shared Function Remainder(data As List(Of Integer), div As Integer()) As Integer()
        Dim r(div.Length - 1) As Integer
        For Each b In data
            Dim f = b Xor r(0)
            For i = 0 To r.Length - 2 : r(i) = r(i + 1) : Next
            r(r.Length - 1) = 0
            For i = 0 To r.Length - 1 : r(i) = r(i) Xor Mul(div(i), f) : Next
        Next
        Return r
    End Function
    Private Shared Function AddEcc(ver As Integer, data As Byte()) As Byte()
        Dim nb = NumBlocks(ver), eccLen = EccPerBlock(ver)
        Dim raw = RawModules(ver) \ 8
        Dim nShort = nb - raw Mod nb
        Dim shortLen = raw \ nb
        Dim blocks As New List(Of List(Of Integer))
        Dim div = Divisor(eccLen)
        Dim k = 0
        For i = 0 To nb - 1
            Dim len = shortLen - eccLen + If(i < nShort, 0, 1)
            Dim dat As New List(Of Integer)
            For j = 0 To len - 1 : dat.Add(data(k + j)) : Next
            k += len
            Dim ecc = Remainder(dat, div)
            If i < nShort Then dat.Add(0)
            dat.AddRange(ecc)
            blocks.Add(dat)
        Next
        Dim res As New List(Of Byte)
        For i = 0 To blocks(0).Count - 1
            For j = 0 To nb - 1
                If i <> shortLen - eccLen OrElse j >= nShort Then res.Add(CByte(blocks(j)(i)))
            Next
        Next
        Return res.ToArray()
    End Function

    ' ----- patterns -----
    Private Sub SetF(x As Integer, y As Integer, dark As Boolean)
        m(y, x) = dark : fn(y, x) = True
    End Sub
    Private Sub DrawFunctionPatterns(ver As Integer)
        For i = 0 To Size - 1
            SetF(6, i, i Mod 2 = 0) : SetF(i, 6, i Mod 2 = 0)
        Next
        Finder(3, 3) : Finder(Size - 4, 3) : Finder(3, Size - 4)
        Dim pos = AlignPositions(ver)
        Dim n = pos.Count
        For i = 0 To n - 1
            For j = 0 To n - 1
                If (i = 0 AndAlso j = 0) OrElse (i = 0 AndAlso j = n - 1) OrElse (i = n - 1 AndAlso j = 0) Then Continue For
                For dy = -2 To 2
                    For dx = -2 To 2
                        SetF(pos(i) + dx, pos(j) + dy, Math.Max(Math.Abs(dx), Math.Abs(dy)) <> 1)
                    Next
                Next
            Next
        Next
        DrawFormat(0)
        If ver >= 7 Then
            Dim r = ver
            For i = 0 To 11 : r = (r << 1) Xor ((r >> 11) * &H1F25) : Next
            Dim b = (ver << 12) Or r
            For i = 0 To 17
                Dim bit = ((b >> i) And 1) <> 0
                Dim a = Size - 11 + i Mod 3, c = i \ 3
                SetF(a, c, bit) : SetF(c, a, bit)
            Next
        End If
    End Sub
    Private Sub Finder(x As Integer, y As Integer)
        For dy = -4 To 4
            For dx = -4 To 4
                Dim d = Math.Max(Math.Abs(dx), Math.Abs(dy))
                Dim xx = x + dx, yy = y + dy
                If xx >= 0 AndAlso xx < Size AndAlso yy >= 0 AndAlso yy < Size Then SetF(xx, yy, d <> 2 AndAlso d <> 4)
            Next
        Next
    End Sub
    Private Function AlignPositions(ver As Integer) As List(Of Integer)
        Dim L As New List(Of Integer)
        If ver = 1 Then Return L
        Dim na = ver \ 7 + 2
        Dim stp = CInt(Math.Ceiling((ver * 4 + 4) / (na * 2 - 2))) * 2
        L.Add(6)
        Dim p = Size - 7
        While L.Count < na
            L.Insert(1, p) : p -= stp
        End While
        Return L
    End Function
    Private Sub DrawFormat(mask As Integer)
        Dim data = (0 << 3) Or mask ' level M = 0
        Dim r = data
        For i = 0 To 9 : r = (r << 1) Xor ((r >> 9) * &H537) : Next
        Dim b = ((data << 10) Or r) Xor &H5412
        Dim bit = Function(i As Integer) ((b >> i) And 1) <> 0
        For i = 0 To 5 : SetF(8, i, bit(i)) : Next
        SetF(8, 7, bit(6)) : SetF(8, 8, bit(7)) : SetF(7, 8, bit(8))
        For i = 9 To 14 : SetF(14 - i, 8, bit(i)) : Next
        For i = 0 To 7 : SetF(Size - 1 - i, 8, bit(i)) : Next
        For i = 8 To 14 : SetF(8, Size - 15 + i, bit(i)) : Next
        SetF(8, Size - 8, True)
    End Sub
    Private Sub DrawCodewords(data As Byte())
        Dim i = 0
        Dim right = Size - 1
        While right >= 1
            If right = 6 Then right = 5
            For vert = 0 To Size - 1
                For j = 0 To 1
                    Dim x = right - j
                    Dim upward = ((right + 1) And 2) = 0
                    Dim y = If(upward, Size - 1 - vert, vert)
                    If Not fn(y, x) AndAlso i < data.Length * 8 Then
                        m(y, x) = ((data(i >> 3) >> (7 - (i And 7))) And 1) <> 0
                        i += 1
                    End If
                Next
            Next
            right -= 2
        End While
    End Sub
    Private Sub ApplyMask(k As Integer)
        For y = 0 To Size - 1
            For x = 0 To Size - 1
                If fn(y, x) Then Continue For
                Dim inv As Boolean
                Select Case k
                    Case 0 : inv = (x + y) Mod 2 = 0
                    Case 1 : inv = y Mod 2 = 0
                    Case 2 : inv = x Mod 3 = 0
                    Case 3 : inv = (x + y) Mod 3 = 0
                    Case 4 : inv = (x \ 3 + y \ 2) Mod 2 = 0
                    Case 5 : inv = x * y Mod 2 + x * y Mod 3 = 0
                    Case 6 : inv = (x * y Mod 2 + x * y Mod 3) Mod 2 = 0
                    Case Else : inv = ((x + y) Mod 2 + x * y Mod 3) Mod 2 = 0
                End Select
                If inv Then m(y, x) = Not m(y, x)
            Next
        Next
    End Sub
    Private Function Penalty() As Integer
        Dim p = 0
        For pass = 0 To 1
            For a = 0 To Size - 1
                Dim run = 1
                Dim line(Size - 1) As Boolean
                For b = 0 To Size - 1 : line(b) = If(pass = 0, m(a, b), m(b, a)) : Next
                For b = 1 To Size - 1
                    If line(b) = line(b - 1) Then
                        run += 1
                        If run = 5 Then p += 3 Else If run > 5 Then p += 1
                    Else
                        run = 1
                    End If
                Next
                For b = 0 To Size - 11
                    If line(b) AndAlso Not line(b + 1) AndAlso line(b + 2) AndAlso line(b + 3) AndAlso line(b + 4) AndAlso Not line(b + 5) AndAlso line(b + 6) Then
                        Dim before = Not line(b + 7) AndAlso Not line(b + 8) AndAlso Not line(b + 9) AndAlso Not line(b + 10)
                        Dim after = b >= 4 AndAlso Not line(b - 1) AndAlso Not line(b - 2) AndAlso Not line(b - 3) AndAlso Not line(b - 4)
                        If before OrElse after Then p += 40
                    End If
                Next
            Next
        Next
        Dim darkN = 0
        For y = 0 To Size - 1
            For x = 0 To Size - 1
                If m(y, x) Then darkN += 1
                If x < Size - 1 AndAlso y < Size - 1 AndAlso m(y, x) = m(y, x + 1) AndAlso m(y, x) = m(y + 1, x) AndAlso m(y, x) = m(y + 1, x + 1) Then p += 3
            Next
        Next
        Dim total = Size * Size
        Dim kk = CInt(Math.Ceiling(Math.Abs(darkN * 20 - total * 10) / CDbl(total))) - 1
        p += Math.Max(0, kk) * 10
        Return p
    End Function

    ''' <summary>Picture of the code with a white border; scale = pixels per module.</summary>
    Public Function ToBitmap(scale As Integer) As Bitmap
        Dim border = 4
        Dim px = (Size + border * 2) * scale
        Dim b As New Bitmap(px, px)
        Using g = Graphics.FromImage(b)
            g.Clear(Color.White)
            For y = 0 To Size - 1
                For x = 0 To Size - 1
                    If m(y, x) Then g.FillRectangle(Brushes.Black, (x + border) * scale, (y + border) * scale, scale, scale)
                Next
            Next
        End Using
        Return b
    End Function
End Class
