Imports System.Threading

Public Class EffectParam
    Public Property Name As String
    Public Property Low As Double
    Public Property High As Double
    Public Property Start As Double
    Public Property StepSize As Double
    Public Property Unit As String
End Class

''' <summary>One effect: its settings and what it does to the sound.</summary>
Public Class Effect
    Public Delegate Sub Worker(ByRef left() As Single, ByRef right() As Single, v() As Double, ct As CancellationToken)

    Public Property Id As String
    Public Property Name As String
    Public Property Hint As String = ""
    Public Property Params As EffectParam() = {}
    Public Property Run As Worker
    ''' <summary>A choice above the sliders; its number comes after their values.</summary>
    Public Property Options As String() = {}
    ''' <summary>The part of the song that the effect works on, for effects that listen to the rest of the song too.</summary>
    Public Property Song As Song
    Public Property From As Long
    Public Property Track As Integer
    ''' <summary>Fade between the old and the new sound at the edges of the selection.</summary>
    Public Property Blend As Boolean = True

    Private Shared Function P(name As String, low As Double, high As Double, start As Double, stepSize As Double, unit As String) As EffectParam
        Return New EffectParam With {.Name = name, .Low = low, .High = high, .Start = start, .StepSize = stepSize, .Unit = unit}
    End Function

    ''' <summary>The list is made anew each time, because the names follow the language.</summary>
    Public Shared Function All() As Effect()
        Return {
            New Effect With {.Id = "silence", .Name = Lang.T("Σίγαση", "Silence"), .Run = AddressOf Dsp.Silence},
            New Effect With {.Id = "fadein", .Name = Lang.T("Σταδιακή είσοδος (fade in)", "Fade in"), .Run = AddressOf Dsp.FadeIn, .Blend = False},
            New Effect With {.Id = "fadeout", .Name = Lang.T("Σταδιακό σβήσιμο (fade out)", "Fade out"), .Run = AddressOf Dsp.FadeOut, .Blend = False},
            Tune(),
            New Effect With {.Id = "gain", .Name = Lang.T("Ένταση", "Volume"), .Run = AddressOf Dsp.Gain, .Params = {P(Lang.T("Αλλαγή", "Change"), -24, 12, 3, 0.5, " dB")}},
            New Effect With {.Id = "normalize", .Name = Lang.T("Κανονικοποίηση", "Normalize"), .Hint = Lang.T("Δυναμώνει κάθε κανάλι ώστε η πιο δυνατή στιγμή του να φτάνει σε αυτό το επίπεδο.", "Makes each track as loud as its loudest moment allows."), .Run = AddressOf Dsp.Normalize, .Params = {P(Lang.T("Κορυφή", "Peak"), -12, 0, -1, 0.5, " dB")}},
            New Effect With {.Id = "noise", .Name = Lang.T("Αφαίρεση θορύβου", "Noise removal"), .Hint = Lang.T("Για σταθερό θόρυβο, π.χ. φύσημα ή βουητό. Βρίσκει μόνη της πώς ακούγεται ο θόρυβος στα ήσυχα σημεία.", "For steady noise such as hiss or hum. It learns the noise from the quiet moments."), .Run = AddressOf Dsp.Denoise, .Params = {P(Lang.T("Μείωση", "Reduction"), 3, 30, 12, 1, " dB"), P(Lang.T("Ευαισθησία", "Sensitivity"), 0.5, 4, 2.2, 0.1, "")}},
            New Effect With {.Id = "eq", .Name = Lang.T("Ισοσταθμιστής (EQ)", "Equalizer (EQ)"), .Run = AddressOf Dsp.Equalize, .Params = {P("80 Hz", -12, 12, 0, 0.5, " dB"), P("250 Hz", -12, 12, 0, 0.5, " dB"), P("1 kHz", -12, 12, 0, 0.5, " dB"), P("4 kHz", -12, 12, 0, 0.5, " dB"), P("10 kHz", -12, 12, 0, 0.5, " dB")}},
            New Effect With {.Id = "compressor", .Name = Lang.T("Συμπιεστής", "Compressor"), .Hint = Lang.T("Χαμηλώνει τα δυνατά σημεία, ώστε η ένταση να είναι πιο ομοιόμορφη.", "Turns loud moments down, so the volume is more even."), .Run = AddressOf Dsp.Compress, .Params = {P(Lang.T("Κατώφλι", "Threshold"), -48, 0, -20, 1, " dB"), P(Lang.T("Αναλογία", "Ratio"), 1.5, 12, 3, 0.5, ":1"), P(Lang.T("Ενίσχυση μετά", "Make-up gain"), 0, 18, 4, 0.5, " dB")}},
            New Effect With {.Id = "reverb", .Name = "Reverb", .Hint = Lang.T("Αίσθηση χώρου, από μικρό δωμάτιο ως μεγάλη αίθουσα.", "The feeling of a room, from small to large hall."), .Run = AddressOf Dsp.Reverb, .Params = {P(Lang.T("Μέγεθος", "Size"), 0, 100, 50, 1, "%"), P(Lang.T("Ποσότητα", "Amount"), 0, 100, 25, 1, "%")}},
            New Effect With {.Id = "echo", .Name = Lang.T("Ηχώ (echo)", "Echo"), .Run = AddressOf Dsp.Echo, .Params = {P(Lang.T("Καθυστέρηση", "Delay"), 50, 1000, 300, 10, " ms"), P(Lang.T("Επαναλήψεις", "Repeats"), 0, 85, 40, 5, "%"), P(Lang.T("Ποσότητα", "Amount"), 0, 100, 35, 5, "%")}}}
    End Function

    ''' <summary>Auto-tune. The notes come from the singer of the song or from its key.</summary>
    Private Shared Function Tune() As Effect
        Dim fx As New Effect With {.Id = "tune", .Name = "Auto-tune", .Hint = Lang.T("Φέρνει τις φάλτσες νότες στο σωστό ύψος. Για μία φωνή τη φορά.", "Moves notes that are off to the right pitch. For one voice at a time."),
            .Params = {P(Lang.T("Από φυσικό (0) ως ρομπότ (100)", "From natural (0) to robot (100)"), 0, 100, 20, 5, "")},
            .Options = {Lang.T("Οι νότες του τραγουδιστή", "The notes of the song's singer"), Lang.T("Οι νότες που ταιριάζουν στο τραγούδι", "The nearest notes that fit the song")}}
        fx.Run = Sub(ByRef l() As Single, ByRef r() As Single, v() As Double, ct As CancellationToken)
                     Dim guide() As Single = Nothing, other() As Single = Nothing
                     If v(1) = 0 AndAlso fx.Track = Stems.Recording AndAlso fx.Song IsNot Nothing Then
                         SongEditor.ReadPart(fx.Song.TrackFile(StemKind.Vocals), fx.From, l.Length, guide, other)
                         For i = 0 To guide.Length - 1 : guide(i) = (guide(i) + other(i)) * 0.5F : Next
                     End If
                     Tuner.Run(l, r, v(0) / 100, guide, If(fx.Song Is Nothing, -1, Analyzer.MajorOf(fx.Song.Analysis.Key)), ct)
                 End Sub
        Return fx
    End Function

    ''' <summary>What the settings are when nothing was changed.</summary>
    Public Function Defaults() As Double()
        Return Params.Select(Function(p) p.Start).Concat(If(Options.Length > 0, New Double() {0}, New Double() {})).ToArray()
    End Function

    Public Shared Function ById(id As String) As Effect
        Return All().First(Function(e) e.Id = id)
    End Function
End Class

Public Module Dsp
    Private Function Db(x As Double) As Double
        Return Math.Pow(10, x / 20)
    End Function

    Private Sub Each2(ByRef l() As Single, ByRef r() As Single, gain As Func(Of Integer, Double))
        Dim a(l.Length - 1) As Single, b(l.Length - 1) As Single
        For i = 0 To l.Length - 1
            Dim g = CSng(gain(i))
            a(i) = l(i) * g
            b(i) = r(i) * g
        Next
        l = a : r = b
    End Sub

    Public Sub Silence(ByRef l() As Single, ByRef r() As Single, v() As Double, ct As CancellationToken)
        Dim n = l.Length
        l = New Single(n - 1) {}
        r = New Single(n - 1) {}
    End Sub

    Public Sub FadeIn(ByRef l() As Single, ByRef r() As Single, v() As Double, ct As CancellationToken)
        Dim n = l.Length
        Each2(l, r, Function(i) Math.Sin(Math.PI / 2 * i / n))
    End Sub

    Public Sub FadeOut(ByRef l() As Single, ByRef r() As Single, v() As Double, ct As CancellationToken)
        Dim n = l.Length
        Each2(l, r, Function(i) Math.Sin(Math.PI / 2 * (n - 1 - i) / n))
    End Sub

    Public Sub Gain(ByRef l() As Single, ByRef r() As Single, v() As Double, ct As CancellationToken)
        Dim g = Db(v(0))
        Each2(l, r, Function(i) g)
    End Sub

    Public Sub Normalize(ByRef l() As Single, ByRef r() As Single, v() As Double, ct As CancellationToken)
        Dim peak = 0.0F
        For i = 0 To l.Length - 1 : peak = Math.Max(peak, Math.Max(Math.Abs(l(i)), Math.Abs(r(i)))) : Next
        If peak < 0.001F Then Return          ' practically silence: only noise would get louder
        Dim g = Db(v(0)) / peak
        Each2(l, r, Function(i) g)
    End Sub

    ' ---------- equalizer: five filters after each other ----------

    Public Sub Equalize(ByRef l() As Single, ByRef r() As Single, v() As Double, ct As CancellationToken)
        Dim hz = {80.0, 250.0, 1000.0, 4000.0, 10000.0}
        Dim a = CType(l.Clone(), Single()), b = CType(r.Clone(), Single())
        For band = 0 To 4
            If Math.Abs(v(band)) < 0.01 Then Continue For
            ct.ThrowIfCancellationRequested()
            Dim c = Filter(hz(band), v(band), If(band = 0, -1, If(band = 4, 1, 0)))
            RunFilter(a, c)
            RunFilter(b, c)
        Next
        l = a : r = b
    End Sub

    ''' <summary>Coefficients from the Audio EQ Cookbook. shape: -1 low shelf, 0 bell, 1 high shelf.</summary>
    Private Function Filter(hz As Double, gainDb As Double, shape As Integer) As Double()
        Dim a = Math.Pow(10, gainDb / 40), w = 2 * Math.PI * hz / Pcm.Rate
        Dim cs = Math.Cos(w), sn = Math.Sin(w)
        Dim b0, b1, b2, a0, a1, a2 As Double
        If shape = 0 Then
            Dim al = sn / (2 * 0.9)
            b0 = 1 + al * a : b1 = -2 * cs : b2 = 1 - al * a
            a0 = 1 + al / a : a1 = -2 * cs : a2 = 1 - al / a
        Else
            Dim q = 2 * Math.Sqrt(a) * (sn / 2 * Math.Sqrt(2))
            Dim s = -shape         ' the two shelves are mirror images
            b0 = a * ((a + 1) - s * (a - 1) * cs + q)
            b1 = s * 2 * a * ((a - 1) - s * (a + 1) * cs)
            b2 = a * ((a + 1) - s * (a - 1) * cs - q)
            a0 = (a + 1) + s * (a - 1) * cs + q
            a1 = -s * 2 * ((a - 1) + s * (a + 1) * cs)
            a2 = (a + 1) + s * (a - 1) * cs - q
        End If
        Return {b0 / a0, b1 / a0, b2 / a0, a1 / a0, a2 / a0}
    End Function

    Private Sub RunFilter(x() As Single, c() As Double)
        Dim z1 = 0.0, z2 = 0.0
        For i = 0 To x.Length - 1
            Dim v = CDbl(x(i))
            Dim y = c(0) * v + z1
            z1 = c(1) * v - c(3) * y + z2
            z2 = c(2) * v - c(4) * y
            x(i) = CSng(y)
        Next
    End Sub

    ' ---------- compressor ----------

    Public Sub Compress(ByRef l() As Single, ByRef r() As Single, v() As Double, ct As CancellationToken)
        Dim limit = v(0), slope = 1 - 1 / v(1), makeup = Db(v(2))
        Dim attack = Math.Exp(-1 / (0.008 * Pcm.Rate)), release = Math.Exp(-1 / (0.15 * Pcm.Rate))
        Dim a(l.Length - 1) As Single, b(l.Length - 1) As Single
        Dim cut = 0.0         ' dB taken away at the moment
        For i = 0 To l.Length - 1
            Dim level = Math.Max(Math.Abs(l(i)), Math.Abs(r(i)))
            Dim over = 20 * Math.Log10(level + 0.000001) - limit
            Dim want = If(over > 0, over * slope, 0)
            Dim k = If(want > cut, attack, release)
            cut = want + (cut - want) * k
            Dim g = CSng(Math.Pow(10, -cut / 20) * makeup)
            a(i) = l(i) * g
            b(i) = r(i) * g
        Next
        l = a : r = b
    End Sub

    ' ---------- echo ----------

    Public Sub Echo(ByRef l() As Single, ByRef r() As Single, v() As Double, ct As CancellationToken)
        Dim delay = CInt(v(0) * Pcm.Rate / 1000), again = v(1) / 100, wet = CSng(v(2) / 100)
        ' until it is 50 dB quieter
        Dim repeats = If(again < 0.01, 1, CInt(Math.Ceiling(Math.Log(0.003) / Math.Log(again))))
        Dim n = l.Length, tail = CInt(Math.Min(delay * CLng(repeats), 15L * Pcm.Rate))
        l = EchoOne(l, n + tail, delay, CSng(again), wet)
        r = EchoOne(r, n + tail, delay, CSng(again), wet)
    End Sub

    Private Function EchoOne(x() As Single, total As Integer, delay As Integer, again As Single, wet As Single) As Single()
        Dim line(total - 1) As Single, y(total - 1) As Single
        For i = 0 To total - 1
            Dim dry = If(i < x.Length, x(i), 0F)
            Dim e = 0.0F
            If i >= delay Then e = line(i - delay)
            line(i) = dry + e * again
            y(i) = dry + e * wet
        Next
        Return y
    End Function

    ' ---------- reverb: eight combs side by side, then four all-pass filters (the classic Schroeder design) ----------

    Private ReadOnly Combs As Integer() = {1116, 1188, 1277, 1356, 1422, 1491, 1557, 1617}
    Private ReadOnly Passes As Integer() = {556, 441, 341, 225}

    Public Sub Reverb(ByRef l() As Single, ByRef r() As Single, v() As Double, ct As CancellationToken)
        Dim again = CSng(0.7 + 0.28 * v(0) / 100), wet = CSng(v(1) / 100)
        Dim n = l.Length
        Dim seconds = 0.5 + 3.5 * v(0) / 100
        Dim total = n + CInt(seconds * Pcm.Rate)
        Dim input(total - 1) As Single
        For i = 0 To n - 1 : input(i) = (l(i) + r(i)) * 0.03F : Next
        Dim wl = Room(input, again, 0), wr = Room(input, again, 23)
        ct.ThrowIfCancellationRequested()
        Dim a(total - 1) As Single, b(total - 1) As Single
        For i = 0 To total - 1
            ' the last half second fades to nothing
            Dim f = If(i > total - 22050, (total - i) / 22050.0F, 1.0F)
            Dim dry = 1 - wet * 0.5F
            a(i) = If(i < n, l(i) * dry, 0F) + wl(i) * wet * f
            b(i) = If(i < n, r(i) * dry, 0F) + wr(i) * wet * f
        Next
        l = a : r = b
    End Sub

    Private Function Room(x() As Single, again As Single, spread As Integer) As Single()
        Dim y(x.Length - 1) As Single
        For Each size In Combs
            Dim buf(size + spread - 1) As Single
            Dim p = 0, low = 0.0F
            For i = 0 To x.Length - 1
                Dim o = buf(p)
                low = o * 0.75F + low * 0.25F
                buf(p) = x(i) + low * again
                y(i) += o
                p += 1
                If p = buf.Length Then p = 0
            Next
        Next
        For Each size In Passes
            Dim buf(size + spread - 1) As Single
            Dim p = 0
            For i = 0 To y.Length - 1
                Dim o = buf(p), v = y(i)
                buf(p) = v + o * 0.5F
                y(i) = o - v
                p += 1
                If p = buf.Length Then p = 0
            Next
        Next
        Return y
    End Function

    ' ---------- noise ----------

    ''' <summary>
    ''' Measures for every frequency how loud it is in the quiet moments, and turns a frequency down whenever it is not
    ''' clearly louder than that.
    ''' </summary>
    Public Sub Denoise(ByRef l() As Single, ByRef r() As Single, v() As Double, ct As CancellationToken)
        Const N As Integer = 2048, Hop As Integer = 512, Half As Integer = N \ 2
        If l.Length < N * 4 Then Return
        Dim least = Db(-v(0)), strength = v(1)
        Dim fft As New Fft(N)
        Dim win = BandApart.Fft.Hann(N)
        Dim len = l.Length
        Dim frames = (len + N) \ Hop
        Dim srcL = l, srcR = r
        Dim re(N - 1) As Single, im(N - 1) As Single
        Dim load = Sub(f As Integer)
                       Dim start = f * Hop - (N - Hop)
                       For i = 0 To N - 1
                           Dim p = start + i
                           Dim ok = p >= 0 AndAlso p < len
                           re(i) = If(ok, srcL(p) * win(i), 0F)
                           im(i) = If(ok, srcR(p) * win(i), 0F)
                       Next
                       fft.Forward(re, im)
                   End Sub
        Dim level = Function(b As Integer) As Double
                        Dim m = (N - b) And (N - 1)
                        Return Math.Sqrt((CDbl(re(b)) * re(b) + CDbl(im(b)) * im(b) + CDbl(re(m)) * re(m) + CDbl(im(m)) * im(m)) / 2)
                    End Function
        ' the noise: the quietest seventh of the moments
        Dim stride = Math.Max(1, frames \ 1200)
        Dim used = New List(Of Single())
        For f = 4 To frames - 5 Step stride
            load(f)
            Dim row(Half) As Single
            For b = 0 To Half : row(b) = CSng(level(b)) : Next
            If row.Sum() > 0.0001F Then used.Add(row)
        Next
        If used.Count < 4 Then Return
        Dim noise(Half) As Double
        Dim col(used.Count - 1) As Single
        For b = 0 To Half
            For i = 0 To used.Count - 1 : col(i) = used(i)(b) : Next
            Array.Sort(col)
            noise(b) = col(used.Count \ 7) * 2.2        ' from the lower edge to the average of random noise
        Next
        Dim yl(len + N - 1) As Single, yr(len + N - 1) As Single
        Dim old(Half) As Double
        Dim g(Half) As Double, s(Half) As Double
        For f = 0 To frames - 1
            If (f And 255) = 0 Then ct.ThrowIfCancellationRequested()
            load(f)
            For b = 0 To Half
                Dim ratio = strength * noise(b) / (level(b) + 0.000000001)
                g(b) = Math.Max(least, Math.Sqrt(Math.Max(0, 1 - ratio * ratio)))
            Next
            ' neighbours in frequency and time move together, otherwise single tones flutter
            For b = 0 To Half
                Dim a = Math.Max(0, b - 1), z = Math.Min(Half, b + 1)
                s(b) = Math.Max((g(a) + 2 * g(b) + g(z)) / 4, old(b) * 0.75)
                old(b) = s(b)
            Next
            For b = 0 To Half
                Dim k = CSng(s(b))
                re(b) *= k : im(b) *= k
                If b > 0 AndAlso b < Half Then re(N - b) *= k : im(N - b) *= k
            Next
            fft.Inverse(re, im)
            Dim start = f * Hop - (N - Hop)
            For i = 0 To N - 1
                Dim p = start + i
                If p >= 0 AndAlso p < len Then
                    yl(p) += re(i) * win(i) / 1.5F         ' four overlapping squared windows add up to 1.5
                    yr(p) += im(i) * win(i) / 1.5F
                End If
            Next
        Next
        Array.Resize(yl, len)
        Array.Resize(yr, len)
        l = yl : r = yr
    End Sub
End Module
