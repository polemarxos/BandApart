Imports System.IO
Imports System.Threading
Imports System.Threading.Tasks
Imports Microsoft.ML.OnnxRuntime
Imports Microsoft.ML.OnnxRuntime.Tensors

''' <summary>
''' Splits a song. The song is cut into overlapping pieces, each piece goes through the network, and the results are
''' cross-faded together while they are written to disk, so memory use does not depend on the song's length.
''' </summary>
Public NotInheritable Class Separator
    Implements IDisposable

    Private Const N As Integer = 2048
    Private Const Bins As Integer = N \ 2 + 1

    Public ReadOnly Spec As ModelSpec
    Public ReadOnly OnGpu As Boolean
    Private ReadOnly _session As InferenceSession
    Private ReadOnly _fft As New Fft(N)
    Private ReadOnly _hann As Single() = Fft.Hann(N)
    Private ReadOnly Hop As Integer
    Private ReadOnly _frames As Integer
    Private ReadOnly _winSum As Single()
    Private ReadOnly _map As String = ""
    Private ReadOnly _bands As (First As Integer, Size As Integer)() = Bands

    ''' <param name="gpuIndex">DXGI adapter number, or -1 for the CPU.</param>
    Public Sub New(spec As ModelSpec, modelPath As String, gpuIndex As Integer)
        Me.Spec = spec
        Hop = spec.SpectrumHop
        OnGpu = gpuIndex >= 0
        If spec Is ModelSpec.VocalsBig Then modelPath = MapFor(modelPath)
        If spec.Id = "instrument" Then
            modelPath = Instrument.Prepare(modelPath)
            _map = modelPath
            _bands = InstrumentBands
        End If
        If OnGpu Then
            Try
                If spec.WholeOnGpu Then
                    ' made to run on the graphics card as a whole: first ask for exactly that
                    Try
                        _session = Open(modelPath, gpuIndex, True)
                        Log.Write(spec.Name & ": every step runs on the graphics card")
                    Catch ex As OnnxRuntimeException
                        Log.Write(spec.Name & ": not every step runs on the graphics card: " & ex.Message)
                    End Try
                End If
                If _session Is Nothing Then _session = Open(modelPath, gpuIndex, False)
            Catch ex As Exception When TypeOf ex IsNot FileNotFoundException
                Throw New GpuFailedException(ex.Message, ex)
            End Try
        Else
            _session = Open(modelPath, -1, False)
        End If
        If spec.Spectral Then
            _frames = spec.Chunk \ Hop + 1
            _winSum = New Single(spec.Chunk + N - 1) {}
            For f = 0 To _frames - 1
                For i = 0 To N - 1
                    _winSum(f * Hop + i) += _hann(i) * _hann(i)
                Next
            Next
        End If
    End Sub

    Private Shared Function Open(modelPath As String, gpuIndex As Integer, gpuOnly As Boolean) As InferenceSession
        Using so As New SessionOptions
            ' the arena keeps its largest size for good; without it the big model needs several GB less
            so.EnableCpuMemArena = False
            so.EnableMemoryPattern = False
            so.ExecutionMode = ExecutionMode.ORT_SEQUENTIAL
            so.AddFreeDimensionOverrideByName("batch_size", 1)
            so.LogSeverityLevel = OrtLoggingLevel.ORT_LOGGING_LEVEL_ERROR
            If gpuIndex >= 0 Then
                If gpuOnly Then so.AddSessionConfigEntry("session.disable_cpu_ep_fallback", "1")
                ' when DirectML joins the steps of these networks it calculates a * sigmoid(a) in place of a * sigmoid(b), and every
                ' result is wrong (seen with 1.24.4 in all of them, compared with the processor). One by one the steps are right.
                so.AddSessionConfigEntry("ep.dml.disable_graph_fusion", "1")
                so.AddFreeDimensionOverrideByName("frames", 862)      ' the instrument networks: DirectML wants to know all sizes before
                so.AppendExecutionProvider_DML(gpuIndex)
            Else
                ' leave one core free so that the computer stays responsive
                so.IntraOpNumThreads = Math.Max(1, If(Environment.ProcessorCount > 4, Environment.ProcessorCount - 1, Environment.ProcessorCount))
            End If
            Return New InferenceSession(modelPath, so)
        End Using
    End Function

    ''' <summary>
    ''' The published file of the big vocals model has thousands of steps that DirectML leaves to the processor, which made it
    ''' very slow. The app has its own description of the same network with plain steps and fixed sizes. It is written next
    ''' to the published file and reads the weights out of it.
    ''' </summary>
    Friend Shared Function MapFor(weights As String) As String
        If Not File.Exists(weights) Then Throw New FileNotFoundException(weights)
        Dim map = Path.Combine(Path.GetDirectoryName(weights), "vocals-big-map.onnx")
        Using src = GetType(Separator).Assembly.GetManifestResourceStream("vocals-big.onnx"), mem As New MemoryStream
            src.CopyTo(mem)
            Dim data = mem.ToArray()
            If Not File.Exists(map) OrElse Not File.ReadAllBytes(map).AsSpan().SequenceEqual(data) Then File.WriteAllBytes(map, data)
        End Using
        Return map
    End Function

    ''' <summary>Cross-fade weights of one piece.</summary>
    Public Shared Function MakeWindow(chunk As Integer, fade As Integer) As Single()
        Dim w(chunk - 1) As Single
        For i = 0 To chunk - 1
            Dim d = Math.Min(i, chunk - 1 - i) + 1
            w(i) = If(d >= fade, 1.0F, CSng(d / fade))
        Next
        Return w
    End Function

    ''' <summary>Writes the stems to the given files (index = StemKind; one file for a vocals-only network).</summary>
    Public Sub Run(songFile As String, outFiles As String(), progress As Action(Of Integer, Integer), ct As CancellationToken)
        Using src As New FloatReader(songFile)
            Dim total = src.Frames
            Dim made = Spec.Order.Length
            Dim mean As Single = 0, std As Single = 1
            If Spec.Level Then MeasureLevel(src, mean, std)

            Dim chunk = Spec.Chunk, hopLen = Spec.HopLength
            Dim win = MakeWindow(chunk, Spec.Fade)
            Dim acc(made * 2 - 1)() As Single
            For i = 0 To acc.Length - 1 : acc(i) = New Single(chunk - 1) {} : Next
            Dim weight(chunk - 1) As Single
            Dim left(chunk - 1) As Single, right(chunk - 1) As Single
            Dim writers(made - 1) As PcmWriter
            Try
                For i = 0 To made - 1 : writers(i) = New PcmWriter(outFiles(i)) : Next
                Dim count = Spec.ChunkCount(total)
                progress?.Invoke(0, count)
                For c = 0 To count - 1
                    ct.ThrowIfCancellationRequested()
                    Dim start = -CLng(Spec.LeadIn) + CLng(c) * hopLen
                    src.Read(start, left, right, chunk)
                    Dim silent = IsSilent(left) AndAlso IsSilent(right)
                    Dim out As Single()() = Nothing
                    If Not silent Then
                        Select Case Spec.Id
                            Case "vocals", "kara" : out = RunVocals(left, right, ct)
                            Case "vocals-big", "instrument" : out = RunBig(left, right, ct)
                            Case "drums" : out = RunDrums(left, right, ct)
                            Case Else : out = If(Spec.Spectral, RunSpectral(left, right, ct), RunWave(left, right, mean, std, ct))
                        End Select
                        If OnGpu AndAlso (HasBadNumbers(out) OrElse TooLoud(left, right, out)) Then Throw New GpuFailedException("The graphics card returned invalid numbers.", Nothing)
                    End If
                    Dim outCopy = out
                    If Not silent Then
                        Parallel.For(0, acc.Length, Sub(k)
                                                        Dim a = acc(k), o = outCopy(k)
                                                        For i = 0 To chunk - 1
                                                            a(i) += o(i) * win(i)
                                                        Next
                                                    End Sub)
                    End If
                    For i = 0 To chunk - 1 : weight(i) += win(i) : Next

                    ' the first part gets no more contributions: write it and move everything forward
                    Dim last = (c = count - 1)
                    Dim ready = If(last, chunk, hopLen)
                    Dim from = CInt(Math.Clamp(-start, 0L, CLng(ready)))
                    Dim upTo = CInt(Math.Clamp(total - start, 0L, CLng(ready)))
                    Parallel.For(0, made, Sub(k)
                                                     Dim l = acc(k * 2), r = acc(k * 2 + 1)
                                                     For i = from To upTo - 1
                                                         Dim g = 1.0F / weight(i)
                                                         l(i) *= g
                                                         r(i) *= g
                                                     Next
                                                     writers(k).Write(l, r, from, upTo - from)
                                                     Array.Copy(l, ready, l, 0, chunk - ready)
                                                     Array.Copy(r, ready, r, 0, chunk - ready)
                                                     Array.Clear(l, chunk - ready, ready)
                                                     Array.Clear(r, chunk - ready, ready)
                                                 End Sub)
                    Array.Copy(weight, ready, weight, 0, chunk - ready)
                    Array.Clear(weight, chunk - ready, ready)
                    progress?.Invoke(c + 1, count)
                Next
            Finally
                For Each w In writers : w?.Dispose() : Next
            End Try
        End Using
    End Sub

    Private Shared Function IsSilent(x() As Single) As Boolean
        For i = 0 To x.Length - 1
            If Math.Abs(x(i)) > 0.00001F Then Return False
        Next
        Return True
    End Function

    Private Shared Function HasBadNumbers(x As Single()()) As Boolean
        For Each a In x
            For i = 0 To a.Length - 1 Step 37
                If Not Single.IsFinite(a(i)) Then Return True
            Next
        Next
        Return False
    End Function

    ''' <summary>A part of a song cannot be several times louder than the song: then the numbers are wrong.</summary>
    Friend Shared Function TooLoud(left As Single(), right As Single(), out As Single()()) As Boolean
        Dim whole = Math.Max(0.003, Math.Max(Level(left), Level(right)))
        Return out.Any(Function(a) Level(a) > 3 * whole)
    End Function

    Private Shared Function Level(x As Single()) As Double
        Dim s As Double = 0
        For i = 0 To x.Length - 1 : s += CDbl(x(i)) * x(i) : Next
        Return Math.Sqrt(s / x.Length)
    End Function

    Private Shared Sub MeasureLevel(src As FloatReader, ByRef mean As Single, ByRef std As Single)
        Const block As Integer = 65536
        Dim l(block - 1) As Single, r(block - 1) As Single
        Dim sum As Double = 0, sq As Double = 0
        Dim p As Long = 0
        While p < src.Frames
            Dim cnt = CInt(Math.Min(block, src.Frames - p))
            src.Read(p, l, r, cnt)
            For i = 0 To cnt - 1
                Dim m = (CDbl(l(i)) + r(i)) * 0.5
                sum += m
                sq += m * m
            Next
            p += cnt
        End While
        Dim avg = sum / src.Frames
        mean = CSng(avg)
        std = CSng(Math.Sqrt(Math.Max(0, sq / src.Frames - avg * avg)))
        If std < 0.00001F Then std = 1
    End Sub

    ''' <summary>Runs the network. Cancelling stops it in the middle of a piece.</summary>
    Private Function Infer(inputs As List(Of NamedOnnxValue), ct As CancellationToken) As IDisposableReadOnlyCollection(Of DisposableNamedOnnxValue)
        Using ro As New RunOptions
            Using ct.Register(Sub() ro.Terminate = True)
                Try
                    Return _session.Run(inputs, _session.OutputNames, ro)
                Catch ex As OnnxRuntimeException
                    ct.ThrowIfCancellationRequested()
                    If OnGpu Then Throw New GpuFailedException(ex.Message, ex)
                    Throw
                End Try
            End Using
        End Using
    End Function

    ' ---------- Demucs: sound in, sound out ----------

    Private Function RunWave(left() As Single, right() As Single, mean As Single, std As Single, ct As CancellationToken) As Single()()
        Dim chunk = Spec.Chunk
        Dim x(chunk * 2 - 1) As Single
        For i = 0 To chunk - 1
            x(i) = (left(i) - mean) / std
            x(chunk + i) = (right(i) - mean) / std
        Next
        Dim res(Spec.Order.Length * 2 - 1)() As Single
        Using o = Infer(New List(Of NamedOnnxValue) From {NamedOnnxValue.CreateFromTensor("mix", New DenseTensor(Of Single)(x, {1, 2, chunk}))}, ct)
            Dim y = DirectCast(o.First().Value, DenseTensor(Of Single)).Buffer
            For s = 0 To Spec.Order.Length - 1
                For ch = 0 To 1
                    Dim a = y.Slice((s * 2 + ch) * chunk, chunk).ToArray()
                    For i = 0 To chunk - 1
                        a(i) = a(i) * std
                    Next
                    res(Spec.Order(s) * 2 + ch) = a
                Next
            Next
        End Using
        Return res
    End Function

    ' ---------- Kim Vocal 2 and KARA 2: spectrum in, spectrum out ----------

    Private Const VHop As Integer = 1024
    Private Const VFrames As Integer = 256
    Private _longFft As LongFft
    Private _longHann As Single()

    Private Function RunVocals(left() As Single, right() As Single, ct As CancellationToken) As Single()()
        Dim kara = Spec.Id = "kara"
        If _longFft Is Nothing Then
            _longFft = If(kara, New LongFft(5, 1024), New LongFft(15, 512))
            _longHann = Fft.Hann(_longFft.Size)
        End If
        Dim size = _longFft.Size, VBins = If(kara, 2048, 3072)
        ' these networks answer slightly too quietly
        Dim VLevel = If(kara, 1.065F, 1.009F)
        Dim len = left.Length
        ' channels: left real, left imaginary, right real, right imaginary; then [bin, frame]
        Dim x(4 * VBins * VFrames - 1) As Single
        Dim plane = VBins * VFrames
        Parallel.For(0, VFrames, Sub(f)
                                     Dim re(size - 1) As Single, im(size - 1) As Single
                                     Dim start = f * VHop - size \ 2
                                     For i = 0 To size - 1
                                         Dim p = start + i
                                         If p < 0 Then p = -p
                                         If p >= len Then p = 2 * len - 2 - p
                                         re(i) = left(p) * _longHann(i)
                                         im(i) = right(p) * _longHann(i)
                                     Next
                                     _longFft.Forward(re, im)
                                     ' the network was trained without the three lowest frequencies
                                     For b = 3 To VBins - 1
                                         Dim m = size - b, k = b * VFrames + f
                                         x(k) = (re(b) + re(m)) * 0.5F
                                         x(plane + k) = (im(b) - im(m)) * 0.5F
                                         x(2 * plane + k) = (im(b) + im(m)) * 0.5F
                                         x(3 * plane + k) = (re(m) - re(b)) * 0.5F
                                     Next
                                 End Sub)
        Dim y() As Single
        Using o = Infer(New List(Of NamedOnnxValue) From {NamedOnnxValue.CreateFromTensor("input", New DenseTensor(Of Single)(x, {1, 4, VBins, VFrames}))}, ct)
            y = DirectCast(o.First().Value, DenseTensor(Of Single)).Buffer.ToArray()
        End Using
        Dim ol(len + size - 1) As Single, orr(len + size - 1) As Single, sum(len + size - 1) As Single
        Const lanes As Integer = 8           ' frames 8 apart (8192 samples) do not overlap
        For lane = 0 To lanes - 1
            Dim first = lane
            Parallel.For(0, VFrames \ lanes, Sub(q)
                                                 Dim f = first + q * lanes
                                                 Dim re(size - 1) As Single, im(size - 1) As Single
                                                 re(0) = y(f) : im(0) = y(2 * plane + f)
                                                 For b = 1 To VBins - 1
                                                     Dim k = b * VFrames + f
                                                     Dim lr = y(k), li = y(plane + k), rr = y(2 * plane + k), ri = y(3 * plane + k)
                                                     re(b) = lr - ri
                                                     im(b) = li + rr
                                                     re(size - b) = lr + ri
                                                     im(size - b) = rr - li
                                                 Next
                                                 _longFft.Inverse(re, im)
                                                 Dim start = f * VHop
                                                 For i = 0 To size - 1
                                                     ol(start + i) += re(i) * _longHann(i)
                                                     orr(start + i) += im(i) * _longHann(i)
                                                     sum(start + i) += _longHann(i) * _longHann(i)
                                                 Next
                                             End Sub)
        Next
        Dim a(len - 1) As Single, c(len - 1) As Single
        For i = 0 To len - 1
            Dim w = sum(i + size \ 2)
            If w > 0.00001F Then
                a(i) = ol(i + size \ 2) / w * VLevel
                c(i) = orr(i + size \ 2) / w * VLevel
            End If
        Next
        Return {a, c}
    End Function

    ' ---------- DrumSep: spectrum in, spectra of the drums out ----------

    Private Function RunDrums(left() As Single, right() As Single, ct As CancellationToken) As Single()()
        Const used As Integer = 1024          ' without the highest frequency
        Dim t = _frames, plane = used * t
        Dim c(3)() As Single
        For i = 0 To 3 : c(i) = New Single(Bins * t - 1) {} : Next
        Stft(left, right, c(0), c(1), c(2), c(3))
        Dim x(4 * plane - 1) As Single
        For i = 0 To 3 : Array.Copy(c(i), 0, x, i * plane, plane) : Next
        Dim res(7)() As Single
        Using o = Infer(New List(Of NamedOnnxValue) From {NamedOnnxValue.CreateFromTensor("input", New DenseTensor(Of Single)(x, {1, 4, used, t}))}, ct)
            Dim y = DirectCast(o.First().Value, DenseTensor(Of Single)).Buffer
            For k = 0 To 3
                For i = 0 To 3 : Array.Clear(c(i)) : Next
                ' the network tells hi-hat, ride and crash apart; here they are one track
                For part = k To If(k = 3, 5, k)
                    For i = 0 To 3
                        Dim src = y.Slice((part * 4 + i) * plane, plane).Span, dst = c(i)
                        For j = 0 To plane - 1 : dst(j) += src(j) : Next
                    Next
                Next
                Istft(c(0), c(1), c(2), c(3), res(k * 2), res(k * 2 + 1))
            Next
        End Using
        Return res
    End Function

    ' ---------- Mel-RoFormer: spectrum in, complex masks for 60 overlapping bands out ----------

    ''' <summary>First frequency and size of each band.</summary>
    Friend Shared ReadOnly Bands As (First As Integer, Size As Integer)() = {
        (0, 7), (4, 6), (7, 6), (10, 6), (13, 6), (16, 6), (19, 6), (22, 6), (25, 6), (28, 6), (31, 6), (34, 6), (37, 6), (40, 6), (43, 6), (46, 7),
        (49, 7), (53, 7), (56, 9), (60, 9), (65, 9), (69, 10), (74, 10), (79, 11), (84, 13), (90, 13), (97, 13), (103, 15), (110, 16), (118, 17),
        (126, 19), (135, 20), (145, 20), (155, 22), (165, 24), (177, 26), (189, 28), (203, 29), (217, 31), (232, 33), (248, 36), (265, 39),
        (284, 41), (304, 44), (325, 47), (348, 50), (372, 54), (398, 57), (426, 61), (455, 66), (487, 71), (521, 76), (558, 80), (597, 86),
        (638, 93), (683, 99), (731, 105), (782, 113), (836, 122), (895, 130)}

    ''' <summary>The networks for one instrument: 62 bands next to each other.</summary>
    Friend Shared ReadOnly InstrumentBands As (First As Integer, Size As Integer)() = MakeBands(
        Enumerable.Repeat(2, 24).Concat(Enumerable.Repeat(4, 12)).Concat(Enumerable.Repeat(12, 8)).Concat(Enumerable.Repeat(24, 8)).Concat(Enumerable.Repeat(48, 8)).Concat({128, 129}))

    Private Shared Function MakeBands(sizes As IEnumerable(Of Integer)) As (First As Integer, Size As Integer)()
        Dim at = 0, res As New List(Of (First As Integer, Size As Integer))
        For Each s In sizes : res.Add((at, s)) : at += s : Next
        Return res.ToArray()
    End Function

    Private Function RunBig(left() As Single, right() As Single, ct As CancellationToken) As Single()()
        Dim t = _frames, width = _bands.Sum(Function(b) b.Size) * 4
        Dim lr(Bins * t - 1) As Single, li(Bins * t - 1) As Single, rr(Bins * t - 1) As Single, ri(Bins * t - 1) As Single
        Stft(left, right, lr, li, rr, ri)
        Dim x(t * width - 1) As Single
        Parallel.For(0, t, Sub(f)
                               Dim p = f * width
                               For Each band In _bands
                                   For b = band.First To band.First + band.Size - 1
                                       Dim k = b * t + f
                                       x(p) = lr(k) : x(p + 1) = li(k) : x(p + 2) = rr(k) : x(p + 3) = ri(k)
                                       p += 4
                                   Next
                               Next
                           End Sub)
        Dim mask() As Single
        Using o = Infer(New List(Of NamedOnnxValue) From {NamedOnnxValue.CreateFromTensor("x", New DenseTensor(Of Single)(x, {1, t, width}))}, ct)
            mask = DirectCast(o.First().Value, DenseTensor(Of Single)).Buffer.ToArray()
        End Using
        ' where bands overlap, the average of their masks counts
        Dim times(Bins - 1) As Integer
        For Each band In _bands
            For b = band.First To band.First + band.Size - 1 : times(b) += 1 : Next
        Next
        Parallel.For(0, t, Sub(f)
                               Dim sum(Bins * 4 - 1) As Single
                               Dim p = f * width
                               For Each band In _bands
                                   For j = band.First * 4 To (band.First + band.Size) * 4 - 1
                                       sum(j) += mask(p)
                                       p += 1
                                   Next
                               Next
                               For b = 0 To Bins - 1
                                   Dim k = b * t + f, g = 1.0F / times(b)
                                   Dim mr = sum(b * 4) * g, mi = sum(b * 4 + 1) * g, a = lr(k), c = li(k)
                                   lr(k) = a * mr - c * mi
                                   li(k) = a * mi + c * mr
                                   mr = sum(b * 4 + 2) * g : mi = sum(b * 4 + 3) * g : a = rr(k) : c = ri(k)
                                   rr(k) = a * mr - c * mi
                                   ri(k) = a * mi + c * mr
                               Next
                           End Sub)
        Dim res(1)() As Single
        Istft(lr, li, rr, ri, res(0), res(1))
        Return res
    End Function

    ' ---------- BS-RoFormer: spectrum in, spectrum (or masks) out ----------

    Private Function RunSpectral(left() As Single, right() As Single, ct As CancellationToken) As Single()()
        Dim t = _frames
        ' spectra of both channels: [bin * frames + frame]
        Dim lr(Bins * t - 1) As Single, li(Bins * t - 1) As Single, rr(Bins * t - 1) As Single, ri(Bins * t - 1) As Single
        Stft(left, right, lr, li, rr, ri)
        Dim res(Stems.Count * 2 - 1)() As Single

        If Spec.Id = "sw13" Then
            ' one matrix with four rows per frequency; the network returns complex masks
            Dim x(Bins * 4 * t - 1) As Single
            For b = 0 To Bins - 1
                Array.Copy(lr, b * t, x, (b * 4) * t, t)
                Array.Copy(li, b * t, x, (b * 4 + 1) * t, t)
                Array.Copy(rr, b * t, x, (b * 4 + 2) * t, t)
                Array.Copy(ri, b * t, x, (b * 4 + 3) * t, t)
            Next
            Using o = Infer(New List(Of NamedOnnxValue) From {NamedOnnxValue.CreateFromTensor("stft_chunk", New DenseTensor(Of Single)(x, {Bins * 4, t}))}, ct)
                Dim mem = DirectCast(o.First().Value, DenseTensor(Of Single)).Buffer
                For s = 0 To Stems.Count - 1
                    Dim stem = s
                    Dim ol(Bins * t - 1) As Single, oli(Bins * t - 1) As Single, orr(Bins * t - 1) As Single, ori(Bins * t - 1) As Single
                    Parallel.For(1, Bins, Sub(b)
                                              Dim m = mem.Span
                                              Dim r0 = ((b * 4) * Stems.Count + stem) * t
                                              Dim r1 = ((b * 4 + 1) * Stems.Count + stem) * t
                                              Dim r2 = ((b * 4 + 2) * Stems.Count + stem) * t
                                              Dim r3 = ((b * 4 + 3) * Stems.Count + stem) * t
                                              For f = 0 To t - 1
                                                  Dim k = b * t + f
                                                  Dim mr = m(r0 + f), mi = m(r1 + f)
                                                  ol(k) = lr(k) * mr - li(k) * mi
                                                  oli(k) = lr(k) * mi + li(k) * mr
                                                  mr = m(r2 + f) : mi = m(r3 + f)
                                                  orr(k) = rr(k) * mr - ri(k) * mi
                                                  ori(k) = rr(k) * mi + ri(k) * mr
                                              Next
                                          End Sub)
                    Istft(ol, oli, orr, ori, res(Spec.Order(s) * 2), res(Spec.Order(s) * 2 + 1))
                Next
            End Using
        Else
            Dim xr(Bins * t * 2 - 1) As Single, xi(Bins * t * 2 - 1) As Single
            Array.Copy(lr, 0, xr, 0, Bins * t) : Array.Copy(rr, 0, xr, Bins * t, Bins * t)
            Array.Copy(li, 0, xi, 0, Bins * t) : Array.Copy(ri, 0, xi, Bins * t, Bins * t)
            Dim dims = {1, 2, Bins, t}
            Using o = Infer(New List(Of NamedOnnxValue) From {
                                NamedOnnxValue.CreateFromTensor("spec_real", New DenseTensor(Of Single)(xr, dims)),
                                NamedOnnxValue.CreateFromTensor("spec_imag", New DenseTensor(Of Single)(xi, dims))}, ct)
                Dim yr = DirectCast(o.First(Function(v) v.Name = "out_spec_real").Value, DenseTensor(Of Single)).Buffer
                Dim yi = DirectCast(o.First(Function(v) v.Name = "out_spec_imag").Value, DenseTensor(Of Single)).Buffer
                Dim size = Bins * t
                For s = 0 To Stems.Count - 1
                    Dim a = yr.Slice(s * 2 * size, size).ToArray(), b = yi.Slice(s * 2 * size, size).ToArray()
                    Dim c = yr.Slice((s * 2 + 1) * size, size).ToArray(), d = yi.Slice((s * 2 + 1) * size, size).ToArray()
                    ' no constant offset in the result
                    Array.Clear(a, 0, t) : Array.Clear(b, 0, t) : Array.Clear(c, 0, t) : Array.Clear(d, 0, t)
                    Istft(a, b, c, d, res(Spec.Order(s) * 2), res(Spec.Order(s) * 2 + 1))
                Next
            End Using
        End If
        Return res
    End Function

    ''' <summary>Both channels go through one complex transform (left = real part, right = imaginary part).</summary>
    Friend Sub Stft(left() As Single, right() As Single, lr() As Single, li() As Single, rr() As Single, ri() As Single)
        Dim len = left.Length, t = _frames
        Parallel.For(0, t, Sub(f)
                               Dim re(N - 1) As Single, im(N - 1) As Single
                               Dim start = f * Hop - N \ 2
                               For i = 0 To N - 1
                                   Dim p = start + i
                                   If p < 0 Then p = -p
                                   If p >= len Then p = 2 * len - 2 - p
                                   re(i) = left(p) * _hann(i)
                                   im(i) = right(p) * _hann(i)
                               Next
                               _fft.Forward(re, im)
                               For b = 0 To Bins - 1
                                   Dim m = (N - b) And (N - 1)
                                   Dim k = b * t + f
                                   lr(k) = (re(b) + re(m)) * 0.5F
                                   li(k) = (im(b) - im(m)) * 0.5F
                                   rr(k) = (im(b) + im(m)) * 0.5F
                                   ri(k) = (re(m) - re(b)) * 0.5F
                               Next
                           End Sub)
    End Sub

    Friend Sub Istft(lr() As Single, li() As Single, rr() As Single, ri() As Single, ByRef left() As Single, ByRef right() As Single)
        Dim t = _frames, len = Spec.Chunk
        Dim ol(len + N - 1) As Single, orr(len + N - 1) As Single
        ' frames that are N apart never overlap, so these passes can each run in parallel
        Dim lanes = (N + Hop - 1) \ Hop
        For lane = 0 To lanes - 1
            Dim first = lane
            Parallel.For(0, (t - lane + lanes - 1) \ lanes,
                Sub(q)
                    Dim f = first + q * lanes
                    Dim re(N - 1) As Single, im(N - 1) As Single
                    For b = 0 To Bins - 1
                        Dim k = b * t + f
                        re(b) = lr(k) - ri(k)
                        im(b) = li(k) + rr(k)
                        If b > 0 AndAlso b < Bins - 1 Then
                            re(N - b) = lr(k) + ri(k)
                            im(N - b) = rr(k) - li(k)
                        End If
                    Next
                    ' the first and the middle bin of a real signal have no imaginary part
                    re(0) = lr(f) : im(0) = rr(f)
                    Dim ny = (Bins - 1) * t + f
                    re(N \ 2) = lr(ny) : im(N \ 2) = rr(ny)
                    _fft.Inverse(re, im)
                    Dim start = f * Hop
                    For i = 0 To N - 1
                        ol(start + i) += re(i) * _hann(i)
                        orr(start + i) += im(i) * _hann(i)
                    Next
                End Sub)
        Next
        Dim a(len - 1) As Single, c(len - 1) As Single
        For i = 0 To len - 1
            Dim w = _winSum(i + N \ 2)
            If w > 0.00000001F Then
                a(i) = ol(i + N \ 2) / w
                c(i) = orr(i + N \ 2) / w
            End If
        Next
        left = a
        right = c
    End Sub

    Public Sub Dispose() Implements IDisposable.Dispose
        _session?.Dispose()
        If _map <> "" Then Instrument.Forget(_map)
    End Sub
End Class
