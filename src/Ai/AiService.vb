Option Strict On
Option Infer On
Imports System.IO
Imports System.Net.Http
Imports System.Text
Imports System.Threading
Imports System.Threading.Tasks

''' <summary>One way to talk to "the AI", whichever it is: built into the Studio, Ollama, or an online service.</summary>
Public MustInherit Class AiEngine
    Implements IDisposable
    Public MustOverride ReadOnly Property Name As String
    ''' <summary>Can it look at pictures?</summary>
    Public MustOverride ReadOnly Property CanSee As Boolean
    ''' <summary>About how many characters of text fit in one question.</summary>
    Public MustOverride ReadOnly Property ContextChars As Integer
    ''' <summary>schemaJson: Nothing = free text; "{}" = any JSON object; otherwise a JSON Schema the answer must follow.</summary>
    Public MustOverride Function AskAsync(system As String, user As String, schemaJson As String, imageFile As String,
                                         onToken As Action(Of String), ct As CancellationToken) As Task(Of String)
    Public Overridable Sub Dispose() Implements IDisposable.Dispose
    End Sub
End Class

''' <summary>The Qwen3.5 models the built-in AI can use (all read pictures too).</summary>
Public Class ModelInfo
    Public Id, Title, Repo, File, Mmproj As String
    Public SizeGB, MmprojGB As Double
    Public MinVramGB, MinRamGB As Double
    Public ContextTokens As Integer
    Public Note As String
    Public ReadOnly Property TotalGB As Double
        Get
            Return SizeGB + MmprojGB
        End Get
    End Property
    Public ReadOnly Property Folder As String
        Get
            Return Path.Combine(AppSettings.ModelsDir, Id)
        End Get
    End Property
    ''' <summary>Set for "your own model file": a .gguf anywhere on the PC (its mmproj*.gguf next to it reads pictures).</summary>
    Public CustomPath As String
    Public ReadOnly Property ModelPath As String
        Get
            Return If(CustomPath, Path.Combine(Folder, File))
        End Get
    End Property
    Public ReadOnly Property MmprojPath As String
        Get
            If CustomPath IsNot Nothing Then
                Try
                    Return If(Directory.GetFiles(Path.GetDirectoryName(CustomPath), "mmproj*.gguf").FirstOrDefault(), "")
                Catch
                    Return ""
                End Try
            End If
            Return Path.Combine(Folder, "mmproj-" & Id & ".gguf")
        End Get
    End Property
    Public ReadOnly Property Downloaded As Boolean
        Get
            If CustomPath IsNot Nothing Then Return IO.File.Exists(CustomPath)
            Return IO.File.Exists(ModelPath) AndAlso New FileInfo(ModelPath).Length > SizeGB * 0.9E9
        End Get
    End Property
End Class

