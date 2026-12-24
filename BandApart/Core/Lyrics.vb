Imports System.Globalization
Imports System.IO
Imports System.Text
Imports System.Text.RegularExpressions
Imports System.Threading
Imports System.Threading.Tasks
Imports Whisper.net
Imports Whisper.net.LibraryLoader

Public Class LyricWord
    Public Property Start As Double
    Public Property Finish As Double
    Public Property Text As String
End Class

Public Class LyricLine
    Public Property Start As Double
    Public Property Finish As Double
    Public Property Words As New List(Of LyricWord)

    Public Function Text() As String
        Return String.Join(" ", Words.Select(Function(w) w.Text))
    End Function

    ''' <summary>Splits a text into words and spreads the time over them by their length.</summary>
    Public Shared Function FromText(start As Double, finish As Double, text As String) As LyricLine
        Dim r As New LyricLine With {.Start = start, .Finish = finish}
        Dim parts = text.Split({" "c, ChrW(9)}, StringSplitOptions.RemoveEmptyEntries)
        Dim total = parts.Sum(Function(p) p.Length + 1)
        Dim t = start
        For Each p In parts
            Dim d = (finish - start) * (p.Length + 1) / Math.Max(1, total)
            r.Words.Add(New LyricWord With {.Start = t, .Finish = t + d, .Text = p})
            t += d
        Next
        Return r
    End Function
End Class

Public Module Lyrics
    ''' <summary>Groups words into lines that a singer can read.</summary>
    Public Function ToLines(words As IEnumerable(Of LyricWord)) As List(Of LyricLine)
        Dim res As New List(Of LyricLine)
        Dim cur As LyricLine = Nothing
        For Each w In words
            Dim fresh = cur Is Nothing
            If Not fresh Then
                Dim len = cur.Text().Length
                Dim prev = cur.Words.Last()
                Dim endsPhrase = ",.!?;:·…".Contains(prev.Text.Last())
                fresh = w.Start - prev.Finish > 0.9 OrElse len + w.Text.Length > 44 OrElse (endsPhrase AndAlso len > 14)
            End If
            If fresh Then
                cur = New LyricLine With {.Start = w.Start}
                res.Add(cur)
            End If
            cur.Words.Add(w)
            cur.Finish = w.Finish
        Next
        Return res
    End Function

    Public Function ToLrc(lines As IEnumerable(Of LyricLine), title As String, artist As String) As String
        Dim sb As New StringBuilder
        If artist <> "" Then sb.AppendLine("[ar:" & artist & "]")
        If title <> "" Then sb.AppendLine("[ti:" & title & "]")
        For Each l In lines
            sb.AppendLine("[" & Stamp(l.Start) & "]" & l.Text())
        Next
        Return sb.ToString()
    End Function

    Public Function Stamp(seconds As Double) As String
        Dim cs = CLng(Math.Round(Math.Max(0, seconds) * 100))
        Return String.Format(CultureInfo.InvariantCulture, "{0:00}:{1:00}.{2:00}", cs \ 6000, (cs \ 100) Mod 60, cs Mod 100)
    End Function

    ''' <summary>Reads LRC text. Lines that did not change keep the exact word times they had.</summary>
    Public Function FromLrc(text As String, songSeconds As Double, Optional old As List(Of LyricLine) = Nothing) As List(Of LyricLine)
        Dim found As New List(Of Tuple(Of Double, String))
        For Each raw In text.Split(vbLf)
            Dim line = raw.Trim()
            Dim stamps = Regex.Matches(line, "\[(\d+):(\d{1,2}(?:[.:]\d{1,3})?)\]")
            If stamps.Count = 0 Then Continue For
            Dim body = Regex.Replace(Regex.Replace(line, "\[[^\]]*\]", ""), "<\d+:\d+(?:\.\d+)?>", "").Trim()
            If body = "" Then Continue For
            For Each m As Match In stamps
                found.Add(Tuple.Create(Integer.Parse(m.Groups(1).Value) * 60 + Double.Parse(m.Groups(2).Value.Replace(":"c, "."c), CultureInfo.InvariantCulture), body))
            Next
        Next
        found = found.OrderBy(Function(x) x.Item1).ToList()
        Dim res As New List(Of LyricLine)
        For i = 0 To found.Count - 1
            Dim start = found(i).Item1, body = found(i).Item2
            Dim same = old?.FirstOrDefault(Function(o) Math.Abs(o.Start - start) < 0.011 AndAlso o.Text() = body)
            If same IsNot Nothing Then
                res.Add(same)
                Continue For
            End If
            Dim nextStart = If(i + 1 < found.Count, found(i + 1).Item1, Math.Max(start + 4, songSeconds))
            Dim finish = Math.Min(nextStart, start + Math.Max(1.5, body.Length * 0.11))
            res.Add(LyricLine.FromText(start, Math.Max(start + 0.2, finish), body))
        Next
        Return res
    End Function

    ''' <summary>Which engine files are needed.</summary>
    Public Function Needs(gpu As Boolean) As String()
        Return {"whisper-model", If(gpu, "whisper-vulkan", "whisper-cpu")}
    End Function

    Private _engineLoaded As String

    ''' <summary>Writes down the words of the vocal stem with their times.</summary>
    Public Async Function TranscribeAsync(vocalsPcm As String, language As String, useGpu As Boolean, progress As Action(Of Integer), ct As CancellationToken) As Task(Of List(Of LyricLine))
        Dim samples = Await Task.Run(Function() ToMono16k(vocalsPcm), ct).ConfigureAwait(False)
        Dim level = Loudness(samples)
        If OperatingSystem.IsWindows() Then
            ' Windows can hold one Whisper engine per run of the program
            If _engineLoaded Is Nothing Then
                _engineLoaded = If(useGpu, "whisper-gpu", "whisper-cpu")
                RuntimeOptions.LibraryPath = Path.Combine(Paths.Tools, _engineLoaded, "whisper.dll")
                RuntimeOptions.RuntimeLibraryOrder = New List(Of RuntimeLibrary) From {If(useGpu, RuntimeLibrary.Vulkan, RuntimeLibrary.Cpu)}
            End If
        End If
        Dim words As New List(Of LyricWord)
        Dim parts = SungParts(level, samples.Length)
        If parts.Count = 0 Then Return New List(Of LyricLine)
        ' the longest part decides the language for the whole song
        Dim order = parts.OrderByDescending(Function(p) p.Item2 - p.Item1).ToList()
        Using factory = WhisperFactory.FromPath(Asset.ById("whisper-model").Target(), New WhisperFactoryOptions With {.UseGpu = useGpu})
            For i = 0 To order.Count - 1
                ct.ThrowIfCancellationRequested()
                Dim part = order(i)
                Dim piece(Math.Max(17600, part.Item2 - part.Item1) - 1) As Single
                Array.Copy(samples, part.Item1, piece, 0, part.Item2 - part.Item1)
                Dim b = factory.CreateBuilder().WithThreads(Math.Clamp(Environment.ProcessorCount - 1, 1, 8)).
                    WithTokenTimestamps().WithMaxSegmentLength(1).SplitOnWord().WithNoContext()
                If language = "auto" Then b = b.WithLanguageDetection() Else b = b.WithLanguage(language)
                Dim found As New List(Of LyricWord)
                Using proc = b.Build()
                    Dim e = proc.ProcessAsync(piece, ct).GetAsyncEnumerator(ct)
                    Dim failure As Runtime.ExceptionServices.ExceptionDispatchInfo = Nothing
                    Try
                        While Await e.MoveNextAsync().ConfigureAwait(False)
                            AddWord(found, e.Current)
                            If language = "auto" AndAlso Not String.IsNullOrEmpty(e.Current.Language) Then language = e.Current.Language
                        End While
                    Catch ex As Exception
                        failure = Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(ex)
                    End Try
                    Await e.DisposeAsync().ConfigureAwait(False)
                    failure?.Throw()
                End Using
                Dim offset = part.Item1 / 16000.0, limit = part.Item2 / 16000.0
                For Each w In found
                    w.Start = Math.Min(w.Start + offset, limit)
                    w.Finish = Math.Clamp(w.Finish + offset, w.Start, limit)
                    words.Add(w)
                Next
                progress?.Invoke(100 * (i + 1) \ order.Count)
            Next
        End Using
        Return ToLines(DropRepeats(words.OrderBy(Function(w) w.Start).ToList()))
    End Function

    ''' <summary>
    ''' The parts of the song with singing (from, to in samples), at most 28 s long each. Speech recognition on silence
    ''' invents words and moves the first word too early, so it only gets to hear these.
    ''' </summary>
    Public Function SungParts(level() As Single, samples As Integer) As List(Of Tuple(Of Integer, Integer))
        Dim res As New List(Of Tuple(Of Integer, Integer))
        Dim sorted = level.OrderBy(Function(x) x).ToArray()
        Dim limit = Math.Max(0.003F, sorted(CInt(Math.Floor((sorted.Length - 1) * 0.95))) * 0.08F)
        Const pad As Integer = 3, gap As Integer = 15, longest As Integer = 280
        Dim start = -1, last = -1
        Dim close = Sub()
                        If start >= 0 AndAlso last - start >= 2 Then res.Add(Tuple.Create(Math.Max(0, start - pad) * 1600, Math.Min(samples, (last + 1 + pad) * 1600)))
                        start = -1
                    End Sub
        For i = 0 To level.Length - 1
            Dim loud = level(i) > limit
            If start >= 0 AndAlso (i - last > gap OrElse i - start >= longest OrElse (i - start > 180 AndAlso i - last >= 4)) Then close()
            If loud Then
                If start < 0 Then start = i
                last = i
            End If
        Next
        close()
        Return res
    End Function

    Private Sub AddWord(words As List(Of LyricWord), s As SegmentData)
        Dim raw = If(s.Text, "")
        Dim text = raw.Trim()
        If text = "" OrElse text.StartsWith("["c) OrElse text.StartsWith("("c) OrElse text.StartsWith("♪"c) Then Return
        Dim a = s.Start.TotalSeconds, z = Math.Max(s.End.TotalSeconds, s.Start.TotalSeconds + 0.05)
        ' without a space in front it is the rest of the previous word (or punctuation)
        If words.Count > 0 AndAlso Not Char.IsWhiteSpace(raw(0)) AndAlso a - words.Last().Finish < 0.6 Then
            words.Last().Text &= text
            words.Last().Finish = Math.Max(words.Last().Finish, z)
            Return
        End If
        words.Add(New LyricWord With {.Start = a, .Finish = z, .Text = text})
    End Sub

    ''' <summary>In long quiet parts speech recognition sometimes repeats one word again and again.</summary>
    Public Function DropRepeats(words As List(Of LyricWord)) As List(Of LyricWord)
        Dim res As New List(Of LyricWord)
        Dim run = 0
        For Each w In words
            If res.Count > 0 AndAlso String.Equals(res.Last().Text, w.Text, StringComparison.OrdinalIgnoreCase) Then run += 1 Else run = 0
            If run < 8 Then res.Add(w)
        Next
        Return res
    End Function

    ' loudness of every 0.1 s
    Private Function Loudness(x() As Single) As Single()
        Dim r(x.Length \ 1600) As Single
        For i = 0 To r.Length - 1
            Dim s = 0.0
            For j = i * 1600 To Math.Min(x.Length, (i + 1) * 1600) - 1 : s += x(j) * x(j) : Next
            r(i) = CSng(Math.Sqrt(s / 1600))
        Next
        Return r
    End Function

    ''' <summary>44.1 kHz stereo -> 16 kHz mono, with a low-pass filter so that nothing folds back.</summary>
    Public Function ToMono16k(file As String) As Single()
        Using r As New PcmReader(file)
            Dim n = CInt(Math.Min(Integer.MaxValue \ 8, r.Frames * 16000 \ Pcm.Rate))
            Dim out(n - 1) As Single
            Const half As Integer = 40
            Const cut As Double = 7400.0 / 22050
            Const block As Integer = 16000
            Dim ratio = Pcm.Rate / 16000.0
            ' 160 output samples span exactly 441 input samples, so 160 filters are enough
            Dim taps(159)() As Single
            For p = 0 To 159
                Dim frac = p * ratio - Math.Floor(p * ratio)
                Dim h(half * 2 - 1) As Single
                Dim sum = 0.0
                For i = 0 To half * 2 - 1
                    Dim d = i - half + 1 - frac
                    Dim v = If(Math.Abs(d) < 0.000001, cut, Math.Sin(Math.PI * cut * d) / (Math.PI * d)) * (0.5 + 0.5 * Math.Cos(Math.PI * d / (half + 1)))
                    h(i) = CSng(v) : sum += v
                Next
                For i = 0 To h.Length - 1 : h(i) = CSng(h(i) / sum) : Next
                taps(p) = h
            Next
            Dim len = CInt(Math.Ceiling(block * ratio)) + half * 2 + 2
            Dim buf(len * 2 - 1) As Short
            For first = 0 To n - 1 Step block
                Dim origin = CLng(Math.Floor(first * ratio)) - half + 1
                r.Read(origin, buf, len)
                For i = first To Math.Min(n, first + block) - 1
                    Dim p0 = CInt(CLng(i) * Pcm.Rate \ 16000 - half + 1 - origin)
                    Dim h = taps(i Mod 160)
                    Dim s = 0.0F
                    For q = 0 To h.Length - 1
                        s += (CSng(buf((p0 + q) * 2)) + buf((p0 + q) * 2 + 1)) * h(q)
                    Next
                    out(i) = s / 32767.0F      ' (L + R) / 2 * headroom 2
                Next
            Next
            Return out
        End Using
    End Function
End Module
