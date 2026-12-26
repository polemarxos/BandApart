Imports System.IO
Imports System.Threading
Imports Microsoft.ML.OnnxRuntime
Imports Microsoft.ML.OnnxRuntime.Tensors

''' <summary>
''' Writes down which notes an instrument plays. Piano, guitar and the rest: the small network Basic Pitch by Spotify (Apache 2.0,
''' part of the app), several notes at once. Bass: the same, one note at a time. Vocals: the pitch of the voice, cut into notes.
''' Drums: the hits, by where in the spectrum they are.
''' </summary>
Public Module Transcriber
    Private Const Window As Integer = 43844, Hop As Integer = 256, Keep As Integer = 142, Edge As Integer = 15
    Private Const Frame As Double = 256.0 / 22050
    Private Const Lowest As Integer = 21, Keys As Integer = 88

    ''' <summary>amount: −1 only the clear notes, 0 normal, 1 also the faint ones.</summary>
    Public Function Find(song As Song, track As Integer, amount As Integer, progress As Action(Of Double), ct As CancellationToken) As List(Of NoteEvent)
        If ScoreMaker.IsDrum(track) Then Return Drums(song, amount, ct)
        Dim x = Mono(song.TrackFile(track))
        progress?.Invoke(0.05)
        Dim active(,) As Single = Nothing, onset(,) As Single = Nothing
        Network(x, active, onset, Sub(v) progress?.Invoke(0.05 + v * 0.8), ct)
        Quiet(x, active, onset)
        Select Case track
            Case StemKind.Vocals, Stems.Backing, Stems.Recording
                Return Sung(Voice.FollowPitch(x, ct), onset, Analyzer.MajorOf(song.Analysis.Key), amount)
            Case StemKind.Bass
                Return OneAtATime(active, onset, 28, 64, 0.3 - amount * 0.08)
            Case Else
                Return Several(active, onset, If(track = StemKind.Guitar, 40, 28), If(track = StemKind.Guitar, 88, 104), If(track = StemKind.Other, 0.7, 0.55) - amount * 0.15, 0.35 - amount * 0.08, track = StemKind.Other, ct)
        End Select
    End Function

    Private Function Mono(file As String) As Single()
        Dim frames As Integer
        Using r As New PcmReader(file) : frames = CInt(Math.Min(r.Frames, 20L * 60 * Pcm.Rate)) : End Using
        Dim l() As Single = Nothing, rr() As Single = Nothing
        SongEditor.ReadPart(file, 0, frames, l, rr)
        For i = 0 To l.Length - 1 : l(i) = (l(i) + rr(i)) * 0.5F : Next
        Return l
    End Function

    ''' <summary>44.1 -> 22.05 kHz; what would be too high for that is filtered out first.</summary>
    Private Function Half(x As Single()) As Single()
        Const reach As Integer = 31
        Dim h(reach * 2) As Double
        For i = -reach To reach
            Dim s = If(i = 0, 0.48, Math.Sin(Math.PI * 0.48 * i) / (Math.PI * i))
            h(i + reach) = s * (0.54 + 0.46 * Math.Cos(Math.PI * i / reach))
        Next
        Dim y(Math.Max(0, x.Length \ 2 - 1)) As Single
        Parallel.For(0, y.Length, Sub(i)
                                      Dim sum = 0.0, c = i * 2
                                      For k = Math.Max(0, c - reach) To Math.Min(x.Length - 1, c + reach) : sum += x(k) * h(k - c + reach) : Next
                                      y(i) = CSng(sum)
                                  End Sub)
        Return y
    End Function

    Private Sub Network(x As Single(), ByRef active As Single(,), ByRef onset As Single(,), progress As Action(Of Double), ct As CancellationToken)
        Dim y = Half(x), total = y.Length \ Hop + 1
        Dim f(total - 1, Keys - 1) As Single, o(total - 1, Keys - 1) As Single
        Dim model As Byte()
        Using src = GetType(ScoreMaker).Assembly.GetManifestResourceStream("notes.onnx"), m As New MemoryStream
            src.CopyTo(m)
            model = m.ToArray()
        End Using
        Engines.UseOnnx()
        Using so As New SessionOptions
            so.EnableCpuMemArena = False
            so.LogSeverityLevel = OrtLoggingLevel.ORT_LOGGING_LEVEL_ERROR
            so.IntraOpNumThreads = Math.Clamp(Environment.ProcessorCount - 1, 1, 4)
            Using s As New InferenceSession(model, so)
                Dim name = s.InputMetadata.Keys.First()
                For at = 0 To total - 1 Step Keep
                    ct.ThrowIfCancellationRequested()
                    Dim part(Window - 1) As Single, from = (at - Edge) * Hop
                    For i = Math.Max(0, -from) To Window - 1
                        If from + i >= y.Length Then Exit For
                        part(i) = y(from + i)
                    Next
                    Using res = s.Run({NamedOnnxValue.CreateFromTensor(name, New DenseTensor(Of Single)(part, {1, Window, 1}))})
                        ' output 1 = sounding notes, output 2 = beginnings
                        Dim a = DirectCast(res.First(Function(v) v.Name.EndsWith(":1")).Value, DenseTensor(Of Single)).Buffer.Span
                        Dim b = DirectCast(res.First(Function(v) v.Name.EndsWith(":2")).Value, DenseTensor(Of Single)).Buffer.Span
                        For t As Integer = 0 To Math.Min(Keep, total - at) - 1
                            For k = 0 To Keys - 1
                                f(at + t, k) = a((t + Edge) * Keys + k)
                                o(at + t, k) = b((t + Edge) * Keys + k)
                            Next
                        Next
                    End Using
                    progress?.Invoke(Math.Min(1, (at + Keep) / total))
                Next
            End Using
        End Using
        active = f : onset = o
    End Sub

    ''' <summary>Where the track is almost silent there is only what separation left of the other instruments.</summary>
    Private Sub Quiet(x As Single(), active As Single(,), onset As Single(,))
        Dim n = active.GetLength(0), level(n - 1) As Double
        For t As Integer = 0 To n - 1
            Dim sum = 0.0, c = 0
            For i = Math.Max(0, t * 512 - 1024) To Math.Min(x.Length - 1, t * 512 + 1023) : sum += x(i) * x(i) : c += 1 : Next
            level(t) = Math.Sqrt(sum / Math.Max(1, c))
        Next
        Dim floor = Math.Max(0.0004, level.OrderBy(Function(v) v).ElementAt(CInt((n - 1) * 0.95)) * 0.035)
        For t As Integer = 0 To n - 1
            If level(t) >= floor Then Continue For
            For k = 0 To Keys - 1 : active(t, k) = 0 : onset(t, k) = 0 : Next
        Next
    End Sub

    Private Function Strength(active As Single(,), from As Integer, upTo As Integer, k As Integer) As Double
        Dim sum = 0.0
        For t As Integer = from To upTo - 1 : sum += active(t, k) : Next
        Return Math.Clamp(sum / Math.Max(1, upTo - from), 0, 1)
    End Function

    ''' <summary>Strings and organs come in slowly: the note begins where the rise began.</summary>
    Private Function Swell(active As Single(,), at As Integer, k As Integer) As Integer
        Dim i = at
        While i > 0 AndAlso at - i < 14 AndAlso active(i - 1, k) > 0.08 AndAlso active(i - 1, k) < active(i, k) : i -= 1 : End While
        Return i
    End Function

    ''' <summary>Chords: every clear beginning is a note that lasts as long as the network hears it.</summary>
    Private Function Several(active As Single(,), onset As Single(,), low As Integer, high As Integer, begin As Double, hold As Double, slow As Boolean, ct As CancellationToken) As List(Of NoteEvent)
        Dim n = active.GetLength(0), a = low - Lowest, b = high - Lowest, res As New List(Of NoteEvent)
        ' sudden rises count as beginnings too
        Dim rise(n - 1, Keys - 1) As Single, mostRise = 0.0F, mostOnset = 0.0F
        For t As Integer = 2 To n - 1
            For k = a To b
                rise(t, k) = Math.Max(0, Math.Min(active(t, k) - active(t - 1, k), active(t, k) - active(t - 2, k)))
                mostRise = Math.Max(mostRise, rise(t, k)) : mostOnset = Math.Max(mostOnset, onset(t, k))
            Next
        Next
        If mostRise <= 0 Then Return res
        Dim start(n - 1, Keys - 1) As Single, rest = DirectCast(active.Clone(), Single(,))
        For t As Integer = 0 To n - 1
            For k = a To b : start(t, k) = Math.Max(onset(t, k), rise(t, k) * mostOnset / mostRise) : Next
        Next
        Dim take = Sub(from As Integer, upTo As Integer, k As Integer)
                       For t As Integer = from To upTo - 1
                           For j = Math.Max(0, k - 1) To Math.Min(Keys - 1, k + 1) : rest(t, j) = 0 : Next
                       Next
                   End Sub
        Const patience As Integer = 11, shortest As Integer = 8
        For t As Integer = n - 2 To 1 Step -1
            If (t And 1023) = 0 Then ct.ThrowIfCancellationRequested()
            For k = a To b
                If start(t, k) < begin OrElse start(t, k) <= start(t - 1, k) OrElse start(t, k) <= start(t + 1, k) Then Continue For
                Dim i = t + 1, below = 0
                While i < n - 1 AndAlso below < patience
                    below = If(rest(i, k) < hold, below + 1, 0)
                    i += 1
                End While
                i -= below
                If i - t <= shortest Then Continue For
                take(t, i, k)
                res.Add(New NoteEvent With {.Start = If(slow, Swell(active, t, k), t) * Frame, .Finish = i * Frame, .Pitch = k + Lowest, .Strength = Strength(active, t, i, k)})
            Next
        Next
        ' long notes whose beginning was not clear
        For k = a To b
            Dim t = 0
            While t < n
                If rest(t, k) < hold + 0.1 Then t += 1 : Continue While
                Dim i = t, below = 0
                While i < n - 1 AndAlso below < patience
                    below = If(rest(i, k) < hold, below + 1, 0)
                    i += 1
                End While
                i -= below
                Dim loudest = 0.0F
                For j = t To Math.Max(t, i - 1) : loudest = Math.Max(loudest, rest(j, k)) : Next
                If i - t > shortest * 2 AndAlso loudest >= Math.Max(0.5, hold + 0.15) Then
                    res.Add(New NoteEvent With {.Start = If(slow, Swell(active, t, k), t) * Frame, .Finish = i * Frame, .Pitch = k + Lowest, .Strength = Strength(active, t, i, k)})
                    take(t, i, k)
                End If
                t = Math.Max(i, t) + 1
            End While
        Next
        Return res.OrderBy(Function(q) q.Start).ToList()
    End Function

    ''' <summary>Cheapest way through the song with one state for silence (0) and one for every note.</summary>
    Private Function Path_(count As Integer, states As Integer, cost As Func(Of Integer, Integer, Double), change As Double) As Integer()
        Dim d(states - 1) As Double, from(count - 1, states - 1) As Short
        For s = 0 To states - 1 : d(s) = cost(0, s) : Next
        For t As Integer = 1 To count - 1
            Dim best = 0
            For s = 1 To states - 1
                If d(s) < d(best) Then best = s
            Next
            Dim other = d(best) + change
            For s = 0 To states - 1
                If other < d(s) Then
                    from(t, s) = CShort(best) : d(s) = other
                Else
                    from(t, s) = CShort(s)
                End If
                d(s) += cost(t, s)
            Next
        Next
        Dim res(count - 1) As Integer
        res(count - 1) = Array.IndexOf(d, d.Min())
        For t As Integer = count - 1 To 1 Step -1 : res(t - 1) = from(t, res(t)) : Next
        Return res
    End Function

    ''' <summary>Pieces of the path become notes; a clear new beginning in the middle makes two of one.</summary>
    Private Sub Cut(path As Integer(), low As Integer, onset As Func(Of Integer, Integer, Double), split As Double, gap As Integer, shortest As Integer, add As Action(Of Integer, Integer, Integer))
        Dim t = 0
        While t < path.Length
            Dim e = t
            While e < path.Length AndAlso path(e) = path(t) : e += 1 : End While
            If path(t) > 0 Then
                Dim pitch = path(t) - 1 + low, from = t
                For i = t + 3 To e - 4
                    Dim v = onset(i, pitch)
                    If v < split OrElse v < onset(i - 1, pitch) OrElse v <= onset(i + 1, pitch) OrElse i - from < gap Then Continue For
                    If i - from >= shortest Then add(from, i, pitch)
                    from = i
                Next
                If e - from >= shortest Then add(from, e, pitch)
            End If
            t = e
        End While
    End Sub

    Private Function OneAtATime(active As Single(,), onset As Single(,), low As Integer, high As Integer, silence As Double) As List(Of NoteEvent)
        Dim n = active.GetLength(0), a = low - Lowest, res As New List(Of NoteEvent)
        ' the overtones of a string look like notes one octave, a twelfth and two octaves higher
        Dim cost = Function(t As Integer, s As Integer) As Double
                       If s = 0 Then Return -silence
                       Dim k = a + s - 1, v As Double = active(t, k)
                       If s > 12 Then v -= 0.6 * active(t, k - 12)
                       If s > 19 Then v = Math.Min(v, active(t, k) - 0.4 * active(t, k - 19))
                       If s > 24 Then v = Math.Min(v, active(t, k) - 0.3 * active(t, k - 24))
                       Return -Math.Max(0, v)
                   End Function
        Dim path = Path_(n, high - low + 2, cost, 0.6)
        Cut(path, low, Function(t, p) onset(t, p - Lowest), 0.6, 6, 5,
            Sub(f, e, p) res.Add(New NoteEvent With {.Start = f * Frame, .Finish = e * Frame, .Pitch = p, .Strength = Strength(active, f, e, p - Lowest)}))
        Return res
    End Function

    ''' <summary>The voice slides and trembles: it gets the note it stays closest to, a little sooner one of the key.</summary>
    Private Function Sung(pitch As Double(), onset As Single(,), major As Integer, amount As Integer) As List(Of NoteEvent)
        Dim res As New List(Of NoteEvent)
        If pitch.Length < 10 Then Return res
        Const low As Integer = 36, count As Integer = 61
        Dim inKey = Function(p As Integer) major < 0 OrElse {0, 2, 4, 5, 7, 9, 11}.Contains(((p - major) Mod 12 + 12) Mod 12)
        Dim odd = Enumerable.Range(0, count).Select(Function(s) If(s = 0 OrElse inKey(low + s - 1), 0, 0.25)).ToArray()
        Dim cost = Function(t As Integer, s As Integer) As Double
                       If Double.IsNaN(pitch(t)) Then Return If(s = 0, 0, 1.9)
                       If s = 0 Then Return 4
                       Dim d = pitch(t) - (low + s - 1)
                       Return Math.Min(d * d * 1.7, 8) + odd(s)
                   End Function
        Dim path = Path_(pitch.Length, count, cost, 6 - amount * 1.5)
        Dim at = Function(t As Integer, p As Integer) As Double
                     Dim i = CInt(t * Singing.Step_ / Frame), k = p - Lowest, v = 0.0
                     For j = Math.Max(0, i - 1) To Math.Min(onset.GetLength(0) - 1, i + 1) : v = Math.Max(v, onset(j, k)) : Next
                     Return v
                 End Function
        Cut(path, low, at, 0.75, 5, 4,
            Sub(f, e, p)
                ' the pitch is felt a little before the voice begins: such a short piece belongs to the note after it
                Dim before = res.LastOrDefault()
                If before IsNot Nothing AndAlso before.Pitch = p AndAlso Math.Abs(before.Finish - f * Singing.Step_) < 0.001 AndAlso before.Finish - before.Start < 0.14 Then res.RemoveAt(res.Count - 1)
                res.Add(New NoteEvent With {.Start = f * Singing.Step_, .Finish = e * Singing.Step_, .Pitch = p, .Strength = 0.7})
            End Sub)
        Return res
    End Function

    ' ---------- drums ----------

    ''' <summary>Kick 36, snare 38, toms 45, cymbals 42. When the drums are split, every piece is heard by itself.</summary>
    Private Function Drums(song As Song, amount As Integer, ct As CancellationToken) As List(Of NoteEvent)
        Dim res As New List(Of NoteEvent)
        If song.Has(Stems.Snare) Then
            Dim pieces = {(CInt(StemKind.Drums), 36), (Stems.Snare, 38), (Stems.Toms, 45), (Stems.Cymbals, 42)}
            Dim sound = pieces.Select(Function(p) Mono(song.TrackFile(p.Item1))).ToArray()
            Dim loud = sound.Select(Function(x) Peak(x)).ToArray()
            For i = 0 To 3
                ' a piece that is hardly there was not played
                If loud(i) < loud.Max() * 0.06 Then Continue For
                Hits(sound(i), {(30.0, 16000.0)}, pieces(i).Item2, 0.24 - amount * 0.08, res, ct)
            Next
        Else
            Dim x = Mono(song.TrackFile(StemKind.Drums))
            If Peak(x) < 0.003 Then Return res
            Hits(x, {(35.0, 100.0)}, 36, 0.3 - amount * 0.1, res, ct)
            Dim snare As New List(Of NoteEvent)
            Hits(x, {(170.0, 420.0), (1800.0, 5000.0)}, 38, 0.38 - amount * 0.1, snare, ct)
            ' the click of a kick reaches up into the range of the snare, but weaker than a real one
            Dim kicks = res.ToList()
            res.AddRange(snare.Where(Function(n) n.Strength >= 0.35 + 0.5 * 0.85 OrElse Not kicks.Any(Function(k) Math.Abs(k.Start - n.Start) < 0.035)))
            Hits(x, {(7500.0, 15500.0)}, 42, 0.2 - amount * 0.07, res, ct)
        End If
        Return res.OrderBy(Function(n) n.Start).ToList()
    End Function

    Private Function Peak(x As Single()) As Double
        Dim m = 0.0F
        For Each v In x : m = Math.Max(m, Math.Abs(v)) : Next
        Return m
    End Function

    ''' <summary>Hits in all of the given ranges at once: a sudden rise that is large enough for this song.</summary>
    Private Sub Hits(x As Single(), ranges As (Low As Double, High As Double)(), pitch As Integer, least As Double, res As List(Of NoteEvent), ct As CancellationToken)
        Const size As Integer = 1024, hop_ As Integer = 441
        Dim n = Math.Max(0, (x.Length - size) \ hop_)
        If n < 10 Then Return
        Dim energy(ranges.Length - 1)() As Double, fft_ As New Fft(size), shape = Fft.Hann(size)
        For r = 0 To ranges.Length - 1 : energy(r) = New Double(n - 1) {} : Next
        Parallel.For(0, n, Sub(t)
                               Dim re(size - 1) As Single, im(size - 1) As Single
                               For i = 0 To size - 1 : re(i) = x(t * hop_ + i) * shape(i) : Next
                               fft_.Forward(re, im)
                               For r = 0 To ranges.Length - 1
                                   Dim sum = 0.0
                                   For k = Math.Max(1, CInt(ranges(r).Low * size / Pcm.Rate)) To CInt(ranges(r).High * size / Pcm.Rate) : sum += re(k) * re(k) + im(k) * im(k) : Next
                                   energy(r)(t) = Math.Sqrt(sum)
                               Next
                           End Sub)
        ct.ThrowIfCancellationRequested()
        Dim flux(n - 1) As Double
        For r = 0 To ranges.Length - 1
            Dim e = energy(r), rise(n - 1) As Double
            For t As Integer = 2 To n - 1 : rise(t) = Math.Max(0, e(t) - Math.Min(e(t - 1), e(t - 2))) : Next
            Dim top = rise.OrderBy(Function(v) v).ElementAt(CInt((n - 1) * 0.985))
            If top <= 0 Then Return
            For t As Integer = 0 To n - 1
                Dim v = Math.Min(rise(t) / top, 1.5)
                ' with two ranges both must rise
                flux(t) = If(r = 0, v, Math.Min(flux(t), v))
            Next
        Next
        Dim last = -100
        For t As Integer = 3 To n - 4
            If flux(t) < least OrElse t - last < 7 Then Continue For
            Dim highest = True, around = 0.0
            For j = t - 3 To t + 3 : highest = highest AndAlso flux(j) <= flux(t) : Next
            For j = Math.Max(0, t - 30) To Math.Min(n - 1, t + 30) : around += flux(j) : Next
            If Not highest OrElse flux(t) < around / 61 * 2.2 Then Continue For
            res.Add(New NoteEvent With {.Start = (t * hop_ + size * 0.5) / Pcm.Rate - 0.004, .Finish = (t * hop_ + size * 0.5) / Pcm.Rate + 0.09, .Pitch = pitch, .Strength = Math.Clamp(0.35 + flux(t) * 0.5, 0, 1)})
            last = t
        Next
    End Sub
End Module