Public NotInheritable Class ModelCatalog
    Private Sub New()
    End Sub

    Public Shared ReadOnly Models As ModelInfo() = {
        New ModelInfo With {.Id = "qwen3.5-2b", .Title = "Qwen3.5 2B (small PC)", .Repo = "unsloth/Qwen3.5-2B-GGUF", .File = "Qwen3.5-2B-Q4_K_M.gguf", .SizeGB = 1.28, .MmprojGB = 0.67,
                            .MinVramGB = 0, .MinRamGB = 6, .ContextTokens = 16384, .Note = "Fast, but makes many mistakes. Only simple card and dice games."},
        New ModelInfo With {.Id = "qwen3.5-4b", .Title = "Qwen3.5 4B", .Repo = "unsloth/Qwen3.5-4B-GGUF", .File = "Qwen3.5-4B-Q4_K_M.gguf", .SizeGB = 2.74, .MmprojGB = 0.67,
                            .MinVramGB = 4, .MinRamGB = 12, .ContextTokens = 24576, .Note = "Good for card and dice games."},
        New ModelInfo With {.Id = "qwen3.5-9b", .Title = "Qwen3.5 9B", .Repo = "unsloth/Qwen3.5-9B-GGUF", .File = "Qwen3.5-9B-Q4_K_M.gguf", .SizeGB = 5.68, .MmprojGB = 0.92,
                            .MinVramGB = 8, .MinRamGB = 16, .ContextTokens = 32768, .Note = "Good all-round choice."},
        New ModelInfo With {.Id = "qwen3.5-35b-a3b", .Title = "Qwen3.5 35B-A3B (lots of RAM)", .Repo = "unsloth/Qwen3.5-35B-A3B-GGUF", .File = "Qwen3.5-35B-A3B-Q4_K_M.gguf", .SizeGB = 22.02, .MmprojGB = 0.9,
                            .MinVramGB = 0, .MinRamGB = 32, .ContextTokens = 32768, .Note = "Big but quick: only 3B parts work at a time. With a 6–12 GB graphics card its main part runs on the card and the rest in RAM."},
        New ModelInfo With {.Id = "qwen3.8-27b-iq2", .Title = "Qwen3.8 27B (12 GB graphics card)", .Repo = "unsloth/Qwen3.8-27B-GGUF", .File = "Qwen3.8-27B-UD-IQ2_S.gguf", .SizeGB = 8.42, .MmprojGB = 0.93,
                            .MinVramGB = 11, .MinRamGB = 16, .ContextTokens = 32768, .Note = "The big Qwen3.8 squeezed to fit a 12 GB card; reads rulebooks better than the 9B."},
        New ModelInfo With {.Id = "qwen3.8-27b-iq3", .Title = "Qwen3.8 27B (16 GB graphics card)", .Repo = "unsloth/Qwen3.8-27B-GGUF", .File = "Qwen3.8-27B-UD-IQ3_S.gguf", .SizeGB = 12.04, .MmprojGB = 0.93,
                            .MinVramGB = 15, .MinRamGB = 16, .ContextTokens = 32768, .Note = "Newest and strong; compressed so it fits a 16 GB card with room for long rulebooks."},
        New ModelInfo With {.Id = "qwen3.8-27b", .Title = "Qwen3.8 27B (best)", .Repo = "unsloth/Qwen3.8-27B-GGUF", .File = "Qwen3.8-27B-UD-Q4_K_M.gguf", .SizeGB = 16.56, .MmprojGB = 0.93,
                            .MinVramGB = 22, .MinRamGB = 24, .ContextTokens = 32768, .Note = "Best quality. Needs a 24 GB graphics card."},
        New ModelInfo With {.Id = "qwen3.5-27b-q3", .Title = "Qwen3.5 27B (older, 16 GB card)", .Repo = "unsloth/Qwen3.5-27B-GGUF", .File = "Qwen3.5-27B-Q3_K_M.gguf", .SizeGB = 13.51, .MmprojGB = 0.93,
                            .MinVramGB = 15, .MinRamGB = 16, .ContextTokens = 32768, .Note = "The older 27B (Qwen3.8 27B is better). Keep it only if you already downloaded it."},
        New ModelInfo With {.Id = "qwen3.5-27b", .Title = "Qwen3.5 27B (older, best)", .Repo = "unsloth/Qwen3.5-27B-GGUF", .File = "Qwen3.5-27B-Q4_K_M.gguf", .SizeGB = 16.74, .MmprojGB = 0.93,
                            .MinVramGB = 22, .MinRamGB = 24, .ContextTokens = 32768, .Note = "The older 27B (Qwen3.8 27B is better)."}}

    Public Shared Function ById(id As String) As ModelInfo
        Return Models.FirstOrDefault(Function(m) m.Id = id)
    End Function

    ''' <summary>The best model for this PC (see the table in the README).</summary>
    Public Shared Function Recommend(vramGB As Double, ramGB As Double) As ModelInfo
        If vramGB >= 22 Then Return ById("qwen3.8-27b")
        If vramGB >= 15 Then Return ById("qwen3.8-27b-iq3")
        If vramGB >= 11 Then Return ById("qwen3.8-27b-iq2")
        If vramGB >= 6 AndAlso ramGB >= 31 Then Return ById("qwen3.5-35b-a3b") ' graphics card + experts in RAM
        If vramGB >= 8 Then Return ById("qwen3.5-9b")
        If ramGB >= 31 Then Return ById("qwen3.5-35b-a3b")
        If vramGB >= 4 OrElse ramGB >= 15 Then Return ById("qwen3.5-4b")
        Return ById("qwen3.5-2b")
    End Function

    Public Shared Function DownloadUrl(repo As String, file As String) As String
        Return "https://huggingface.co/" & repo & "/resolve/main/" & file & "?download=true"
    End Function

    ''' <summary>Downloads the model and its picture reader into models\&lt;id&gt; (resumes a stopped download).</summary>
    Public Shared Async Function DownloadAsync(m As ModelInfo, progress As Action(Of String, Double), ct As CancellationToken) As Task
        Directory.CreateDirectory(m.Folder)
        Await FileDownloader.GetAsync(DownloadUrl(m.Repo, "mmproj-F16.gguf"), m.MmprojPath, Sub(f) progress?.Invoke("Picture reader", f), ct)
        Await FileDownloader.GetAsync(DownloadUrl(m.Repo, m.File), m.ModelPath, Sub(f) progress?.Invoke(m.Title, f), ct)
    End Function
End Class

