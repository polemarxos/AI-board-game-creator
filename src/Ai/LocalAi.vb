Option Strict On
Option Infer On
Imports System.IO
Imports System.Text
Imports System.Threading
Imports System.Threading.Tasks
Imports System.Linq
Imports LLama
Imports LLama.Common
Imports LLama.Native
Imports LLama.Sampling

''' <summary>The AI that runs inside the Studio (llama.cpp through LLamaSharp). No Ollama, no internet after the
''' model is downloaded. Qwen3.5 models also read pictures through their "mmproj" file.</summary>
Public Class LocalAi
    Implements IDisposable

    Private ReadOnly weights As LLamaWeights
    Private ReadOnly vision As MtmdWeights
    Private ReadOnly mp As ModelParams
    Private ReadOnly gate As New SemaphoreSlim(1, 1)
    Public ReadOnly ContextTokens As Integer
    ''' <summary>True when the AI memory (key/value cache) is compressed to 8 bits.</summary>
    Public ReadOnly Compressed As Boolean
    Public ReadOnly ModelFile As String

    Public Shared Log As Action(Of String)

    Shared Sub New()
        ' quiet llama.cpp; only errors go to our log
        Try
            NativeLibraryConfig.All.WithLogCallback(Sub(level, message)
                                                         If level = LLamaLogLevel.Error AndAlso Log IsNot Nothing Then Log("AI: " & message.Trim())
                                                     End Sub)
        Catch
        End Try
    End Sub

    ''' <summary>Loads the model. gpuLayers: -1 = as many as fit (all), 0 = only the processor.</summary>
    Public Sub New(modelFile As String, mmprojFile As String, contextTokens As Integer, gpuLayers As Integer, Optional expertsInRam As Boolean = False,
                   Optional compressMemory As Boolean = False, Optional fallbackTokens As Integer = 0)
        Me.ModelFile = modelFile
        Me.ContextTokens = contextTokens
        cacheBroken = Environment.GetEnvironmentVariable("BGS_NO_PROMPT_CACHE") = "1" ' escape hatch: read everything each time
        mp = New ModelParams(modelFile) With {
            .ContextSize = CUInt(contextTokens),
            .GpuLayerCount = If(gpuLayers < 0, 999, gpuLayers),
            .BatchSize = 1024, .UBatchSize = 512,
            .FlashAttention = Nothing}
        ' mixture-of-experts: keep the expert weights in RAM (like llama.cpp --override-tensor "ffn_.*_exps=CPU")
        If expertsInRam Then mp.TensorBufferOverrides.Add(New LLama.Abstractions.TensorBufferOverride("\.ffn_(up|down|gate|gate_up)_exps", "CPU"))
        ' compressed AI memory (8-bit key/value cache): about half the memory, so twice as much rulebook fits
        If compressMemory Then
            mp.TypeK = GGMLType.GGML_TYPE_Q8_0 : mp.TypeV = GGMLType.GGML_TYPE_Q8_0 : mp.FlashAttention = True
        End If
        weights = LLamaWeights.LoadFromFile(mp)
        ' make sure the memory for this much text can really be made; otherwise go back to the plain, smaller one
        Try
            Using test = weights.CreateContext(mp)
            End Using
        Catch ex As Exception When compressMemory OrElse fallbackTokens > 0
            Log?.Invoke("AI: the large memory could not be made (" & ex.Message & "); using " & If(fallbackTokens > 0, fallbackTokens, contextTokens) & " tokens.")
            mp.TypeK = Nothing : mp.TypeV = Nothing : mp.FlashAttention = Nothing
            If fallbackTokens > 0 Then mp.ContextSize = CUInt(fallbackTokens) : Me.ContextTokens = fallbackTokens
            Using test = weights.CreateContext(mp)
            End Using
        End Try
        Compressed = mp.TypeK IsNot Nothing
        If Not String.IsNullOrEmpty(mmprojFile) AndAlso File.Exists(mmprojFile) Then
            Try
                vision = MtmdWeights.LoadFromFile(mmprojFile, weights, MtmdContextParams.Default())
            Catch ex As Exception
                Log?.Invoke("The picture reader could not be loaded (" & ex.Message & "); pictures will not be named.")
            End Try
        End If
    End Sub

    Public ReadOnly Property CanSee As Boolean
        Get
            Return vision IsNot Nothing
        End Get
    End Property

    ''' <summary>One question, one answer (no chat history). grammar = GBNF text that forces the answer's shape
    ''' (see JsonGrammar), Nothing = free text. imageFile = a picture to look at (needs the vision file).</summary>
    Public Async Function AskAsync(system As String, user As String, grammar As String, imageFile As String, maxTokens As Integer,
                                   onToken As Action(Of String), ct As CancellationToken) As Task(Of String)
        Await gate.WaitAsync(ct)
        Try
            ' text questions: keep what the AI already read (the system part, e.g. the whole rulebook) between questions
            If String.IsNullOrEmpty(imageFile) AndAlso Not cacheBroken Then
                Try
                    Return Await Task.Run(Function() AskCached(system, user, grammar, maxTokens, onToken, ct), ct)
                Catch e As OperationCanceledException
                    DropCache() : Throw
                Catch e As Exception
                    Log?.Invoke("AI: reusing the read text did not work (" & e.Message & "); reading everything each time instead.")
                    cacheBroken = True
                    DropCache()
                End Try
            Else
                DropCache() ' free its memory for the picture question
            End If
            Using context = weights.CreateContext(mp)
                Dim ex = If(vision IsNot Nothing, New InteractiveExecutor(context, vision), New InteractiveExecutor(context))
                Dim u = user
                If Not String.IsNullOrEmpty(imageFile) Then
                    If vision Is Nothing Then Throw New InvalidOperationException("This model cannot look at pictures.")
                    Dim marker = NativeApi.MtmdDefaultMarker()
                    u = marker & vbLf & user
                    ex.Embeds.Add(vision.LoadMedia(imageFile))
                End If
                ' Qwen3.5 chat format, with the "thinking" part left empty (answers come straight away)
                Dim prompt = "<|im_start|>system" & vbLf & system & "<|im_end|>" & vbLf &
                             "<|im_start|>user" & vbLf & u & "<|im_end|>" & vbLf &
                             "<|im_start|>assistant" & vbLf & "<think>" & vbLf & vbLf & "</think>" & vbLf & vbLf
                Dim pipe As New DefaultSamplingPipeline() With {.Temperature = 0.3F, .TopP = 0.9F, .TopK = 40, .RepeatPenalty = 1.05F,
                                                                .Grammar = If(String.IsNullOrEmpty(grammar), Nothing, New Grammar(grammar, "root"))}
                Dim ip As New InferenceParams() With {.MaxTokens = Math.Max(16, maxTokens), .SamplingPipeline = pipe,
                                                      .AntiPrompts = New List(Of String) From {"<|im_end|>", "<|im_start|>"}}
                Dim sb As New StringBuilder()
                ' (Visual Basic has no "Await For Each": walk the async stream by hand)
                Dim en = ex.InferAsync(prompt, ip, ct).GetAsyncEnumerator(ct)
                Dim failure As Exception = Nothing
                Try
                    While Await en.MoveNextAsync()
                        sb.Append(en.Current)
                        onToken?.Invoke(en.Current)
                    End While
                Catch e As Exception
                    failure = e
                End Try
                Await en.DisposeAsync()
                If failure IsNot Nothing Then Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(failure).Throw()
                Dim s = sb.ToString()
                For Each stopText In {"<|im_end|>", "<|im_start|>"}
                    Dim k = s.IndexOf(stopText, StringComparison.Ordinal)
                    If k >= 0 Then s = s.Substring(0, k)
                Next
                Return s.Trim()
            End Using
        Finally
            gate.Release()
        End Try
    End Function

    ' ===================== text questions with a kept start (prompt cache) =====================
    ' Sequence 0 keeps the start of the prompt (system part) the AI has already read. Each question copies it to
    ' sequence 1, reads only the new part and writes the answer there; sequence 1 is cleared afterwards.
    ' (A copy is used instead of cutting the memory back, because Qwen3.5/3.8 also keep a running state that cannot be cut.)
    Private cacheCtx As LLamaContext
    Private cachedStart As LLamaToken()
    Private cacheBroken As Boolean
    ''' <summary>How many tokens of the last question were reused (for tests and the log).</summary>
    Public LastReused As Integer

    Private Sub DropCache()
        cacheCtx?.Dispose()
        cacheCtx = Nothing
        cachedStart = Nothing
    End Sub

    Private Function AskCached(system As String, user As String, grammar As String, maxTokens As Integer,
                               onToken As Action(Of String), ct As CancellationToken) As String
        If cacheCtx Is Nothing Then
            Dim cp As New ModelParams(ModelFile) With {.ContextSize = mp.ContextSize, .BatchSize = mp.BatchSize, .UBatchSize = mp.UBatchSize,
                                                       .FlashAttention = mp.FlashAttention, .SeqMax = 2, .KVUnified = True}
            cacheCtx = weights.CreateContext(cp)
            cachedStart = Nothing
        End If
        Dim ctx = cacheCtx
        Dim h = ctx.NativeHandle
        Dim startText = "<|im_start|>system" & vbLf & system & "<|im_end|>" & vbLf
        Dim restText = "<|im_start|>user" & vbLf & user & "<|im_end|>" & vbLf &
                       "<|im_start|>assistant" & vbLf & "<think>" & vbLf & vbLf & "</think>" & vbLf & vbLf
        Dim tStart = ctx.Tokenize(startText, False, True)
        Dim tRest = ctx.Tokenize(restText, False, True)
        If tStart.Length + tRest.Length + 16 > ContextTokens Then Throw New InvalidOperationException("The question is longer than the AI's memory (" & ContextTokens & " tokens).")
        Dim s0 As LLamaSeqId = CType(0, LLamaSeqId), s1 As LLamaSeqId = CType(1, LLamaSeqId)
        Dim batch As New LLamaBatch()
        Dim feed = Sub(toks As LLamaToken(), first As Integer, seq As LLamaSeqId, lastLogits As Boolean)
                       Dim size = CInt(mp.BatchSize)
                       For i = 0 To toks.Length - 1 Step size
                           ct.ThrowIfCancellationRequested()
                           batch.Clear()
                           Dim n = Math.Min(size, toks.Length - i)
                           For j = 0 To n - 1
                               batch.Add(toks(i + j), CType(first + i + j, LLamaPos), seq, lastLogits AndAlso i + j = toks.Length - 1)
                           Next
                           Dim r = ctx.Decode(batch)
                           If r <> DecodeResult.Ok Then Throw New InvalidOperationException("decode " & r.ToString())
                       Next
                   End Sub
        ' read the start only when it changed
        If cachedStart Is Nothing OrElse Not cachedStart.SequenceEqual(tStart) Then
            h.MemoryClear(True)
            cachedStart = Nothing
            feed(tStart, 0, s0, False)
            cachedStart = tStart
            LastReused = 0
        Else
            LastReused = tStart.Length
        End If
        h.MemorySequenceRemove(s1, CType(-1, LLamaPos), CType(-1, LLamaPos))
        h.MemorySequenceCopy(s0, s1, CType(-1, LLamaPos), CType(-1, LLamaPos))
        Dim sb As New StringBuilder()
        Try
            feed(tRest, tStart.Length, s1, True)
            Using pipe As New DefaultSamplingPipeline() With {.Temperature = 0.3F, .TopP = 0.9F, .TopK = 40, .RepeatPenalty = 1.05F,
                                                               .Grammar = If(String.IsNullOrEmpty(grammar), Nothing, New Grammar(grammar, "root"))}
                Dim decoder As New StreamingTokenDecoder(ctx)
                Dim pos = tStart.Length + tRest.Length
                Dim logitIndex = batch.TokenCount - 1
                For k = 1 To Math.Max(16, maxTokens)
                    ct.ThrowIfCancellationRequested()
                    Dim tok = pipe.Sample(h, logitIndex)
                    If tok.IsEndOfGeneration(weights.NativeHandle) Then Exit For
                    decoder.Add(tok)
                    Dim piece = decoder.Read()
                    sb.Append(piece)
                    onToken?.Invoke(piece)
                    If sb.ToString().Contains("<|im_end|>") OrElse sb.ToString().Contains("<|im_start|>") Then Exit For
                    batch.Clear()
                    batch.Add(tok, CType(pos, LLamaPos), s1, True)
                    pos += 1
                    If pos >= ContextTokens Then Exit For
                    Dim r = ctx.Decode(batch)
                    If r <> DecodeResult.Ok Then Throw New InvalidOperationException("decode " & r.ToString())
                    logitIndex = 0
                Next
            End Using
        Finally
            h.MemorySequenceRemove(s1, CType(-1, LLamaPos), CType(-1, LLamaPos))
        End Try
        Dim s = sb.ToString()
        For Each stopText In {"<|im_end|>", "<|im_start|>"}
            Dim k = s.IndexOf(stopText, StringComparison.Ordinal)
            If k >= 0 Then s = s.Substring(0, k)
        Next
        Return s.Trim()
    End Function

    Public Sub Dispose() Implements IDisposable.Dispose
        DropCache()
        vision?.Dispose()
        weights?.Dispose()
    End Sub
End Class
