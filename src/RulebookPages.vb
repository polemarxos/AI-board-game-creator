Option Strict On
Option Infer On
Imports System.Drawing
Imports System.IO
Imports System.Text.RegularExpressions
Imports System.Windows.Forms

''' <summary>The rulebook pages of a game (PDF pages and photos of pages) with their text, to open the page a rule
''' comes from: "📖 Page" next to a rulebook difference or an unclear-rule question.</summary>
Public NotInheritable Class RulebookPages
    Public Class Page
        Public Image As String
        Public Text As String
        Public Label As String
        Public Words As HashSet(Of String)
    End Class

    Public ReadOnly Pages As New List(Of Page)

    Public Sub New(p As GameProject)
        ' PDF pages: the text of page N is the N-th part of <book>.raw.txt (pages are separated by form feeds)
        For Each pdf In p.Sources().Where(Function(f) Path.GetExtension(f).ToLowerInvariant() = ".pdf")
            Dim bn = Regex.Replace(Path.GetFileNameWithoutExtension(pdf), "[^\w\-]+", "_")
            Dim dir = Path.Combine(p.ExtractedDir, bn & "-pages")
            If Not Directory.Exists(dir) Then Continue For
            Dim raw = Path.Combine(p.ExtractedDir, bn & ".raw.txt")
            Dim texts = If(File.Exists(raw), File.ReadAllText(raw).Split(ChrW(12)), New String() {})
            For Each img In Directory.GetFiles(dir, "page-*.png").OrderBy(Function(x) x)
                Dim n = CInt(Regex.Match(Path.GetFileNameWithoutExtension(img), "\d+").Value)
                Add(img, If(n - 1 < texts.Length, texts(n - 1), ""), Path.GetFileName(pdf) & " — page " & n)
            Next
        Next
        ' pages the AI read from pictures (photos and scanned pages): their text is in autobuild\photo-pages.json
        Dim cacheFile = Path.Combine(p.Folder, "autobuild", "photo-pages.json")
        If File.Exists(cacheFile) Then
            Try
                Dim cache = Json.Obj(Json.Parse(File.ReadAllText(cacheFile)))
                Dim pics = p.Sources().ToList()
                For Each pd In Directory.GetDirectories(p.ExtractedDir, "*-pages") : pics.AddRange(Directory.GetFiles(pd, "page-*.png")) : Next
                For Each f In pics
                    If Not File.Exists(f) Then Continue For
                    Dim e = Json.Obj(Json.GetV(cache, Path.GetFileName(f) & "|" & New FileInfo(f).Length))
                    If e Is Nothing OrElse Json.GetV(e, "rules") Is Nothing OrElse Not CBool(Json.GetV(e, "rules")) Then Continue For
                    Dim existing = Pages.FirstOrDefault(Function(x) String.Equals(x.Image, f, StringComparison.OrdinalIgnoreCase))
                    If existing IsNot Nothing Then
                        existing.Text &= " " & Json.Str(e, "text") : existing.Words = WordsOf(existing.Text) ' a scanned PDF page: add what the AI read
                    Else
                        Add(f, Json.Str(e, "text"), Path.GetFileName(f))
                    End If
                Next
            Catch
            End Try
        End If
    End Sub

    Private Sub Add(img As String, text As String, label As String)
        Pages.Add(New Page With {.Image = img, .Text = If(text, ""), .Label = label, .Words = WordsOf(If(text, ""))})
    End Sub

    Private Shared Function WordsOf(t As String) As HashSet(Of String)
        Dim h As New HashSet(Of String)
        For Each m As Match In Regex.Matches(t.ToLowerInvariant(), "[\p{L}\p{N}]{4,}") : h.Add(m.Value) : Next
        Return h
    End Function

    ''' <summary>The page whose words match the quote best (Nothing when nothing matches well enough).</summary>
    Public Function Find(quote As String) As Page
        Dim q = WordsOf(If(quote, ""))
        If q.Count = 0 OrElse Pages.Count = 0 Then Return Nothing
        Dim best As Page = Nothing, bestScore = 0.0
        For Each pg In Pages
            If pg.Words.Count = 0 Then Continue For
            Dim hits = q.Where(Function(w) pg.Words.Contains(w)).Count()
            Dim score = hits / q.Count
            If score > bestScore Then bestScore = score : best = pg
        Next
        If best Is Nothing OrElse bestScore < 0.34 OrElse q.Where(Function(w) best.Words.Contains(w)).Count() < 2 Then Return Nothing
        Return best
    End Function

    ''' <summary>What the rulebook says, from a difference line ("…: the rulebook says X; the game: Y").</summary>
    Public Shared Function BookPart(differenceLine As String) As String
        Dim m = Regex.Match(differenceLine, "the rulebook says (.*?)(; the game|$)", RegexOptions.IgnoreCase Or RegexOptions.Singleline)
        Return If(m.Success, m.Groups(1).Value, differenceLine)
    End Function

    ''' <summary>Opens a window with the page (zoom with the mouse wheel or the buttons, ◀ ▶ for the other pages).</summary>
    Public Sub Show(owner As IWin32Window, start As Page, Optional hint As String = "")
        If start Is Nothing Then Return
        Dim idx = Pages.IndexOf(start)
        Dim f As New Form() With {.Text = "Rulebook", .Size = New Size(980, 900), .StartPosition = FormStartPosition.CenterParent}
        Dim host As New Panel() With {.Dock = DockStyle.Fill, .AutoScroll = True, .BackColor = Color.FromArgb(60, 60, 60)}
        Dim pic As New PictureBox() With {.SizeMode = PictureBoxSizeMode.Zoom, .Location = New Point(0, 0)}
        host.Controls.Add(pic)
        Dim info As New Label() With {.Dock = DockStyle.Top, .Height = 46, .Padding = New Padding(8, 4, 8, 0), .Font = New Font("Segoe UI", 9.5F),
                                      .Text = If(hint <> "", "Looking for: " & If(hint.Length > 220, hint.Substring(0, 220) & "…", hint), "")}
        Dim bar As New FlowLayoutPanel() With {.Dock = DockStyle.Bottom, .Height = 44, .Padding = New Padding(6)}
        Dim prevB As New Button() With {.Text = "◀", .Width = 44, .Height = 30}, nextB As New Button() With {.Text = "▶", .Width = 44, .Height = 30}
        Dim zin As New Button() With {.Text = "+", .Width = 40, .Height = 30}, zout As New Button() With {.Text = "−", .Width = 40, .Height = 30}
        Dim lbl As New Label() With {.AutoSize = True, .Margin = New Padding(10, 9, 3, 3)}
        bar.Controls.AddRange({prevB, nextB, zout, zin, lbl})
        Dim img As Image = Nothing, zoom = 1.0
        Dim layout = Sub()
                         If img Is Nothing Then Return
                         Dim w = CInt((host.ClientSize.Width - 20) * zoom)
                         pic.Size = New Size(Math.Max(50, w), Math.Max(50, CInt(w * img.Height / Math.Max(1, img.Width))))
                     End Sub
        Dim load = Sub()
                       pic.Image = Nothing
                       img?.Dispose()
                       Try
                           img = ImageTools.Load(Pages(idx).Image)
                       Catch
                           img = Nothing
                       End Try
                       pic.Image = img
                       lbl.Text = Pages(idx).Label & "   (" & (idx + 1) & " of " & Pages.Count & ")"
                       layout()
                       host.AutoScrollPosition = New Point(0, 0)
                   End Sub
        AddHandler prevB.Click, Sub()
                                    If idx > 0 Then idx -= 1 : load()
                                End Sub
        AddHandler nextB.Click, Sub()
                                    If idx < Pages.Count - 1 Then idx += 1 : load()
                                End Sub
        AddHandler zin.Click, Sub()
                                  zoom = Math.Min(4, zoom * 1.25) : layout()
                              End Sub
        AddHandler zout.Click, Sub()
                                   zoom = Math.Max(0.5, zoom / 1.25) : layout()
                               End Sub
        AddHandler host.Resize, Sub() layout()
        AddHandler pic.MouseWheel, Sub(o, e)
                                       If (Control.ModifierKeys And Keys.Control) = Keys.Control Then zoom = Math.Max(0.5, Math.Min(4, zoom * If(e.Delta > 0, 1.15, 1 / 1.15))) : layout()
                                   End Sub
        AddHandler f.FormClosed, Sub()
                                     pic.Image = Nothing
                                     img?.Dispose()
                                 End Sub
        f.Controls.Add(host) : f.Controls.Add(bar) : f.Controls.Add(info)
        load()
        f.Show(owner)
    End Sub
End Class