''' <summary>Graphics card memory and RAM of this PC.</summary>
Public NotInheritable Class Hardware
    Private Sub New()
    End Sub

    Public Shared Function RamGB() As Double
#If NETCOREAPP Then
        Try
            Return GC.GetGCMemoryInfo().TotalAvailableMemoryBytes / 1073741824.0
        Catch
        End Try
#End If
        Return 8
    End Function

    ''' <summary>Memory of the biggest graphics card (0 when none or unknown). Read from the display driver's
    ''' registry entry (the WMI value stops at 4 GB).</summary>
    Public Shared Function VramGB() As Double
        Dim best As Double = 0
#If NETCOREAPP Then
        If Not OperatingSystem.IsWindows() Then Return 0
        Try
            Using cls = Microsoft.Win32.Registry.LocalMachine.OpenSubKey("SYSTEM\CurrentControlSet\Control\Class\{4d36e968-e325-11ce-bfc1-08002be10318}")
                If cls Is Nothing Then Return 0
                For Each n In cls.GetSubKeyNames()
                    If Not Text.RegularExpressions.Regex.IsMatch(n, "^\d{4}$") Then Continue For
                    Try
                        Using k = cls.OpenSubKey(n)
                            Dim v = k?.GetValue("HardwareInformation.qwMemorySize")
                            Dim bytes As Double = 0
                            If TypeOf v Is Long Then
                                bytes = CLng(v)
                            ElseIf TypeOf v Is Byte() AndAlso DirectCast(v, Byte()).Length >= 8 Then
                                bytes = BitConverter.ToInt64(DirectCast(v, Byte()), 0)
                            Else
                                Dim v2 = k?.GetValue("HardwareInformation.MemorySize")
                                If TypeOf v2 Is Integer Then bytes = CUInt(CInt(v2) And &H7FFFFFFF)
                                If TypeOf v2 Is Byte() AndAlso DirectCast(v2, Byte()).Length >= 4 Then bytes = BitConverter.ToUInt32(DirectCast(v2, Byte()), 0)
                            End If
                            best = Math.Max(best, bytes / 1073741824.0)
                        End Using
                    Catch
                    End Try
                Next
            End Using
        Catch
        End Try
#End If
        Return best
    End Function

    Public Shared Function GpuName() As String
#If NETCOREAPP Then
        If Not OperatingSystem.IsWindows() Then Return ""
        Try
            Using cls = Microsoft.Win32.Registry.LocalMachine.OpenSubKey("SYSTEM\CurrentControlSet\Control\Class\{4d36e968-e325-11ce-bfc1-08002be10318}")
                Dim names As New List(Of String)
                For Each n In cls.GetSubKeyNames().Where(Function(x) Text.RegularExpressions.Regex.IsMatch(x, "^\d{4}$"))
                    Try
                        Using k = cls.OpenSubKey(n)
                            Dim d = TryCast(k?.GetValue("DriverDesc"), String)
                            If Not String.IsNullOrEmpty(d) AndAlso Not names.Contains(d) Then names.Add(d)
                        End Using
                    Catch
                    End Try
                Next
                Return String.Join(", ", names)
            End Using
        Catch
        End Try
#End If
        Return ""
    End Function

    ''' <summary>Vulkan is the way the built-in AI uses NVIDIA, AMD and Intel graphics cards.</summary>
    Public Shared Function HasVulkan() As Boolean
        Try
            Return File.Exists(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "vulkan-1.dll"))
        Catch
            Return False
        End Try
    End Function
End Class

