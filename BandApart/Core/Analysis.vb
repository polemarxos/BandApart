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
    ''' <summary>0 for songs from before the app knew more than major and minor.</summary>
    Public Property ChordVersion As Integer
    ''' <summary>Intro, verse, chorus ...</summary>
    Public Property Parts As New List(Of SongPart)
    Public Property PartsVersion As Integer
End Class

''' <summary>Tempo, beats, key and chords, worked out from the separated stems (cleaner than from the full song).</summary>
Public Module Analyzer
    Private ReadOnly Notes As String() = {"C", "C#", "D", "Eb", "E", "F", "F#", "G", "Ab", "A", "Bb", "B"}

    Public Const ChordVersion As Integer = 2
    Public Const PartsVersion As Integer = 1

    ''' <summary>Only key and chords, for a song whose beats are known.</summary>
    Public Function KeyAndChords(files As String(), beats As List(Of Double), ct As CancellationToken) As SongAnalysis
        Dim r(Stems.Count - 1) As PcmReader
        Try
            For i = 0 To Stems.Count - 1 : r(i) = New PcmReader(files(i)) : Next
            Dim chroma = ChromaFrames(r, r.Max(Function(x) x.Frames), ct)
            Return New SongAnalysis With {.Key = EstimateKey(chroma.Item1), .Chords = FindChords(chroma.Item1, chroma.Item2, chroma.Item3, beats), .ChordVersion = ChordVersion,
                .Parts = Structure_.Find(chroma.Item1, Structure_.Loudness(r, chroma.Item1.Length, ChromaHop), chroma.Item3, beats), .PartsVersion = PartsVersion}
        Finally
            For Each x In r : x?.Dispose() : Next
        End Try
    End Function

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
            res.ChordVersion = ChordVersion
            res.Parts = Structure_.Find(chroma.Item1, Structure_.Loudness(r, chroma.Item1.Length, ChromaHop), chroma.Item3, res.Beats)
            res.PartsVersion = PartsVersion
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
        Dim harmony(n - 1)() As Double, low(n - 1)() As Double
        Dim top = CInt(TopHz * size / Pcm.Rate), from = CInt(LoHz * size / Pcm.Rate)
        Parallel.For(0, n, New ParallelOptions With {.CancellationToken = ct},
            Sub(f)
                Dim buf(size * 2 - 1) As Short
                Dim re(size - 1) As Single, im(size - 1) As Single
                ' without the voice: a melody goes through many notes that are not in the chord
                ' harmony in the real part, bass in the imaginary part: two spectra from one transform
                For Each s In {StemKind.Guitar, StemKind.Piano, StemKind.Other, StemKind.Bass}
                    SyncLock r(s)
                        r(s).Read(CLng(f) * ChromaHop + ChromaHop \ 2 - size \ 2, buf, size)
                    End SyncLock
                    For i = 0 To size - 1
                        Dim v = (CSng(buf(i * 2)) + buf(i * 2 + 1)) / 65536.0F * hann(i)
                        If s = StemKind.Bass Then im(i) += v Else re(i) += v
                    Next
                Next
                fft.Forward(re, im)
                Dim h(11) As Double, l(11) As Double
                Dim ph(size \ 2) As Double, pl(size \ 2) As Double
                For b = 1 To top + 2
                    Dim m = size - b
                    Dim ar = (re(b) + re(m)) * 0.5, ai = (im(b) - im(m)) * 0.5
                    Dim br = (im(b) + im(m)) * 0.5, bi = (re(m) - re(b)) * 0.5
                    ph(b) = ar * ar + ai * ai
                    pl(b) = br * br + bi * bi
                Next
                ' only the peaks: the slopes of a loud note would count for its neighbours
                For b = 3 To top
                    If b >= from AndAlso ph(b) > ph(b - 1) AndAlso ph(b) >= ph(b + 1) AndAlso ph(b) > ph(b - 2) AndAlso ph(b) >= ph(b + 2) Then h(PitchClass(b, ph, size)) += ph(b)
                    If b * Pcm.Rate / size < 400 AndAlso pl(b) > pl(b - 1) AndAlso pl(b) >= pl(b + 1) AndAlso pl(b) > pl(b - 2) AndAlso pl(b) >= pl(b + 2) Then l(PitchClass(b, pl, size)) += pl(b)
                Next
                ' energy instead of level: the notes that are played stand out from their overtones
                For i = 0 To 11 : h(i) = Math.Sqrt(h(i)) : l(i) = Math.Sqrt(l(i)) : Next
                harmony(f) = h
                low(f) = l
            End Sub)
        Return Tuple.Create(harmony, low, ChromaHop / CDbl(Pcm.Rate))
    End Function

    ''' <summary>The note of a peak; its exact place is between the lines of the spectrum.</summary>
    Private Function PitchClass(b As Integer, power() As Double, size As Integer) As Integer
        Dim a = Math.Log(power(b - 1) + 1.0E-30), m = Math.Log(power(b) + 1.0E-30), c = Math.Log(power(b + 1) + 1.0E-30)
        Dim bend = a - 2 * m + c
        Dim hz = (b + If(bend < 0, Math.Clamp(0.5 * (a - c) / bend, -0.5, 0.5), 0)) * Pcm.Rate / size
        Return ((CInt(Math.Round(12 * Math.Log(hz / 440, 2))) + 9) Mod 12 + 12) Mod 12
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

    ''' <summary>The kinds of chords, as steps above the root, and how sure the notes must be before one is chosen.</summary>
    Private ReadOnly Kinds As (Name As String, Tones As Integer(), Cost As Double)() = {
        ("", {0, 4, 7}, 0.0), ("m", {0, 3, 7}, 0.0),
        ("7", {0, 4, 7, 10}, 0.064), ("maj7", {0, 4, 7, 11}, 0.120), ("m7", {0, 3, 7, 10}, 0.064),
        ("sus2", {0, 2, 7}, 0.089), ("sus4", {0, 5, 7}, 0.089), ("6", {0, 4, 7, 9}, 0.100), ("add9", {0, 2, 4, 7}, 0.100),
        ("dim", {0, 3, 6}, 0.037), ("m7b5", {0, 3, 6, 10}, 0.037), ("aug", {0, 4, 8}, 0.037), ("5", {0, 7}, 0.023)}

    ' found by trying some thousands of combinations on songs with known chords
    Private Const BassWeight As Double = 0.051, RootBonus As Double = 0.14, Change As Double = 0.337, Gam As Double = 0.513
    Private Const KeyCost As Double = 0.026           ' for each note outside the key
    Private Const SlashShare As Double = 0.479
    Private Const LoHz As Double = 100, TopHz As Double = 1100
    ''' <summary>Overtones: steps above the note, and their share of its energy.</summary>
    Private ReadOnly Overtones As (Offset As Integer, Share As Double)() = {(0, 1.0), (7, 0.24), (4, 0.012), (10, 0.006)}

    ''' <summary>
    ''' How strongly each of the 12 notes is really played. A string or a voice also sounds its overtones: a C carries some G,
    ''' E and Bb. They are taken out, or every C would look like a C7.
    ''' </summary>
    Friend Function PlayedNotes(level As Double()) As Double()
        Dim energy = level.Select(Function(v) v * v).ToArray()
        Dim x = energy.ToArray()
        ' multiplicative updates: never negative, and close enough after 60 rounds
        For round = 1 To 60
            Dim made(11) As Double
            For i = 0 To 11
                For Each q In Overtones : made((i + q.Offset) Mod 12) += x(i) * q.Share : Next
            Next
            Dim nx(11) As Double
            For i = 0 To 11
                Dim up = 0.0, down = 0.0
                For Each q In Overtones
                    Dim j = (i + q.Offset) Mod 12
                    up += q.Share * energy(j) : down += q.Share * made(j)
                Next
                nx(i) = x(i) * up / (down + 0.000000000001)
            Next
            x = nx
        Next
        Return x.Select(Function(v) Math.Sqrt(v)).ToArray()
    End Function

    Private Function Unit(x As Double()) As Double()
        Dim n = Math.Sqrt(x.Sum(Function(v) v * v)) + 0.000000001
        Return x.Select(Function(v) v / n).ToArray()
    End Function

    ''' <summary>One chord per beat, or none, smoothed so that it only changes when the sound really does.</summary>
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

        Dim none = 12 * Kinds.Length
        Dim tonic = Major(EstimateKey(harmony)), inKey(11) As Boolean
        For i = 0 To 11 : inKey(i) = tonic < 0 OrElse InScale(tonic, i) : Next
        Dim fit(n - 1, none) As Double, bass(n - 1)() As Double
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
            Dim notes_ = Unit(PlayedNotes(c).Select(Function(v) Math.Pow(v, Gam)).ToArray()), deep = Unit(PlayedNotes(d))
            bass(s) = deep
            ' the bass helps, but a loud passing note must not decide the chord
            Dim x = Unit(notes_.Select(Function(v, i) v + BassWeight * deep(i)).ToArray())
            For root = 0 To 11
                For k = 0 To Kinds.Length - 1
                    Dim sum = 0.0
                    Dim outside = 0
                    For Each q In Kinds(k).Tones
                        sum += x((root + q) Mod 12)
                        If Not inKey((root + q) Mod 12) Then outside += 1
                    Next
                    fit(s, root * Kinds.Length + k) = sum / Math.Sqrt(Kinds(k).Tones.Length) + RootBonus * deep(root) - Kinds(k).Cost - KeyCost * outside
                Next
            Next
            fit(s, none) = If(loud < level * 0.08, 1.3, 0.5)
        Next

        ' Viterbi: staying on a chord is free, changing costs a little
        Dim best(none) As Double, back(n - 1, none) As Integer
        For k = 0 To none : best(k) = fit(0, k) : Next
        For s = 1 To n - 1
            Dim top = 0
            For k = 1 To none
                If best(k) > best(top) Then top = k
            Next
            Dim nx(none) As Double
            For k = 0 To none
                Dim stay = best(k), jump = best(top) - Change
                back(s, k) = If(stay >= jump, k, top)
                nx(k) = Math.Max(stay, jump) + fit(s, k)
            Next
            best = nx
        Next
        Dim cur = 0
        For k = 1 To none
            If best(k) > best(cur) Then cur = k
        Next
        Dim path(n - 1) As Integer
        For s = n - 1 To 0 Step -1
            path(s) = cur
            If s > 0 Then cur = back(s, cur)
        Next
        Dim first = 0
        For s = 1 To n
            If s < n AndAlso path(s) = path(first) Then Continue For
            If path(first) <> none Then
                Dim root = path(first) \ Kinds.Length, kind = Kinds(path(first) Mod Kinds.Length)
                ' another note of the chord in the bass, most of the time: C/E
                Dim sum(11) As Double
                For j = first To s - 1
                    For i = 0 To 11 : sum(i) += bass(j)(i) * bass(j)(i) : Next
                Next
                Dim lowest = Array.IndexOf(sum, sum.Max())
                Dim name = Notes(root) & kind.Name
                If lowest <> root AndAlso sum(lowest) > SlashShare * (s - first) AndAlso kind.Tones.Contains((lowest - root + 12) Mod 12) Then name &= "/" & Notes(lowest)
                res.Add(New ChordSpan With {.Start = edges(first), .Finish = edges(s), .Name = name})
            End If
            first = s
        Next
        Return res
    End Function

    ' ---------- names ----------

    Public Function TonesOf(kind As String) As Integer()
        Return If(Kinds.Where(Function(k) k.Name = kind).Select(Function(k) k.Tones).FirstOrDefault(), Kinds(0).Tones)
    End Function

    Private ReadOnly Sharps As String() = {"C", "C#", "D", "D#", "E", "F", "F#", "G", "G#", "A", "A#", "B"}
    Private ReadOnly Flats As String() = {"C", "Db", "D", "Eb", "E", "F", "Gb", "G", "Ab", "A", "Bb", "B"}

    ''' <summary>"C#m7/E" -> 1, "m7", 4. Without another bass note the last one is the root. False when it is no chord.</summary>
    Public Function Parse(chord As String, ByRef root As Integer, ByRef kind As String, ByRef bass As Integer) As Boolean
        root = -1 : kind = "" : bass = -1
        If String.IsNullOrEmpty(chord) Then Return False
        Dim cut = chord.IndexOf("/"c)
        Dim main = If(cut < 0, chord, chord.Substring(0, cut))
        Dim size = If(main.Length > 1 AndAlso (main(1) = "#"c OrElse main(1) = "b"c), 2, 1)
        If main.Length < size Then Return False
        root = NoteOf(main.Substring(0, size))
        kind = main.Substring(size)
        bass = If(cut < 0, root, NoteOf(chord.Substring(cut + 1)))
        Return root >= 0 AndAlso bass >= 0
    End Function

    Private Function NoteOf(name As String) As Integer
        Return Math.Max(Array.IndexOf(Sharps, name), Array.IndexOf(Flats, name))
    End Function

    ''' <summary>The way the app stores a chord.</summary>
    Public Function Compose(root As Integer, kind As String, bass As Integer) As String
        Return Notes(root) & kind & If(bass = root OrElse bass < 0, "", "/" & Notes(bass))
    End Function

    ''' <summary>"Am" moved by 2 semitones is "Bm".</summary>
    Public Function Transpose(chord As String, semitones As Integer) As String
        Dim root, bass As Integer, kind As String = Nothing
        If Not Parse(chord, root, kind, bass) Then Return If(chord, "")
        Return Compose(((root + semitones) Mod 12 + 12) Mod 12, kind, ((bass + semitones) Mod 12 + 12) Mod 12)
    End Function

    ''' <summary>Only major or minor, for easy playing: Am7/G -> Am. What has no third takes the one of the key.</summary>
    Public Function Simple(chord As String, key As String) As String
        Dim root, bass As Integer, kind As String = Nothing
        If Not Parse(chord, root, kind, bass) Then Return If(chord, "")
        Dim minor = {"m", "m7", "dim", "m7b5"}.Contains(kind)
        If kind = "5" OrElse kind.StartsWith("sus") Then
            Dim scale = Major(key)
            If scale >= 0 Then minor = InScale(scale, root + 3) AndAlso Not InScale(scale, root + 4)
        End If
        Return Notes(root) & If(minor, "m", "")
    End Function

    ''' <summary>The major key with the same notes, or -1.</summary>
    ''' <summary>The major key with the same notes, 0 = C; −1 when the key is not known.</summary>
    Public Function MajorOf(key As String) As Integer
        Return Major(key)
    End Function

    Private Function Major(key As String) As Integer
        Dim root, bass As Integer, kind As String = Nothing
        If Not Parse(key, root, kind, bass) Then Return -1
        Return If(kind = "m", (root + 3) Mod 12, root)
    End Function

    Private Function InScale(tonic As Integer, note As Integer) As Boolean
        Return {0, 2, 4, 5, 7, 9, 11}.Contains(((note - tonic) Mod 12 + 12) Mod 12)
    End Function

    ''' <summary>A chord or key as musicians write it in this key: Bb in F major, A# in B major.</summary>
    Public Function Spell(chord As String, key As String) As String
        Dim root, bass As Integer, kind As String = Nothing
        If Not Parse(chord, root, kind, bass) Then Return If(chord, "")
        Dim names = Notes
        Select Case Major(key)
            Case 7, 2, 9, 4, 11, 6 : names = Sharps
            Case 5, 10, 3, 8, 1 : names = Flats
        End Select
        Return names(root) & kind & If(bass = root, "", "/" & names(bass))
    End Function

    ''' <summary>The chords as they are shown: moved with the pitch, simple or full, and written for the key.</summary>
    Public Function Shown(a As SongAnalysis, semitones As Integer, full As Boolean) As List(Of ChordSpan)
        Dim res As New List(Of ChordSpan)
        Dim key = Transpose(a.Key, semitones)
        For Each c In a.Chords
            Dim name = Transpose(c.Name, semitones)
            If Not full Then name = Simple(name, key)
            name = Spell(name, key)
            Dim last = If(res.Count = 0, Nothing, res(res.Count - 1))
            If Not full AndAlso last IsNot Nothing AndAlso last.Name = name AndAlso c.Start - last.Finish < 0.02 Then
                last.Finish = c.Finish
            Else
                res.Add(New ChordSpan With {.Start = c.Start, .Finish = c.Finish, .Name = name})
            End If
        Next
        Return res
    End Function
End Module
