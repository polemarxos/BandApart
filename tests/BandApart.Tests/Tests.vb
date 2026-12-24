Imports System.IO
Imports System.Threading
Imports Xunit

Public Class CoreTests
    Private Shared Function Noise(n As Integer, seed As Integer) As Single()
        Dim r As New Random(seed)
        Return Enumerable.Range(0, n).Select(Function(i) CSng(r.NextDouble() - 0.5)).ToArray()
    End Function

    <Fact> Public Sub Fft_RoundTrip()
        Dim f As New Fft(2048), a = Noise(2048, 1), b = Noise(2048, 2)
        Dim re = CType(a.Clone(), Single()), im = CType(b.Clone(), Single())
        f.Forward(re, im)
        Assert.Equal(CDbl(a.Sum()), re(0), 2)
        f.Inverse(re, im)
        For i = 0 To 2047
            Assert.InRange(re(i) - a(i), -0.00001F, 0.00001F)
            Assert.InRange(im(i) - b(i), -0.00001F, 0.00001F)
        Next
    End Sub

    <Fact> Public Sub Windows_CoverTheWholeSong()
        For Each m In ModelSpec.All
            Dim w = Separator.MakeWindow(m.Chunk, m.Fade)
            For Each frames In {1L, 44100L, CLng(m.HopLength), CLng(m.HopLength) + 1, 10000019L}
                Dim n = m.ChunkCount(frames)
                Dim finish = -CLng(m.LeadIn) + CLng(n - 1) * m.HopLength + m.Chunk
                Assert.True(finish >= frames, m.Id)
            Next
            Assert.All(w, Sub(x) Assert.InRange(x, 0.000001F, 1.0F))
        Next
    End Sub

    <Theory, InlineData(0.0, "sw-none"), InlineData(4.0, "sw4"), InlineData(8.0, "sw13"), InlineData(16.0, "sw13")>
    Public Sub BestModel(vram As Double, id As String)
        Assert.Equal(If(id = "sw-none", "demucs", id), ModelSpec.Best(vram).Id)
    End Sub

    Private Shared Function Tone(hz As Double, seconds As Double) As Single()
        Dim n = CInt(seconds * 44100)
        Dim x(n * 2 - 1) As Single
        For i = 0 To n - 1
            x(i * 2) = CSng(0.5 * Math.Sin(2 * Math.PI * hz * i / 44100))
            x(i * 2 + 1) = x(i * 2)
        Next
        Return x
    End Function

    Private Shared Function RunStretch(x() As Single, speed As Double, semi As Double) As List(Of Single)
        Dim p = 0
        Dim s As New Stretcher(Function(buf, frames)
                                   Dim n = Math.Min(frames, x.Length \ 2 - p)
                                   Array.Copy(x, p * 2, buf, 0, n * 2)
                                   p += n
                                   Return n
                               End Function) With {.Speed = speed, .Semitones = semi}
        Dim res As New List(Of Single), b(2047) As Single
        Do
            Dim n = s.Read(b, 1024)
            For i = 0 To n - 1 : res.Add(b(i * 2)) : Next
            If n < 1024 Then Exit Do
        Loop
        Return res
    End Function

    Private Shared Function Frequency(x As List(Of Single)) As Double
        Dim a = x.Count \ 4, z = x.Count * 3 \ 4, c = 0
        For i = a To z
            If x(i) >= 0 AndAlso x(i - 1) < 0 Then c += 1
        Next
        Return c / ((z - a) / 44100.0)
    End Function

    <Theory, InlineData(1.0, 0.0), InlineData(0.5, 0.0), InlineData(1.5, 0.0), InlineData(1.0, 5.0), InlineData(1.0, -5.0), InlineData(0.75, 3.0), InlineData(1.5, -7.0)>
    Public Sub Stretch_LengthPitchAndLevel(speed As Double, semi As Double)
        Dim y = RunStretch(Tone(440, 4), speed, semi)
        Assert.InRange(y.Count / 44100.0, 4 / speed - 0.12, 4 / speed + 0.12)
        Assert.InRange(Frequency(y), 440 * Math.Pow(2, semi / 12) * 0.985, 440 * Math.Pow(2, semi / 12) * 1.015)
        Dim rms = Math.Sqrt(y.Average(Function(v) CDbl(v) * v))
        Assert.InRange(rms, 0.33, 0.37)
    End Sub

    Friend Shared Function TempDir() As String
        Dim d = Path.Combine(Path.GetTempPath(), "bandapart-test-" & Guid.NewGuid().ToString("N"))
        Directory.CreateDirectory(d)
        Return d
    End Function

    Private Shared Function MakeStems(frames As Integer, value As Func(Of Integer, Integer, Single)) As String()
        Dim d = TempDir()
        Dim files = Stems.Ids.Select(Function(k) Path.Combine(d, k & ".pcm")).ToArray()
        For s = 0 To 5
            Dim x(frames - 1) As Single
            Dim k = s
            For i = 0 To frames - 1 : x(i) = value(k, i) : Next
            Using w As New PcmWriter(files(s)) : w.Write(x, x, 0, frames) : End Using
        Next
        Return files
    End Function

    <Fact> Public Sub Mixer_MuteSoloVolumeLoopSeek()
        Using e As New MixEngine(MakeStems(44100, Function(s, i) CSng(0.05 * (s + 1))))
            Dim b(2047) As Single
            Dim level = Function() As Single
                            e.Read(b, 1024) : e.Read(b, 1024)
                            Return b(500)
                        End Function
            Assert.Equal(1.05, level(), 3)
            e.State.Mute(5) = True
            Assert.Equal(0.75, level(), 3)
            e.State.Solo(0) = True
            Assert.Equal(0.05, level(), 3)
            e.State.Solo(5) = True   ' muted wins over solo
            Assert.Equal(0.05, level(), 3)
            e.State.Volume(0) = 0.5F
            Assert.Equal(0.025, level(), 3)
            e.State.Pan(0) = -1
            level()
            Assert.Equal(0, b(501), 4)
            e.LoopStart = 10000 : e.LoopEnd = 20000 : e.LoopOn = True
            e.Position = 19500
            e.Read(b, 1024)
            Assert.InRange(e.Position, 10000L, 20000L)
            e.LoopOn = False
            e.Position = 44000
            Assert.Equal(100, e.Read(b, 1024))
            Assert.Equal(0, e.Read(b, 1024))
        End Using
    End Sub

    <Fact> Public Sub Mixer_ReportsPositionWhileSlow()
        Using e As New MixEngine(MakeStems(44100 * 6, Function(s, i) 0.01F))
            e.Speed = 0.5
            Dim b(8819) As Single
            For i = 1 To 20 : e.Read(b, 4410) : Next    ' 2 s heard = 1 s of the song
            Assert.InRange(e.Position / 44100.0, 0.93, 1.07)
            e.LoopStart = 44100 : e.LoopEnd = 66150 : e.LoopOn = True : e.RampUp = True
            e.Position = 44100
            For i = 1 To 200
                e.Read(b, 4410)
                Assert.InRange(e.Position, 44100L - 4000, 66150L)
            Next
            Assert.InRange(e.Speed, 0.6, 1.0)
        End Using
    End Sub

    <Theory, InlineData(1.0), InlineData(0.5), InlineData(1.5)>
    Public Sub Player_PositionFollowsWhatIsHeard(speed As Double)
        Using e As New MixEngine(MakeStems(44100 * 8, Function(s, i) 0.3F))
            e.Position = 44100
            e.Speed = speed
            Dim f As New Player.Feed(e)
            Dim b(9407) As Byte       ' 2352 frames, as the sound device asks for them
            For i = 0 To 59
                Assert.Equal(9408, f.Read(b, 0, 9408))
                If i < 3 Then Continue For
                ' three buffers wait in the device: what is heard is older than what was read
                Dim heard = CLng(i - 2) * 2352
                Assert.InRange(f.SongFrameAt(heard) - (44100 + heard * speed), -1800.0, 1800.0)
            Next
            ' six stems of 0.3 would be 1.8: the peak is rounded, never wrapped to the other side
            Dim v = BitConverter.ToInt16(b, 0)
            Assert.InRange(CInt(v), 32000, 32767)
            While f.Read(b, 0, 9408) = 9408 : End While
            Assert.True(f.Finished)
        End Using
    End Sub

    <Fact> Public Sub Pcm_KeepsPeaksAboveFullScale()
        Dim d = TempDir(), f = Path.Combine(d, "a.pcm")
        Using w As New PcmWriter(f) : w.Write({1.4F, -1.4F, Single.NaN}, {0.5F, 9, -9}, 0, 3) : End Using
        Using r As New PcmReader(f)
            Dim s(9) As Short
            r.Read(-1, s, 5)
            Assert.Equal(0, CInt(s(0)))
            Assert.Equal(1.4, s(2) / 32767.0 * Pcm.Headroom, 3)
            Assert.Equal(0, CInt(s(6)))
            Assert.Equal(32767, CInt(s(5)))
            Assert.Equal(0, CInt(s(8)))
        End Using
    End Sub

    <Fact> Public Sub Lrc_RoundTripAndEdit()
        Dim words = "Καλημέρα ήλιε μου, πάμε μαζί στη θάλασσα τώρα".Split(" "c).Select(Function(t, i) New LyricWord With {.Text = t, .Start = i, .Finish = i + 0.8}).ToList()
        Dim lines = Lyrics.ToLines(words)
        Assert.Equal(2, lines.Count)
        Dim lrc = Lyrics.ToLrc(lines, "Τίτλος", "")
        Assert.Contains("[00:00.00]Καλημέρα ήλιε μου,", lrc)
        Dim back = Lyrics.FromLrc(lrc, 20, lines)
        Assert.Equal(2, back.Count)
        Assert.Same(lines(0), back(0))
        Dim changed = Lyrics.FromLrc("[01:02.5]a b" & vbCrLf & "[ti:x]" & vbCrLf & "no time" & vbCrLf & "[00:10][00:20.123]c", 100, lines)
        Assert.Equal({10.0, 20.123, 62.5}, changed.Select(Function(l) l.Start).ToArray())
        Assert.Equal(2, changed(2).Words.Count)
        Assert.Equal("101:01.50", Lyrics.Stamp(6061.5))
    End Sub

    <Fact> Public Sub Lyrics_FindsSungParts()
        Dim level(1199) As Single
        For i = 40 To 100 : level(i) = 0.1F : Next
        For i = 200 To 1100 : level(i) = If(i Mod 100 < 5, 0F, 0.1F) : Next
        Dim p = Lyrics.SungParts(level, 1200 * 1600)
        Assert.Equal(37 * 1600, p(0).Item1)
        Assert.Equal(104 * 1600, p(0).Item2)
        Assert.All(p, Sub(x) Assert.InRange(x.Item2 - x.Item1, 1600, 287 * 1600))
        Assert.InRange(p.Last().Item2, 1100 * 1600, 1104 * 1600)
        Assert.Empty(Lyrics.SungParts(New Single(99) {}, 160000))
    End Sub

    <Fact> Public Sub Lyrics_DropsEndlessRepeats()
        Dim w = Enumerable.Range(0, 50).Select(Function(i) New LyricWord With {.Text = "ναι", .Start = i, .Finish = i + 0.5}).ToList()
        Assert.Equal(8, Lyrics.DropRepeats(w).Count)
    End Sub

    <Fact> Public Sub Names_AreSafeForWindows()
        Assert.Equal("a_b_c", Fmt.SafeName("a/b:c. "))
        Assert.Equal("_CON.x", Fmt.SafeName("CON.x"))
        Assert.Equal("song", Fmt.SafeName("  ..."))
        Assert.Equal(100, Fmt.SafeName(New String("α"c, 300)).Length)
    End Sub

    <Fact> Public Sub Transpose()
        Assert.Equal("Bm", Analyzer.Transpose("Am", 2))
        Assert.Equal("B", Analyzer.Transpose("C", -1))
        Assert.Equal("Ebm", Analyzer.Transpose("C#m", 14))
        Assert.Equal("", Analyzer.Transpose("", 3))
    End Sub

    <Fact> Public Sub Update_VersionsAndSums()
        Assert.True(UpdateLogic.IsNewer(UpdateLogic.ParseVersion("v1.10.0"), New Version(1, 9, 9, 0)))
        Assert.False(UpdateLogic.IsNewer(UpdateLogic.ParseVersion("1.0.0"), New Version(1, 0, 0, 0)))
        Assert.Null(UpdateLogic.ParseVersion("latest"))
        Dim h = New String("a"c, 64)
        Assert.Equal(h, UpdateLogic.HashFromSums("x" & vbCrLf & h.ToUpperInvariant() & "  BandApart-win-x64.zip" & vbCrLf, "BandApart-win-x64.zip"))
        Assert.Equal("", UpdateLogic.HashFromSums(h & "  Other.zip", "BandApart-win-x64.zip"))
    End Sub

    <Fact> Public Sub Ffmpeg_InfoParsing()
        Dim i = Ffmpeg.ParseInfo("Input #0, mp3" & vbLf & "  Metadata:" & vbLf & "    title           : A: B" & vbLf & "    artist          : Ορφέας" & vbLf & "  Duration: 01:02:03.50, start: 0" & vbLf & "  Stream #0:0: Audio: mp3, 44100 Hz")
        Assert.Equal("A: B", i.Title)
        Assert.Equal("Ορφέας", i.Artist)
        Assert.Equal(3723.5, i.Seconds, 2)
        Assert.True(i.HasAudio)
        Assert.False(Ffmpeg.ParseInfo("Stream #0:0: Video: h264").HasAudio)
    End Sub

    <Fact> Public Sub Mono16k_KeepsToneAndLevel()
        Dim d = TempDir(), f = Path.Combine(d, "a.pcm")
        Dim t = Tone(1000, 2).Where(Function(v, i) i Mod 2 = 0).ToArray()
        Using w As New PcmWriter(f) : w.Write(t, t, 0, t.Length) : End Using
        Dim y = Lyrics.ToMono16k(f)
        Assert.InRange(y.Length, 31990, 32000)
        For i = 2000 To 30000 Step 7
            Assert.Equal(0.5 * Math.Sin(2 * Math.PI * 1000 * i / 16000), y(i), 2)
        Next
    End Sub
