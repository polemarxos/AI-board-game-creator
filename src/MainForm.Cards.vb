Option Strict On
Option Infer On
Imports System.Drawing
Imports System.IO
Imports System.Text.RegularExpressions
Imports System.Windows.Forms

Partial Public Class MainForm
    Private cutImages As ListBox
    Private cutter As CutterCanvas
    Private cutRegions As ListBox
    Private cutName As TextBox
    Private cutCorner As CheckBox
    Private cutSens As TrackBar
    Private cutMin, cutRows, cutCols, cutGap, cutW, cutH As NumericUpDown
    Private cutKeepShape As CheckBox
    Private cutRotate, cutUpscale, cutFormat As ComboBox
    Private outList As ListBox
    Private outPic As PictureBox
    Private cutFile As String

    Private Function BuildCardsTab() As TabPage
        Dim tp As New TabPage("3 · Cut out cards") With {.Padding = New Padding(6)}
        ' left: images to cut from
        cutImages = New ListBox() With {.Dock = DockStyle.Fill, .IntegralHeight = False, .HorizontalScrollbar = True}
        AddHandler cutImages.SelectedIndexChanged, Sub() If cutImages.SelectedItem IsNot Nothing Then OpenInCutter(Path.Combine(proj.Folder, CStr(cutImages.SelectedItem)))
        Dim left As New Panel() With {.Dock = DockStyle.Left, .Width = 270}
        left.Controls.Add(cutImages)
        left.Controls.Add(Row(MkBtn("Refresh", AddressOf RefreshCardImages), MkBtn("Add image…", AddressOf AddCutImage)))
        left.Controls.Add(New Label() With {.Text = "Photos, sheets and rendered pages:", .Dock = DockStyle.Top, .Height = 20})

        ' right: tools
        Dim right As New FlowLayoutPanel() With {.Dock = DockStyle.Right, .Width = 340, .FlowDirection = FlowDirection.TopDown, .WrapContents = False, .AutoScroll = True, .Padding = New Padding(4)}

        cutCorner = New CheckBox() With {.Text = "Corner mode (tilted cards: click 4 corners)", .AutoSize = True}
        AddHandler cutCorner.CheckedChanged, Sub()
                                                   cutter.CornerMode = cutCorner.Checked
                                                   cutter.Invalidate()
                                               End Sub
        Dim g1 = CardBox("Mark the cards")
        FitGroup(g1, Inner(cutCorner, Lbl("Drag on the picture to mark a card. Drag the orange corners to adjust.")))
        right.Controls.Add(g1)

        cutSens = New TrackBar() With {.Minimum = 1, .Maximum = 100, .Value = 60, .Width = 150, .TickStyle = TickStyle.None}
        cutMin = NumBox(0, 50, 0, 1) : cutMin.Value = 0.4D
        Dim g2 = CardBox("Automatic")
        FitGroup(g2, Inner(Lbl("Sensitivity"), cutSens, Lbl("Min size %"), cutMin, MkBtn("Find cards automatically", AddressOf AutoDetect, 280)))
        right.Controls.Add(g2)

        cutRows = NumBox(1, 30, 3) : cutCols = NumBox(1, 30, 3) : cutGap = NumBox(0, 500, 0)
        Dim g3 = CardBox("Print sheet grid")
        FitGroup(g3, Inner(Lbl("Rows"), cutRows, Lbl("Cols"), cutCols, Lbl("Gap px"), cutGap,
                              MkBtn("Split the selected area (or the whole page)", AddressOf GridSplit, 280)))
        right.Controls.Add(g3)

        cutRegions = New ListBox() With {.Width = 290, .Height = 130, .IntegralHeight = False}
        AddHandler cutRegions.SelectedIndexChanged, Sub()
                                                        If cutRegions.SelectedIndex >= 0 AndAlso cutter.Selected <> cutRegions.SelectedIndex Then cutter.Selected = cutRegions.SelectedIndex : cutter.Invalidate()
                                                        If cutRegions.SelectedIndex >= 0 Then cutName.Text = cutter.Regions(cutRegions.SelectedIndex).Name
                                                    End Sub
        cutName = New TextBox() With {.Width = 150}
        AddHandler cutName.KeyDown, Sub(o, e) If e.KeyCode = Keys.Enter Then e.SuppressKeyPress = True : RenameRegion()
        Dim g4 = CardBox("Regions")
        FitGroup(g4, Inner(cutRegions, Lbl("Name"), cutName, MkBtn("Rename", AddressOf RenameRegion),
                              MkBtn("Number all…", AddressOf NumberRegions), MkBtn("Same size as selected", AddressOf SameSize),
                              MkBtn("Delete", Sub() DeleteRegion()), MkBtn("Clear", AddressOf ClearRegions)))
        right.Controls.Add(g4)

        cutW = NumBox(16, 4000, 720) : cutH = NumBox(16, 6000, 1008)
        cutKeepShape = New CheckBox() With {.Text = "Height from each region's shape", .AutoSize = True}
        cutRotate = New ComboBox() With {.DropDownStyle = ComboBoxStyle.DropDownList, .Width = 90}
        cutRotate.Items.AddRange(New Object() {"0°", "90°", "180°", "270°"}) : cutRotate.SelectedIndex = 0
        cutUpscale = New ComboBox() With {.DropDownStyle = ComboBoxStyle.DropDownList, .Width = 280}
        cutUpscale.Items.AddRange(New Object() {"Normal resize (fast)", "Real-ESRGAN ×4 – drawings / card art", "Real-ESRGAN ×4 – photos"}) : cutUpscale.SelectedIndex = 0
        cutFormat = New ComboBox() With {.DropDownStyle = ComboBoxStyle.DropDownList, .Width = 120}
        cutFormat.Items.AddRange(New Object() {"JPEG (small)", "PNG (exact)"}) : cutFormat.SelectedIndex = 0
        Dim g5 = CardBox("Output → game\img")
        FitGroup(g5, Inner(Lbl("Size"), cutW, Lbl("×"), cutH, cutKeepShape, Lbl("Rotate"), cutRotate, cutFormat, cutUpscale,
                              MkBtn("Cut selected", Sub() CutPictures(True), 135), MkBtn("Cut all", Sub() CutPictures(False), 135)))
        right.Controls.Add(g5)

        outList = New ListBox() With {.Width = 290, .Height = 150, .IntegralHeight = False, .SelectionMode = SelectionMode.MultiExtended}
        AddHandler outList.SelectedIndexChanged, Sub() ShowOutput()
        outPic = New PictureBox() With {.Width = 290, .Height = 190, .SizeMode = PictureBoxSizeMode.Zoom, .BackColor = Color.FromArgb(40, 40, 46)}
        Dim g6 = CardBox("Game pictures (game\img)")
        FitGroup(g6, Inner(outList, outPic, MkBtn("Make cards in the rules", AddressOf ImagesToCards), MkBtn("Cover", Sub() UseOutput("cover")),
                              MkBtn("Card back", Sub() UseOutput("cardBack")), MkBtn("Icon", Sub() UseOutput("icon")), MkBtn("Delete", AddressOf DeleteOutput),
                              MkBtn("Folder", Sub() OpenPath(proj.ImgDir))))
        right.Controls.Add(g6)

        cutter = New CutterCanvas() With {.Dock = DockStyle.Fill}
        AddHandler cutter.RegionsChanged, Sub() FillRegionList()
        AddHandler cutter.SelectionChanged, Sub()
                                                If cutter.Selected >= 0 AndAlso cutter.Selected < cutRegions.Items.Count Then cutRegions.SelectedIndex = cutter.Selected
                                            End Sub
        tp.Controls.Add(cutter)
        tp.Controls.Add(right)
        tp.Controls.Add(left)
        Return tp
    End Function

    Private Shared Function CardBox(title As String) As GroupBox
        Return New GroupBox() With {.Text = title, .Width = 312, .Padding = New Padding(6)}
    End Function

    ''' <summary>Puts content in a group box and sizes both to fit (explicit sizes behave the same on every Windows version).</summary>
    Friend Shared Sub FitGroup(g As GroupBox, content As Control)
        g.Controls.Add(content)
        content.Location = New Point(8, 20)
        content.AutoSize = False
        Dim ps = content.GetPreferredSize(New Size(g.Width - 16, 0))
        content.Size = New Size(g.Width - 16, ps.Height + 24)
        g.Height = ps.Height + 66 ' a little room: text can measure taller on some PCs (bigger fonts)
    End Sub
    Private Shared Function Inner(ParamArray cs() As Control) As FlowLayoutPanel
        Dim f As New FlowLayoutPanel() With {.Width = 296, .WrapContents = True}
        For Each c In cs
            If TypeOf c Is Label Then c.Margin = New Padding(3, 8, 3, 3) : c.MaximumSize = New Size(290, 0)
            f.Controls.Add(c)
        Next
        Return f
    End Function
    Private Shared Function NumBox(mn As Integer, mx As Integer, v As Integer, Optional dec As Integer = 0) As NumericUpDown
        Return New NumericUpDown() With {.Minimum = mn, .Maximum = mx, .Value = v, .Width = 62, .DecimalPlaces = dec}
    End Function

    Private Sub RefreshCardImages()
        If proj Is Nothing Then Return
        Dim cur = cutImages.SelectedItem
        cutImages.Items.Clear()
        Dim exts = {".png", ".jpg", ".jpeg", ".bmp", ".gif", ".tif", ".tiff", ".webp"}
        Dim root = proj.Folder.TrimEnd(Path.DirectorySeparatorChar) & Path.DirectorySeparatorChar
        For Each d In {proj.SourcesDir, proj.ExtractedDir}
            If Not Directory.Exists(d) Then Continue For
            For Each f In Directory.GetFiles(d, "*.*", SearchOption.AllDirectories).Where(Function(x) exts.Contains(Path.GetExtension(x).ToLowerInvariant())).OrderBy(Function(x) x, StringComparer.OrdinalIgnoreCase)
                If f.Contains(Path.DirectorySeparatorChar & "app-pages") OrElse f.Contains("-app-pages" & Path.DirectorySeparatorChar) Then Continue For
                cutImages.Items.Add(f.Substring(root.Length))
            Next
        Next
        If cur IsNot Nothing AndAlso cutImages.Items.Contains(cur) Then cutImages.SelectedItem = cur
        RefreshOutputs()
    End Sub

    Private Sub AddCutImage()
        Using od As New OpenFileDialog() With {.Multiselect = True, .Filter = "Images|*.png;*.jpg;*.jpeg;*.bmp;*.gif;*.tif;*.tiff;*.webp"}
            If od.ShowDialog(Me) <> DialogResult.OK Then Return
            For Each f In od.FileNames : proj.AddSource(f) : Next
        End Using
        RefreshCardImages()
    End Sub

    Friend Sub OpenInCutter(file As String)
        Try
            cutter.SetImage(ImageTools.Load(file))
            cutFile = file
            Dim root = proj.Folder.TrimEnd(Path.DirectorySeparatorChar) & Path.DirectorySeparatorChar
            If file.StartsWith(root, StringComparison.OrdinalIgnoreCase) Then
                Dim rel = file.Substring(root.Length)
                If Not cutImages.Items.Contains(rel) Then RefreshCardImages()
                If cutImages.SelectedItem Is Nothing OrElse CStr(cutImages.SelectedItem) <> rel Then cutImages.SelectedItem = rel
            End If
            SetStatus(Path.GetFileName(file) & " — " & cutter.Image.Width & "×" & cutter.Image.Height)
        Catch ex As Exception
            MessageBox.Show(Me, "Cannot open the image: " & ex.Message)
        End Try
    End Sub

    Private Sub FillRegionList()
        cutRegions.Items.Clear()
        For i = 0 To cutter.Regions.Count - 1
            Dim r = cutter.Regions(i), sz = r.Size
            cutRegions.Items.Add((i + 1) & ". " & r.Name & "  (" & CInt(sz.Width) & "×" & CInt(sz.Height) & If(r.IsRect, "", ", tilted") & ")")
        Next
        If cutter.Selected >= 0 AndAlso cutter.Selected < cutRegions.Items.Count Then cutRegions.SelectedIndex = cutter.Selected
    End Sub

    Private Sub AutoDetect()
        If cutter.Image Is Nothing Then Return
        Try
            Dim found = ImageTools.DetectCards(cutter.Image, cutSens.Value, CDbl(cutMin.Value))
            If found.Count < 2 Then
                Dim grid = ImageTools.DetectGrid(cutter.Image)
                If grid.Count >= 2 Then found = grid : Log("The cards touch each other: found them as a grid of " & grid.Count & ".")
            End If
            cutter.Regions.Clear() : cutter.Regions.AddRange(found) : cutter.Selected = -1
            cutter.NotifyChanged()
            Log("Found " & found.Count & " cards. Check them, drag corners to adjust, then name and cut them." &
                If(found.Count = 0, " Nothing found: raise the sensitivity, or use the grid or draw them by hand.", ""))
            If found.Count > 0 Then
                Dim sz = found(0).Size
                If sz.Width > 0 Then cutH.Value = CDec(Math.Min(cutH.Maximum, Math.Max(cutH.Minimum, CDec(Math.Round(cutW.Value * CDec(sz.Height / sz.Width))))))
            End If
        Catch ex As Exception
            Log("Auto-detect failed: " & ex.Message)
        End Try
    End Sub

    Private Sub GridSplit()
        If cutter.Image Is Nothing Then Return
        Dim area As RectangleF
        Dim sel = cutter.Selected
        If sel >= 0 AndAlso sel < cutter.Regions.Count Then area = cutter.Regions(sel).Bounds Else area = New RectangleF(0, 0, cutter.Image.Width, cutter.Image.Height)
        Dim cells = ImageTools.Grid(area, CInt(cutRows.Value), CInt(cutCols.Value), CSng(cutGap.Value), CSng(cutGap.Value))
        If sel >= 0 AndAlso sel < cutter.Regions.Count Then cutter.Regions.RemoveAt(sel) Else cutter.Regions.Clear()
        cutter.Regions.AddRange(cells)
        For i = 0 To cutter.Regions.Count - 1 : cutter.Regions(i).Name = "card" & (i + 1).ToString("00") : Next
        cutter.Selected = -1 : cutter.NotifyChanged()
        Dim sz = cells(0).Size
        If sz.Width > 0 Then cutH.Value = CDec(Math.Min(cutH.Maximum, Math.Max(cutH.Minimum, CDec(Math.Round(cutW.Value * CDec(sz.Height / sz.Width))))))
        Log(cells.Count & " grid cells. Tip: draw a rectangle around the printed area first (without the page margins) and select it, then split.")
    End Sub

    Private Shared Function SafeName(s1 As String) As String
        Dim t = Regex.Replace(s1.Trim().ToLowerInvariant(), "[^a-z0-9_\-]+", "_").Trim("_"c)
        Return If(t = "", "card", t)
    End Function

    Private Sub RenameRegion()
        Dim i = cutter.Selected
        If i < 0 OrElse i >= cutter.Regions.Count Then Return
        cutter.Regions(i).Name = SafeName(cutName.Text)
        cutter.NotifyChanged()
        ' jump to the next region for quick naming
        If i + 1 < cutter.Regions.Count Then cutter.Selected = i + 1 : cutRegions.SelectedIndex = i + 1 : cutName.SelectAll() : cutName.Focus()
    End Sub

    Private Sub NumberRegions()
        Dim prefix = Ask("Number all regions", "Name prefix (regions become prefix01, prefix02, …):", "card")
        If prefix = "" Then Return
        For i = 0 To cutter.Regions.Count - 1 : cutter.Regions(i).Name = SafeName(prefix) & (i + 1).ToString("00") : Next
        cutter.NotifyChanged()
    End Sub

    Private Sub SameSize()
        Dim i = cutter.Selected
        If i < 0 OrElse i >= cutter.Regions.Count Then MessageBox.Show(Me, "Select the region with the right size first.") : Return
        Dim b = cutter.Regions(i).Bounds
        For Each r In cutter.Regions
            Dim c = r.Bounds
            Dim cx = c.X + c.Width / 2, cy = c.Y + c.Height / 2
            Dim nr = CutRegion.FromRect(New RectangleF(cx - b.Width / 2, cy - b.Height / 2, b.Width, b.Height), r.Name)
            r.P = nr.P
        Next
        cutter.NotifyChanged()
    End Sub

    Private Sub ClearRegions()
        cutter.Regions.Clear()
        cutter.Selected = -1
        cutter.NotifyChanged()
    End Sub

    Private Sub DeleteRegion()
        Dim i = cutter.Selected
        If i < 0 OrElse i >= cutter.Regions.Count Then Return
        cutter.Regions.RemoveAt(i) : cutter.Selected = Math.Min(i, cutter.Regions.Count - 1) : cutter.NotifyChanged()
    End Sub

    Private Async Sub CutPictures(onlySelected As Boolean)
        If cutter.Image Is Nothing OrElse cutter.Regions.Count = 0 Then MessageBox.Show(Me, "Mark at least one region first.") : Return
        Dim list = If(onlySelected, cutter.Regions.Where(Function(r, i) i = cutter.Selected).ToList(), cutter.Regions.ToList())
        If list.Count = 0 Then MessageBox.Show(Me, "Select a region first.") : Return
        Dim dupes = list.GroupBy(Function(r) r.Name).Where(Function(g) g.Count() > 1).Select(Function(g) g.Key).ToList()
        If dupes.Count > 0 Then MessageBox.Show(Me, "Two regions have the same name (" & String.Join(", ", dupes) & "). Rename them first.") : Return
        Dim w = CInt(cutW.Value), h = CInt(cutH.Value), keep = cutKeepShape.Checked, rot = cutRotate.SelectedIndex
        Dim up = cutUpscale.SelectedIndex, png = cutFormat.SelectedIndex = 1
        Dim src = New Bitmap(cutter.Image)
        Dim esr = S.RealEsrganPath
        If up > 0 AndAlso (esr = "" OrElse Not File.Exists(esr)) Then
            Log("Real-ESRGAN is not installed (Settings → Tools); using normal resizing.") : up = 0
        End If
        Dim done As New List(Of String)
        Await Busy("Cutting " & list.Count & " picture(s)", Sub()
                                                               For Each r In list
                                                                   Dim sz = r.Size
                                                                   Dim oh = If(keep, CInt(Math.Round(w * sz.Height / Math.Max(1, sz.Width))), h)
                                                                   Dim outBmp As Bitmap
                                                                   If up = 0 Then
                                                                       outBmp = ImageTools.Warp(src, r, If(rot Mod 2 = 1, oh, w), If(rot Mod 2 = 1, w, oh))
                                                                   Else
                                                                       Using native = ImageTools.Warp(src, r, Math.Max(8, CInt(sz.Width)), Math.Max(8, CInt(sz.Height)))
                                                                           Using big = ImageTools.Upscale(native, 4, esr, If(up = 1, "realesrgan-x4plus-anime", "realesrgan-x4plus"), AddressOf Log)
                                                                               outBmp = ImageTools.Resize(big, If(rot Mod 2 = 1, oh, w), If(rot Mod 2 = 1, w, oh))
                                                                           End Using
                                                                       End Using
                                                                   End If
                                                                   If rot > 0 Then
                                                                       Dim r2 = ImageTools.Rotate(outBmp, rot) : outBmp.Dispose() : outBmp = r2
                                                                   End If
                                                                   Dim dst = Path.Combine(proj.ImgDir, SafeName(r.Name) & If(png, ".png", ".jpg"))
                                                                   ImageTools.Save(outBmp, dst, 90)
                                                                   outBmp.Dispose()
                                                                   done.Add(dst)
                                                                   Log("  saved " & proj.GameRel(dst))
                                                               Next
                                                           End Sub)
        src.Dispose()
        RefreshOutputs()
    End Sub

    Private Sub RefreshOutputs()
        If proj Is Nothing Then Return
        outList.Items.Clear()
        If Not Directory.Exists(proj.ImgDir) Then Return
        For Each f In Directory.GetFiles(proj.ImgDir).Where(Function(x) {".png", ".jpg", ".jpeg", ".webp"}.Contains(Path.GetExtension(x).ToLowerInvariant())).OrderBy(Function(x) x, StringComparer.OrdinalIgnoreCase)
            outList.Items.Add(Path.GetFileName(f))
        Next
    End Sub

    Private Sub ShowOutput()
        If outList.SelectedItem Is Nothing Then Return
        Try
            Dim old = outPic.Image
            outPic.Image = ImageTools.Load(Path.Combine(proj.ImgDir, CStr(outList.SelectedItem)))
            If old IsNot Nothing Then old.Dispose()
        Catch
        End Try
    End Sub

    Private Sub DeleteOutput()
        If outList.SelectedItems.Count = 0 Then Return
        If MessageBox.Show(Me, "Delete " & outList.SelectedItems.Count & " picture(s) from game\img?", "Delete", MessageBoxButtons.YesNo) <> DialogResult.Yes Then Return
        If outPic.Image IsNot Nothing Then outPic.Image.Dispose() : outPic.Image = Nothing
        For Each it In outList.SelectedItems.Cast(Of Object).ToList()
            Try : File.Delete(Path.Combine(proj.ImgDir, CStr(it))) : Catch ex As Exception : Log(ex.Message) : End Try
        Next
        RefreshOutputs()
    End Sub

    Private Sub UseOutput(what As String)
        If outList.SelectedItem Is Nothing Then MessageBox.Show(Me, "Select a picture in the list first.") : Return
        Dim rel = "img/" & CStr(outList.SelectedItem)
        Select Case what
            Case "cover" : pCover.Text = rel
            Case "cardBack" : pBack.Text = rel
            Case "icon" : pIcon.Text = rel : proj.Icon = rel
        End Select
        SaveAll(False)
        Log("Set " & what & " = " & rel)
    End Sub

    ''' <summary>Adds a card entry to the rules for every selected picture that no card uses yet.</summary>
    Private Sub ImagesToCards()
        If Not S.Advanced Then
            ' easy view: the Game Maker owns the card list
            GoTo1(tabMaker)
            CardsFromPictures()
            Return
        End If
        Dim sel = If(outList.SelectedItems.Count > 0, outList.SelectedItems.Cast(Of Object).Select(Function(x) CStr(x)).ToList(), outList.Items.Cast(Of Object).Select(Function(x) CStr(x)).ToList())
        Dim added = 0
        UpdateGame(Sub(g)
                       Dim cards = Json.Arr(Json.GetV(g, "cards"))
                       If cards Is Nothing Then cards = New List(Of Object) : g("cards") = cards
                       Dim used = New HashSet(Of String)(cards.Select(Function(c) Json.Str(Json.Obj(c), "image")))
                       Dim ids = New HashSet(Of String)(cards.Select(Function(c) Json.Str(Json.Obj(c), "id")))
                       Dim th = Json.Obj(Json.GetV(g, "theme"))
                       Dim special = {Json.Str(th, "cover"), Json.Str(th, "cardBack"), proj.Icon}
                       For Each f In sel
                           Dim rel = "img/" & f
                           If used.Contains(rel) OrElse special.Contains(rel) Then Continue For
                           Dim id = SafeName(Path.GetFileNameWithoutExtension(f)).Replace("-", "_")
                           If Char.IsDigit(id(0)) Then id = "c" & id
                           Dim baseId = id, n = 2
                           While ids.Contains(id) : id = baseId & "_" & n : n += 1 : End While
                           ids.Add(id)
                           Dim nice = Globalization.CultureInfo.CurrentCulture.TextInfo.ToTitleCase(Regex.Replace(Path.GetFileNameWithoutExtension(f), "[_\-]+", " "))
                           cards.Add(Json.NewObj("id", id, "name", Json.NewObj("en", nice, "el", nice), "count", 1.0, "image", rel, "props", New Dictionary(Of String, Object)))
                           added += 1
                       Next
                   End Sub)
        Log(added & " card(s) added to the rules. Set their count, props and effects in the Rules tab.")
        If added > 0 Then GoTo1(tabRules)
    End Sub
End Class
