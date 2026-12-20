Option Strict On
Option Infer On
Imports System.IO
Imports System.Threading

''' <summary>Runs the automatic playtest without showing anything: starts Microsoft Edge (built into Windows) or Chrome
''' in headless mode on the playtest page and waits for its report.</summary>
Public NotInheritable Class HeadlessTest
    Private Sub New()
    End Sub

    Public Shared Function FindBrowser() As String
        Dim c As New List(Of String)
        Dim own = Environment.GetEnvironmentVariable("BGS_BROWSER") ' lets the user point to another Chromium-based browser
        If Not String.IsNullOrEmpty(own) Then c.Add(own)
        For Each pf In {Environment.GetEnvironmentVariable("ProgramFiles(x86)"), Environment.GetEnvironmentVariable("ProgramFiles"), Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData)}
            If String.IsNullOrEmpty(pf) Then Continue For
            c.Add(Path.Combine(pf, "Microsoft", "Edge", "Application", "msedge.exe"))
            c.Add(Path.Combine(pf, "Google", "Chrome", "Application", "chrome.exe"))
        Next
#If MONOCHECK Then
        ' Linux test machine: the Chromium that Playwright uses
        For Each root In {Environment.GetEnvironmentVariable("PLAYWRIGHT_BROWSERS_PATH"), "/opt/pw-browsers", "/root/.cache/ms-playwright", Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".cache", "ms-playwright")}
            If String.IsNullOrEmpty(root) OrElse Not Directory.Exists(root) Then Continue For
            For Each d In Directory.GetDirectories(root, "chromium-*").OrderByDescending(Function(x) x)
                For Each sub1 In {"chrome-linux64", "chrome-linux"}
                    c.Add(Path.Combine(d, sub1, "chrome"))
                Next
            Next
        Next
#End If
        Return c.FirstOrDefault(Function(f) File.Exists(f))
    End Function

    ''' <summary>Plays `games` games per player count with computer players. Returns the report (JSON text) or Nothing on timeout.</summary>
    Public Shared Function Run(server As PlaytestServer, games As Integer, level As String, timeoutSec As Integer, log As Action(Of String), Optional extra As String = "") As String
        Dim browser = FindBrowser()
        If browser Is Nothing Then Throw New Exception("Microsoft Edge or Google Chrome is needed for the automatic test.")
        Dim got As String = Nothing
        Dim done As New ManualResetEventSlim(False)
        Dim handler As PlaytestServer.ReportEventHandler = Sub(js)
                                                                got = js
                                                                done.Set()
                                                            End Sub
        AddHandler server.Report, handler
        Dim profile = Path.Combine(Path.GetTempPath(), "bgs-headless-" & Guid.NewGuid().ToString("N"))
        Dim url = server.Url & "?autotest=" & games & "&level=" & level & extra & "&t=" & Date.Now.Ticks
        Dim args = "--headless=new --disable-gpu --no-first-run --no-default-browser-check --disable-extensions --mute-audio " &
                   "--autoplay-policy=no-user-gesture-required --user-data-dir=" & ToolRunner.Q(profile) & " " & ToolRunner.Q(url)
#If MONOCHECK Then
        args = "--no-sandbox " & args
#End If
        Dim p As Process = Nothing
        Try
            p = Process.Start(New ProcessStartInfo(browser, args) With {.UseShellExecute = False, .CreateNoWindow = True, .RedirectStandardError = True, .RedirectStandardOutput = True})
            p.BeginErrorReadLine() : p.BeginOutputReadLine()
            If Not done.Wait(TimeSpan.FromSeconds(timeoutSec)) Then log?.Invoke("The automatic test did not finish in " & timeoutSec & " s (a game may never end).")
        Finally
            RemoveHandler server.Report, handler
            Try
                If p IsNot Nothing AndAlso Not p.HasExited Then
#If NETCOREAPP Then
                    p.Kill(True)
#Else
                    p.Kill()
#End If
                End If
            Catch
            End Try
            Try : Thread.Sleep(300) : Directory.Delete(profile, True) : Catch : End Try
        End Try
        Return got
    End Function

    ''' <summary>Short text of the problems in a report ("" when there are none).</summary>
    Public Shared Function Problems(report As String) As String
        If report Is Nothing Then Return "The automatic test did not finish: probably a game can never end, or the rules loop forever. Make sure the end condition can become true."
        Dim r = Json.Obj(Json.Parse(report))
        Dim sb As New Text.StringBuilder()
        Dim summ = Json.Arr(Json.GetV(r, "errorSummary"))
        If summ IsNot Nothing Then
            For Each e In summ.Take(15) : sb.AppendLine(CStr(e)) : Next
        End If
        Dim per = Json.Obj(Json.GetV(r, "perCount"))
        If per IsNot Nothing Then
            For Each kv In per
                Dim o = Json.Obj(kv.Value)
                Dim games = Json.Num(o, "games"), fin = Json.Num(o, "finished")
                If games > 0 AndAlso fin < games Then sb.AppendLine(kv.Key & " players: only " & fin & " of " & games & " games ended.")
                If fin > 0 AndAlso Json.Num(o, "avgTurns") < 2 Then sb.AppendLine(kv.Key & " players: games end after " & Json.Num(o, "avgTurns") & " turns — the end condition is probably true from the start.")
                If fin > 0 AndAlso Json.Num(o, "draws") = fin Then sb.AppendLine(kv.Key & " players: nobody ever wins — check end.winners.")
            Next
        End If
        Return sb.ToString().Trim()
    End Function
End Class
