Option Strict On
Option Infer On
Imports System.IO
Imports System.IO.Compression
Imports System.Net.Http
Imports System.Text
Imports System.Threading
Imports System.Threading.Tasks

''' <summary>Runs external programs (poppler, JDK, Android build tools, Real-ESRGAN) and reports their output.</summary>
Public NotInheritable Class ToolRunner
    ''' <summary>Stop of the Home screen: a running program (PDF reader, app builder) is closed at once.</summary>
    Public Shared StopToken As CancellationToken

    Private Sub New()
    End Sub

    Public Shared ReadOnly IsWindows As Boolean = Path.DirectorySeparatorChar = "\"c

    Public Class Result
        Public ExitCode As Integer
        Public Output As String = ""
        Public ReadOnly Property Ok As Boolean
            Get
                Return ExitCode = 0
            End Get
        End Property
    End Class

    Public Shared Function Q(a As String) As String
        If a Is Nothing Then Return """"""
        If a.Length > 0 AndAlso a.IndexOfAny(New Char() {" "c, """"c, vbTab(0), "&"c, "("c, ")"c, ";"c}) < 0 Then Return a
        If a.EndsWith("\") Then a &= "\"
        Return """" & a.Replace("""", "\""") & """"
    End Function

    Public Shared Function Exe(dir As String, name As String) As String
        If IsWindows Then
            For Each ext In {".exe", ".bat", ".cmd", ""}
                Dim p = Path.Combine(dir, name & ext)
                If File.Exists(p) Then Return p
            Next
        End If
        Dim u = Path.Combine(dir, name)
        If File.Exists(u) Then Return u
        Return ""
    End Function

    Public Shared Function Run(exePath As String, args As String, Optional workDir As String = Nothing, Optional log As Action(Of String) = Nothing,
                               Optional timeoutMs As Integer = 600000, Optional stdin As String = Nothing, Optional env As Dictionary(Of String, String) = Nothing) As Result
        If IsWindows AndAlso (exePath.EndsWith(".bat", StringComparison.OrdinalIgnoreCase) OrElse exePath.EndsWith(".cmd", StringComparison.OrdinalIgnoreCase)) Then
            ' batch files (sdkmanager.bat) run through cmd.exe; /s keeps the quotes right
            args = "/d /s /c """ & Q(exePath) & " " & args & """"
            exePath = Path.Combine(Environment.SystemDirectory, "cmd.exe")
        End If
        Dim psi As New ProcessStartInfo(exePath, args) With {
            .UseShellExecute = False, .RedirectStandardOutput = True, .RedirectStandardError = True,
            .RedirectStandardInput = stdin IsNot Nothing, .CreateNoWindow = True,
            .StandardOutputEncoding = Encoding.UTF8, .StandardErrorEncoding = Encoding.UTF8}
        If workDir IsNot Nothing Then psi.WorkingDirectory = workDir
        If env IsNot Nothing Then
            For Each kv In env : psi.EnvironmentVariables(kv.Key) = kv.Value : Next
        End If
        Dim sb As New StringBuilder()
        Dim r As New Result()
        Try
            Using p As New Process() With {.StartInfo = psi}
                AddHandler p.OutputDataReceived, Sub(s, e)
                                                     If e.Data Is Nothing Then Return
                                                     SyncLock sb : sb.AppendLine(e.Data) : End SyncLock
                                                     If log IsNot Nothing Then log(e.Data)
                                                 End Sub
                AddHandler p.ErrorDataReceived, Sub(s, e)
                                                    If e.Data Is Nothing Then Return
                                                    SyncLock sb : sb.AppendLine(e.Data) : End SyncLock
                                                    If log IsNot Nothing Then log(e.Data)
                                                End Sub
                p.Start()
                p.BeginOutputReadLine() : p.BeginErrorReadLine()
                If stdin IsNot Nothing Then
                    Try
                        p.StandardInput.Write(stdin) : p.StandardInput.Close()
                    Catch
                    End Try
                End If
                ' wait in short steps so Stop can close the program
                Dim stopTok = StopToken
                Dim waited = 0, exited = False
                Do
                    If p.WaitForExit(Math.Min(500, Math.Max(1, timeoutMs - waited))) Then exited = True : Exit Do
                    waited += 500
                    If stopTok.IsCancellationRequested Then
                        Try
#If NETCOREAPP Then
                            p.Kill(True)
#Else
                            p.Kill()
#End If
                        Catch
                        End Try
                        Throw New OperationCanceledException(stopTok)
                    End If
                Loop While waited < timeoutMs
                If Not exited Then
                    Try : p.Kill() : Catch : End Try
                    r.ExitCode = -2 : sb.AppendLine("(stopped: took longer than " & (timeoutMs \ 1000) & " s)")
                Else
                    p.WaitForExit()
                    r.ExitCode = p.ExitCode
                End If
            End Using
        Catch ex As OperationCanceledException
            Throw
        Catch ex As Exception
            r.ExitCode = -1
            sb.AppendLine("Could not start " & exePath & ": " & ex.Message)
            If log IsNot Nothing Then log("Could not start " & exePath & ": " & ex.Message)
        End Try
        r.Output = sb.ToString()
        Return r
    End Function
End Class

