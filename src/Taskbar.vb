Option Strict On
Option Infer On
Imports System.Runtime.InteropServices
Imports System.Windows.Forms

''' <summary>Shows progress on the Studio's Windows taskbar button (green bar), so a long build can be followed while minimised.</summary>
Friend NotInheritable Class Taskbar
    Private Sub New()
    End Sub

    <ComImport, Guid("ea1afb91-9e28-4b86-90e9-9e9f8a5eefaf"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)>
    Private Interface ITaskbarList3
        ' ITaskbarList
        Sub HrInit()
        Sub AddTab(hwnd As IntPtr)
        Sub DeleteTab(hwnd As IntPtr)
        Sub ActivateTab(hwnd As IntPtr)
        Sub SetActiveAlt(hwnd As IntPtr)
        ' ITaskbarList2
        Sub MarkFullscreenWindow(hwnd As IntPtr, <MarshalAs(UnmanagedType.Bool)> fFullscreen As Boolean)
        ' ITaskbarList3
        Sub SetProgressValue(hwnd As IntPtr, ullCompleted As ULong, ullTotal As ULong)
        Sub SetProgressState(hwnd As IntPtr, state As Integer)
    End Interface

    <ComImport, Guid("56fdf344-fd6d-11d0-958a-006097c9a090"), ClassInterface(ClassInterfaceType.None)>
    Private Class TaskbarInstance
    End Class

    <StructLayout(LayoutKind.Sequential)>
    Private Structure FLASHWINFO
        Public cbSize As UInteger
        Public hwnd As IntPtr
        Public dwFlags As UInteger
        Public uCount As UInteger
        Public dwTimeout As UInteger
    End Structure
    <DllImport("user32.dll")>
    Private Shared Function FlashWindowEx(ByRef pwfi As FLASHWINFO) As <MarshalAs(UnmanagedType.Bool)> Boolean
    End Function

    Private Shared tray As NotifyIcon

    ''' <summary>"Done" message: a sound, a Windows notification, and the taskbar button flashes until the window is opened.</summary>
    Public Shared Sub Notify(f As Form, title As String, text As String, good As Boolean)
        Try
            If good Then Media.SystemSounds.Asterisk.Play() Else Media.SystemSounds.Hand.Play()
        Catch
        End Try
        If f Is Nothing OrElse Not f.IsHandleCreated Then Return
        Try
            If tray Is Nothing Then tray = New NotifyIcon() With {.Icon = If(f.Icon, Drawing.SystemIcons.Application), .Text = "Board Game Studio"}
            tray.Visible = True
            tray.ShowBalloonTip(10000, title, If(text.Length > 250, text.Substring(0, 250) & "…", text), If(good, ToolTipIcon.Info, ToolTipIcon.Warning))
            Dim t As New Timer() With {.Interval = 15000}
            AddHandler t.Tick, Sub()
                                   t.Stop() : t.Dispose()
                                   If tray IsNot Nothing Then tray.Visible = False
                               End Sub
            t.Start()
        Catch
        End Try
        Try
            If Form.ActiveForm IsNot f AndAlso Environment.OSVersion.Platform = PlatformID.Win32NT Then
                ' FLASHW_ALL | FLASHW_TIMERNOFG: flash until the window comes to the front
                Dim fi As New FLASHWINFO With {.hwnd = f.Handle, .dwFlags = 15UI, .uCount = UInteger.MaxValue, .dwTimeout = 0UI}
                fi.cbSize = CUInt(Marshal.SizeOf(fi))
                FlashWindowEx(fi)
            End If
        Catch
        End Try
    End Sub

    Private Shared list As ITaskbarList3
    Private Shared failed As Boolean

    ''' <summary>fraction 0…1 shows the bar; a negative value removes it.</summary>
    Public Shared Sub SetProgress(f As Form, fraction As Double)
        If failed OrElse f Is Nothing OrElse Not f.IsHandleCreated Then Return
        Try
            If list Is Nothing Then
                If Environment.OSVersion.Platform <> PlatformID.Win32NT Then failed = True : Return
                list = CType(New TaskbarInstance(), ITaskbarList3)
                list.HrInit()
            End If
            If fraction < 0 Then
                list.SetProgressState(f.Handle, 0) ' TBPF_NOPROGRESS
            Else
                list.SetProgressState(f.Handle, 2) ' TBPF_NORMAL
                list.SetProgressValue(f.Handle, CULng(Math.Round(Math.Min(1, fraction) * 1000)), 1000UL)
            End If
        Catch
            failed = True ' no taskbar (e.g. not Windows) — the bar in the window is enough
        End Try
    End Sub
End Class
