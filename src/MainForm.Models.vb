Option Strict On
Option Infer On
Imports System.Drawing
Imports System.IO
Imports System.Windows.Forms

''' <summary>Settings → AI → "Manage models…": the downloaded AI models with their size; tick and delete the unused ones.</summary>
Partial Public Class MainForm
    Private Sub ManageModels()
        Dim inUse = Ai.CurrentLocalModel(S)
        Dim picked = If(SelectedModel(), inUse)
        Dim rows As New List(Of Tuple(Of String, String, Long, Boolean)) ' title, folder, bytes, in use
        Dim known As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase)
        For Each m In ModelCatalog.Models
            known.Add(m.Folder)
            If Directory.Exists(m.Folder) Then rows.Add(Tuple.Create(m.Title, m.Folder, FolderBytes(m.Folder), m.Id = inUse.Id OrElse m.Id = picked.Id))
        Next
        If Directory.Exists(AppSettings.ModelsDir) Then
            For Each d In Directory.GetDirectories(AppSettings.ModelsDir)
                If Not known.Contains(d) Then rows.Add(Tuple.Create(Path.GetFileName(d) & " (other)", d, FolderBytes(d), False))
            Next
        End If
        Using dlg As New Form() With {.Text = "AI models on this PC", .Size = New Size(760, 460), .StartPosition = FormStartPosition.CenterParent, .MinimizeBox = False}
            Dim lv As New ListView() With {.Dock = DockStyle.Fill, .View = View.Details, .CheckBoxes = True, .FullRowSelect = True}
            lv.Columns.Add("Model", 380) : lv.Columns.Add("Size", 100, HorizontalAlignment.Right) : lv.Columns.Add("", 200)
            For Each r In rows
                Dim it As New ListViewItem({r.Item1, (r.Item3 / 1073741824.0).ToString("0.0") & " GB", If(r.Item4, "in use — kept", "")}) With {.Tag = r.Item2}
                If r.Item4 Then it.ForeColor = Color.SeaGreen
                lv.Items.Add(it)
            Next
            AddHandler lv.ItemCheck, Sub(o, e)
                                         If CStr(lv.Items(e.Index).SubItems(2).Text) <> "" Then e.NewValue = CheckState.Unchecked ' the model in use stays
                                     End Sub
            Dim total = rows.Sum(Function(r) r.Item3)
            Dim free = 0L
            Try
                free = New DriveInfo(Path.GetPathRoot(Path.GetFullPath(AppSettings.ModelsDir))).AvailableFreeSpace
            Catch
            End Try
            Dim info As New Label() With {.Dock = DockStyle.Top, .Height = 40, .Padding = New Padding(8),
                                          .Text = "Models use " & (total / 1073741824.0).ToString("0.0") & " GB" & If(free > 0, " · free on this drive: " & (free / 1073741824.0).ToString("0.0") & " GB", "") &
                                                  ". Tick the models you don't use and press Delete (they can be downloaded again)."}
            Dim bottom As New FlowLayoutPanel() With {.Dock = DockStyle.Bottom, .Height = 46, .FlowDirection = FlowDirection.RightToLeft, .Padding = New Padding(6)}
            Dim close As New Button() With {.Text = "Close", .Size = New Size(100, 32), .DialogResult = DialogResult.Cancel}
            Dim del As New Button() With {.Text = "Delete ticked", .Size = New Size(130, 32)}
            AddHandler del.Click, Sub()
                                      Dim ticked = lv.CheckedItems.Cast(Of ListViewItem)().ToList()
                                      If ticked.Count = 0 Then Return
                                      If MessageBox.Show(dlg, "Delete " & ticked.Count & " model(s)?", "AI models", MessageBoxButtons.YesNo) <> DialogResult.Yes Then Return
                                      Ai.Unload()
                                      For Each it In ticked
                                          Try
                                              Directory.Delete(CStr(it.Tag), True)
                                              lv.Items.Remove(it)
                                              Log("Deleted the AI model " & it.Text)
                                          Catch ex As Exception
                                              MessageBox.Show(dlg, "Could not delete " & it.Text & ": " & ex.Message, "AI models")
                                          End Try
                                      Next
                                  End Sub
            bottom.Controls.Add(close) : bottom.Controls.Add(del)
            dlg.CancelButton = close
            dlg.Controls.Add(lv) : dlg.Controls.Add(bottom) : dlg.Controls.Add(info)
            dlg.ShowDialog(Me)
        End Using
        RefreshSettingsTab()
    End Sub

    Private Shared Function FolderBytes(d As String) As Long
        Try
            Return Directory.GetFiles(d, "*", SearchOption.AllDirectories).Sum(Function(f) New FileInfo(f).Length)
        Catch
            Return 0
        End Try
    End Function
End Class