''' <summary>Big downloads with resume and progress.</summary>
Public NotInheritable Class FileDownloader
    Private Sub New()
    End Sub
    Private Shared ReadOnly http As New HttpClient() With {.Timeout = Timeout.InfiniteTimeSpan}
    Shared Sub New()
        http.DefaultRequestHeaders.UserAgent.ParseAdd("BoardGameStudio/1.3")
    End Sub

    Public Shared Async Function GetAsync(url As String, target As String, progress As Action(Of Double), ct As CancellationToken) As Task
        Dim part = target & ".part"
        If File.Exists(target) Then Return
        For attempt = 1 To 5
            Try
                Dim have As Long = If(File.Exists(part), New FileInfo(part).Length, 0)
                Using req As New HttpRequestMessage(HttpMethod.Get, url)
                    If have > 0 Then req.Headers.Range = New Headers.RangeHeaderValue(have, Nothing)
                    Using resp = Await http.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, ct)
                        If resp.StatusCode = Net.HttpStatusCode.RequestedRangeNotSatisfiable Then
                            File.Move(part, target) : Return
                        End If
                        resp.EnsureSuccessStatusCode()
                        If resp.StatusCode <> Net.HttpStatusCode.PartialContent Then have = 0
                        Dim total = have + If(resp.Content.Headers.ContentLength, 0L)
                        Using src = Await resp.Content.ReadAsStreamAsync(),
                              dst As New FileStream(part, If(have > 0, FileMode.Append, FileMode.Create), FileAccess.Write, FileShare.None, 1 << 20)
                            Dim buf(1048575) As Byte
                            Dim got = have, last = Date.MinValue
                            While True
                                Dim n = Await src.ReadAsync(buf, 0, buf.Length, ct)
                                If n = 0 Then Exit While
                                Await dst.WriteAsync(buf, 0, n, ct)
                                got += n
                                If (Date.Now - last).TotalMilliseconds > 400 Then
                                    last = Date.Now
                                    progress?.Invoke(If(total > 0, got / CDbl(total), 0))
                                End If
                            End While
                        End Using
                    End Using
                End Using
                File.Move(part, target)
                progress?.Invoke(1)
                Return
            Catch ex As OperationCanceledException
                Throw
            Catch ex As Exception When attempt < 5
                Thread.Sleep(2000 * attempt)
            End Try
        Next
    End Function
End Class

''' <summary>Creates the AI the user chose in Settings.</summary>
Public NotInheritable Class Ai
    Private Sub New()
    End Sub
    Private Shared local As LocalAiEngine

    Public Shared Function Describe(s As AppSettings) As String
        Select Case s.AiMode
            Case "ollama" : Return "Ollama (" & If(s.OllamaModel = "", "no model chosen", s.OllamaModel) & ")"
            Case "online" : Return "Online AI (" & If(s.OnlineProvider = "anthropic", "Claude", s.OnlineProvider) & ")"
            Case "off" : Return "No AI"
            Case Else
                Dim m = CurrentLocalModel(s)
                Return "Built-in AI: " & m.Title & If(m.Downloaded, "", " (not downloaded yet)")
        End Select
    End Function

    Public Shared Function CustomModel(file As String) As ModelInfo
        Dim gb = New FileInfo(file).Length / 1.0E9
        Return New ModelInfo With {.Id = "custom", .Title = "Your model: " & Path.GetFileNameWithoutExtension(file), .CustomPath = file, .File = Path.GetFileName(file),
                                   .SizeGB = gb, .MmprojGB = 0.9, .ContextTokens = 32768, .Note = "A model file you chose (" & gb.ToString("0.0") & " GB). It must be a chat model llama.cpp can run; Qwen-family models work best."}
    End Function

    Public Shared Function CurrentLocalModel(s As AppSettings) As ModelInfo
        If s.LocalModelId = "custom" AndAlso File.Exists(s.LocalModelFile) Then Return CustomModel(s.LocalModelFile)
        Dim m = ModelCatalog.ById(s.LocalModelId)
        If m Is Nothing Then m = ModelCatalog.Recommend(Hardware.VramGB(), Hardware.RamGB())
        Return m
    End Function

    ''' <summary>The engine; for the built-in AI the model is loaded once and kept.</summary>
    Public Shared Function Create(s As AppSettings) As AiEngine
        Select Case s.AiMode
            Case "ollama" : Return New OllamaEngine(s)
            Case "online" : Return New OnlineEngine(s)
            Case "off" : Throw New InvalidOperationException("The AI is switched off (Settings → AI).")
            Case Else
                Dim m = CurrentLocalModel(s)
                If Not m.Downloaded Then Throw New InvalidOperationException("The built-in AI model is not downloaded yet. Press 'Download the AI' (Settings → AI or the Start page).")
                If local IsNot Nothing AndAlso local.Model.Id = m.Id Then Return local
                local?.RealDispose()
                local = New LocalAiEngine(m, s)
                Return local
        End Select
    End Function

    Public Shared Sub Unload()
        local?.RealDispose()
        local = Nothing
    End Sub

    ''' <summary>The innermost error message (the useful one behind "type initializer … threw an exception").</summary>
    Public Shared Function Deepest(ex As Exception) As String
        If ex Is Nothing Then Return ""
        Dim e = ex
        While e.InnerException IsNot Nothing : e = e.InnerException : End While
        Return If(e Is ex, ex.Message, ex.Message & " → " & e.Message)
    End Function

    ''' <summary>Takes the JSON object out of an answer (strips ``` fences and any text around it).</summary>
    Public Shared Function ExtractJson(answer As String) As String
        Return OllamaClient.ExtractJson(answer)
    End Function
End Class

Public Class LocalAiEngine
    Inherits AiEngine
    Public ReadOnly Model As ModelInfo
    Private ai As LocalAi
    Private Shared backendChosen As Boolean
    ''' <summary>What the AI runs on (set once per start of the Studio).</summary>
    Public Shared Backend As String

    Public Sub New(m As ModelInfo, s As AppSettings)
        Model = m
        Dim vram = Hardware.VramGB()
        Dim useGpu = s.LocalBackend = "gpu" OrElse (s.LocalBackend = "auto" AndAlso vram >= 3.5 AndAlso Hardware.HasVulkan())
        If Not backendChosen Then
            backendChosen = True
            Backend = ChooseBackend(useGpu)
            LocalAi.Log?.Invoke("AI runs on: " & Backend)
            If useGpu AndAlso Not Backend.StartsWith("graphics") Then useGpu = False
        ElseIf Backend IsNot Nothing AndAlso Not Backend.StartsWith("graphics") Then
            useGpu = False
        End If
        Dim layers = 0
        Dim expertsInRam = False
        If useGpu Then
            ' all layers when the model fits; otherwise the share that fits (the rest runs on the processor)
            Dim free = vram - 1.2 - m.MmprojGB
            Dim total = Gguf.BlockCount(m.ModelPath)
            layers = If(free >= m.SizeGB, -1, CInt(Math.Floor(If(total > 0, total, 48) * Math.Max(0, free) / m.SizeGB)))
            ' a mixture-of-experts model that does not fit: everything on the card except the experts, which stay in RAM
            ' (much faster than splitting by layers, because only a few experts work for each word)
            If layers >= 0 AndAlso free >= 2.5 AndAlso Gguf.ExpertCount(m.ModelPath) > 0 Then layers = -1 : expertsInRam = True
        End If
        ' AI memory: as much text as the free memory holds (compressed to 8 bits), so long rulebooks fit whole
        Dim ctxTok = m.ContextTokens, compress = False
        Try
            Dim perTok = Gguf.KvBytesPerToken(m.ModelPath, True)
            Dim trained = Gguf.TrainedContext(m.ModelPath)
            If perTok > 0 Then
                Dim freeGB As Double
                If useGpu AndAlso layers = -1 Then
                    freeGB = vram - 1.2 - m.MmprojGB - If(expertsInRam, 2.5, m.SizeGB) - 0.6 ' 0.6 GB for the working buffers
                Else
                    freeGB = Math.Min(Hardware.RamGB() - m.SizeGB - m.MmprojGB - 6, 8)
                End If
                Dim cap = If(trained > 0, Math.Min(trained, 131072), 65536)
                If Not (useGpu AndAlso layers = -1) Then cap = Math.Min(cap, 65536) ' long texts are slow on the processor
                Dim fit = CInt(Math.Min(cap, Math.Floor(freeGB * 0.85 * 1073741824.0 / perTok)))
                fit -= fit Mod 4096
                ' always compressed (half the memory, very small quality cost); longer than the default when there is room
                ctxTok = Math.Max(m.ContextTokens, fit) : compress = True
            End If
        Catch
        End Try
        ' if the graphics card runs out of memory, try again with fewer layers on it (the rest runs on the processor)
        Dim tries = If(layers = 0, {0}, {layers, Math.Max(1, Gguf.BlockCount(m.ModelPath) \ 2), 0})
        Dim lastError As Exception = Nothing
        For Each l In tries
            Try
                Dim big = compress AndAlso l = layers
                ai = New LocalAi(m.ModelPath, m.MmprojPath, If(big, ctxTok, m.ContextTokens), l, expertsInRam AndAlso l = layers, big, If(big, m.ContextTokens, 0))
                LocalAi.Log?.Invoke("AI memory: " & ai.ContextTokens.ToString("N0") & " tokens (about " & (ai.ContextTokens * 3 \ 1000) & "k characters of rulebook and questions)" & If(ai.Compressed, ", compressed", "") & ".")
                If expertsInRam AndAlso l = layers Then LocalAi.Log?.Invoke("The AI's main part runs on the graphics card, its experts in RAM.")
                If l <> layers Then LocalAi.Log?.Invoke("The AI runs partly on the processor (" & If(l = 0, "all", "some") & " layers), because the graphics card memory is full.")
                Exit For
            Catch ex As Exception
                lastError = ex
            End Try
        Next
        If ai Is Nothing Then
            Throw New InvalidOperationException("The built-in AI could not start (" & Global.BoardGameStudio.Ai.Deepest(lastError) & "). " &
                If(useGpu, "Try Settings → AI → Runs on: Processor only, then restart the Studio. ", "") &
                "If the model file is damaged, delete its folder in 'models' and download it again.", lastError)
        End If
    End Sub

    ''' <summary>Picks and loads the llama.cpp files: the Vulkan build for graphics cards, else the best processor build.
    ''' The Vulkan files need the processor part (ggml-cpu.dll) too, which LLamaSharp ships in the processor folders, so
    ''' both are put together in data\ai-gpu. Every file is loaded here in dependency order, so Windows never has to
    ''' search for them (a missing file then gives a clear message instead of "type initializer … threw an exception").
    ''' Returns what was chosen, for the log.</summary>
    Friend Shared Function ChooseBackend(gpu As Boolean) As String
#If NETCOREAPP Then
        Dim nat = Path.Combine(AppSettings.AppDir, "runtimes", If(Runtime.InteropServices.RuntimeInformation.ProcessArchitecture = Runtime.InteropServices.Architecture.Arm64, "win-arm64", "win-x64"), "native")
        If Not Directory.Exists(nat) Then Return "development build (LLamaSharp chooses)"
        Dim cpuDirs As New List(Of String)
        If Runtime.Intrinsics.X86.Avx512F.IsSupported Then cpuDirs.Add("avx512")
        If Runtime.Intrinsics.X86.Avx2.IsSupported Then cpuDirs.Add("avx2")
        If Runtime.Intrinsics.X86.Avx.IsSupported Then cpuDirs.Add("avx")
        cpuDirs.Add("noavx") : cpuDirs.Add("")
        Dim cpu = cpuDirs.Select(Function(d) Path.Combine(nat, d)).FirstOrDefault(Function(d) File.Exists(Path.Combine(d, "llama.dll")) AndAlso File.Exists(Path.Combine(d, "ggml-cpu.dll")))
        Dim errors As New List(Of String)
        Dim vk As IntPtr
        If gpu AndAlso Not Runtime.InteropServices.NativeLibrary.TryLoad("vulkan-1.dll", vk) Then
            errors.Add("graphics card: Vulkan is not available (update the graphics card driver)")
            gpu = False
        End If
        If gpu AndAlso cpu IsNot Nothing AndAlso File.Exists(Path.Combine(nat, "vulkan", "llama.dll")) Then
            Try
                Dim gdir = Path.Combine(AppSettings.DataDir, "ai-gpu", Updater.CurrentVersion.ToString(3) & "-" & Path.GetFileName(cpu))
                If Not File.Exists(Path.Combine(gdir, "llama.dll")) Then
                    Directory.CreateDirectory(gdir)
                    For Each f In Directory.GetFiles(Path.Combine(nat, "vulkan")) : File.Copy(f, Path.Combine(gdir, Path.GetFileName(f)), True) : Next
                    File.Copy(Path.Combine(cpu, "ggml-cpu.dll"), Path.Combine(gdir, "ggml-cpu.dll"), True)
                End If
                Preload(gdir, {"ggml-base.dll", "ggml-cpu.dll", "ggml-vulkan.dll", "ggml.dll", "llama.dll", "mtmd.dll"})
                LLama.Native.NativeLibraryConfig.All.WithLibrary(Path.Combine(gdir, "llama.dll"), Path.Combine(gdir, "mtmd.dll"))
                Return "graphics card (Vulkan) + processor part from " & Path.GetFileName(cpu)
            Catch ex As Exception
                errors.Add("graphics card: " & ex.Message)
            End Try
        End If
        If cpu Is Nothing Then Throw New InvalidOperationException("The AI files are missing in " & nat & ". Download the Studio again.")
        Preload(cpu, {"ggml-base.dll", "ggml-cpu.dll", "ggml.dll", "llama.dll", "mtmd.dll"})
        LLama.Native.NativeLibraryConfig.All.WithLibrary(Path.Combine(cpu, "llama.dll"), Path.Combine(cpu, "mtmd.dll"))
        Return "processor (" & If(Path.GetFileName(cpu) = "", "basic", Path.GetFileName(cpu)) & ")" & If(errors.Count > 0, " — " & String.Join("; ", errors), "")
#Else
        Return "test build"
#End If
    End Function

#If NETCOREAPP Then
    ''' <summary>Loads the DLLs one by one from their folder. The Visual C++ runtime files they need ship next to
    ''' BoardGameStudio.exe, so the AI also works on PCs without the Visual C++ Redistributable.</summary>
    Private Shared Sub Preload(dir As String, files As String())
        For Each f In files
            Dim p = Path.Combine(dir, f)
            If Not File.Exists(p) Then Continue For
            Dim h As IntPtr
            If Not Runtime.InteropServices.NativeLibrary.TryLoad(p, h) Then
                Dim missing = New String() {"msvcp140.dll", "vcruntime140.dll", "vcruntime140_1.dll", "vcomp140.dll"}.
                    Where(Function(x) Not File.Exists(Path.Combine(AppSettings.AppDir, x))).ToList()
                Throw New InvalidOperationException("Windows could not load " & f & " from " & dir &
                    If(f = "ggml-vulkan.dll", " (the graphics card driver may be too old for Vulkan — update the driver)", "") &
                    If(missing.Count > 0, " (missing next to the Studio: " & String.Join(", ", missing) & " — install the Microsoft Visual C++ Redistributable x64)", "") & ".")
            End If
        Next
    End Sub
#End If

    Public Overrides ReadOnly Property Name As String
        Get
            Return Model.Title
        End Get
    End Property
    Public Overrides ReadOnly Property CanSee As Boolean
        Get
            Return ai.CanSee
        End Get
    End Property
    Public Overrides ReadOnly Property ContextChars As Integer
        Get
            Return If(ai IsNot Nothing, ai.ContextTokens, Model.ContextTokens) * 3
        End Get
    End Property

    Public Overrides Function AskAsync(system As String, user As String, schemaJson As String, imageFile As String,
                                       onToken As Action(Of String), ct As CancellationToken) As Task(Of String)
        Dim grammar As String = Nothing
        If schemaJson IsNot Nothing Then
            grammar = If(schemaJson.Trim() = "{}" OrElse schemaJson.Trim() = "", JsonGrammar.AnyObject, JsonGrammar.FromSchema(schemaJson))
        End If
        ' leave room for the answer (the answers themselves are never longer than ~12k tokens)
        Dim maxTok = Math.Max(512, Math.Min(12288, ai.ContextTokens \ 4 + 4096))
        Return Task.Run(Function() ai.AskAsync(system, user, grammar, imageFile, maxTok, onToken, ct), ct)
    End Function

    ''' <summary>Kept loaded between questions; only Ai.Unload frees it.</summary>
    Public Overrides Sub Dispose()
    End Sub
    Friend Sub RealDispose()
        ai.Dispose()
    End Sub
