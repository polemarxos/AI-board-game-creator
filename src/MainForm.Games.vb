Option Strict On
Option Infer On
Imports System.Drawing
Imports System.IO
Imports System.Windows.Forms

''' <summary>"My games" gallery on the Home screen, and the backup of each game's signing key.</summary>
Partial Public Class MainForm
    Private hGallery As FlowLayoutPanel
    Private ReadOnly thumbCache As New Dictionary(Of String, Bitmap)(StringComparer.OrdinalIgnoreCase)

    Private Function BuildGallery() As FlowLayoutPanel
        hGallery = New FlowLayoutPanel() With {.Height = 194, .Width = 1100, .AutoScroll = True, .WrapContents = False, .FlowDirection = FlowDirection.LeftToRight,
                                              .Margin = New Padding(3, 2, 3, 2), .BackColor = Color.FromArgb(250, 248, 242)}
        Return hGallery
    End Function

    ''' <summary>All games: the Games folder plus recently opened ones elsewhere.</summary>
    Private Function AllGames() As List(Of GameItem)
        Dim items As New List(Of GameItem)
        Dim seen As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase)
        Dim addF = Sub(f As String)
                       Try
                           If Not File.Exists(Path.Combine(f, "project.json")) OrElse Not seen.Add(Path.GetFullPath(f)) Then Return
                           Dim nm = Path.GetFileName(f)
                           nm = Json.Str(Json.Obj(Json.Parse(File.ReadAllText(Path.Combine(f, "project.json")))), "name", nm)
                           items.Add(New GameItem With {.Name = nm, .Folder = f})
                       Catch
                       End Try
                   End Sub
        If proj IsNot Nothing Then addF(proj.Folder)
        For Each r In S.Recent : addF(r) : Next
        Try
            For Each d In Directory.GetDirectories(AppSettings.GamesDir) : addF(d) : Next
        Catch
        End Try
        ' newest work first (the open game stays first)
        Dim openOne = items.FirstOrDefault()
        Dim rest = items.Skip(If(proj IsNot Nothing, 1, 0)).OrderByDescending(Function(g) LastTouched(g.Folder)).ToList()
        If proj IsNot Nothing AndAlso openOne IsNot Nothing Then rest.Insert(0, openOne)
        Return rest
    End Function

    Private Shared Function LastTouched(folder As String) As Date
        Try
            Dim f = Path.Combine(folder, "game", "game.json")
            Return If(File.Exists(f), File.GetLastWriteTime(f), Directory.GetLastWriteTime(folder))
        Catch
            Return Date.MinValue
        End Try
    End Function

    Private Sub RefreshGallery()
        If hGallery Is Nothing Then Return
        hGallery.SuspendLayout()
        For Each c As Control In hGallery.Controls.Cast(Of Control).ToList()
            hGallery.Controls.Remove(c) : c.Dispose()
        Next
        ' "new game" card
        Dim nw = CardPanel(False)
        Dim plus As New Label() With {.Text = "＋" & vbLf & "New game", .Dock = DockStyle.Fill, .TextAlign = ContentAlignment.MiddleCenter,
                                      .Font = New Font("Segoe UI", 13, FontStyle.Bold), .ForeColor = Color.FromArgb(160, 110, 40), .Cursor = Cursors.Hand}
        AddHandler plus.Click, Sub() NewProject()
        Dim plusMenu As New ContextMenuStrip()
        plusMenu.Items.Add("New game", Nothing, Sub() NewProject())
        plusMenu.Items.Add("Import a game (.bgsgame)…", Nothing, Sub() ImportGame())
        plus.ContextMenuStrip = plusMenu
        nw.Controls.Add(plus)
        hGallery.Controls.Add(nw)
        For Each g In AllGames()
            hGallery.Controls.Add(GameCard(g))
        Next
        hGallery.ResumeLayout()
    End Sub

    Private Shared Function CardPanel(selected As Boolean) As Panel
        Dim p As New Panel() With {.Size = New Size(168, 164), .Margin = New Padding(4), .BackColor = If(selected, Color.FromArgb(255, 241, 214), Color.White), .Padding = New Padding(6)}
        AddHandler p.Paint, Sub(o, e)
                                Using pen As New Pen(If(selected, Color.FromArgb(214, 150, 50), Color.FromArgb(225, 215, 195)), If(selected, 3, 1))
                                    e.Graphics.DrawRectangle(pen, 1, 1, p.Width - 3, p.Height - 3)
                                End Using
                            End Sub
        Return p
    End Function

    Private Function GameCard(g As GameItem) As Panel
        Dim isOpen = proj IsNot Nothing AndAlso String.Equals(Path.GetFullPath(proj.Folder), Path.GetFullPath(g.Folder), StringComparison.OrdinalIgnoreCase)
        Dim p = CardPanel(isOpen)
        Dim pic As New PictureBox() With {.Dock = DockStyle.Top, .Height = 78, .SizeMode = PictureBoxSizeMode.Zoom, .Image = GameThumb(g.Folder), .Cursor = Cursors.Hand}
        Dim name As New Label() With {.Dock = DockStyle.Top, .Height = 22, .Text = g.Name, .Font = New Font("Segoe UI", 10, FontStyle.Bold), .AutoEllipsis = True, .Cursor = Cursors.Hand}
        Dim apk = LatestApkIn(g.Folder)
        Dim info As New Label() With {.Dock = DockStyle.Top, .Height = 20, .ForeColor = Color.DimGray, .Font = New Font("Segoe UI", 8.5F),
                                      .Text = If(apk Is Nothing, "No app yet", "App made " & File.GetLastWriteTime(apk).ToString("d MMM, HH:mm"))}
        Dim btn As New Button() With {.Dock = DockStyle.Bottom, .Height = 28, .FlatStyle = FlatStyle.System, .Font = New Font("Segoe UI", 8.5F),
                                      .Text = If(apk Is Nothing, "Open", "📱 Update phone app")}
        Dim folder = g.Folder
        Dim open = Sub()
                       If hBusy IsNot Nothing Then SetStatus("Wait until the build is finished (or press Stop) to open another game.") : Return
                       If Not isOpen Then OpenProject(folder)
                   End Sub
        For Each c As Control In {CType(p, Control), pic, name, info}
            AddHandler c.Click, Sub() open()
        Next
        AddHandler btn.Click, Sub()
                                  If hBusy IsNot Nothing Then SetStatus("Wait until the build is finished (or press Stop).") : Return
                                  open()
                                  If apk IsNot Nothing Then HomeSendToPhone()
                              End Sub
        Dim menu As New ContextMenuStrip()
        menu.Items.Add("Open", Nothing, Sub() open())
        menu.Items.Add("Open the folder", Nothing, Sub() OpenPath(folder))
        menu.Items.Add("Export this game…", Nothing, Sub() ExportGame(folder))
        menu.Items.Add("Back up the signing key…", Nothing, Sub()
                                                                open()
                                                                BackupKeystore(False)
                                                            End Sub)
        menu.Items.Add(New ToolStripSeparator())
        menu.Items.Add("🗑 Delete this game…", Nothing, Sub() DeleteGame(folder, g.Name))
        p.ContextMenuStrip = menu : pic.ContextMenuStrip = menu : name.ContextMenuStrip = menu : info.ContextMenuStrip = menu
        ' Dock=Top stacks in reverse order of adding
        btn.Visible = Not (isOpen AndAlso apk Is Nothing) ' the open game without an app: step 3 makes it
        p.Controls.Add(btn) : p.Controls.Add(info) : p.Controls.Add(name) : p.Controls.Add(pic)
        Return p
    End Function

    ''' <summary>Right-click → Delete: the game's folder goes to the Recycle Bin (it can be brought back from there).</summary>
    Private Sub DeleteGame(folder As String, name As String)
        If hBusy IsNot Nothing Then SetStatus("Wait until the build is finished (or press Stop) to delete a game.") : Return
        Dim hasKey = GameArchive.KeyFiles(folder).Count > 0
        Dim hasApp = LatestApkIn(folder) IsNot Nothing
        Dim msg = "Delete """ & name & """?" & vbLf & vbLf &
                  "Its folder goes to the Recycle Bin, with the rulebook, pictures, rules" & If(hasApp, " and the phone apps", "") & "." & vbLf &
                  folder
        If hasKey Then msg &= vbLf & vbLf & "⚠ Its signing key goes too. Without it, the app already on phones can never be updated again. " &
                              "If you may want that, press No and first right-click → Back up the signing key."
        If MessageBox.Show(Me, msg, "Delete a game", MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) <> DialogResult.Yes Then Return
        Dim same = Function(a As String, b As String) String.Equals(Path.GetFullPath(a).TrimEnd("\"c, "/"c), Path.GetFullPath(b).TrimEnd("\"c, "/"c), StringComparison.OrdinalIgnoreCase)
        Dim isOpen = proj IsNot Nothing AndAlso same(proj.Folder, folder)
        If isOpen Then
            ' close it first: the playtest server and the editors must let go of its files
            StopServer()
            proj = Nothing
            Text = "Board Game Studio"
        End If
        thumbCache.Clear() ' the pictures may be open from the folder
        GC.Collect() : GC.WaitForPendingFinalizers()
        Dim gone = False
        Try
#If MONOCHECK Then
            Throw New PlatformNotSupportedException("no Recycle Bin here")
#Else
            Microsoft.VisualBasic.FileIO.FileSystem.DeleteDirectory(folder, Microsoft.VisualBasic.FileIO.UIOption.OnlyErrorDialogs,
                                                                     Microsoft.VisualBasic.FileIO.RecycleOption.SendToRecycleBin)
#End If
            gone = True
        Catch ex As OperationCanceledException
            Log("Delete cancelled.")
        Catch ex As Exception
            If MessageBox.Show(Me, "It could not go to the Recycle Bin (" & ex.Message & ")." & vbLf & vbLf & "Delete it for good instead?", "Delete a game",
                               MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) = DialogResult.Yes Then
                Try
                    Directory.Delete(folder, True) : gone = True
                Catch ex2 As Exception
                    MessageBox.Show(Me, "Could not delete it: " & ex2.Message & vbLf & "(Is a file of the game open in another program?)", "Delete a game")
                End Try
            End If
        End Try
        If gone Then
            S.Recent.RemoveAll(Function(x) same(x, folder))
            If S.LastProject <> "" AndAlso same(S.LastProject, folder) Then S.LastProject = ""
            Try : S.Save() : Catch : End Try
            FillRecent()
            Log("🗑 Deleted " & name & " (it is in the Recycle Bin if you need it back).")
        End If
        If isOpen Then ShowWelcome() Else RefreshHome()
        RefreshGallery()
    End Sub

    Private Shared Function LatestApkIn(folder As String) As String
        Dim o = Path.Combine(folder, "out")
        If Not Directory.Exists(o) Then Return Nothing
        Return Directory.GetFiles(o, "*.apk").OrderByDescending(Function(f) File.GetLastWriteTimeUtc(f)).FirstOrDefault()
    End Function

    ''' <summary>A small picture of the game: its cover, else its first card picture, else its initials.</summary>
    Private Function GameThumb(folder As String) As Bitmap
        Dim img = Path.Combine(folder, "game", "img")
        Dim src As String = Nothing
        For Each c In {"cover.jpg", "cover.png", "board.jpg"}
            If File.Exists(Path.Combine(img, c)) Then src = Path.Combine(img, c) : Exit For
        Next
        If src Is Nothing AndAlso Directory.Exists(img) Then
            src = Directory.GetFiles(img, "*.*", SearchOption.AllDirectories).Where(Function(f) {".jpg", ".jpeg", ".png", ".webp"}.Contains(Path.GetExtension(f).ToLowerInvariant())).OrderBy(Function(f) f).FirstOrDefault()
        End If
        Dim key = If(src, folder) & "|" & If(src Is Nothing, "", File.GetLastWriteTimeUtc(src).Ticks.ToString())
        Dim b As Bitmap = Nothing
        If thumbCache.TryGetValue(key, b) Then Return b
        Try
            If src IsNot Nothing Then
                Using full = ImageTools.Load(src)
                    b = ImageTools.Fit(full, 156, 78)
                End Using
            End If
        Catch
        End Try
        If b Is Nothing Then b = ImageTools.TextIcon(Path.GetFileName(folder), 78, Color.FromArgb(227, 176, 75), Color.FromArgb(32, 38, 58))
        thumbCache(key) = b
        Return b
    End Function

    ' ================= signing key backup =================
    Private ReadOnly Property BackupMarker As String
        Get
            Return Path.Combine(proj.Folder, "keystore-backup.txt")
        End Get
    End Property

    Private ReadOnly Property KeystorePath As String
        Get
            Return If(Path.IsPathRooted(proj.KeystoreFile), proj.KeystoreFile, Path.Combine(proj.Folder, proj.KeystoreFile))
        End Get
    End Property

    ''' <summary>After an app is made: if the signing key has never been backed up, ask once per session.</summary>
    Friend Sub OfferKeystoreBackup()
        If proj Is Nothing OrElse Not File.Exists(KeystorePath) OrElse File.Exists(BackupMarker) Then Return
        If keyBackupAsked.Contains(proj.Folder) Then Return
        keyBackupAsked.Add(proj.Folder)
        BackupKeystore(True)
    End Sub
    Private ReadOnly keyBackupAsked As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase)

    ''' <summary>Copies release.keystore and its password note to a USB stick or a cloud folder.</summary>
    Friend Sub BackupKeystore(afterBuild As Boolean)
        If proj Is Nothing Then Return
        If Not File.Exists(KeystorePath) Then
            MessageBox.Show(Me, "This game has no signing key yet — it is made with the first app.", "Back up the signing key") : Return
        End If
        If afterBuild AndAlso MessageBox.Show(Me, "Your app is signed with a key that is kept only on this computer (" & proj.KeystoreFile & ")." & vbLf & vbLf &
                "If it is lost, you can never update this game on phones again — people would have to uninstall it and lose their progress." & vbLf & vbLf &
                "Copy the key to a USB stick or a cloud folder (OneDrive, Google Drive, Dropbox) now?", "Back up the signing key",
                MessageBoxButtons.YesNo, MessageBoxIcon.Warning) <> DialogResult.Yes Then
            Log("Tip: back up the signing key later — right-click the game on the Home screen → Back up the signing key.")
            Return
        End If
        Using fb As New FolderBrowserDialog() With {.Description = "Choose a USB stick or a cloud folder for the signing key", .ShowNewFolderButton = True}
            If fb.ShowDialog(Me) <> DialogResult.OK Then Return
            Try
                Dim dst = Path.Combine(fb.SelectedPath, "BoardGameStudio-keys", GameProject.Slug(proj.Name))
                Directory.CreateDirectory(dst)
                File.Copy(KeystorePath, Path.Combine(dst, Path.GetFileName(KeystorePath)), True)
                File.WriteAllText(Path.Combine(dst, "key-info.txt"),
                    "Board Game Studio signing key" & vbCrLf &
                    "Game: " & proj.Name & vbCrLf &
                    "Package: " & proj.PackageId & vbCrLf &
                    "Key file: " & Path.GetFileName(KeystorePath) & vbCrLf &
                    "Alias: " & proj.KeyAlias & vbCrLf &
                    "Password: " & proj.KeyPass & vbCrLf &
                    "Saved: " & Date.Now.ToString("yyyy-MM-dd HH:mm") & vbCrLf & vbCrLf &
                    "To restore: copy the key file back into the game's folder (" & proj.Folder & ")." & vbCrLf &
                    "Keep this folder private: with the key and password anyone could sign apps as this game." & vbCrLf)
                File.WriteAllText(BackupMarker, Date.Now.ToString("s") & vbTab & dst & vbCrLf)
                Log("✔ Signing key backed up to " & dst)
                MessageBox.Show(Me, "The signing key is saved in:" & vbLf & dst & vbLf & vbLf & "Keep it private (it includes the password).", "Back up the signing key",
                                MessageBoxButtons.OK, MessageBoxIcon.Information)
            Catch ex As Exception
                ErrorLog.Problem("key backup", ex)
                MessageBox.Show(Me, "Could not copy the key: " & ex.Message, "Back up the signing key", MessageBoxButtons.OK, MessageBoxIcon.Warning)
            End Try
        End Using
    End Sub
End Class
