Imports System.Threading
Imports System.Threading.Tasks

Public Class ChordSpan
    Public Property Start As Double
    Public Property Finish As Double
    Public Property Name As String
End Class

Public Class SongAnalysis
    Public Property Bpm As Double
    Public Property Key As String = ""
    Public Property Beats As New List(Of Double)
    Public Property Chords As New List(Of ChordSpan)
End Class

''' <summary>Tempo, beats, key and chords, worked out from the separated stems (cleaner than from the full song).</summary>
Public Module Analyzer
    Private ReadOnly Notes As String() = {"C", "C#", "D", "Eb", "E", "F", "F#", "G", "Ab", "A", "Bb", "B"}

    Public Function Analyze(files As String(), ct As CancellationToken) As SongAnalysis
        Dim res As New SongAnalysis
        Dim r(Stems.Count - 1) As PcmReader
        Try
            For i = 0 To Stems.Count - 1 : r(i) = New PcmReader(files(i)) : Next
            Dim frames = r.Max(Function(x) x.Frames)
            If frames < Pcm.Rate * 4L Then Return res

            Const hop As Integer = 512
            Dim onset = OnsetCurve(r, frames, hop, ct)
            Dim rate = Pcm.Rate / CDbl(hop)
            Dim bpm = EstimateTempo(onset, rate)
            If bpm > 0 Then
                Dim b = TrackBeats(onset, rate, bpm)
                If b.Count > 8 Then
                    ' the average over the whole song is more exact than the first estimate
                    Dim gaps = b.Zip(b.Skip(1), Function(x, y) y - x).OrderBy(Function(x) x).ToArray()
                    Dim mid = gaps.Skip(gaps.Length \ 4).Take(Math.Max(1, gaps.Length \ 2)).Average()
                    res.Bpm = Math.Round(60 / mid, 1)
                    res.Beats = b
                End If
            End If
            ct.ThrowIfCancellationRequested()

            Dim chroma = ChromaFrames(r, frames, ct)
            res.Key = EstimateKey(chroma.Item1)
            res.Chords = FindChords(chroma.Item1, chroma.Item2, chroma.Item3, res.Beats)
        Finally
            For Each x In r : x?.Dispose() : Next
        End Try
        Return res
    End Function

    ' ---------- rhythm ----------

    Private Function OnsetCurve(r() As PcmReader, frames As Long, hop As Integer, ct As CancellationToken) As Double()
        Const size As Integer = 1024
        Dim n = CInt(frames \ hop)
        Dim fft As New Fft(size)
        Dim hann = BandApart.Fft.Hann(size)
        Dim curve(n - 1) As Double
        ' drums decide the rhythm; the other instruments help when a song has few drums
        Dim weights = {0.15F, 1.0F, 0.5F, 0.4F, 0.4F, 0.4F}
        Const part As Integer = 256
        Parallel.For(0, (n + part - 1) \ part, New ParallelOptions With {.CancellationToken = ct},
            Sub(p)
                Dim prev(size \ 2) As Double
                Dim buf(size * 2 - 1) As Short
                Dim re(size - 1) As Single, im(size - 1) As Single
                Dim first = p * part
                For f = first - 1 To Math.Min(n, first + part) - 1
                    Array.Clear(re) : Array.Clear(im)
                    For s = 0 To Stems.Count - 1
                        SyncLock r(s)
                            r(s).Read(CLng(f) * hop - size \ 2, buf, size)
                        End SyncLock
                        For i = 0 To size - 1
                            re(i) += (CSng(buf(i * 2)) + buf(i * 2 + 1)) / 32768.0F * weights(s)
                        Next
                    Next
                    For i = 0 To size - 1 : re(i) *= hann(i) : Next
                    fft.Forward(re, im)
                    Dim flux = 0.0
                    For b = 1 To size \ 2
                        Dim m = Math.Log(1 + 20 * Math.Sqrt(CDbl(re(b)) * re(b) + CDbl(im(b)) * im(b)))
                        If m > prev(b) Then flux += m - prev(b)
                        prev(b) = m
                    Next
                    If f >= first Then curve(f) = flux
                Next
            End Sub)
        ' remove the slow changes, keep the hits
        Dim radius = 40
        Dim sum(n) As Double
        For i = 0 To n - 1 : sum(i + 1) = sum(i) + curve(i) : Next
        Dim out(n - 1) As Double
        For i = 0 To n - 1
            Dim a = Math.Max(0, i - radius), b = Math.Min(n, i + radius + 1)
            out(i) = Math.Max(0, curve(i) - (sum(b) - sum(a)) / (b - a))
        Next
        Dim sd = Math.Sqrt(out.Average(Function(x) x * x))
        If sd > 0 Then
            For i = 0 To n - 1 : out(i) /= sd : Next
        End If
        Return out
    End Function

    Public Function EstimateTempo(o As Double(), rate As Double) As Double
        If o.Length = 0 OrElse o.Max() <= 0 Then Return 0
        Dim ac = Function(lag As Double) As Double
                     Dim l0 = CInt(Math.Floor(lag))
                     Dim f = lag - l0
                     If l0 + 1 >= o.Length Then Return 0
                     Dim s = 0.0
                     For i = 0 To o.Length - l0 - 2
                         s += o(i) * (o(i + l0) * (1 - f) + o(i + l0 + 1) * f)
                     Next
                     Return s / (o.Length - l0)
                 End Function
        Dim bestBpm = 0.0, best = 0.0
        For bpm = 55.0 To 210 Step 0.5
            Dim lag = rate * 60 / bpm
            ' a real beat also repeats after 2 and 4 beats
            Dim v = ac(lag) + 0.5 * ac(lag * 2) + 0.25 * ac(lag * 4)
            Dim d = Math.Log(bpm / 115, 2)
            v *= Math.Exp(-0.5 * d * d / (0.75 * 0.75))
            If v > best Then best = v : bestBpm = bpm
        Next
        Return bestBpm
    End Function

    ''' <summary>The sequence of beats that hits the most onsets while staying close to the tempo (dynamic programming).</summary>
    Public Function TrackBeats(o As Double(), rate As Double, bpm As Double) As List(Of Double)
        Dim period = rate * 60 / bpm
        Dim n = o.Length
        Dim score(n - 1) As Double, back(n - 1) As Integer
        Dim lo = CInt(Math.Round(period * 0.5)), hi = CInt(Math.Round(period * 2))
        Dim cost(hi) As Double
        For d = Math.Max(1, lo) To hi
            Dim x = Math.Log(d / period)
            cost(d) = -200 * x * x
        Next
        For i = 0 To n - 1
            Dim best = 0.0, from = -1
            For d = Math.Max(1, lo) To Math.Min(hi, i)
                Dim v = score(i - d) + cost(d)
                If v > best Then best = v : from = i - d
            Next
            score(i) = o(i) + best
            back(i) = from
        Next
        Dim last = n - 1
        For i = Math.Max(0, n - hi) To n - 1
            If score(i) > score(last) Then last = i
        Next
        Dim res As New List(Of Double)
        While last >= 0
            res.Add(last / rate)
            last = back(last)
        End While
        res.Reverse()
        Return res
    End Function

    ' ---------- harmony ----------

    Private Const ChromaHop As Integer = 4096

    ''' <summary>Item1: 12 pitch classes per frame, Item2: the same for the bass only, Item3: seconds per frame.</summary>
    Private Function ChromaFrames(r() As PcmReader, frames As Long, ct As CancellationToken) As Tuple(Of Double()(), Double()(), Double)
        Const size As Integer = 16384
        Dim n = CInt(Math.Max(1, frames \ ChromaHop))
        Dim fft As New Fft(size)
        Dim hann = BandApart.Fft.Hann(size)
        Dim cls(size \ 2) As Integer
        For b = 0 To size \ 2
            Dim hz = b * Pcm.Rate / CDbl(size)
            cls(b) = -1
            If hz >= 60 AndAlso hz <= 1100 Then cls(b) = ((CInt(Math.Round(12 * Math.Log(hz / 440, 2))) + 9) Mod 12 + 12) Mod 12
        Next
        Dim harmony(n - 1)() As Double, low(n - 1)() As Double
        Parallel.For(0, n, New ParallelOptions With {.CancellationToken = ct},
            Sub(f)
                Dim buf(size * 2 - 1) As Short
                Dim re(size - 1) As Single, im(size - 1) As Single
                ' harmony in the real part, bass in the imaginary part: two spectra from one transform
                For Each s In {StemKind.Guitar, StemKind.Piano, StemKind.Other, StemKind.Vocals, StemKind.Bass}
                    SyncLock r(s)
                        r(s).Read(CLng(f) * ChromaHop + ChromaHop \ 2 - size \ 2, buf, size)
                    End SyncLock
                    Dim g = If(s = StemKind.Vocals, 0.3F, 1.0F) / 65536
                    For i = 0 To size - 1
                        Dim v = (CSng(buf(i * 2)) + buf(i * 2 + 1)) * g * hann(i)
                        If s = StemKind.Bass Then im(i) += v Else re(i) += v
                    Next
                Next
                fft.Forward(re, im)
                Dim h(11) As Double, l(11) As Double
                For b = 1 To size \ 2 - 1
                    Dim c = cls(b)
                    If c < 0 Then Continue For
                    Dim m = size - b
                    Dim ar = (re(b) + re(m)) * 0.5, ai = (im(b) - im(m)) * 0.5
                    Dim br = (im(b) + im(m)) * 0.5, bi = (re(m) - re(b)) * 0.5
                    h(c) += ar * ar + ai * ai
                    If b * Pcm.Rate / size < 400 Then l(c) += br * br + bi * bi
                Next
                ' energy instead of level: the notes that are played stand out from their overtones
                For i = 0 To 11 : h(i) = Math.Sqrt(h(i)) : l(i) = Math.Sqrt(l(i)) : Next
                harmony(f) = h
                low(f) = l
            End Sub)
        Return Tuple.Create(harmony, low, ChromaHop / CDbl(Pcm.Rate))
    End Function

    Public Function EstimateKey(chroma As Double()()) As String
        Dim total(11) As Double
        For Each c In chroma
            For i = 0 To 11 : total(i) += c(i) : Next
        Next
        If total.Sum() <= 0.0001 Then Return ""
        ' how strongly each note belongs to a major / minor key (Krumhansl and Kessler)
        Dim major = {6.35, 2.23, 3.48, 2.33, 4.38, 4.09, 2.52, 5.19, 2.39, 3.66, 2.29, 2.88}
        Dim minor = {6.33, 2.68, 3.52, 5.38, 2.6, 3.53, 2.54, 4.75, 3.98, 2.69, 3.34, 3.17}
        Dim best = Double.NegativeInfinity, name = ""
        For root = 0 To 11
            For mode = 0 To 1
                Dim v = Correlation(total, If(mode = 0, major, minor), root)
                If v > best Then best = v : name = Notes(root) & If(mode = 0, "", "m")
            Next
        Next
        Return name
    End Function

    Private Function Correlation(x() As Double, profile() As Double, root As Integer) As Double
        Dim mx = x.Average(), mp = profile.Average()
        Dim a = 0.0, b = 0.0, c = 0.0
        For i = 0 To 11
            Dim dx = x((i + root) Mod 12) - mx, dp = profile(i) - mp
            a += dx * dp : b += dx * dx : c += dp * dp
        Next
        Return a / Math.Sqrt(b * c + 0.000000001)
    End Function

    ''' <summary>One chord per beat (major, minor or none), smoothed so that it only changes when the sound really does.</summary>
    Public Function FindChords(harmony As Double()(), low As Double()(), secs As Double, beats As List(Of Double)) As List(Of ChordSpan)
        Dim res As New List(Of ChordSpan)
        Dim total = harmony.Length * secs
        Dim edges As New List(Of Double) From {0}
        If beats IsNot Nothing AndAlso beats.Count > 4 Then
            For Each b In beats
                If b > edges.Last() + 0.15 AndAlso b < total Then edges.Add(b)
            Next
        Else
            Dim t = 0.5
            While t < total : edges.Add(t) : t += 0.5 : End While
        End If
        edges.Add(total)
        Dim n = edges.Count - 1
        Dim level = harmony.Average(Function(h) h.Sum()) + low.Average(Function(h) h.Sum())
        If level <= 0.0001 Then Return res

        Dim fit(n - 1, 24) As Double
        For s = 0 To n - 1
            Dim c(11) As Double, d(11) As Double
            Dim loud = 0.0
            Dim a = Math.Clamp(CInt(Math.Floor(edges(s) / secs)), 0, harmony.Length - 1)
            Dim b = Math.Clamp(CInt(Math.Ceiling(edges(s + 1) / secs)) - 1, a, harmony.Length - 1)
            For f = a To b
                For i = 0 To 11
                    c(i) += harmony(f)(i)
                    d(i) += low(f)(i)
                    loud += harmony(f)(i) + low(f)(i)
                Next
            Next
            loud /= (b - a + 1)
            ' the bass helps, but a loud passing note must not decide the chord
            Dim nc = Math.Sqrt(c.Sum(Function(x) x * x)) + 0.000000001, nd = Math.Sqrt(d.Sum(Function(x) x * x)) + 0.000000001
            For i = 0 To 11 : c(i) = c(i) / nc + 0.35 * d(i) / nd : Next
            Dim norm = Math.Sqrt(c.Sum(Function(x) x * x)) + 0.000000001
            For root = 0 To 11
                For mode = 0 To 1
                    Dim third = If(mode = 0, 4, 3)
                    Dim v = (c(root) + c((root + third) Mod 12) + c((root + 7) Mod 12)) / (norm * Math.Sqrt(3))
                    fit(s, root * 2 + mode) = v
                Next
            Next
            fit(s, 24) = If(loud < level * 0.08, 1.0, 0.55)
        Next

        ' Viterbi: staying on a chord is free, changing costs a little
        Const change As Double = 0.12
        Dim best(24) As Double, back(n - 1, 24) As Integer
        For k = 0 To 24 : best(k) = fit(0, k) : Next
        For s = 1 To n - 1
            Dim top = 0
            For k = 1 To 24
                If best(k) > best(top) Then top = k
            Next
            Dim nx(24) As Double
            For k = 0 To 24
                Dim stay = best(k), jump = best(top) - change
                back(s, k) = If(stay >= jump, k, top)
                nx(k) = Math.Max(stay, jump) + fit(s, k)
            Next
            best = nx
        Next
        Dim cur = 0
        For k = 1 To 24
            If best(k) > best(cur) Then cur = k
        Next
        Dim path(n - 1) As Integer
        For s = n - 1 To 0 Step -1
            path(s) = cur
            If s > 0 Then cur = back(s, cur)
        Next
        For s = 0 To n - 1
            Dim name = If(path(s) = 24, "", Notes(path(s) \ 2) & If(path(s) Mod 2 = 1, "m", ""))
            If res.Count > 0 AndAlso res.Last().Name = name Then
                res.Last().Finish = edges(s + 1)
            Else
                res.Add(New ChordSpan With {.Start = edges(s), .Finish = edges(s + 1), .Name = name})
            End If
        Next
        res.RemoveAll(Function(x) x.Name = "")
        Return res
    End Function

    ''' <summary>"Am" moved by 2 semitones is "Bm".</summary>
    Public Function Transpose(chord As String, semitones As Integer) As String
        If String.IsNullOrEmpty(chord) Then Return ""
        Dim root = If(chord.Length > 1 AndAlso (chord(1) = "#"c OrElse chord(1) = "b"c), chord.Substring(0, 2), chord.Substring(0, 1))
        Dim i = Array.IndexOf(Notes, root)
        If i < 0 Then Return chord
        Return Notes(((i + semitones) Mod 12 + 12) Mod 12) & chord.Substring(root.Length)
    End Function
End Module
