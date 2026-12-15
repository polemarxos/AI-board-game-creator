Option Strict On
Option Infer On
Imports System.Drawing
Imports System.IO
Imports System.Net
Imports System.Net.NetworkInformation
Imports System.Net.Sockets
Imports System.Text
Imports System.Threading
Imports System.Windows.Forms

''' <summary>Tiny web server on this PC so a phone on the same Wi-Fi can download the APK (by scanning a QR code).
''' Uses a plain TCP socket, so it needs no administrator rights (Windows may ask once to allow it through the firewall).</summary>
Public Class PhoneServer
    Private listener As TcpListener
    Private ReadOnly apk As String
    Private ReadOnly title As String
    Public Port As Integer
    Public Event Downloaded()
    Private running As Boolean

    Public Sub New(apkFile As String, gameTitle As String)
        apk = apkFile : title = gameTitle
    End Sub

    Public Sub Start()
        For p = 8799 To 8830
            Try
                listener = New TcpListener(IPAddress.Any, p)
                listener.Start()
                Port = p : Exit For
            Catch
                listener = Nothing
            End Try
        Next
        If listener Is Nothing Then Throw New Exception("No free network port for sending the app.")
        running = True
        Dim t As New Thread(AddressOf AcceptLoop) With {.IsBackground = True}
        t.Start()
    End Sub

    Public Sub [Stop]()
        running = False
        Try : listener.Stop() : Catch : End Try
    End Sub

    Private Sub AcceptLoop()
        While running
            Dim c As TcpClient
            Try
                c = listener.AcceptTcpClient()
            Catch
                Exit While
            End Try
            ThreadPool.QueueUserWorkItem(Sub(o) Serve(c))
        End While
    End Sub

    Private Sub Serve(c As TcpClient)
        Try
            Using c
                c.ReceiveTimeout = 10000 : c.SendTimeout = 600000
                Dim ns = c.GetStream()
                Dim rd As New StreamReader(ns, Encoding.ASCII, False, 4096, True)
                Dim first = rd.ReadLine()
                If first Is Nothing Then Return
                While True
                    Dim l = rd.ReadLine()
                    If l Is Nothing OrElse l = "" Then Exit While
                End While
                Dim parts = first.Split(" "c)
                Dim path1 = If(parts.Length > 1, parts(1), "/")
                Dim fileName = IO.Path.GetFileName(apk)
                If path1.EndsWith(".apk", StringComparison.OrdinalIgnoreCase) Then
                    Dim len = New FileInfo(apk).Length
                    Dim head = "HTTP/1.1 200 OK" & vbCrLf & "Content-Type: application/vnd.android.package-archive" & vbCrLf & "Content-Length: " & len & vbCrLf &
                               "Content-Disposition: attachment; filename=""" & fileName & """" & vbCrLf & "Connection: close" & vbCrLf & vbCrLf
                    Dim hb = Encoding.ASCII.GetBytes(head)
                    ns.Write(hb, 0, hb.Length)
                    Using fs = File.OpenRead(apk) : fs.CopyTo(ns) : End Using
                    RaiseEvent Downloaded()
                Else
                    Dim html = "<!DOCTYPE html><html><head><meta charset='utf-8'><meta name='viewport' content='width=device-width,initial-scale=1'><title>" & WebUtility.HtmlEncode(title) & "</title>" &
                        "<style>body{font-family:sans-serif;background:#20263a;color:#f4efe6;text-align:center;padding:24px}a{display:block;margin:28px auto;padding:20px;max-width:340px;background:#e3b04b;color:#1b1408;border-radius:14px;font-size:1.4em;font-weight:bold;text-decoration:none}p{line-height:1.5;color:#c9c2b6}</style></head><body>" &
                        "<h1>" & WebUtility.HtmlEncode(title) & "</h1><a href='/" & Uri.EscapeDataString(fileName) & "'>⬇ Download the game<br><small>Κατέβασε το παιχνίδι</small></a>" &
                        "<p>When the download finishes, open it and tap <b>Install</b>.<br>If the phone asks, allow installing apps from this browser.</p>" &
                        "<p>Όταν τελειώσει η λήψη, άνοιξέ το και πάτα <b>Εγκατάσταση</b>.<br>Αν ζητηθεί, επίτρεψε την εγκατάσταση εφαρμογών από αυτόν τον browser.</p></body></html>"
                    Dim body = Encoding.UTF8.GetBytes(html)
                    Dim head = Encoding.ASCII.GetBytes("HTTP/1.1 200 OK" & vbCrLf & "Content-Type: text/html; charset=utf-8" & vbCrLf & "Content-Length: " & body.Length & vbCrLf & "Connection: close" & vbCrLf & vbCrLf)
                    ns.Write(head, 0, head.Length) : ns.Write(body, 0, body.Length)
                End If
            End Using
        Catch
        End Try
    End Sub

    ''' <summary>This PC's address on the home network (Wi-Fi or cable).</summary>
    Public Shared Function LocalAddresses() As List(Of String)
        Dim L As New List(Of Tuple(Of Integer, String))
        For Each ni In NetworkInterface.GetAllNetworkInterfaces()
            If ni.OperationalStatus <> OperationalStatus.Up Then Continue For
            If ni.NetworkInterfaceType = NetworkInterfaceType.Loopback OrElse ni.NetworkInterfaceType = NetworkInterfaceType.Tunnel Then Continue For
            Dim props = ni.GetIPProperties()
            Dim hasGw = props.GatewayAddresses.Any(Function(g) g.Address.AddressFamily = AddressFamily.InterNetwork AndAlso Not g.Address.Equals(IPAddress.Any))
            Dim desc = (ni.Name & " " & ni.Description).ToLowerInvariant()
            Dim virt = desc.Contains("virtual") OrElse desc.Contains("vmware") OrElse desc.Contains("hyper-v") OrElse desc.Contains("vbox") OrElse desc.Contains("wsl") OrElse desc.Contains("docker")
            For Each a In props.UnicastAddresses
                If a.Address.AddressFamily <> AddressFamily.InterNetwork Then Continue For
                Dim s = a.Address.ToString()
                If s.StartsWith("169.254.") OrElse s.StartsWith("127.") Then Continue For
                Dim score = If(hasGw, 0, 10) + If(virt, 20, 0) + If(ni.NetworkInterfaceType = NetworkInterfaceType.Wireless80211, 0, 1)
                L.Add(Tuple.Create(score, s))
            Next
        Next
        Return L.OrderBy(Function(t) t.Item1).Select(Function(t) t.Item2).Distinct().ToList()
    End Function
End Class

Partial Public Class MainForm
    Private Function LatestApk() As String
        If proj Is Nothing OrElse Not Directory.Exists(proj.OutDir) Then Return Nothing
        Return Directory.GetFiles(proj.OutDir, "*.apk").OrderByDescending(Function(f) File.GetLastWriteTimeUtc(f)).FirstOrDefault()
    End Function

    ''' <summary>Shows a QR code that a phone on the same Wi-Fi scans to download and install the app.</summary>
    Friend Sub SendToPhone()
        Dim apk = LatestApk()
        If apk Is Nothing Then MessageBox.Show(Me, "Make the app first (step 7).", "Send to phone") : Return
        Dim ips = PhoneServer.LocalAddresses()
        If ips.Count = 0 Then MessageBox.Show(Me, "This computer is not connected to a network. Connect it to the same Wi-Fi as the phone.", "Send to phone") : Return
        Dim srv As New PhoneServer(apk, proj.Name)
        Try
            srv.Start()
        Catch ex As Exception
            MessageBox.Show(Me, ex.Message, "Send to phone") : Return
        End Try
        Dim url = "http://" & ips(0) & ":" & srv.Port & "/"
        Log("Phone download page: " & url & " (" & Path.GetFileName(apk) & ")")
        Using f As New Form() With {.Text = "Put the game on your phone", .StartPosition = FormStartPosition.CenterParent, .ClientSize = New Size(820, 520),
                                   .FormBorderStyle = FormBorderStyle.FixedDialog, .MaximizeBox = False, .MinimizeBox = False, .BackColor = Color.White, .Font = Font}
            Dim qr As New PictureBox() With {.Image = QrCode.Encode(url).ToBitmap(9), .SizeMode = PictureBoxSizeMode.Zoom, .Location = New Point(20, 20), .Size = New Size(400, 400)}
            Dim info As New Label() With {.Location = New Point(440, 20), .Size = New Size(360, 400), .Font = New Font("Segoe UI", 11),
                .Text = "1.  Connect the phone to the same Wi-Fi as this computer." & vbLf & vbLf &
                        "2.  Open the phone's camera and point it at the code. Tap the link that appears." & vbLf & vbLf &
                        "3.  Tap 'Download the game', then open the downloaded file and tap Install." & vbLf & vbLf &
                        "4.  The first time, the phone may ask you to allow installing apps from the browser — allow it." & vbLf & vbLf &
                        "If Windows asks about the firewall, click 'Allow'." & vbLf & vbLf &
                        "Without the camera, type this address in the phone's browser:"}
            Dim link As New TextBox() With {.Text = url, .ReadOnly = True, .Location = New Point(440, 425), .Width = 360, .Font = New Font("Consolas", 12)}
            Dim other As New Label() With {.Location = New Point(20, 430), .AutoSize = True, .ForeColor = Color.DimGray,
                .Text = If(ips.Count > 1, "Other addresses of this PC: " & String.Join(", ", ips.Skip(1)), "")}
            Dim count As New Label() With {.Location = New Point(20, 470), .AutoSize = True, .Font = New Font("Segoe UI", 10, FontStyle.Bold), .ForeColor = Color.SeaGreen, .Text = ""}
            Dim n = 0
            AddHandler srv.Downloaded, Sub()
                                           n += 1
                                           f.BeginInvoke(New Action(Sub() count.Text = "✔ Downloaded " & n & " time(s)."))
                                       End Sub
            Dim close As New Button() With {.Text = "Done", .Location = New Point(700, 470), .Size = New Size(100, 34), .DialogResult = DialogResult.OK}
            Dim usb As New Button() With {.Text = "Use a USB cable instead…", .Location = New Point(480, 470), .Size = New Size(210, 34)}
            AddHandler usb.Click, Sub()
                                      f.Close()
                                      InstallUsb()
                                  End Sub
            f.Controls.AddRange(New Control() {qr, info, link, other, count, close, usb})
            f.AcceptButton = close
            f.ShowDialog(Me)
            sentToPhone = sentToPhone OrElse n > 0
        End Using
        srv.Stop()
        RefreshStart()
    End Sub

    ''' <summary>Installs the app on a phone connected with a USB cable (adb from the Android SDK platform-tools).</summary>
    Friend Async Sub InstallUsb()
        Dim apk = LatestApk()
        If apk Is Nothing Then MessageBox.Show(Me, "Make the app first.", "USB") : Return
        Dim adb = ToolRunner.Exe(Path.Combine(S.AndroidSdkPath, "platform-tools"), "adb")
        If adb = "" Then
            If MessageBox.Show(Me, "The USB tool (adb) is not installed yet. Download it now (about 10 MB)?", "USB", MessageBoxButtons.YesNo) <> DialogResult.Yes Then Return
            Dim st As New ToolSetup()
            AddHandler st.Progress, AddressOf Log
            Try
                Await st.SetupPlatformTools(S, CancellationToken.None)
            Catch ex As Exception
                MessageBox.Show(Me, ex.Message, "USB") : Return
            End Try
            adb = ToolRunner.Exe(Path.Combine(S.AndroidSdkPath, "platform-tools"), "adb")
            If adb = "" Then MessageBox.Show(Me, "adb could not be installed.", "USB") : Return
        End If
        Dim devices = Await Threading.Tasks.Task.Run(Function() ToolRunner.Run(adb, "devices", Nothing, Nothing, 30000))
        Dim lines = devices.Output.Split({vbLf, vbCr}, StringSplitOptions.RemoveEmptyEntries).Where(Function(l) l.Contains(vbTab)).ToList()
        If lines.Any(Function(l) l.EndsWith("unauthorized")) Then
            MessageBox.Show(Me, "The phone is asking for permission. Unlock it, tick 'Always allow from this computer' and tap Allow, then try again.", "USB") : Return
        End If
        If Not lines.Any(Function(l) l.EndsWith("device")) Then
            MessageBox.Show(Me, "No phone found. To use a cable:" & vbLf & vbLf &
                "1. On the phone: Settings → About phone → tap 'Build number' 7 times (developer options appear)." & vbLf &
                "2. Settings → System → Developer options → turn on 'USB debugging'." & vbLf &
                "3. Connect the cable, unlock the phone and allow this computer." & vbLf & vbLf &
                "(Easier: use the Wi-Fi QR code instead.)", "USB", MessageBoxButtons.OK, MessageBoxIcon.Information)
            Return
        End If
        Dim ok = Await Busy("Installing on the phone", Sub()
                                                          Dim r = ToolRunner.Run(adb, "install -r " & ToolRunner.Q(apk), Nothing, AddressOf Log, 300000)
                                                          If Not r.Output.Contains("Success") Then
                                                              If r.Output.Contains("INSTALL_FAILED_UPDATE_INCOMPATIBLE") Then Throw New Exception("The phone has this game signed with another key. Uninstall the old game from the phone first.")
                                                              If r.Output.Contains("INSTALL_FAILED_VERSION_DOWNGRADE") Then Throw New Exception("The phone has a newer version. Raise the version (Make the app → New version + build).")
                                                              Throw New Exception("Install failed:" & vbLf & r.Output)
                                                          End If
                                                      End Sub)
        If ok Then sentToPhone = True : MessageBox.Show(Me, "Installed! Look for '" & proj.Name & "' on the phone.", "USB") : RefreshStart()
    End Sub
End Class