End Class

Public Class OllamaEngine
    Inherits AiEngine
    Private ReadOnly s As AppSettings
    Private ReadOnly cl As OllamaClient
    Private seeing As Boolean?

    Public Sub New(settings As AppSettings)
        s = settings
        cl = New OllamaClient(s.OllamaUrl)
        If s.OllamaModel = "" Then Throw New InvalidOperationException("Choose an Ollama model in Settings → AI.")
    End Sub
    Public Overrides ReadOnly Property Name As String
        Get
            Return "Ollama " & s.OllamaModel
        End Get
    End Property
    Public Overrides ReadOnly Property CanSee As Boolean
        Get
            If Not seeing.HasValue Then
                Try
                    seeing = cl.CanSee(s.OllamaModel).GetAwaiter().GetResult()
                Catch
                    seeing = False
                End Try
            End If
            Return seeing.Value
        End Get
    End Property
    Public Overrides ReadOnly Property ContextChars As Integer
        Get
            Return s.OllamaContext * 3
        End Get
    End Property
    Public Overrides Async Function AskAsync(system As String, user As String, schemaJson As String, imageFile As String,
                                             onToken As Action(Of String), ct As CancellationToken) As Task(Of String)
        If Not String.IsNullOrEmpty(imageFile) Then
            Return Await cl.Look(s.OllamaModel, If(system = "", "", system & vbLf & vbLf) & user, imageFile, schemaJson IsNot Nothing, ct)
        End If
        Return Await cl.Chat(s.OllamaModel, system, user, s.OllamaContext, schemaJson IsNot Nothing, onToken, ct)
    End Function
