Option Strict On
Option Infer On
Imports System.Drawing
Imports System.Drawing.Drawing2D
Imports System.Windows.Forms

''' <summary>Shows an image with zoom (mouse wheel) and pan (right or middle drag). Left drag draws a rectangle;
''' in corner mode four clicks mark a tilted card. Click a region to select it, drag its corners to adjust, Delete removes it.</summary>
Public Class CutterCanvas
    Inherits Control

    <System.ComponentModel.Browsable(False), System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)>
    Public Property Image As Bitmap
    Public ReadOnly Regions As New List(Of CutRegion)
    <System.ComponentModel.Browsable(False), System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)>
    Public Property Selected As Integer = -1
    <System.ComponentModel.Browsable(False), System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)>
    Public Property CornerMode As Boolean
    Public Event RegionsChanged()
    Public Event SelectionChanged()

    Private zoom As Single = 1, offX As Single, offY As Single
    Private dragStart As PointF?, dragNow As PointF, panning As Boolean, panLast As Point
    Private corners As New List(Of PointF)
    Private dragCorner As Integer = -1

    Public Sub New()
        DoubleBuffered = True
        SetStyle(ControlStyles.ResizeRedraw Or ControlStyles.Selectable Or ControlStyles.AllPaintingInWmPaint Or ControlStyles.UserPaint Or ControlStyles.OptimizedDoubleBuffer, True)
        BackColor = Color.FromArgb(40, 40, 46)
        TabStop = True
    End Sub

    Public Sub SetImage(b As Bitmap)
        If Image IsNot Nothing AndAlso Image IsNot b Then Image.Dispose()
        Image = b
        Regions.Clear() : Selected = -1 : corners.Clear()
        FitView()
        RaiseEvent RegionsChanged()
    End Sub

    Public Sub FitView()
        If Image Is Nothing OrElse Width < 10 OrElse Height < 10 Then Invalidate() : Return
        zoom = Math.Min((Width - 20) / CSng(Image.Width), (Height - 20) / CSng(Image.Height))
        offX = (Width - Image.Width * zoom) / 2 : offY = (Height - Image.Height * zoom) / 2
        Invalidate()
    End Sub

    Private Function ToImg(p As PointF) As PointF
        Return New PointF((p.X - offX) / zoom, (p.Y - offY) / zoom)
    End Function
    Private Function ToScr(p As PointF) As PointF
        Return New PointF(p.X * zoom + offX, p.Y * zoom + offY)
    End Function
    Private Function Clamp(p As PointF) As PointF
        If Image Is Nothing Then Return p
        Return New PointF(Math.Max(0, Math.Min(Image.Width, p.X)), Math.Max(0, Math.Min(Image.Height, p.Y)))
    End Function

    Protected Overrides Sub OnPaint(e As PaintEventArgs)
        Dim g = e.Graphics
        g.Clear(BackColor)
        If Image Is Nothing Then
            Using f As New Font("Segoe UI", 11), b As New SolidBrush(Color.Gray)
                g.DrawString("Choose an image on the left. Drag to mark a card, or use Auto-detect / Grid.", f, b, 12, 12)
            End Using
            Return
        End If
        g.InterpolationMode = If(zoom < 1, InterpolationMode.HighQualityBilinear, InterpolationMode.NearestNeighbor)
        g.PixelOffsetMode = PixelOffsetMode.Half
        g.DrawImage(Image, offX, offY, Image.Width * zoom, Image.Height * zoom)
        g.SmoothingMode = SmoothingMode.AntiAlias
        Using f As New Font("Segoe UI", 9, FontStyle.Bold)
            For i = 0 To Regions.Count - 1
                Dim r = Regions(i)
                Dim pts = r.P.Select(Function(q) ToScr(q)).ToArray()
                Dim sel = i = Selected
                Using pen As New Pen(If(sel, Color.Orange, Color.DeepSkyBlue), If(sel, 3, 2))
                    g.DrawPolygon(pen, pts)
                End Using
                Using br As New SolidBrush(Color.FromArgb(If(sel, 50, 25), If(sel, Color.Orange, Color.DeepSkyBlue)))
                    g.FillPolygon(br, pts)
                End Using
                Dim label = (i + 1).ToString() & " " & r.Name
                Dim sz = g.MeasureString(label, f)
                g.FillRectangle(Brushes.Black, pts(0).X, pts(0).Y - sz.Height, sz.Width, sz.Height)
                g.DrawString(label, f, Brushes.White, pts(0).X, pts(0).Y - sz.Height)
                If sel Then
                    For Each q In pts : g.FillEllipse(Brushes.Orange, q.X - 5, q.Y - 5, 10, 10) : Next
                End If
            Next
        End Using
        If dragStart.HasValue Then
            Dim a = ToScr(dragStart.Value), b = ToScr(dragNow)
            Using pen As New Pen(Color.Yellow, 2) With {.DashStyle = DashStyle.Dash}
                g.DrawRectangle(pen, Math.Min(a.X, b.X), Math.Min(a.Y, b.Y), Math.Abs(a.X - b.X), Math.Abs(a.Y - b.Y))
            End Using
        End If
        For Each c In corners
            Dim s = ToScr(c) : g.FillEllipse(Brushes.Yellow, s.X - 5, s.Y - 5, 10, 10)
        Next
        If corners.Count > 1 Then
            Using pen As New Pen(Color.Yellow, 2) : g.DrawLines(pen, corners.Select(Function(q) ToScr(q)).ToArray()) : End Using
        End If
        Using f As New Font("Segoe UI", 8.5F), b As New SolidBrush(Color.FromArgb(200, 255, 255, 255))
            g.DrawString(Image.Width & "×" & Image.Height & "   zoom " & CInt(zoom * 100) & "%   " & If(CornerMode, "corner mode: click the 4 corners (top-left first, clockwise)", "drag = new region · right-drag = move view · wheel = zoom · Del = remove"), f, b, 6, Height - 20)
        End Using
    End Sub

    Protected Overrides Sub OnMouseWheel(e As MouseEventArgs)
        If Image Is Nothing Then Return
        Dim before = ToImg(e.Location)
        zoom = Math.Max(0.02F, Math.Min(16, zoom * If(e.Delta > 0, 1.2F, 1 / 1.2F)))
        offX = e.X - before.X * zoom : offY = e.Y - before.Y * zoom
        Invalidate()
    End Sub

    Protected Overrides Sub OnMouseDown(e As MouseEventArgs)
        Focus()
        If Image Is Nothing Then Return
        If e.Button = MouseButtons.Right OrElse e.Button = MouseButtons.Middle Then panning = True : panLast = e.Location : Return
        If e.Button <> MouseButtons.Left Then Return
        Dim ip = ToImg(e.Location)
        ' grab a corner of the selected region
        If Selected >= 0 AndAlso Selected < Regions.Count Then
            For k = 0 To 3
                Dim s = ToScr(Regions(Selected).P(k))
                If Math.Abs(s.X - e.X) < 9 AndAlso Math.Abs(s.Y - e.Y) < 9 Then dragCorner = k : Return
            Next
        End If
        If CornerMode Then
            corners.Add(Clamp(ip))
            If corners.Count = 4 Then
                Dim r As New CutRegion With {.Name = "card" & (Regions.Count + 1).ToString("00")}
                For k = 0 To 3 : r.P(k) = corners(k) : Next
                corners.Clear()
                Regions.Add(r) : Selected = Regions.Count - 1
                RaiseEvent RegionsChanged() : RaiseEvent SelectionChanged()
            End If
            Invalidate() : Return
        End If
        ' click inside an existing region selects it
        For i = Regions.Count - 1 To 0 Step -1
            If Inside(Regions(i), ip) Then
                Selected = i : RaiseEvent SelectionChanged() : Invalidate()
                Return
            End If
        Next
        dragStart = Clamp(ip) : dragNow = dragStart.Value
    End Sub

    Private Shared Function Inside(r As CutRegion, p As PointF) As Boolean
        Using gp As New GraphicsPath()
            gp.AddPolygon(r.P)
            Return gp.IsVisible(p)
        End Using
    End Function

    Protected Overrides Sub OnMouseMove(e As MouseEventArgs)
        If panning Then
            offX += e.X - panLast.X : offY += e.Y - panLast.Y : panLast = e.Location : Invalidate() : Return
        End If
        If dragCorner >= 0 AndAlso Selected >= 0 Then
            Regions(Selected).P(dragCorner) = Clamp(ToImg(e.Location)) : Invalidate() : Return
        End If
        If dragStart.HasValue Then dragNow = Clamp(ToImg(e.Location)) : Invalidate()
    End Sub

    Protected Overrides Sub OnMouseUp(e As MouseEventArgs)
        If panning Then panning = False : Return
        If dragCorner >= 0 Then dragCorner = -1 : RaiseEvent RegionsChanged() : Return
        If dragStart.HasValue Then
            Dim a = dragStart.Value, b = dragNow
            dragStart = Nothing
            Dim r = RectangleF.FromLTRB(Math.Min(a.X, b.X), Math.Min(a.Y, b.Y), Math.Max(a.X, b.X), Math.Max(a.Y, b.Y))
            If r.Width * zoom > 6 AndAlso r.Height * zoom > 6 Then
                Regions.Add(CutRegion.FromRect(r, "card" & (Regions.Count + 1).ToString("00")))
                Selected = Regions.Count - 1
                RaiseEvent RegionsChanged() : RaiseEvent SelectionChanged()
            End If
            Invalidate()
        End If
    End Sub

    Protected Overrides Function IsInputKey(k As Keys) As Boolean
        Return k = Keys.Delete OrElse k = Keys.Escape OrElse MyBase.IsInputKey(k)
    End Function

    Protected Overrides Sub OnKeyDown(e As KeyEventArgs)
        If e.KeyCode = Keys.Delete AndAlso Selected >= 0 AndAlso Selected < Regions.Count Then
            Regions.RemoveAt(Selected) : Selected = Math.Min(Selected, Regions.Count - 1)
            RaiseEvent RegionsChanged() : RaiseEvent SelectionChanged() : Invalidate()
        ElseIf e.KeyCode = Keys.Escape Then
            corners.Clear() : dragStart = Nothing : Invalidate()
        End If
    End Sub

    Protected Overrides Sub OnResize(e As EventArgs)
        MyBase.OnResize(e)
        If Image IsNot Nothing AndAlso zoom = 1 Then FitView()
    End Sub

    Public Sub NotifyChanged()
        Invalidate() : RaiseEvent RegionsChanged()
    End Sub
End Class
