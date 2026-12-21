Option Strict On
Option Infer On
Imports System.Drawing
Imports System.IO
Imports System.Windows.Forms

''' <summary>"Check the cards": every card's picture next to its text and what the game makes it do.
''' Game Maker games can be corrected here (copies, number, effect, "must play"); for other games a card can be
''' described to the AI ("Ask the AI…").</summary>
Public Class CardReview
    Inherits Form

    Private ReadOnly proj As GameProject
    Private ReadOnly design As GameDesign
    Private ReadOnly grid As New DataGridView()
    Private ReadOnly thumbs As New List(Of Image)
    ''' <summary>Text for "Tell the AI what's wrong" when the user pressed "Ask the AI…" on a card.</summary>
    Public AskText As String
    ''' <summary>The corrected design when the user saved (Nothing = nothing saved).</summary>
    Public Saved As GameDesign

    Private Const ColPic = 0, ColName = 1, ColCopies = 2, ColValue = 3, ColText = 4, ColEffect = 5, ColN = 6, ColMust = 7, ColAsk = 8

    Public Sub New(p As GameProject)
        proj = p
        Text = "Check the cards — " & p.Name
        Size = New Size(1280, 760)
        StartPosition = FormStartPosition.CenterParent
        Font = New Font("Segoe UI", 9.5F)
        Dim dj = Path.Combine(p.Folder, "design.json")
        If File.Exists(dj) Then
            Try
                design = GameDesign.Load(dj)
            Catch
                design = Nothing
            End Try
        End If

        Dim head As New Label() With {.Dock = DockStyle.Top, .Height = 48, .Padding = New Padding(10, 6, 10, 0),
            .Text = If(design IsNot Nothing,
                       "Compare every card with the real one. You can correct copies, number, effect and ""must play with"" here, then press Save. For anything else press ""Ask the AI…"" on that card.",
                       "Compare every card with the real one. If a card does something wrong, press ""Ask the AI…"" on it and describe what it should do.")}
        grid.Dock = DockStyle.Fill
        grid.AllowUserToAddRows = False : grid.AllowUserToDeleteRows = False
        grid.RowHeadersVisible = False
        grid.AutoSizeRowsMode = DataGridViewAutoSizeRowsMode.AllCells
        grid.DefaultCellStyle.WrapMode = DataGridViewTriState.True
        grid.SelectionMode = DataGridViewSelectionMode.CellSelect
        grid.BackgroundColor = Color.White
        Dim picCol As New DataGridViewImageColumn() With {.HeaderText = "Picture", .Width = 76, .ImageLayout = DataGridViewImageCellLayout.Zoom, .ReadOnly = True}
        picCol.DefaultCellStyle.NullValue = Nothing ' no red cross for cards without a picture
        grid.Columns.Add(picCol)
        grid.Columns.Add(New DataGridViewTextBoxColumn() With {.HeaderText = "Card", .Width = 150, .ReadOnly = True})
        grid.Columns.Add(New DataGridViewTextBoxColumn() With {.HeaderText = "Copies", .Width = 110, .ReadOnly = design Is Nothing})
        grid.Columns.Add(New DataGridViewTextBoxColumn() With {.HeaderText = "Number", .Width = 64, .ReadOnly = design Is Nothing})
        grid.Columns.Add(New DataGridViewTextBoxColumn() With {.HeaderText = "Card text", .Width = 330, .MinimumWidth = 240, .AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill, .ReadOnly = design Is Nothing,
                                                           .DefaultCellStyle = New DataGridViewCellStyle() With {.WrapMode = DataGridViewTriState.True}})
        If design IsNot Nothing Then
            Dim fx As New DataGridViewComboBoxColumn() With {.HeaderText = "What the game makes it do", .Width = 300, .FlatStyle = FlatStyle.Flat}
            For Each e In GameDesign.Effects : fx.Items.Add(EffectLabel(e)) : Next
            grid.Columns.Add(fx)
        Else
            grid.Columns.Add(New DataGridViewTextBoxColumn() With {.HeaderText = "What the game makes it do", .Width = 360, .ReadOnly = True})
        End If
        grid.Columns.Add(New DataGridViewTextBoxColumn() With {.HeaderText = "n", .Width = 36, .ReadOnly = design Is Nothing, .Visible = design IsNot Nothing})
        grid.Columns.Add(New DataGridViewTextBoxColumn() With {.HeaderText = "Must be played with", .Width = 130, .ReadOnly = design Is Nothing, .Visible = design IsNot Nothing})
        grid.Columns.Add(New DataGridViewButtonColumn() With {.HeaderText = "", .Text = "Ask the AI…", .UseColumnTextForButtonValue = True, .Width = 100})
        AddHandler grid.CellContentClick, AddressOf CellClick
        AddHandler grid.DataError, Sub(o, e) e.ThrowException = False

        If design IsNot Nothing Then FillFromDesign() Else FillFromGame()
        grid.Columns(ColPic).Visible = grid.Rows.Cast(Of DataGridViewRow)().Any(Function(r) r.Cells(ColPic).Value IsNot Nothing)

        Dim bottom As New FlowLayoutPanel() With {.Dock = DockStyle.Bottom, .Height = 48, .FlowDirection = FlowDirection.RightToLeft, .Padding = New Padding(6)}
        Dim close As New Button() With {.Text = "Close", .Size = New Size(110, 34), .DialogResult = DialogResult.Cancel}
        bottom.Controls.Add(close)
        If design IsNot Nothing Then
            Dim save As New Button() With {.Text = "Save the changes", .Size = New Size(160, 34)}
            AddHandler save.Click, AddressOf SaveDesign
            bottom.Controls.Add(save)
        End If
        CancelButton = close
        Controls.Add(grid) : Controls.Add(bottom) : Controls.Add(head)
        If design IsNot Nothing Then
            ' the deck size for every number of players, kept up to date while copies are changed
            Dim deck As New Label() With {.Dock = DockStyle.Top, .Height = 24, .Padding = New Padding(10, 2, 10, 0), .ForeColor = Color.DarkBlue, .Font = New Font(Font, FontStyle.Bold)}
            Controls.Add(deck) : Controls.SetChildIndex(deck, Controls.GetChildIndex(head)) ' just under the explanation
            AddHandler Shown, Sub() deck.Text = DeckLine()
            AddHandler grid.CellEndEdit, Sub(s2, e2) If e2.ColumnIndex = ColCopies Then deck.Text = DeckLine()
        End If
    End Sub

    Private Shared Function EffectLabel(e As EffectInfo) As String
        Return e.Title
    End Function

    Private Function Thumb(rel As String) As Image
        If String.IsNullOrEmpty(rel) Then Return Nothing
        Dim f = Path.Combine(proj.GameDir, rel.Replace("/"c, Path.DirectorySeparatorChar))
        If Not File.Exists(f) Then Return Nothing
        Try
            Using src = ImageTools.Load(f)
                Dim h = 100, w = Math.Max(1, CInt(src.Width * h / Math.Max(1, src.Height)))
                Dim b As New Bitmap(w, h)
                Using g = Graphics.FromImage(b)
                    g.InterpolationMode = Drawing2D.InterpolationMode.HighQualityBicubic
                    g.DrawImage(src, 0, 0, w, h)
                End Using
                thumbs.Add(b)
                Return b
            End Using
        Catch
            Return Nothing
        End Try
    End Function

    ''' <summary>Reads a Copies cell: "5", "0 (1 from 5)" or "5 (6 from 5)" → copies with the fewest players and the changes.</summary>
    Private Shared Function ParseCopies(text As String, ByRef baseCount As Integer, ByRef byPlayers As Dictionary(Of String, Integer)) As Boolean
        Dim m = System.Text.RegularExpressions.Regex.Match(If(text, ""), "^\s*(\d+)")
        If Not m.Success Then Return False
        baseCount = Integer.Parse(m.Groups(1).Value)
        byPlayers = New Dictionary(Of String, Integer)
        For Each pm As System.Text.RegularExpressions.Match In System.Text.RegularExpressions.Regex.Matches(text, "(\d+)\s*(?:from|από)\s*(\d+)")
            byPlayers(pm.Groups(2).Value) = Integer.Parse(pm.Groups(1).Value)
        Next
        Return True
    End Function

    ''' <summary>"Deck: 2–4 players 16 cards · 5–8 players 32 cards" from the Copies column as it is now.</summary>
    Private Function DeckLine() As String
        If design Is Nothing Then Return ""
        Dim tmp As New List(Of DesignCard)
        For Each r As DataGridViewRow In grid.Rows
            Dim b = 0
            Dim map As Dictionary(Of String, Integer) = Nothing
            If Not ParseCopies(Convert.ToString(r.Cells(ColCopies).Value), b, map) Then Continue For
            tmp.Add(New DesignCard With {.Count = b, .CountByPlayers = map})
        Next
        Dim sizes = Enumerable.Range(design.MinPlayers, Math.Max(1, design.MaxPlayers - design.MinPlayers + 1)).
            Select(Function(np) Tuple.Create(np, tmp.Sum(Function(c) GameDesign.CopiesFor(c, np)))).ToList()
        Dim parts = sizes.GroupBy(Function(t) t.Item2).Select(Function(gr) If(gr.Count() > 1, gr.First().Item1 & "–" & gr.Last().Item1, gr.First().Item1.ToString()) & " players: " & gr.Key & " cards")
        Return "Deck size — " & String.Join(" · ", parts) & "   (compare with the rulebook; write copies as ""0 (3 from 5)"" for a card used only from 5 players on)"
    End Function

    Private Sub FillFromDesign()
        For Each c In design.Cards
            Dim i = grid.Rows.Add()
            Dim r = grid.Rows(i)
            r.Cells(ColPic).Value = Thumb(c.Image)
            r.Cells(ColName).Value = c.NameEn
            ' copies that change with the number of players are shown too, e.g. "0 (1 from 5)"
            r.Cells(ColCopies).Value = c.Count.ToString() & If(c.CountByPlayers.Count > 0, " (" & String.Join(", ", c.CountByPlayers.Select(Function(kv) kv.Value & " from " & kv.Key)) & ")", "")
            r.Cells(ColValue).Value = c.Value
            Dim shown = If(c.Effect = "custom" AndAlso c.CustomText <> "", c.CustomText, design.CardTextEn(c))
            r.Cells(ColText).Value = shown
            r.Cells(ColText).Tag = shown ' only a changed text is saved as the card's own text
            Dim e = GameDesign.Effect(c.Effect)
            r.Cells(ColEffect).Value = EffectLabel(e)
            If c.Effect = "custom" AndAlso (c.Ops Is Nothing OrElse c.Ops.Count = 0) Then r.Cells(ColEffect).Style.BackColor = Color.MistyRose
            r.Cells(ColN).Value = c.N
            r.Cells(ColMust).Value = String.Join(", ", c.MustPlayWith)
            r.Tag = c
        Next
    End Sub

    Private Sub FillFromGame()
        Dim g As Dictionary(Of String, Object)
        Try
            g = Json.Obj(Json.Parse(File.ReadAllText(proj.GameFile)))
        Catch
            Return
        End Try
        For Each o In If(Json.Arr(Json.GetV(g, "cards")), New List(Of Object))
            Dim c = Json.Obj(o)
            If c Is Nothing Then Continue For
            Dim i = grid.Rows.Add()
            Dim r = grid.Rows(i)
            Dim nm = Json.GetV(c, "name")
            r.Cells(ColPic).Value = Thumb(Json.Str(c, "image"))
            r.Cells(ColName).Value = If(TypeOf nm Is String, CStr(nm), Json.Str(Json.Obj(nm), "en", Json.Str(c, "id")))
            Dim cnt = Json.GetV(c, "count")
            r.Cells(ColCopies).Value = If(TypeOf cnt Is Double, CDbl(cnt).ToString(), Json.Stringify(cnt, False))
            r.Cells(ColValue).Value = Json.Num(Json.Obj(Json.GetV(c, "props")), "value", 0)
            Dim tx = Json.GetV(c, "text")
            r.Cells(ColText).Value = If(TypeOf tx Is String, CStr(tx), Json.Str(Json.Obj(tx), "en"))
            Dim events = c.Keys.Where(Function(k) k.StartsWith("on") AndAlso Json.Arr(c(k)) IsNot Nothing).ToList()
            r.Cells(ColEffect).Value = If(events.Count = 0, "nothing (no effect)", String.Join("; ", events.Select(Function(k) If(k = "onPlay", "", k & ": ") & DescribeOps(Json.Arr(c(k))))))
            If events.Count = 0 AndAlso CStr(r.Cells(ColText).Value) <> "" Then r.Cells(ColEffect).Style.BackColor = Color.MistyRose
        Next
    End Sub

    ''' <summary>A rough plain-words summary of what a list of rules ops does.</summary>
    Friend Shared Function DescribeOps(ops As List(Of Object)) As String
        Dim words As New List(Of String)
        Dim walk As Action(Of List(Of Object)) = Nothing
        walk = Sub(L)
                   If L Is Nothing Then Return
                   For Each o In L
                       Dim d = Json.Obj(o)
                       If d Is Nothing Then Continue For
                       Dim w As String = Nothing
                       Select Case Json.Str(d, "op")
                           Case "choose"
                               Dim k = Json.Str(d, "kind", "player")
                               w = If(k = "player", "choose a player", If(k = "type", "name a card", If(k = "card" OrElse k = "cards", "choose a card", "choose")))
                           Case "move" : w = "move cards " & Json.Str(d, "from") & "→" & Json.Str(d, "to")
                           Case "deal" : w = "deal cards"
                           Case "eliminate" : w = "a player is out"
                           Case "reveal" : w = "look at cards"
                           Case "add", "set"
                               Dim v = Json.Str(d, "pvar", Json.Str(d, "var"))
                               If v <> "" Then w = Json.Str(d, "op") & " " & v
                           Case "trigger" : w = "use a card's effect"
                           Case "extraTurn" : w = "extra turn"
                           Case "win" : w = "game won"
                           Case "endRound" : w = "round ends"
                           Case "roll" : w = "roll dice"
                           Case "call" : w = "do " & Json.Str(d, "proc")
                       End Select
                       If w IsNot Nothing AndAlso Not words.Contains(w) Then words.Add(w)
                       For Each k In {"then", "else", "do", "ifNone"}
                           walk(Json.Arr(Json.GetV(d, k)))
                       Next
                       Dim cs = Json.Obj(Json.GetV(d, "cases"))
                       If cs IsNot Nothing Then
                           For Each kv In cs : walk(Json.Arr(kv.Value)) : Next
                       End If
                   Next
               End Sub
        walk(ops)
        Return If(words.Count = 0, "something (see the rules)", String.Join(", ", words.Take(8)))
    End Function

    Private Sub CellClick(sender As Object, e As DataGridViewCellEventArgs)
        If e.RowIndex < 0 OrElse e.ColumnIndex <> ColAsk Then Return
        AskText = "The card """ & CStr(grid.Rows(e.RowIndex).Cells(ColName).Value) & """ should: "
        DialogResult = DialogResult.OK
        Close()
    End Sub

    Private Sub SaveDesign(sender As Object, e As EventArgs)
        grid.EndEdit()
        Dim names = design.Cards.Select(Function(x) x.NameEn).ToList()
        For Each r As DataGridViewRow In grid.Rows
            Dim c = CType(r.Tag, DesignCard)
            Dim n As Integer
            Dim cb = 0
            Dim cmap As Dictionary(Of String, Integer) = Nothing
            If ParseCopies(Convert.ToString(r.Cells(ColCopies).Value), cb, cmap) AndAlso (cb >= 1 OrElse cmap.Count > 0) Then c.Count = cb : c.CountByPlayers = cmap
            If Integer.TryParse(Convert.ToString(r.Cells(ColValue).Value), n) Then c.Value = n
            If Integer.TryParse(Convert.ToString(r.Cells(ColN).Value), n) AndAlso n >= 0 Then c.N = n
            Dim txt = Convert.ToString(r.Cells(ColText).Value)
            Dim textChanged = txt <> Convert.ToString(r.Cells(ColText).Tag)
            Dim label = Convert.ToString(r.Cells(ColEffect).Value)
            Dim eff = GameDesign.Effects.FirstOrDefault(Function(x) EffectLabel(x) = label)
            Dim newId = If(eff Is Nothing, c.Effect, eff.Id)
            If newId = "custom" AndAlso c.Effect <> "custom" Then
                MessageBox.Show(Me, """" & c.NameEn & """: for a special rule use ""Ask the AI…"" and describe what the card does.", "Check the cards") : Return
            End If
            If c.Effect = "custom" Then
                If newId = "custom" Then
                    If txt <> c.CustomText Then c.CustomText = txt : c.Ops = Nothing ' changed: the AI writes it again
                Else
                    c.Ops = Nothing : c.CustomText = ""
                    If textChanged Then c.TextEn = txt
                End If
            ElseIf textChanged Then
                c.TextEn = txt
            End If
            c.Effect = newId
            c.MustPlayWith = Convert.ToString(r.Cells(ColMust).Value).Split(","c).Select(Function(x) x.Trim()).
                Where(Function(x) x <> "" AndAlso names.Any(Function(y) String.Equals(y, x, StringComparison.OrdinalIgnoreCase))).ToList()
        Next
        Dim pr = design.Problems()
        If pr.Count > 0 Then MessageBox.Show(Me, String.Join(vbLf, pr), "Check the cards") : Return
        Saved = design
        DialogResult = DialogResult.OK
        Close()
    End Sub

    Protected Overrides Sub Dispose(disposing As Boolean)
        If disposing Then
            For Each t In thumbs : t.Dispose() : Next
        End If
        MyBase.Dispose(disposing)
    End Sub
End Class