End Class

''' <summary>Optional online AI with the user's own API key: Anthropic Claude, or any OpenAI-compatible service.</summary>
Public Class OnlineEngine
    Inherits AiEngine
    Private ReadOnly s As AppSettings
    Private Shared ReadOnly http As New HttpClient() With {.Timeout = TimeSpan.FromMinutes(15)}

    Public Sub New(settings As AppSettings)
        s = settings
        If s.OnlineKey = "" Then Throw New InvalidOperationException("Paste your API key in Settings → AI → Online AI.")
    End Sub
    Private ReadOnly Property ModelName As String
        Get
            If s.OnlineModel <> "" Then Return s.OnlineModel
            Return If(s.OnlineProvider = "anthropic", "claude-sonnet-5-5", "gpt-4.1")
        End Get
    End Property
    Public Overrides ReadOnly Property Name As String
        Get
            Return "Online " & ModelName
        End Get
    End Property
    Public Overrides ReadOnly Property CanSee As Boolean
        Get
            Return True
        End Get
    End Property
    Public Overrides ReadOnly Property ContextChars As Integer
        Get
            Return 400000
        End Get
    End Property

    Public Overrides Async Function AskAsync(system As String, user As String, schemaJson As String, imageFile As String,
                                             onToken As Action(Of String), ct As CancellationToken) As Task(Of String)
        Dim sys = system
        If schemaJson IsNot Nothing Then
            sys &= vbLf & vbLf & "Answer with one valid JSON object only, no other text." &
                   If(schemaJson.Trim().Length > 2, vbLf & "It must follow this JSON Schema:" & vbLf & schemaJson, "")
        End If
        Dim img As String = Nothing, mime = "image/jpeg"
        If Not String.IsNullOrEmpty(imageFile) Then
            img = Convert.ToBase64String(File.ReadAllBytes(imageFile))
            Dim ext = Path.GetExtension(imageFile).ToLowerInvariant()
            mime = If(ext = ".png", "image/png", If(ext = ".webp", "image/webp", If(ext = ".gif", "image/gif", "image/jpeg")))
        End If
        Dim answer As String
        If s.OnlineProvider = "anthropic" Then
            Dim content As New List(Of Object)
            If img IsNot Nothing Then content.Add(Json.NewObj("type", "image", "source", Json.NewObj("type", "base64", "media_type", mime, "data", img)))
            content.Add(Json.NewObj("type", "text", "text", user))
            ' a long start (the rulebook) is cached by the service, so the next questions are cheaper and faster
            Dim sysPart As Object = sys
            If sys.Length > 4000 Then sysPart = New List(Of Object) From {Json.NewObj("type", "text", "text", sys, "cache_control", Json.NewObj("type", "ephemeral"))}
            Dim body = Json.NewObj("model", ModelName, "max_tokens", 32000.0, "system", sysPart,
                                   "messages", New List(Of Object) From {Json.NewObj("role", "user", "content", content)})
            Dim url = If(s.OnlineUrl <> "", s.OnlineUrl.TrimEnd("/"c), "https://api.anthropic.com") & "/v1/messages"
            Using req As New HttpRequestMessage(HttpMethod.Post, url)
                req.Headers.Add("x-api-key", s.OnlineKey)
                req.Headers.Add("anthropic-version", "2023-06-01")
                req.Content = New StringContent(Json.Stringify(body, False), Encoding.UTF8, "application/json")
                Using resp = Await http.SendAsync(req, ct)
                    Dim txt = Await resp.Content.ReadAsStringAsync()
                    If Not resp.IsSuccessStatusCode Then Throw New Exception("Online AI error " & CInt(resp.StatusCode) & ": " & Short1(txt))
                    Dim d = Json.Obj(Json.Parse(txt))
                    answer = String.Concat(Json.Arr(Json.GetV(d, "content")).Select(Function(c) Json.Str(Json.Obj(c), "text")))
                End Using
            End Using
        Else
            Dim content As New List(Of Object)
            content.Add(Json.NewObj("type", "text", "text", user))
            If img IsNot Nothing Then content.Add(Json.NewObj("type", "image_url", "image_url", Json.NewObj("url", "data:" & mime & ";base64," & img)))
            Dim body = Json.NewObj("model", ModelName,
                                   "messages", New List(Of Object) From {Json.NewObj("role", "system", "content", sys), Json.NewObj("role", "user", "content", content)})
            If schemaJson IsNot Nothing Then body("response_format") = Json.NewObj("type", "json_object")
            Dim url = If(s.OnlineUrl <> "", s.OnlineUrl.TrimEnd("/"c), "https://api.openai.com/v1") & "/chat/completions"
            Using req As New HttpRequestMessage(HttpMethod.Post, url)
                req.Headers.Authorization = New Headers.AuthenticationHeaderValue("Bearer", s.OnlineKey)
                req.Content = New StringContent(Json.Stringify(body, False), Encoding.UTF8, "application/json")
                Using resp = Await http.SendAsync(req, ct)
                    Dim txt = Await resp.Content.ReadAsStringAsync()
                    If Not resp.IsSuccessStatusCode Then Throw New Exception("Online AI error " & CInt(resp.StatusCode) & ": " & Short1(txt))
                    Dim d = Json.Obj(Json.Parse(txt))
                    Dim ch = Json.Obj(Json.Arr(Json.GetV(d, "choices"))(0))
                    answer = Json.Str(Json.Obj(Json.GetV(ch, "message")), "content")
                End Using
            End Using
        End If
        onToken?.Invoke(answer)
        Return answer
    End Function

    Private Shared Function Short1(t As String) As String
        Return If(t.Length > 300, t.Substring(0, 300) & "…", t)
    End Function
End Class

''' <summary>Reads the number of layers from a GGUF model file header.</summary>
Public NotInheritable Class Gguf
    Private Sub New()
    End Sub
    Public Shared Function BlockCount(file As String) As Integer
        Return ReadUInt(file, ".block_count")
    End Function

    ''' <summary>All number values of the model file's header (arrays give their largest value), plus the architecture name as "arch".</summary>
    Public Shared Function Numbers(file As String) As Dictionary(Of String, Double)
        Dim d As New Dictionary(Of String, Double)
        Try
            Using fs = IO.File.OpenRead(file), br As New BinaryReader(fs, Encoding.UTF8)
                If br.ReadUInt32() <> &H46554747UI Then Return d
                br.ReadUInt32() : br.ReadUInt64()
                Dim kvs = br.ReadUInt64()
                For i As ULong = 1 To Math.Min(kvs, 10000UL)
                    Dim key = Encoding.UTF8.GetString(br.ReadBytes(CInt(br.ReadUInt64())))
                    Dim t = br.ReadUInt32()
                    Select Case t
                        Case 4 : d(key) = br.ReadUInt32()
                        Case 5 : d(key) = br.ReadInt32()
                        Case 10 : d(key) = br.ReadUInt64()
                        Case 11 : d(key) = br.ReadInt64()
                        Case 8
                            Dim s = Encoding.UTF8.GetString(br.ReadBytes(CInt(br.ReadUInt64())))
                            If key = "general.architecture" Then d("arch:" & s) = 1
                        Case 9
                            Dim it = br.ReadUInt32(), n = br.ReadUInt64()
                            If (it = 4 OrElse it = 5) AndAlso n < 100000UL Then
                                Dim mx = 0.0
                                For j As ULong = 1 To n : mx = Math.Max(mx, If(it = 4, CDbl(br.ReadUInt32()), CDbl(br.ReadInt32()))) : Next
                                d(key) = mx
                            Else
                                For j As ULong = 1 To n : Skip(br, it) : Next
                            End If
                        Case Else : Skip(br, t)
                    End Select
                Next
            End Using
        Catch
        End Try
        Return d
    End Function

    ''' <summary>Bytes of AI memory (key/value cache) one token of text needs; 0 = unknown.
    ''' Qwen3.5/3.8 use attention in only every n-th layer (full_attention_interval), so they need far less.</summary>
    Public Shared Function KvBytesPerToken(file As String, compressed As Boolean) As Double
        Dim d = Numbers(file)
        Dim archKey = d.Keys.FirstOrDefault(Function(k) k.StartsWith("arch:"))
        If archKey Is Nothing Then Return 0
        Dim a = archKey.Substring(5)
        Dim g = Function(k As String, def As Double) If(d.ContainsKey(a & "." & k), d(a & "." & k), def)
        Dim layers = g("block_count", 0), heads = g("attention.head_count", 0), kv = g("attention.head_count_kv", heads)
        Dim emb = g("embedding_length", 0)
        Dim kl = g("attention.key_length", If(heads > 0, emb / heads, 0)), vl = g("attention.value_length", kl)
        Dim every = Math.Max(1, g("full_attention_interval", 1))
        If layers <= 0 OrElse kv <= 0 OrElse kl <= 0 Then Return 0
        Return Math.Ceiling(layers / every) * kv * (kl + vl) * If(compressed, 1.0625, 2.0)
    End Function

    ''' <summary>The longest text the model was trained for (0 = unknown).</summary>
    Public Shared Function TrainedContext(file As String) As Integer
        Dim d = Numbers(file)
        Dim k = d.Keys.FirstOrDefault(Function(x) x.EndsWith(".context_length"))
        Return If(k Is Nothing, 0, CInt(Math.Min(Integer.MaxValue, d(k))))
    End Function

    ''' <summary>Number of experts of a mixture-of-experts model (0 = a normal model).</summary>
    Public Shared Function ExpertCount(file As String) As Integer
        Return ReadUInt(file, ".expert_count")
    End Function

    Private Shared Function ReadUInt(file As String, suffix As String) As Integer
        Try
            Using fs = IO.File.OpenRead(file), br As New BinaryReader(fs, Encoding.UTF8)
                If br.ReadUInt32() <> &H46554747UI Then Return 0 ' "GGUF"
                br.ReadUInt32() : br.ReadUInt64()
                Dim kvs = br.ReadUInt64()
                For i As ULong = 1 To Math.Min(kvs, 10000UL)
                    Dim key = Encoding.UTF8.GetString(br.ReadBytes(CInt(br.ReadUInt64())))
                    Dim t = br.ReadUInt32()
                    If key.EndsWith(suffix) AndAlso (t = 4 OrElse t = 5) Then Return CInt(br.ReadUInt32())
                    Skip(br, t)
                Next
            End Using
        Catch
        End Try
        Return 0
    End Function
    Private Shared Sub Skip(br As BinaryReader, t As UInteger)
        Select Case t
            Case 0, 1, 7 : br.ReadByte()
            Case 2, 3 : br.ReadUInt16()
            Case 4, 5, 6 : br.ReadUInt32()
            Case 10, 11, 12 : br.ReadUInt64()
            Case 8 : br.BaseStream.Seek(CLng(br.ReadUInt64()), SeekOrigin.Current)
            Case 9
                Dim it = br.ReadUInt32()
                Dim n = br.ReadUInt64()
                For j As ULong = 1 To n : Skip(br, it) : Next
            Case Else : Throw New InvalidDataException()
        End Select
    End Sub
End Class
