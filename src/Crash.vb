Option Strict On
Option Infer On
Imports System.IO

''' <summary>Notices when the Studio closed by itself (a crash inside the AI library or the graphics driver, which .NET
''' cannot catch, so nothing is written to the log). While the Studio runs, data\running.txt holds what it was doing
''' with the AI; a normal exit deletes it. If it is still there at the next start, the last run died.</summary>
Public NotInheritable Class Crash
    Private Sub New()
    End Sub

    Private Shared ReadOnly gate As New Object()

    Private Shared ReadOnly Property RunFile As String
        Get
            Return Path.Combine(AppSettings.DataDir, "running.txt")
        End Get
    End Property

    ''' <summary>Called at start: returns what the last run was doing when it died ("" = it died outside the AI), or
    ''' Nothing when it ended normally. Then marks this run as running.</summary>
    Public Shared Function Begin() As String
        Dim died As String = Nothing
        Try
            If File.Exists(RunFile) Then
                Dim t = File.ReadAllText(RunFile).Split({vbLf}, StringSplitOptions.None)
                died = If(t.Length > 1, t(1).Trim(), "")
            End If
            Directory.CreateDirectory(AppSettings.DataDir)
            File.WriteAllText(RunFile, "running " & Date.Now.ToString("s") & vbLf)
        Catch
        End Try
        Return died
    End Function

    ''' <summary>What the AI is about to do ("" = nothing risky right now).</summary>
    Public Shared Sub Mark(what As String)
        Try
            SyncLock gate
                File.WriteAllText(RunFile, "running " & Date.Now.ToString("s") & vbLf & If(what, "") & vbLf)
            End SyncLock
        Catch
        End Try
    End Sub

    ''' <summary>A normal exit.</summary>
    Public Shared Sub EndOk()
        Try
            SyncLock gate
                If File.Exists(RunFile) Then File.Delete(RunFile)
            End SyncLock
        Catch
        End Try
    End Sub
End Class
