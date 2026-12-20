Option Strict On
Option Infer On
Imports System.Drawing
Imports System.IO
Imports System.Windows.Forms

''' <summary>The Game Maker: describe the game with forms and a card table; the rules (game.json) are written for you.</summary>
Partial Public Class MainForm
    Private gmStyle As New Dictionary(Of String, RadioButton)
    Private gmMin, gmMax, gmHand, gmDraw, gmAside, gmPoints, gmTokens, gmDiceN, gmDiceSides, gmDiceBust, gmDiceGoal As NumericUpDown
    Private gmMatch, gmWinner As ComboBox
    Private gmEndDeck, gmEndOne, gmEndEmpty, gmEndPts, gmRounds As CheckBox
    Private gmGrid As DataGridView
    Private gmCardsBox, gmDiceBox, gmMatchRow As Control
    Private gmHelp, gmProblems As Label
    Private gmLoading As Boolean
    Private gmThumbs As New Dictionary(Of String, Image)(StringComparer.OrdinalIgnoreCase)

    Private Const ColPic = 0, ColImg = 1, ColName = 2, ColNameEl = 3, ColCount = 4, ColValue = 5, ColColour = 6, ColEffect = 7, ColN = 8, ColText = 9, ColTextEl = 10

    Private Function BuildMakerTab() As TabPage
        Dim tp As New TabPage("4 · Make your game") With {.Padding = New Padding(6)}

        ' ---- examples ----
        Dim ex = Row(Lbl("Start from an example:", True),
                     MkBtn("Like Love Letter", Sub() LoadExample("loveletter")), MkBtn("Like UNO", Sub() LoadExample("uno")),
                     MkBtn("Collect points", Sub() LoadExample("points")), MkBtn("Dice game", Sub() LoadExample("dice")), MkBtn("Empty", Sub() LoadExample("empty")))

        ' ---- left: settings ----
        Dim left As New FlowLayoutPanel() With {.Dock = DockStyle.Left, .Width = 400, .FlowDirection = FlowDirection.TopDown, .WrapContents = False, .AutoScroll = True}
        Dim grp = Function(title As String) New GroupBox() With {.Text = title, .Width = 372, .Padding = New Padding(8)}
        Dim stack = Function() New FlowLayoutPanel() With {.Location = New Point(8, 22), .FlowDirection = FlowDirection.TopDown, .WrapContents = False, .AutoSize = True, .AutoSizeMode = AutoSizeMode.GrowAndShrink}

        Dim g1 = grp("1. What kind of game?")
        Dim s1 = stack()
        For Each st In {Tuple.Create("drawplay", "Draw a card, then play a card", "Like Love Letter: few cards in hand, every card does something."),
                        Tuple.Create("shed", "Match the top card or draw", "Like UNO / Crazy Eights: get rid of your cards."),
                        Tuple.Create("refill", "Play a card, then refill your hand", "Play one card per turn for points or attacks."),
                        Tuple.Create("dice", "Dice: push your luck", "No cards: roll, keep the points or risk them.")}
            Dim rb As New RadioButton() With {.Text = st.Item2, .AutoSize = True, .Font = New Font(Font, FontStyle.Bold), .Margin = New Padding(3, 6, 3, 0)}
            Dim id = st.Item1
            AddHandler rb.CheckedChanged, Sub() If rb.Checked Then UpdateMakerVisibility()
            gmStyle(id) = rb
            s1.Controls.Add(rb)
            s1.Controls.Add(New Label() With {.Text = st.Item3, .AutoSize = True, .ForeColor = Color.DimGray, .Margin = New Padding(22, 0, 3, 2), .MaximumSize = New Size(340, 0)})
        Next
        FitGroup(g1, s1) : left.Controls.Add(g1)

        Dim g2 = grp("2. Players and cards")
        Dim s2 = stack()
        gmMin = NumBox(1, 16, 2) : gmMax = NumBox(1, 16, 4)
        gmHand = NumBox(0, 30, 1) : gmDraw = NumBox(0, 5, 1) : gmAside = NumBox(0, 10, 0)
        gmMatch = New ComboBox() With {.DropDownStyle = ComboBoxStyle.DropDownList, .Width = 170}
        gmMatch.Items.AddRange(New Object() {"colour or value", "colour only", "value only"})
        s2.Controls.Add(Row(Lbl("Players from"), gmMin, Lbl("to"), gmMax))
        s2.Controls.Add(Row(Lbl("Cards in hand at the start"), gmHand))
        s2.Controls.Add(Row(Lbl("Cards drawn at the start of a turn"), gmDraw))
        s2.Controls.Add(Row(Lbl("Cards set aside face down"), gmAside))
        gmMatchRow = Row(Lbl("A card matches by"), gmMatch)
        s2.Controls.Add(gmMatchRow)
        FitGroup(g2, s2) : left.Controls.Add(g2)

        Dim g3 = grp("3. How does it end?")
        Dim s3 = stack()
        gmEndDeck = New CheckBox() With {.Text = "when the deck runs out", .AutoSize = True}
        gmEndOne = New CheckBox() With {.Text = "when only one player is left (the others are out)", .AutoSize = True}
        gmEndEmpty = New CheckBox() With {.Text = "when a player has no cards in hand", .AutoSize = True}
        gmEndPts = New CheckBox() With {.Text = "when a player reaches", .AutoSize = True}
        gmPoints = NumBox(1, 1000, 10)
        gmWinner = New ComboBox() With {.DropDownStyle = ComboBoxStyle.DropDownList, .Width = 240}
        For Each w In GameDesign.Winners : gmWinner.Items.Add(w(1)) : Next
        gmRounds = New CheckBox() With {.Text = "Play several rounds; the round winner gets a point. Rounds to win:", .AutoSize = True, .MaximumSize = New Size(340, 0)}
        gmTokens = NumBox(1, 20, 3)
        s3.Controls.Add(gmEndDeck) : s3.Controls.Add(gmEndOne) : s3.Controls.Add(gmEndEmpty)
        s3.Controls.Add(Row(gmEndPts, gmPoints, Lbl("points")))
        s3.Controls.Add(Row(Lbl("Who wins?"), gmWinner))
        s3.Controls.Add(Row(gmRounds, gmTokens))
        FitGroup(g3, s3) : left.Controls.Add(g3)

        Dim g4 = grp("Dice")
        Dim s4 = stack()
        gmDiceN = NumBox(1, 10, 1) : gmDiceSides = NumBox(2, 100, 6) : gmDiceBust = NumBox(1, 100, 1) : gmDiceGoal = NumBox(5, 10000, 50)
        s4.Controls.Add(Row(Lbl("Dice per roll"), gmDiceN, Lbl("sides"), gmDiceSides))
        s4.Controls.Add(Row(Lbl("A roll showing"), gmDiceBust, Lbl("loses the turn's points")))
        s4.Controls.Add(Row(Lbl("Points needed to win"), gmDiceGoal))
        FitGroup(g4, s4) : left.Controls.Add(g4)
        gmDiceBox = g4

        ' ---- right: cards table ----
        gmGrid = New DataGridView() With {.Dock = DockStyle.Fill, .AllowUserToAddRows = False, .RowHeadersWidth = 28, .RowTemplate = New DataGridViewRow() With {.Height = 64},
                                          .AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.None, .SelectionMode = DataGridViewSelectionMode.CellSelect, .BackgroundColor = Color.White,
                                          .EditMode = DataGridViewEditMode.EditOnEnter}
        Dim pic As New DataGridViewImageColumn() With {.HeaderText = "Picture", .Width = 52, .ImageLayout = DataGridViewImageCellLayout.Zoom, .ToolTipText = "Click to choose a picture"}
        gmGrid.Columns.Add(pic)
        gmGrid.Columns.Add(New DataGridViewTextBoxColumn() With {.HeaderText = "File", .Visible = False})
        gmGrid.Columns.Add(New DataGridViewTextBoxColumn() With {.HeaderText = "Name", .Width = 130})
        gmGrid.Columns.Add(New DataGridViewTextBoxColumn() With {.HeaderText = "Greek name", .Width = 120})
        gmGrid.Columns.Add(New DataGridViewTextBoxColumn() With {.HeaderText = "How many", .Width = 60})
        gmGrid.Columns.Add(New DataGridViewTextBoxColumn() With {.HeaderText = "Value", .Width = 50, .ToolTipText = "A number printed on the card (strength, points…)"})
        gmGrid.Columns.Add(New DataGridViewTextBoxColumn() With {.HeaderText = "Colour", .Width = 70, .ToolTipText = "For matching games: red, blue… (any word)"})
        Dim fx As New DataGridViewComboBoxColumn() With {.HeaderText = "What it does", .Width = 250, .FlatStyle = FlatStyle.Flat, .DropDownWidth = 360}
        For Each e In GameDesign.Effects : fx.Items.Add(e.Title) : Next
        gmGrid.Columns.Add(fx)
        gmGrid.Columns.Add(New DataGridViewTextBoxColumn() With {.HeaderText = "N", .Width = 36, .ToolTipText = "The number used by the effect (how many cards / points)"})
        gmGrid.Columns.Add(New DataGridViewTextBoxColumn() With {.HeaderText = "Card text (empty = automatic)", .Width = 220})
        gmGrid.Columns.Add(New DataGridViewTextBoxColumn() With {.HeaderText = "Greek text (empty = automatic)", .Width = 220})
        AddHandler gmGrid.CellClick, Sub(o, e) If e.RowIndex >= 0 AndAlso e.ColumnIndex = ColPic Then PickCardPicture(e.RowIndex)
        AddHandler gmGrid.CellEndEdit, Sub() MakerChanged()
        AddHandler gmGrid.CurrentCellDirtyStateChanged, Sub() If gmGrid.IsCurrentCellDirty AndAlso TypeOf gmGrid.CurrentCell Is DataGridViewComboBoxCell Then gmGrid.CommitEdit(DataGridViewDataErrorContexts.Commit)
        AddHandler gmGrid.CellValueChanged, Sub() MakerChanged()
        AddHandler gmGrid.SelectionChanged, Sub() ShowCardHelp()
        AddHandler gmGrid.DataError, Sub(o, e) e.ThrowException = False

        gmHelp = New Label() With {.Dock = DockStyle.Bottom, .Height = 40, .ForeColor = Color.DimGray, .Padding = New Padding(4)}
        Dim cardsTop = Row(Lbl("Cards — one line for each kind of card:", True),
                           MkBtn("+ Add card", AddressOf AddCardRow), MkBtn("Remove", AddressOf RemoveCardRow), MkBtn("Copy", AddressOf CopyCardRow),
                           MkBtn("↑", Sub() MoveCardRow(-1)), MkBtn("↓", Sub() MoveCardRow(1)),
                           MkBtn("A card for every picture", AddressOf CardsFromPictures), MkBtn("Translate to Greek (AI)", AddressOf TranslateCards))
        Dim cardsPanel As New Panel() With {.Dock = DockStyle.Fill}
        cardsPanel.Controls.Add(gmGrid) : cardsPanel.Controls.Add(gmHelp) : cardsPanel.Controls.Add(cardsTop)
        gmCardsBox = cardsPanel

        ' ---- bottom ----
        gmProblems = New Label() With {.AutoSize = True, .ForeColor = Color.Firebrick, .MaximumSize = New Size(900, 0), .Margin = New Padding(10, 10, 3, 3)}
        Dim saveB = MkBtn("✔ Save and make the rules", AddressOf MakeRules, 230)
        Dim tryB = MkBtn("▶ Try it now", Sub()
                                             If MakeRules() Then PlayInBrowser()
                                         End Sub, 150)
        saveB.Font = New Font(Font, FontStyle.Bold) : tryB.Font = New Font(Font, FontStyle.Bold) : saveB.Height = 36 : tryB.Height = 36
        Dim bottom As New FlowLayoutPanel() With {.Dock = DockStyle.Bottom, .AutoSize = True, .AutoSizeMode = AutoSizeMode.GrowAndShrink, .Padding = New Padding(4)}
        bottom.Controls.Add(saveB) : bottom.Controls.Add(tryB) : bottom.Controls.Add(gmProblems)

        For Each c As Control In {gmMin, gmMax, gmHand, gmDraw, gmAside, gmPoints, gmTokens, gmDiceN, gmDiceSides, gmDiceBust, gmDiceGoal}
            AddHandler DirectCast(c, NumericUpDown).ValueChanged, Sub() MakerChanged()
        Next
        For Each c In {gmEndDeck, gmEndOne, gmEndEmpty, gmEndPts, gmRounds}
            AddHandler c.CheckedChanged, Sub() MakerChanged()
        Next
        AddHandler gmMatch.SelectedIndexChanged, Sub() MakerChanged()
        AddHandler gmWinner.SelectedIndexChanged, Sub() MakerChanged()

        tp.Controls.Add(cardsPanel)
        tp.Controls.Add(left)
        tp.Controls.Add(bottom)
        tp.Controls.Add(ex)
        Return tp
    End Function

    Private ReadOnly Property DesignFile As String
        Get
            Return Path.Combine(proj.Folder, "design.json")
        End Get
    End Property

    Friend Sub LoadMaker()
        If proj Is Nothing Then Return
        Dim d As GameDesign
        Try
            d = If(File.Exists(DesignFile), GameDesign.Load(DesignFile), GameDesign.Example("loveletter"))
            If Not File.Exists(DesignFile) Then d.Cards.Clear()
        Catch ex As Exception
            Log("design.json could not be read: " & ex.Message) : d = New GameDesign()
        End Try
        ShowDesign(d)
    End Sub

    Private Sub LoadExample(kind As String)
        If gmGrid.Rows.Count > 0 AndAlso MessageBox.Show(Me, "Replace what is in the Game Maker now with this example?", "Example", MessageBoxButtons.YesNo) <> DialogResult.Yes Then Return
        Dim d = GameDesign.Example(kind)
        If kind = "empty" Then d.Cards.Clear()
        ShowDesign(d)
        Log("Example loaded. Change the names, numbers and effects, choose pictures, then press 'Save and make the rules'.")
    End Sub

    Private Sub ShowDesign(d As GameDesign)
        gmLoading = True
        Try
            If gmStyle.ContainsKey(d.Style) Then gmStyle(d.Style).Checked = True Else gmStyle("drawplay").Checked = True
            SetNum(gmMin, d.MinPlayers) : SetNum(gmMax, d.MaxPlayers) : SetNum(gmHand, d.HandSize) : SetNum(gmDraw, d.DrawPerTurn) : SetNum(gmAside, d.SetAside)
            gmMatch.SelectedIndex = If(d.MatchBy = "colour", 1, If(d.MatchBy = "value", 2, 0))
            gmEndDeck.Checked = d.EndDeckEmpty : gmEndOne.Checked = d.EndOneLeft : gmEndEmpty.Checked = d.EndEmptyHand
            gmEndPts.Checked = d.EndPoints > 0 : SetNum(gmPoints, If(d.EndPoints > 0, d.EndPoints, 10))
            Dim wi = Array.FindIndex(GameDesign.Winners, Function(w) w(0) = d.Winner)
            gmWinner.SelectedIndex = Math.Max(0, wi)
            gmRounds.Checked = d.Rounds : SetNum(gmTokens, d.TokensToWin)
            SetNum(gmDiceN, d.DiceCount) : SetNum(gmDiceSides, d.DiceSides) : SetNum(gmDiceBust, d.DiceBust) : SetNum(gmDiceGoal, d.DiceGoal)
            gmGrid.Rows.Clear()
            For Each c In d.Cards : AddRow(c) : Next
        Finally
            gmLoading = False
        End Try
        UpdateMakerVisibility()
        MakerChanged()
    End Sub

    Private Shared Sub SetNum(n As NumericUpDown, v As Integer)
        n.Value = Math.Max(n.Minimum, Math.Min(n.Maximum, v))
    End Sub

    Private Sub AddRow(c As DesignCard)
        Dim i = gmGrid.Rows.Add()
        Dim r = gmGrid.Rows(i)
        r.Cells(ColImg).Value = c.Image
        r.Cells(ColPic).Value = Thumb(c.Image)
        r.Cells(ColName).Value = c.NameEn : r.Cells(ColNameEl).Value = c.NameEl
        r.Cells(ColCount).Value = c.Count.ToString() : r.Cells(ColValue).Value = c.Value.ToString() : r.Cells(ColColour).Value = c.Colour
        r.Cells(ColEffect).Value = GameDesign.Effect(c.Effect).Title
        r.Cells(ColN).Value = c.N.ToString() : r.Cells(ColText).Value = c.TextEn : r.Cells(ColTextEl).Value = c.TextEl
    End Sub

    Private Function Thumb(rel As String) As Image
        Dim blank As New Bitmap(1, 1)
        If proj Is Nothing OrElse String.IsNullOrEmpty(rel) Then Return blank
        Dim f = Path.Combine(proj.GameDir, rel.Replace("/"c, Path.DirectorySeparatorChar))
        If Not File.Exists(f) Then Return blank
        Dim key = f & "|" & File.GetLastWriteTimeUtc(f).Ticks
        Dim im As Image = Nothing
        If gmThumbs.TryGetValue(key, im) Then Return im
        Try
            Using b = ImageTools.Load(f)
                im = ImageTools.Fit(b, 96, 128, True)
            End Using
            gmThumbs(key) = im
            Return im
        Catch
            Return blank
        End Try
    End Function

    Private Shared Function IntOf(v As Object, def As Integer) As Integer
        Dim n As Integer
        If v IsNot Nothing AndAlso Integer.TryParse(v.ToString().Trim(), n) Then Return n
        Return def
    End Function
    Private Shared Function StrOf(v As Object) As String
        Return If(v Is Nothing, "", v.ToString().Trim())
    End Function

    Friend Function ReadDesign() As GameDesign
        Dim d As New GameDesign()
        d.Style = gmStyle.First(Function(kv) kv.Value.Checked).Key
        d.MinPlayers = CInt(gmMin.Value) : d.MaxPlayers = CInt(gmMax.Value)
        d.HandSize = CInt(gmHand.Value) : d.DrawPerTurn = CInt(gmDraw.Value) : d.SetAside = CInt(gmAside.Value)
        d.MatchBy = If(gmMatch.SelectedIndex = 1, "colour", If(gmMatch.SelectedIndex = 2, "value", "either"))
        d.EndDeckEmpty = gmEndDeck.Checked : d.EndOneLeft = gmEndOne.Checked : d.EndEmptyHand = gmEndEmpty.Checked
        d.EndPoints = If(gmEndPts.Checked, CInt(gmPoints.Value), 0)
        d.Winner = GameDesign.Winners(Math.Max(0, gmWinner.SelectedIndex))(0)
        d.Rounds = gmRounds.Checked : d.TokensToWin = CInt(gmTokens.Value)
        d.DiceCount = CInt(gmDiceN.Value) : d.DiceSides = CInt(gmDiceSides.Value) : d.DiceBust = CInt(gmDiceBust.Value) : d.DiceGoal = CInt(gmDiceGoal.Value)
        For Each r As DataGridViewRow In gmGrid.Rows
            Dim title = StrOf(r.Cells(ColEffect).Value)
            Dim eff = GameDesign.Effects.FirstOrDefault(Function(x) x.Title = title)
            d.Cards.Add(New DesignCard With {.Image = StrOf(r.Cells(ColImg).Value), .NameEn = StrOf(r.Cells(ColName).Value), .NameEl = StrOf(r.Cells(ColNameEl).Value),
                .Count = IntOf(r.Cells(ColCount).Value, 1), .Value = IntOf(r.Cells(ColValue).Value, 0), .Colour = StrOf(r.Cells(ColColour).Value),
                .Effect = If(eff Is Nothing, "none", eff.Id), .N = IntOf(r.Cells(ColN).Value, 1), .TextEn = StrOf(r.Cells(ColText).Value), .TextEl = StrOf(r.Cells(ColTextEl).Value)})
        Next
        ' keep the written rules texts from the saved design
        If proj IsNot Nothing AndAlso File.Exists(DesignFile) Then
            Try
                Dim old = GameDesign.Load(DesignFile)
                d.RulesEn = old.RulesEn : d.RulesEl = old.RulesEl
                ' settings this screen does not show (written from the rulebook) stay as they were
                d.TokensByPlayers = old.TokensByPlayers : d.FaceUpTwoPlayers = old.FaceUpTwoPlayers
                d.ExtraPlayerVars = old.ExtraPlayerVars : d.RoundEndOps = old.RoundEndOps
                For Each c In d.Cards
                    Dim nm = c.NameEn
                    Dim oc = old.Cards.FirstOrDefault(Function(x) String.Equals(x.NameEn, nm, StringComparison.OrdinalIgnoreCase))
                    If oc Is Nothing Then Continue For
                    c.MustPlayWith = oc.MustPlayWith : c.CountByPlayers = oc.CountByPlayers
                    If c.Effect = "custom" AndAlso oc.Effect = "custom" Then c.CustomText = oc.CustomText : c.Ops = oc.Ops
                Next
            Catch
            End Try
        End If
        Return d
    End Function

    Private Sub UpdateMakerVisibility()
        If gmStyle.Count = 0 OrElse gmMatchRow Is Nothing Then Return
        Dim isDice = gmStyle("dice").Checked
        gmCardsBox.Visible = Not isDice
        gmDiceBox.Visible = isDice
        gmMatchRow.Visible = gmStyle("shed").Checked
        For Each c As Control In New Control() {gmHand, gmDraw, gmAside, gmEndDeck, gmEndOne, gmEndEmpty, gmWinner, gmRounds, gmTokens, gmEndPts, gmPoints}
            c.Enabled = Not isDice
        Next
        MakerChanged()
    End Sub

    Private Sub MakerChanged()
        If gmLoading OrElse gmProblems Is Nothing OrElse gmStyle.Count = 0 OrElse Not gmStyle.Values.Any(Function(r) r.Checked) Then Return
        Dim pr = ReadDesign().Problems()
        gmProblems.Text = If(pr.Count = 0, "", "⚠ " & String.Join(vbLf & "⚠ ", pr))
        ShowCardHelp()
    End Sub

    Private Sub ShowCardHelp()
        If gmGrid.CurrentRow Is Nothing Then gmHelp.Text = "Tip: click the picture cell to choose the card's picture. 'What it does' gives each card a ready-made effect." : Return
        Dim r = gmGrid.CurrentRow
        Dim title = StrOf(r.Cells(ColEffect).Value)
        Dim eff = GameDesign.Effects.FirstOrDefault(Function(x) x.Title = title)
        If eff Is Nothing Then gmHelp.Text = "" : Return
        Dim n = IntOf(r.Cells(ColN).Value, 1)
        gmHelp.Text = "On the card: " & If(StrOf(r.Cells(ColText).Value) <> "", StrOf(r.Cells(ColText).Value), If(eff.TextEn = "", "(no text)", eff.TextEn.Replace("{n}", n.ToString()))) &
                      If(eff.UsesN, "   ·   N = " & n, "") & If(eff.Styles <> "" AndAlso Not gmStyle("shed").Checked, "   ·   works only in 'Match the top card' games", "")
    End Sub

    Private Sub AddCardRow()
        AddRow(New DesignCard With {.NameEn = "New card " & (gmGrid.Rows.Count + 1), .Count = 1, .Value = gmGrid.Rows.Count + 1})
        gmGrid.CurrentCell = gmGrid.Rows(gmGrid.Rows.Count - 1).Cells(ColName)
        MakerChanged()
    End Sub

    Private Sub RemoveCardRow()
        If gmGrid.CurrentRow Is Nothing Then Return
        gmGrid.Rows.Remove(gmGrid.CurrentRow) : MakerChanged()
    End Sub

    Private Sub CopyCardRow()
        If gmGrid.CurrentRow Is Nothing Then Return
        Dim d = ReadDesign()
        Dim c = d.Cards(gmGrid.CurrentRow.Index)
        c.NameEn &= " (copy)"
        AddRow(c) : MakerChanged()
    End Sub

    Private Sub MoveCardRow(dir As Integer)
        If gmGrid.CurrentRow Is Nothing Then Return
        Dim i = gmGrid.CurrentRow.Index, j = i + dir
        If j < 0 OrElse j >= gmGrid.Rows.Count Then Return
        Dim r = gmGrid.Rows(i)
        gmGrid.Rows.RemoveAt(i) : gmGrid.Rows.Insert(j, r)
        gmGrid.CurrentCell = gmGrid.Rows(j).Cells(ColName)
    End Sub

    Private Sub PickCardPicture(row As Integer)
        Using od As New OpenFileDialog() With {.Title = "Choose the picture for this card", .Filter = "Pictures|*.png;*.jpg;*.jpeg;*.webp;*.bmp", .InitialDirectory = proj.ImgDir}
            If od.ShowDialog(Me) <> DialogResult.OK Then Return
            Dim f = od.FileName
            Dim root = Path.GetFullPath(proj.GameDir).TrimEnd(Path.DirectorySeparatorChar) & Path.DirectorySeparatorChar
            If Not Path.GetFullPath(f).StartsWith(root, StringComparison.OrdinalIgnoreCase) Then
                ' a picture from elsewhere: copy it into game\img (resized to card size)
                Dim dst = Path.Combine(proj.ImgDir, Path.GetFileNameWithoutExtension(f) & ".jpg")
                Using b = ImageTools.Load(f), fit = ImageTools.Fit(b, 900, 1300)
                    ImageTools.Save(fit, dst, 90)
                End Using
                f = dst
            End If
            Dim rel = proj.GameRel(f)
            gmGrid.Rows(row).Cells(ColImg).Value = rel
            gmGrid.Rows(row).Cells(ColPic).Value = Thumb(rel)
            If StrOf(gmGrid.Rows(row).Cells(ColName).Value).StartsWith("New card") Then gmGrid.Rows(row).Cells(ColName).Value = NiceName(f)
        End Using
    End Sub

    Private Shared Function NiceName(file As String) As String
        Dim n = System.Text.RegularExpressions.Regex.Replace(Path.GetFileNameWithoutExtension(file), "[_\-]+", " ").Trim()
        n = System.Text.RegularExpressions.Regex.Replace(n, "\s*\d+$", "")
        If n = "" Then n = Path.GetFileNameWithoutExtension(file)
        Return Globalization.CultureInfo.CurrentCulture.TextInfo.ToTitleCase(n)
    End Function

    ''' <summary>Adds one card line for every picture in game\img that no card uses yet (cover and card back are skipped).</summary>
    Private Sub CardsFromPictures()
        If Not Directory.Exists(proj.ImgDir) Then Return
        Dim used = ReadDesign().Cards.Select(Function(c) c.Image).ToList()
        Dim skip As New List(Of String) From {pCover.Text, pBack.Text, pIcon.Text}
        Dim n = 0
        For Each f In Directory.GetFiles(proj.ImgDir).Where(Function(x) {".png", ".jpg", ".jpeg", ".webp"}.Contains(Path.GetExtension(x).ToLowerInvariant())).OrderBy(Function(x) x, StringComparer.OrdinalIgnoreCase)
            Dim rel = proj.GameRel(f)
            If used.Contains(rel) OrElse skip.Contains(rel) Then Continue For
            AddRow(New DesignCard With {.NameEn = NiceName(f), .Image = rel, .Count = 1, .Value = gmGrid.Rows.Count + 1})
            n += 1
        Next
        Log(n & " card line(s) added from the pictures in game\img." & If(n = 0, " (Cut pictures first in '3 · Cut out cards'.)", ""))
        MakerChanged()
    End Sub

    ''' <summary>Fills empty Greek names and texts with the AI.</summary>
    Private Async Sub TranslateCards()
        Dim d = ReadDesign()
        Dim todo = d.Cards.Select(Function(c, i) Tuple.Create(i, c)).Where(Function(t) t.Item2.NameEl = "" OrElse (t.Item2.TextEn <> "" AndAlso t.Item2.TextEl = "")).ToList()
        If todo.Count = 0 Then MessageBox.Show(Me, "All cards already have Greek names and texts.") : Return
        Dim eng = Await GetEngine()
        If eng Is Nothing Then Return
        Dim model = eng.Name
        Dim items = todo.Select(Function(t) CObj(Json.NewObj("name", t.Item2.NameEn, "text", t.Item2.TextEn))).ToList()
        Dim prompt = "Translate these board game card names and card texts from English to Greek. Keep them short, natural and suitable for a game. " &
                     "Return JSON {""items"": [{""name"": ..., ""text"": ...}]} with the same number of items in the same order." & vbLf & Json.Stringify(Json.NewObj("items", items), False)
        SetStatus("Translating " & todo.Count & " card(s) with " & model & "…")
        UseWaitCursor = True
        Try
            Dim ans = Await eng.AskAsync("You are a professional English to Greek translator for board games.", prompt, "{}", Nothing, Nothing, Threading.CancellationToken.None)
            Dim res = Json.Arr(Json.GetV(Json.Obj(Json.Parse(Ai.ExtractJson(ans))), "items"))
            For k = 0 To Math.Min(todo.Count, If(res Is Nothing, 0, res.Count)) - 1
                Dim o = Json.Obj(res(k))
                Dim r = gmGrid.Rows(todo(k).Item1)
                If StrOf(r.Cells(ColNameEl).Value) = "" Then r.Cells(ColNameEl).Value = Json.Str(o, "name")
                If StrOf(r.Cells(ColText).Value) <> "" AndAlso StrOf(r.Cells(ColTextEl).Value) = "" Then r.Cells(ColTextEl).Value = Json.Str(o, "text")
            Next
            SetStatus("Greek texts added — please read them over.")
        Catch ex As Exception
            MessageBox.Show(Me, "Translation failed: " & ex.Message, "Translate")
        Finally
            UseWaitCursor = False
        End Try
    End Sub

    ''' <summary>Writes design.json and the full rules (game.json). Returns False if something must be fixed first.</summary>
    Friend Function MakeRules() As Boolean
        If proj Is Nothing Then Return False
        gmGrid.EndEdit()
        Dim d = ReadDesign()
        Dim pr = d.Problems()
        If pr.Count > 0 Then
            MessageBox.Show(Me, "Please fix these first:" & vbLf & vbLf & "• " & String.Join(vbLf & "• ", pr), "Make your game", MessageBoxButtons.OK, MessageBoxIcon.Information)
            Return False
        End If
        Dim old As Dictionary(Of String, Object) = Nothing
        Try
            old = Json.Obj(Json.Parse(ed.Text))
        Catch
        End Try
        If old IsNot Nothing AndAlso Json.GetV(old, "designedWith") Is Nothing AndAlso Json.Arr(Json.GetV(old, "cards")) IsNot Nothing AndAlso Json.Arr(Json.GetV(old, "cards")).Count > 0 Then
            If MessageBox.Show(Me, "The rules were written by hand or by the AI. Replace them with the Game Maker's rules?" & vbLf & "(The old version is kept in the history folder.)",
                               "Make your game", MessageBoxButtons.YesNo, MessageBoxIcon.Question) <> DialogResult.Yes Then Return False
        End If
        d.Save(DesignFile)
        Dim title = Json.Obj(Json.GetV(old, "title"))
        If title Is Nothing Then title = Json.NewObj("en", proj.Name, "el", proj.Name)
        Dim g = d.Compile(GameProject.Slug(proj.Name), title, Json.Obj(Json.GetV(old, "theme")))
        If old IsNot Nothing Then
            For Each keep In {"rulebook", "languages", "strings", "script"}
                If old.ContainsKey(keep) Then g(keep) = old(keep)
            Next
        End If
        ApplyTheme(g)
        SetEditor(Json.Stringify(g), True)
        Dim errs = ValidateRules().Where(Function(i) i.IsError).ToList()
        If errs.Count > 0 Then
            Log("The rules have " & errs.Count & " problem(s):" & vbLf & String.Join(vbLf, errs))
            MessageBox.Show(Me, "Something went wrong while making the rules — see the log. You can still fix it in 'Rules (advanced)'.", "Make your game")
            Return False
        End If
        Log("✔ Rules made from the Game Maker (" & d.Cards.Sum(Function(c) c.Count) & " cards). Next: ▶ Try it now.")
        SetStatus("Rules saved")
        RefreshStart()
        Return True
    End Function
End Class