End Class

''' <summary>End-to-end checks with real models; they run only when BANDAPART_IT names a folder with models and a song.</summary>
Public Class RealTests
    Private Shared ReadOnly Root As String = Environment.GetEnvironmentVariable("BANDAPART_IT")

    <Theory, InlineData("demucs"), InlineData("sw4"), InlineData("sw13")>
    Public Async Function Separate(id As String) As Task
        If Root Is Nothing OrElse Not Environment.GetEnvironmentVariable("BANDAPART_MODELS").Contains(id) Then Return
        Paths.BaseDir = Path.Combine(Root, "home")
        Ffmpeg.ExePath = "ffmpeg"
        Dim clock = Stopwatch.StartNew()
        Dim s = Await Job.SeparateAsync(Environment.GetEnvironmentVariable("BANDAPART_SONG"), ModelSpec.ById(id), -1, Sub(p) File.AppendAllText(Path.Combine(Root, "progress.log"), $"{clock.Elapsed.TotalSeconds:0.0} {p.Stage} {p.Fraction:0.00} {p.Detail}" & vbLf), CancellationToken.None)
        File.WriteAllText(Path.Combine(Root, id & ".txt"), s.Folder)
    End Function

    <Fact> Public Async Function Export() As Task
        If Root Is Nothing OrElse Not Environment.GetEnvironmentVariable("BANDAPART_MODELS").Contains("export") Then Return
        Paths.BaseDir = Path.Combine(Root, "home")
        Ffmpeg.ExePath = "ffmpeg"
        Dim s = SongLibrary.LoadAll().First()
        For Each f In {"mp3", "flac", "wav"}
            Await Exporter.WriteAsync(s, New MixState, 0.8, 2, f, Path.Combine(Root, "έξοδος." & f), "Τίτλος", Nothing, CancellationToken.None)
        Next
        Await Assert.ThrowsAsync(Of IOException)(Function() Exporter.WriteAsync(s, New MixState, 1, 0, "mp3", Path.Combine(Root, "no", "such", "x.mp3"), "t", Nothing, CancellationToken.None))
    End Function

    <Fact> Public Sub Reanalyze()
        If Root Is Nothing OrElse Not Environment.GetEnvironmentVariable("BANDAPART_MODELS").Contains("chords") Then Return
        Paths.BaseDir = Path.Combine(Root, "home")
        For Each s In SongLibrary.LoadAll()
            Dim a = Analyzer.Analyze(s.StemFiles(), CancellationToken.None)
            File.AppendAllText(Path.Combine(Root, "chords.txt"), a.Bpm & " " & a.Key & " " & String.Join(" ", a.Chords.Select(Function(c) $"{c.Start:0.0}{c.Name}")) & vbLf)
        Next
    End Sub

    <Fact> Public Async Function Transcribe() As Task
        If Root Is Nothing OrElse Not Environment.GetEnvironmentVariable("BANDAPART_MODELS").Contains("lyrics") Then Return
        Paths.BaseDir = Path.Combine(Root, "home")
        Dim s = SongLibrary.LoadAll().First()
        Dim l = Await Lyrics.TranscribeAsync(s.StemFiles()(0), "el", False, Nothing, CancellationToken.None)
        File.WriteAllText(Path.Combine(Root, "lyrics.lrc"), Lyrics.ToLrc(l, s.Title, s.Artist))
    End Function
End Class
