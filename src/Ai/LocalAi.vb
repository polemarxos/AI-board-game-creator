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
''' <summary>The question (or the question with its answer) does not fit in the AI's memory.</summary>
''' <summary>The graphics card has no room for the AI's working memory: the AI is loaded again with less on the card.</summary>
Public Class AiMemoryException
    Inherits InvalidOperationException
    Public Sub New(inner As Exception)
        MyBase.New("The graphics card has no room for the AI's working memory", inner)
    End Sub
End Class

Public Class AiTooLongException
    Inherits InvalidOperationException
    Public ReadOnly QuestionTokens, MemoryTokens As Integer
    Public Sub New(question As Integer, memory As Integer, Optional answerCut As Boolean = False)
        MyBase.New(If(answerCut, "The AI's answer did not fit in its memory", "The question is too long for the AI's memory") &
                   " (" & question.ToString("N0") & " of " & memory.ToString("N0") & " tokens used by the question). " &
                   "A model with more memory (Settings → AI), an online AI, or a shorter task helps.")
        QuestionTokens = question : MemoryTokens = memory
    End Sub
End Class

Public Class LocalAi
    Implements IDisposable

    Private ReadOnly weights As LLamaWeights
    ' the picture reader is loaded the first time a picture question comes (text-only work never needs its memory)
    Private vision As MtmdWeights
    Private ReadOnly visionFile As String
    Private visionFailed As Boolean
    Private ReadOnly mp As ModelParams
    Private ReadOnly gate As New SemaphoreSlim(1, 1)
    Public ReadOnly ContextTokens As Integer
    ''' <summary>True when the AI memory (key/value cache) is compressed to 8 bits.</summary>
    Public ReadOnly Compressed As Boolean
    Public ReadOnly ModelFile As String

    Public Shared Log As Action(Of String)
    ''' <summary>Told what the AI is about to do with the graphics card: if the program dies inside the AI library (a
    ''' crash .NET cannot catch), the next start can say what it was doing (see Crash.vb).</summary>
    Public Shared Crumb As Action(Of String)
    ''' <summary>Graphics card memory the working memory took in the start test (0 = not known).</summary>
    Private workGB As Double
    ''' <summary>Working memory was cut after the graphics card was too full.</summary>
    Private tight As Boolean = SafeMode
    ''' <summary>Safer memory: smaller working buffers and no guessing ahead (set after an AI crash, or in Settings).</summary>
    Public Shared SafeMode As Boolean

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
            .BatchSize = If(SafeMode, 512UI, 1024UI), .UBatchSize = If(SafeMode, 256UI, 512UI),
            .FlashAttention = Nothing}
        If SafeMode Then specOff = True
        ' mixture-of-experts: keep the expert weights in RAM (like llama.cpp --override-tensor "ffn_.*_exps=CPU")
        If expertsInRam Then mp.TensorBufferOverrides.Add(New LLama.Abstractions.TensorBufferOverride("\.ffn_(up|down|gate|gate_up)_exps", "CPU"))
        ' compressed AI memory (8-bit key/value cache): about half the memory, so twice as much rulebook fits
        If compressMemory Then
            mp.TypeK = GGMLType.GGML_TYPE_Q8_0 : mp.TypeV = GGMLType.GGML_TYPE_Q8_0 : mp.FlashAttention = True
        End If
        weights = LLamaWeights.LoadFromFile(mp)
        ' make sure the memory for this much text can really be made — the same kind the questions use later (two text
        ' slots, snapshots for guessing ahead), so a card that is too full is found now and not in the middle of a build;
        ' otherwise go back to the plain, smaller one
        Try
            Crumb?.Invoke("testing the AI's memory (" & contextTokens & " tokens)")
            ' how much of the graphics card the working memory takes (checked again before it is made for real)
            Dim before = If(mp.GpuLayerCount <> 0, Hardware.GpuMemoryUsedGB(), -1)
            Using test = weights.CreateContext(CacheParams())
                Dim after = If(before >= 0, Hardware.GpuMemoryUsedGB(), -1)
                If before >= 0 AndAlso after > before Then workGB = after - before
            End Using
        Catch ex As Exception When compressMemory OrElse fallbackTokens > 0
            Log?.Invoke("AI: the large memory could not be made (" & ex.Message & "); using " & If(fallbackTokens > 0, fallbackTokens, contextTokens) & " tokens.")
            mp.TypeK = Nothing : mp.TypeV = Nothing : mp.FlashAttention = Nothing
            If fallbackTokens > 0 Then mp.ContextSize = CUInt(fallbackTokens) : Me.ContextTokens = fallbackTokens
            Crumb?.Invoke("testing the AI's smaller memory (" & Me.ContextTokens & " tokens)")
            Using test = weights.CreateContext(CacheParams())
            End Using
        End Try
        Crumb?.Invoke("")
        Compressed = mp.TypeK IsNot Nothing
        If Not String.IsNullOrEmpty(mmprojFile) AndAlso File.Exists(mmprojFile) Then visionFile = mmprojFile
        ' BGS_LOAD_VISION=1: load it at once (the old way)
        If Environment.GetEnvironmentVariable("BGS_LOAD_VISION") = "1" Then LoadVision()
    End Sub

    Private Sub LoadVision()
        If vision IsNot Nothing OrElse visionFailed OrElse visionFile Is Nothing Then Return
        Try
            vision = MtmdWeights.LoadFromFile(visionFile, weights, MtmdContextParams.Default())
            Log?.Invoke("AI: the picture reader is loaded.")
        Catch ex As Exception
            visionFailed = True
            Log?.Invoke("The picture reader could not be loaded (" & ex.Message & "); pictures will not be named.")
        End Try
    End Sub

    ''' <summary>Frees the picture reader's memory (it loads again by itself when a picture question comes).</summary>
    Public Sub FreePictureReader()
        gate.Wait()
        Try
            If vision IsNot Nothing Then vision.Dispose() : vision = Nothing : Log?.Invoke("AI: the picture reader is put away until the next picture.")
        Finally
            gate.Release()
        End Try
    End Sub

    Public ReadOnly Property CanSee As Boolean
        Get
            Return visionFile IsNot Nothing AndAlso Not visionFailed
        End Get
    End Property

    ''' <summary>One question, one answer (no chat history). grammar = GBNF text that forces the answer's shape
    ''' (see JsonGrammar), Nothing = free text. imageFile = a picture to look at (needs the vision file).</summary>
    Public Async Function AskAsync(system As String, user As String, grammar As String, imageFile As String, maxTokens As Integer,
                                   onToken As Action(Of String), ct As CancellationToken) As Task(Of String)
        Dim work = AskInnerAsync(system, user, grammar, imageFile, maxTokens, onToken, ct)
        If Not ct.CanBeCanceled Then Return Await work
        ' Stop answers at once: reading a long text is done in big native steps that cannot be interrupted (on a slow PC a
        ' step can take a minute). That step finishes in the background; it keeps the AI busy (the gate) until then, so
        ' no other question uses the same memory meanwhile.
        Dim stopped As New TaskCompletionSource(Of Boolean)(TaskCreationOptions.RunContinuationsAsynchronously)
        Using ct.Register(Sub() stopped.TrySetResult(True))
            If Await Task.WhenAny(work, stopped.Task) IsNot work Then
                Dim ignore = work.ContinueWith(Sub(t) If t.Exception IsNot Nothing Then t.Exception.Handle(Function(x) True), TaskScheduler.Default)
                Throw New OperationCanceledException(ct)
            End If
        End Using
        Return Await work
    End Function

    Private Async Function AskInnerAsync(system As String, user As String, grammar As String, imageFile As String, maxTokens As Integer,
                                         onToken As Action(Of String), ct As CancellationToken) As Task(Of String)
        Await gate.WaitAsync(ct)
        Try
            ' text questions: keep what the AI already read (the system part, e.g. the whole rulebook) between questions
            If String.IsNullOrEmpty(imageFile) AndAlso Not cacheBroken Then
                ' up to two tries: guessing ahead needs extra memory snapshots that some graphics drivers do not handle,
                ' so after a failure it is tried once more without guessing before reading everything each time
                For attempt = 1 To 2
                    Dim failure As Exception = Nothing
                    Try
                        ' while the AI answers, a crash notice can say so (and turn on the safer memory at the next start)
                        Crumb?.Invoke("answering a question")
                        Dim res = Await Task.Run(Function() AskCached(system, user, grammar, maxTokens, onToken, ct), ct)
                        Crumb?.Invoke("")
                        Return res
                    Catch e As OperationCanceledException
                        Crumb?.Invoke("")
                        DropCache() : Throw
                    Catch e As AiTooLongException
                        Crumb?.Invoke("")
                        Throw ' the question itself is too long: reading it the other way would not help
                    Catch e As AiMemoryException
                        Throw ' the engine loads the AI again with less on the graphics card
                    Catch e As Exception
                        failure = e
                    End Try
                    DropCache()
                    If attempt = 1 AndAlso Not specOff Then
                        specOff = True
                        Log?.Invoke("AI: guessing ahead did not work here (" & failure.Message & "); trying again without it.")
                        Continue For
                    End If
                    Log?.Invoke("AI: reusing the read text did not work (" & failure.Message & "); reading everything each time instead.")
                    cacheBroken = True
                    Exit For
                Next
            Else
                DropCache() ' free its memory for the picture question
            End If
            If Not String.IsNullOrEmpty(imageFile) Then LoadVision()
            Crumb?.Invoke(If(String.IsNullOrEmpty(imageFile), "making the AI's memory for a question", "making the AI's memory for a picture"))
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
                ' the question and the answer must both fit in the AI's memory
                If String.IsNullOrEmpty(imageFile) Then
                    Dim used = context.Tokenize(prompt, False, True).Length
                    maxTokens = Math.Min(maxTokens, ContextTokens - used - 8)
                    If maxTokens < 256 Then Throw New AiTooLongException(used, ContextTokens)
                End If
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

    ' ---- guessing ahead (speculative decoding by prompt lookup) ----
    Private Const DraftMax As Integer = 6
    Private specOff As Boolean = Environment.GetEnvironmentVariable("BGS_NO_GUESSING") = "1"
    ''' <summary>How many guessed words were checked and how many the AI agreed with (for tests and the log).</summary>
    Public GuessedTotal, GuessedRight As Integer

    ' llama_get_memory is private in LLamaSharp; the removal that reports failure (llama_memory_seq_rm) is public
    Private Shared getMemory As Func(Of SafeLLamaContextHandle, IntPtr)

    ''' <summary>Removes the words from position p on; False when the memory cannot do that (then nothing was removed).</summary>
    Private Shared Function TakeBack(h As SafeLLamaContextHandle, seq As LLamaSeqId, p As Integer) As Boolean
        If getMemory Is Nothing Then
            Dim mi = GetType(SafeLLamaContextHandle).GetMethod("llama_get_memory", Reflection.BindingFlags.NonPublic Or Reflection.BindingFlags.Static)
            If mi Is Nothing Then Return False
            getMemory = CType([Delegate].CreateDelegate(GetType(Func(Of SafeLLamaContextHandle, IntPtr)), mi), Func(Of SafeLLamaContextHandle, IntPtr))
        End If
        Return NativeApi.llama_memory_seq_rm(getMemory(h), seq, CType(p, LLamaPos), CType(-1, LLamaPos))
    End Function

    Private Shared Function Gram(a As Integer, b As Integer, c As Integer) As Long
        Return (CLng(a) << 42) Xor (CLng(b) << 21) Xor CLng(c)
    End Function

    ''' <summary>Checks once that words can be taken back out of this context's memory (needed for guessing ahead).</summary>
    Private Shared Function CanTakeBack(ctx As LLamaContext) As Boolean
        Try
            Dim h = ctx.NativeHandle
            Dim toks = ctx.Tokenize("one two three four five six", False, True)
            Dim b As New LLamaBatch()
            Dim s1 As LLamaSeqId = CType(1, LLamaSeqId)
            For i = 0 To toks.Length - 1 : b.Add(toks(i), CType(i, LLamaPos), s1, i = toks.Length - 1) : Next
            If ctx.Decode(b) <> DecodeResult.Ok Then Return False
            Dim ok = TakeBack(h, s1, toks.Length - 2)
            h.MemoryClear(True)
            Return ok
        Catch
            Return False
        End Try
    End Function

    ''' <summary>The memory the text questions use: two text slots (the kept rulebook and the question) and, when
    ''' guessing ahead is on, a few snapshots of the running state so guessed words can be taken back.</summary>
    Private Function CacheParams() As ModelParams
        Dim cp As New ModelParams(ModelFile) With {.ContextSize = mp.ContextSize, .BatchSize = mp.BatchSize, .UBatchSize = mp.UBatchSize,
                                                   .FlashAttention = mp.FlashAttention, .SeqMax = 2, .KVUnified = True,
                                                   .TypeK = mp.TypeK, .TypeV = mp.TypeV, .GpuLayerCount = mp.GpuLayerCount}
        If Not specOff Then cp.RecurrentRollbackSnapshots = CUInt(DraftMax + 1)
        For Each o In mp.TensorBufferOverrides : cp.TensorBufferOverrides.Add(o) : Next ' MoE experts stay in RAM here too
        If tight Then cp.BatchSize = Math.Min(cp.BatchSize, 256UI) : cp.UBatchSize = Math.Min(cp.UBatchSize, 128UI)
        Return cp
    End Function

    Private Sub DropCache()
        cacheCtx?.Dispose()
        cacheCtx = Nothing
        cachedStart = Nothing
    End Sub

    Private Function AskCached(system As String, user As String, grammar As String, maxTokens As Integer,
                               onToken As Action(Of String), ct As CancellationToken) As String
        If cacheCtx Is Nothing Then
            Crumb?.Invoke("making the AI's reading memory (" & ContextTokens & " tokens)")
            ' is there still room on the card? (other programs may have grown; the picture reader may not be freed yet)
            If workGB > 0 AndAlso mp.GpuLayerCount <> 0 Then
                Dim freeNow As Func(Of Double) = Function()
                                                     Dim used = Hardware.GpuMemoryUsedGB(), total = Hardware.VramGB()
                                                     Return If(used < 0 OrElse total <= 0, 99, total - used)
                                                 End Function
                Dim f = freeNow()
                If f < workGB + 0.4 Then
                    Threading.Thread.Sleep(3000) : GC.Collect() : GC.WaitForPendingFinalizers()
                    f = freeNow()
                End If
                If f < workGB + 0.4 Then
                    Crumb?.Invoke("")
                    Throw New AiMemoryException(New Exception("the graphics card has " & f.ToString("0.0") & " GB free, the working memory needs about " & (workGB + 0.4).ToString("0.0") & " GB"))
                End If
            End If
            Try
                cacheCtx = weights.CreateContext(CacheParams())
            Catch ex As Exception
                ' the graphics card is too full for the reading memory. A second try on the same full card can end the
                ' program inside the graphics driver, so the AI is loaded again with less on the card instead (AiMemoryException).
                Crumb?.Invoke("")
                Throw New AiMemoryException(ex)
            End Try
            cachedStart = Nothing
            If Not specOff AndAlso Not CanTakeBack(cacheCtx) Then
                specOff = True
                Log?.Invoke("AI: guessing ahead is not possible with this model; writing word by word.")
            End If
        End If
        Dim ctx = cacheCtx
        Dim h = ctx.NativeHandle
        Dim startText = "<|im_start|>system" & vbLf & system & "<|im_end|>" & vbLf
        Dim restText = "<|im_start|>user" & vbLf & user & "<|im_end|>" & vbLf &
                       "<|im_start|>assistant" & vbLf & "<think>" & vbLf & vbLf & "</think>" & vbLf & vbLf
        Dim tStart = ctx.Tokenize(startText, False, True)
        Dim tRest = ctx.Tokenize(restText, False, True)
        If tStart.Length + tRest.Length + 256 > ContextTokens Then Throw New AiTooLongException(tStart.Length + tRest.Length, ContextTokens)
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
                ' Guessing ahead (speculative decoding by prompt lookup): the answers copy a lot from the question
                ' (card names, rule texts, JSON keys), so after the last few words the next ones are often found in the
                ' text already. The guesses are checked all together in one step; the AI's own choice is still made
                ' for every word (with the same randomness and the JSON grammar), and only guesses it agrees with are
                ' kept — the answer is the same as without guessing, just faster.
                Dim hist As New List(Of Integer)(tStart.Length + tRest.Length + 4096)
                Dim grams As New Dictionary(Of Long, Integer)
                Dim addHist = Sub(t As Integer)
                                  hist.Add(t)
                                  Dim j = hist.Count - 1
                                  If j >= 3 Then grams(Gram(hist(j - 3), hist(j - 2), hist(j - 1))) = j ' the 3 words before position j
                              End Sub
                For Each t In tStart : addHist(CInt(t)) : Next
                For Each t In tRest : addHist(CInt(t)) : Next
                Dim emitted = 0, done = False
                Dim emit = Function(t As LLamaToken) As Boolean
                               ' returns False when the answer is finished
                               If t.IsEndOfGeneration(weights.NativeHandle) Then Return False
                               decoder.Add(t)
                               Dim piece = decoder.Read()
                               sb.Append(piece)
                               onToken?.Invoke(piece)
                               addHist(CInt(t))
                               emitted += 1
                               If piece.Contains("<") AndAlso (sb.ToString().Contains("<|im_end|>") OrElse sb.ToString().Contains("<|im_start|>")) Then Return False
                               Return emitted < Math.Max(16, maxTokens)
                           End Function
                Dim tok = pipe.Sample(h, batch.TokenCount - 1)
                While Not done
                    ct.ThrowIfCancellationRequested()
                    If Not emit(tok) Then Exit While
                    ' guesses: what followed the same 3 words earlier in the text
                    Dim drafts As New List(Of Integer)
                    If Not specOff AndAlso hist.Count >= 3 Then
                        Dim at As Integer
                        If grams.TryGetValue(Gram(hist(hist.Count - 3), hist(hist.Count - 2), hist(hist.Count - 1)), at) Then
                            For d = at To Math.Min(hist.Count - 1, at + DraftMax - 1) : drafts.Add(hist(d)) : Next
                        End If
                    End If
                    If pos + 1 + drafts.Count >= ContextTokens Then drafts.Clear()
                    If pos + 1 >= ContextTokens Then Throw New AiTooLongException(tStart.Length + tRest.Length, ContextTokens, True)
                    batch.Clear()
                    batch.Add(tok, CType(pos, LLamaPos), s1, True)
                    For d = 0 To drafts.Count - 1
                        batch.Add(CType(drafts(d), LLamaToken), CType(pos + 1 + d, LLamaPos), s1, True)
                    Next
                    Dim r = ctx.Decode(batch)
                    If r <> DecodeResult.Ok Then Throw New InvalidOperationException("decode " & r.ToString())
                    Dim accepted = 0
                    For i = 0 To drafts.Count
                        Dim s2 = pipe.Sample(h, i)
                        If i < drafts.Count AndAlso CInt(s2) = drafts(i) Then
                            accepted += 1
                            If Not emit(s2) Then done = True : Exit For
                        Else
                            tok = s2 ' the AI's own next word (the remaining guesses are dropped)
                            Exit For
                        End If
                    Next
                    GuessedTotal += drafts.Count : GuessedRight += accepted
                    pos += 1 + accepted
                    If accepted < drafts.Count Then
                        ' take the wrong guesses back out of the AI's memory
                        If Not TakeBack(h, s1, pos) Then
                            specOff = True
                            Throw New InvalidOperationException("the guessed words could not be taken back")
                        End If
                    End If
                End While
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
        ' an answer that was stopped may still be finishing its last native step: wait for it before freeing the memory
        Dim got = gate.Wait(TimeSpan.FromMinutes(3))
        DropCache()
        vision?.Dispose()
        weights?.Dispose()
    End Sub
End Class
