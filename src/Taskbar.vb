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
