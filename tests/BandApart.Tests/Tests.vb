Imports System.Text.Json
Imports System.IO
Imports System.Threading
Imports Xunit

<Collection("files")>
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

    <Fact> Public Sub LongFft_MatchesTheDefinitionAndComesBack()
        For Each f In {New LongFft(15, 512), New LongFft(5, 1024)} : LongFftWorks(f) : Next
    End Sub

    Private Shared Sub LongFftWorks(f As LongFft)
        Dim a = Noise(f.Size, 1), b = Noise(f.Size, 2)
        Dim re = CType(a.Clone(), Single()), im = CType(b.Clone(), Single())
        f.Forward(re, im)
        For Each k In {0, 1, 511, 512, 3000, f.Size - 1}
            Dim x = 0.0, y = 0.0
            For i = 0 To f.Size - 1
                Dim w = -2 * Math.PI * (CLng(i) * k Mod f.Size) / f.Size
                x += a(i) * Math.Cos(w) - b(i) * Math.Sin(w)
                y += a(i) * Math.Sin(w) + b(i) * Math.Cos(w)
            Next
            Assert.InRange(re(k) - x, -0.002, 0.002)
            Assert.InRange(im(k) - y, -0.002, 0.002)
        Next
        f.Inverse(re, im)
        For i = 0 To f.Size - 1 : Assert.InRange(re(i) - a(i), -0.00001F, 0.00001F) : Next
    End Sub

    <Theory>
    <InlineData("Öôáßù êé åãþ", "Φταίω κι εγώ")>
    <InlineData("Ðïýëïò - Óôïõ 'ðá", "Πούλος - Στου 'πα")>
    <InlineData("ÁãÜðç (Live)", "Αγάπη (Live)")>
    <InlineData("FF.C.", "FF.C.")>
    <InlineData("Björk", "Björk")>
    <InlineData("Déjà vu à la été", "Déjà vu à la été")>
    <InlineData("Sigur Rós – Ágætis byrjun", "Sigur Rós – Ágætis byrjun")>
    <InlineData("Mötley Crüe", "Mötley Crüe")>
    <InlineData("Ça ira", "Ça ira")>
    <InlineData("Φταίω", "Φταίω")>
    <InlineData("", "")>
    Public Sub GreekTitles(raw As String, want As String)
        Assert.Equal(want, GreekText.Fix(raw))
    End Sub

    <Fact> Public Sub Windows_CoverTheWholeSong()
        For Each m In ModelSpec.All.Append(ModelSpec.VocalsOnly)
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
        Dim files = Stems.Ids.Take(6).Select(Function(k) Path.Combine(d, k & ".pcm")).ToArray()
        For s = 0 To 5
            Dim x(frames - 1) As Single
            Dim k = s
            For i = 0 To frames - 1 : x(i) = value(k, i) : Next
            Using w As New PcmWriter(files(s)) : w.Write(x, x, 0, frames) : End Using
        Next
        Return files
    End Function

    <Fact> Public Sub VocalCleaner_GivesLeakedPianoBack()
        Dim n = 44100 * 11
        Dim voice = Function(i As Integer) CSng(0.3 * Math.Sin(2 * Math.PI * 700 * i / 44100) * If((i \ 22050) Mod 2 = 0, 1, 0))
        Dim piano = Function(i As Integer) CSng(0.3 * Math.Sin(2 * Math.PI * 330 * i / 44100))
        ' a third of the piano leaked into the vocals
        Dim files = MakeStems(n, Function(s, i) If(s = 0, voice(i) + 0.33F * piano(i), If(s = 4, 0.67F * piano(i), If(s = 1, 0.1F * CSng(Math.Sin(i * 0.9)), 0F))))
        Dim before = Sum(files, n)
        Dim second = Path.Combine(TempDir(), "v.pcm"), x(n - 1) As Single
        For i = 0 To n - 1 : x(i) = voice(i) : Next
        Using w As New PcmWriter(second) : w.Write(x, x, 0, n) : End Using
        Dim drums = File.ReadAllBytes(files(1))
        Dim report = VocalCleaner.Clean(files, second, files, CancellationToken.None)
        Assert.True(report.Share(4) > 0.9)
        Assert.InRange(report.RemovedDb, -12.0, -3.0)
        Dim l() As Single = Nothing, r() As Single = Nothing
        SongEditor.ReadPart(files(0), 0, n, l, r)
        Assert.True(Difference(l, voice, n) < 0.01, "piano left in the vocals: " & Difference(l, voice, n))
        SongEditor.ReadPart(files(4), 0, n, l, r)
        Assert.True(Difference(l, piano, n) < 0.02, "piano not complete: " & Difference(l, piano, n))
        Dim after = Sum(files, n)
        For i = 0 To n - 1 Step 13 : Assert.InRange(after(i) - before(i), -0.002F, 0.002F) : Next
        Assert.Equal(drums.Length, CInt(New FileInfo(files(1)).Length))

        ' when both networks agree nothing changes
        Dim same = File.ReadAllBytes(files(0))
        File.Copy(files(0), second, True)
        VocalCleaner.Clean(files, second, files, CancellationToken.None)
        Assert.Equal(same, File.ReadAllBytes(files(0)))
    End Sub

    Private Shared Function Sum(files As String(), n As Integer) As Single()
        Dim t(n - 1) As Single
        For Each f In files
            Dim l() As Single = Nothing, r() As Single = Nothing
            SongEditor.ReadPart(f, 0, n, l, r)
            For i = 0 To n - 1 : t(i) += l(i) : Next
        Next
        Return t
    End Function

    Private Shared Function Difference(x() As Single, want As Func(Of Integer, Single), n As Integer) As Double
        Return Math.Sqrt(Enumerable.Range(4096, n - 8192).Average(Function(i) CDbl(x(i) - want(i)) * (x(i) - want(i))))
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
            e.LoopStart = 44100 : e.LoopEnd = 66150 : e.LoopOn = True
            e.Position = 44100
            For i = 1 To 200
                e.Read(b, 4410)
                Assert.InRange(e.Position, 44100L - 4000, 66150L)
            Next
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
        Assert.Equal("Bm7b5/D", Analyzer.Transpose("Am7b5/C", 2))
        Assert.Equal("Am7/G", Analyzer.Transpose(Analyzer.Transpose("Am7/G", 5), -5))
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
<Collection("files")>
Public Class RealTests
    Private Shared ReadOnly Root As String = Environment.GetEnvironmentVariable("BANDAPART_IT")

    <Theory, InlineData("demucs"), InlineData("sw4"), InlineData("sw13")>
    Public Async Function Separate(id As String) As Task
        If Root Is Nothing OrElse Not Environment.GetEnvironmentVariable("BANDAPART_MODELS").Contains(id) Then Return
        Paths.BaseDir = Path.Combine(Root, "home")
        Ffmpeg.ExePath = "ffmpeg"
        Dim clock = Stopwatch.StartNew()
        Dim s = Await Job.SeparateAsync(Environment.GetEnvironmentVariable("BANDAPART_SONG"), ModelSpec.ById(id), Nothing, -1, Sub(p) File.AppendAllText(Path.Combine(Root, "progress.log"), $"{clock.Elapsed.TotalSeconds:0.0} {p.Stage} {p.Fraction:0.00} {p.Detail}" & vbLf), CancellationToken.None)
        File.WriteAllText(Path.Combine(Root, id & ".txt"), s.Folder)
    End Function

    ''' <summary>The vocals model through the app's own code.</summary>
    <Fact> Public Sub VocalsOnly()
        If Root Is Nothing OrElse Not Environment.GetEnvironmentVariable("BANDAPART_MODELS").Contains("vocals") Then Return
        Using sep As New Separator(ModelSpec.VocalsOnly, Path.Combine(Root, "kim2.onnx"), -1)
            sep.Run(Path.Combine(Root, "mix.f32"), {Path.Combine(Root, "kim.pcm")}, Nothing, CancellationToken.None)
        End Using
    End Sub

    ''' <summary>The split of drums whose pieces are known (BANDAPART_IT/drums.pcm), and of the vocals.</summary>
    <Fact> Public Sub SplitTracks()
        If Root Is Nothing OrElse Not Environment.GetEnvironmentVariable("BANDAPART_MODELS").Contains("split") Then Return
        Paths.BaseDir = Path.Combine(Root, "home")
        For Each track In {1, 0}
            Dim s As New Song With {.Folder = Path.Combine(Root, "splitsong"), .Seconds = 17}
            Directory.CreateDirectory(s.Folder)
            File.Copy(Path.Combine(Root, If(track = 1, "drums.pcm", "voices.pcm")), s.TrackFile(track), True)
            Dim made = Job.SplitTrack(s, track, -1, Nothing, CancellationToken.None)
            For i = 0 To made.Length - 1 : File.Move(made(i), Path.Combine(Root, $"split-{track}-{i}.pcm"), True) : Next
        Next
    End Sub

    ''' <summary>The real networks (BANDAPART_IT/other.pcm, models under home/tools/models).</summary>
    <Fact> Public Sub FindInstruments()
        If Root Is Nothing OrElse Not Environment.GetEnvironmentVariable("BANDAPART_MODELS").Contains("inst") Then Return
        Paths.BaseDir = Path.Combine(Root, "home")
        Dim s As New Song With {.Folder = Path.Combine(Root, "instsong")}
        Directory.CreateDirectory(s.Folder)
        For k = 0 To 5 : File.Copy(Path.Combine(Root, If(k = 5, "other.pcm", "quiet.pcm")), s.TrackFile(k), True) : Next
        Instrument.Only = Environment.GetEnvironmentVariable("BANDAPART_INST").Split(","c)
        Try
            Dim clock = Stopwatch.StartNew()
            Dim f = InstrumentFinder.Find(s, -1, Sub(a, b, c) Return, CancellationToken.None)
            File.WriteAllLines(Path.Combine(Root, "found.txt"), f.Ids.Append($"{clock.Elapsed.TotalSeconds:0} s"))
            For i = 0 To f.Files.Count - 1 : File.Move(f.Files(i), Path.Combine(Root, "found-" & f.Ids(i) & ".pcm"), True) : Next
            If f.Rest <> "" Then File.Move(f.Rest, Path.Combine(Root, "found-rest.pcm"), True)
            Assert.Empty(Directory.GetFiles(s.Folder, "*.tmp"))
            Assert.Empty(Directory.GetFiles(Path.Combine(Paths.Tools, "models"), "instrument-*").Where(Function(n) Not n.EndsWith(".ckpt")))
        Finally
            Instrument.Only = Nothing
        End Try
    End Sub

    <Fact> Public Sub VocalsBig()
        If Root Is Nothing OrElse Not Environment.GetEnvironmentVariable("BANDAPART_MODELS").Contains("big") Then Return
        Using sep As New Separator(ModelSpec.VocalsBig, Path.Combine(Root, "melband_roformer_vocals.onnx"), -1)
            sep.Run(Path.Combine(Root, "mix.f32"), {Path.Combine(Root, "big.pcm")}, Nothing, CancellationToken.None)
        End Using
    End Sub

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

<Collection("files")>
Public Class EditorTests
    Private Const R As Integer = 44100

    ''' track k holds the value (k+1)/100 * (1 + second/10): the value tells the track and the second
    Private Shared Function Value(k As Integer, second As Integer) As Single
        Return CSng((k + 1) * 0.01 * (1 + second / 10))
    End Function

    Private Shared Function MakeSong(seconds As Integer) As Song
        Paths.BaseDir = CoreTests.TempDir()
        Dim s As New Song With {.Title = "t", .Seconds = seconds, .Folder = Path.Combine(Paths.Library, "song")}
        Directory.CreateDirectory(s.Folder)
        For k = 0 To 5
            Dim x(seconds * R - 1) As Single
            For i = 0 To x.Length - 1 : x(i) = Value(k, i \ R) : Next
            Using w As New PcmWriter(s.TrackFile(k)) : w.Write(x, x, 0, x.Length) : End Using
        Next
        s.Analysis.Beats = Enumerable.Range(0, seconds).Select(Function(i) CDbl(i)).ToList()
        s.Analysis.Chords = Enumerable.Range(0, seconds).Select(Function(i) New ChordSpan With {.Start = i, .Finish = i + 1, .Name = "C"}).ToList()
        s.Lyrics = Enumerable.Range(0, seconds).Select(Function(i) LyricLine.FromText(i + 0.1, i + 0.9, "w" & i)).ToList()
        s.Save()
        Return s
    End Function

    Private Shared Function At(s As Song, k As Integer, second As Double) As Single
        Dim l() As Single = Nothing, rr() As Single = Nothing
        SongEditor.ReadPart(s.TrackFile(k), CLng(second * R), 1, l, rr)
        Return l(0)
    End Function

    Private Shared Function Sel(a As Double, b As Double, ParamArray tracks As Integer()) As Selection
        Return New Selection With {.From = CLng(a * R), .UpTo = CLng(b * R), .Tracks = tracks.ToList()}
    End Function

    Private Shared ReadOnly None As CancellationToken = CancellationToken.None

    <Fact> Public Sub Delete_AllTracks_MovesEverything_AndUndoRestores()
        Dim s = MakeSong(10), e As New SongEditor(s)
        Dim before = File.ReadAllBytes(s.TrackFile(2))
        e.Delete(Sel(3, 5, 0, 1, 2, 3, 4, 5), "del", None)
        Assert.Equal(8, s.Seconds, 2)
        Assert.Equal(Value(2, 2), At(s, 2, 2.5), 3)
        Assert.Equal(Value(2, 5), At(s, 2, 3.5), 3)
        Assert.Equal({0.0, 1, 2, 3, 4, 5, 6, 7}, s.Analysis.Beats)
        Assert.Equal(8, s.Analysis.Chords.Count)
        Assert.Equal({"w2", "w5"}, s.Lyrics.Skip(2).Take(2).Select(Function(l) l.Text()))
        Assert.Equal(3.1, s.Lyrics(3).Start, 3)
        Assert.Equal("del", e.UndoName)
        e.Undo()
        Assert.Equal(before, File.ReadAllBytes(s.TrackFile(2)))
        Assert.Equal(10, s.Lyrics.Count)
        Assert.Equal(10, s.Seconds, 2)
        e.Redo()
        Assert.Equal(8, s.Seconds, 2)
        Dim again = SongLibrary.LoadAll().Single()
        Assert.Equal(s.Files, again.Files)
        Assert.True(e.IsChanged)
        e.Revert("orig")
        Assert.Equal(before, File.ReadAllBytes(s.TrackFile(2)))
    End Sub

    <Fact> Public Sub Delete_OneTrack_LeavesTheOthersAndTheTimes()
        Dim s = MakeSong(6), e As New SongEditor(s)
        e.Delete(Sel(1, 2, 1), "x", None)
        Assert.Equal(Value(1, 2), At(s, 1, 1.5), 3)
        Assert.Equal(Value(0, 1), At(s, 0, 1.5), 3)
        Assert.Equal(6, s.Analysis.Beats.Count)
        Assert.Equal(6, s.Seconds, 2)
        Using m As New MixEngine(s.StemFiles())      ' tracks of different length play together
            Assert.Equal(6L * R, m.Frames)
        End Using
    End Sub

    <Fact> Public Sub Delete_Everything_IsRefusedAndNothingChanges()
        Dim s = MakeSong(3), e As New SongEditor(s)
        Dim files = s.Files.ToList()
        Assert.Throws(Of InvalidOperationException)(Sub() e.Delete(Sel(0, 3, 0, 1, 2, 3, 4, 5), "x", None))
        Assert.Equal(files, s.Files)
        Assert.Null(e.UndoName)
        Assert.Equal(6, Directory.GetFiles(s.Folder, "*.pcm").Length)
        Assert.Equal(3, s.Analysis.Beats.Count)
    End Sub

    <Fact> Public Sub Paste_InsertAndOver()
        Dim s = MakeSong(6), e As New SongEditor(s)
        e.Copy(Sel(4, 5, 0), None)
        e.Paste(1L * R, 1L * R, 3, "p", None)
        Assert.Equal(Value(0, 4), At(s, 3, 1.5), 3)
        Assert.Equal(Value(3, 1), At(s, 3, 2.5), 3)
        Assert.Equal(7, s.Seconds, 2)
        Assert.Equal(6, s.Analysis.Beats.Count)
        e.Undo()
        e.Paste(1L * R, 2L * R, 3, "p", None)
        Assert.Equal(Value(0, 4), At(s, 3, 1.5), 3)
        Assert.Equal(Value(3, 2), At(s, 3, 2.5), 3)
        Assert.Equal(6, s.Seconds, 2)
        e.Copy(Sel(0, 2, 0, 1, 2, 3, 4, 5), None)
        e.Paste(6L * R, 6L * R, -1, "p", None)          ' at the very end
        Assert.Equal(8, s.Seconds, 2)
        Assert.Equal(Value(5, 1), At(s, 5, 7.5), 3)
        e.Paste(3L * R, 3L * R, 0, "p", None)
        Assert.Equal(10, s.Seconds, 2)
        Assert.Contains(5.0, s.Analysis.Beats)
        Assert.Equal(5.1, s.Lyrics(3).Start, 3)
        Assert.Single(SongLibrary.LoadAll())          ' the clipboard folder is not a song
    End Sub

    <Fact> Public Sub CleanVocals_CanBeUndone()
        Dim s = MakeSong(4), e As New SongEditor(s)
        Dim old = s.Files.ToList()
        Dim joined = Path.Combine(s.Folder, "joined.tmp")
        VocalCleaner.Join(s.StemFiles(), joined, None)
        Using f As New FloatReader(joined)
            Assert.Equal(4L * R, f.Frames)
            Dim l(9) As Single, q(9) As Single
            f.Read(R \ 2, l, q, 10)
            Assert.Equal(Enumerable.Range(0, 6).Sum(Function(k) Value(k, 0)), l(5), 3)
        End Using
        Dim silent = Path.Combine(s.Folder, "second.tmp")
        Using w As New PcmWriter(silent) : w.Write(New Single(4 * R - 1) {}, New Single(4 * R - 1) {}, 0, 4 * R) : End Using
        e.CleanVocals(silent, "clean", None)          ' the second network hears no voice at all
        Assert.InRange(At(s, 0, 1.5), -0.0015F, 0.0015F)      ' it was 0.011
        Assert.Equal("clean", e.UndoName)
        e.Undo()
        Assert.Equal(old, s.Files)
        Assert.Equal(Value(0, 1), At(s, 0, 1.5), 3)
    End Sub

    ''' <summary>One second for each chord; every note with its overtones, the last tone being the bass.</summary>
    Private Shared Function Heard(ParamArray chords()() As Integer) As Tuple(Of Double()(), Double()())
        Dim h As New List(Of Double()), l As New List(Of Double())
        For Each c In chords
            Dim a(11) As Double, b(11) As Double
            For i = 0 To c.Length - 2
                a(c(i)) += 1 : a((c(i) + 7) Mod 12) += 0.24 : a((c(i) + 4) Mod 12) += 0.03
            Next
            b(c.Last()) += 1 : b((c.Last() + 7) Mod 12) += 0.24
            For f = 1 To 10
                h.Add(a.Select(Function(x) Math.Sqrt(x)).ToArray())
                l.Add(b.Select(Function(x) Math.Sqrt(x)).ToArray())
            Next
        Next
        Return Tuple.Create(h.ToArray(), l.ToArray())
    End Function

    <Fact> Public Sub Chords_AllKinds()
        Dim cases = New Dictionary(Of String, Integer()) From {
            {"C", {0, 4, 7, 0}}, {"Am", {9, 0, 4, 9}}, {"G7", {7, 11, 2, 5, 7}}, {"Fmaj7", {5, 9, 0, 4, 5}}, {"Dm7", {2, 5, 9, 0, 2}},
            {"Gsus4", {7, 0, 2, 7}}, {"Dsus2", {2, 4, 9, 2}}, {"Bdim", {11, 2, 5, 11}}, {"Bm7b5", {11, 2, 5, 9, 11}}, {"Caug", {0, 4, 8, 0}},
            {"G5", {7, 2, 7}}, {"C6", {0, 4, 7, 9, 0}}, {"Fadd9", {5, 7, 9, 0, 5}}, {"C/E", {0, 4, 7, 4}}, {"Am7/G", {9, 0, 4, 7, 7}}}
        For Each c In cases
            ' from another chord of the key to the one that is tested
            Dim before = If(c.Key.StartsWith("F"), {0, 4, 7, 0}, {5, 9, 0, 5})
            Dim s = Heard({0, 4, 7, 0}, {7, 11, 2, 7}, before, c.Value, c.Value, c.Value)
            Dim beats = Enumerable.Range(1, 11).Select(Function(i) i * 0.5).ToList()
            Assert.Equal(c.Key, Analyzer.FindChords(s.Item1, s.Item2, 0.1, beats).Last().Name)
        Next
    End Sub

    <Fact> Public Sub Chords_SimpleAndSpelling()
        For Each c In {("Am7/G", "C", "Am"), ("G7", "C", "G"), ("Bm7b5", "C", "Bm"), ("Caug", "C", "C"), ("C/E", "C", "C"), ("A5", "C", "Am"), ("G5", "C", "G"), ("Dsus4", "C", "Dm"), ("Asus2", "A", "A")}
            Assert.Equal(c.Item3, Analyzer.Simple(c.Item1, c.Item2))
        Next
        Assert.Equal("A#", Analyzer.Spell("Bb", "B"))
        Assert.Equal("Bb7/D", Analyzer.Spell("Bb7/D", "F"))
        Assert.Equal("G#m", Analyzer.Spell("Abm", "E"))
        Assert.Equal("Db", Analyzer.Spell("C#", "Fm"))
        Dim a As New SongAnalysis With {.Key = "C"}
        a.Chords.Add(New ChordSpan With {.Start = 0, .Finish = 1, .Name = "C"})
        a.Chords.Add(New ChordSpan With {.Start = 1, .Finish = 2, .Name = "Cmaj7"})
        a.Chords.Add(New ChordSpan With {.Start = 2, .Finish = 3, .Name = "G7/B"})
        Assert.Equal({"C", "G"}, Analyzer.Shown(a, 0, False).Select(Function(x) x.Name))
        Assert.Equal(2.0, Analyzer.Shown(a, 0, False)(0).Finish)
        Assert.Equal({"Eb", "Ebmaj7", "Bb7/D"}, Analyzer.Shown(a, 3, True).Select(Function(x) x.Name))
        Assert.Equal(1.0, a.Chords(0).Finish)
    End Sub

    <Fact> Public Sub Chords_ChangeAndUndo()
        Dim s = MakeSong(8), e As New SongEditor(s)
        Dim show = Function() String.Join(" ", s.Analysis.Chords.Select(Function(c) $"{c.Start:0.#}-{c.Finish:0.#}{c.Name}"))
        Dim before = show()
        e.SetChords({(1.5, 3.0), (6.0, 7.0)}, "Am7", "x")
        Assert.Equal("0-1C 1-1.5C 1.5-3Am7 3-4C 4-5C 5-6C 6-7Am7 7-8C", show().Replace(","c, "."c))
        e.SetChords({(1.5, 3.0)}, "", "x")
        Assert.DoesNotContain("1.5-3", show().Replace(","c, "."c))
        e.Undo() : e.Undo()
        Assert.Equal(before, show())
        Assert.False(e.IsChanged)
    End Sub

    <Fact> Public Sub BigVocals_BandsCoverEveryFrequency()
        Dim n(1024) As Integer
        For Each b In Separator.Bands
            For k = b.First To b.First + b.Size - 1 : n(k) += 1 : Next
        Next
        Assert.Equal(60, Separator.Bands.Length)
        Assert.Equal(7916, Separator.Bands.Sum(Function(b) b.Size) * 4)
        Assert.All(n, Sub(c) Assert.InRange(c, 1, 2))
    End Sub

    <Fact> Public Sub Paste_SeveralTracksAndReplace()
        Dim six = {0, 1, 2, 3, 4, 5}.ToList()
        Assert.Equal({3, 4}, SongEditor.PasteTargets(New List(Of Integer) From {0, 1}, 3, six))
        Assert.Equal({0, 1}, SongEditor.PasteTargets(New List(Of Integer) From {0, 1}, 5, six))
        Assert.Equal({0, 1}, SongEditor.PasteTargets(New List(Of Integer) From {0, 1}, -1, six))
        Dim s = MakeSong(8), e As New SongEditor(s)
        e.Copy(Sel(6, 7, 0, 1), None)
        Assert.Equal({3, 4}, e.Paste(2L * R, 5L * R, 3, "p", None))      ' one second instead of three
        Assert.Equal(Value(0, 6), At(s, 3, 2.5), 3)
        Assert.Equal(Value(1, 6), At(s, 4, 2.5), 3)
        Assert.Equal(Value(3, 5), At(s, 3, 3.5), 3)
        Assert.Equal(Value(0, 2), At(s, 0, 2.5), 3)
        Assert.Equal(8, s.Seconds, 2)
        e.Copy(Sel(6, 7, 0, 1, 2, 3, 4, 5), None)
        e.Paste(1L * R, 3L * R, 2, "p", None)                            ' everything: two seconds become one
        Assert.Equal(7, s.Seconds, 2)
        Assert.Equal(Value(2, 6), At(s, 2, 1.5), 3)
        Assert.Contains(2.0, s.Analysis.Beats)
        Assert.DoesNotContain(7.0, s.Analysis.Beats)
    End Sub

    <Fact> Public Sub Paste_PastTheEndLeavesSilenceBetween()
        Dim s = MakeSong(4), e As New SongEditor(s)
        e.Copy(Sel(1, 2, 0), None)
        e.Paste(6L * R, 7L * R, 3, "p", None)
        Assert.Equal(0.0, At(s, 3, 5), 3)
        Assert.Equal(Value(0, 1), At(s, 3, 6.5), 3)
        Assert.Equal(7, s.Seconds, 2)
    End Sub

    <Fact> Public Sub Split_AddsTracks_UndoAndOldSongs()
        Dim s = MakeSong(6), e As New SongEditor(s)
        s.Mix.Volume(1) = 0.5F
        Dim kinds = Job.SplitKinds(1)
        Dim made = kinds.Select(Function(k) Path.Combine(s.Folder, $"split{k}.tmp")).ToArray()
        For i = 0 To 3
            Dim x = Enumerable.Repeat(CSng(0.1 * (i + 1)), 6 * R).ToArray()
            Using w As New PcmWriter(made(i)) : w.Write(x, x, 0, x.Length) : End Using
        Next
        e.ApplySplit(kinds, made, "split")
        Assert.Equal({0, 1, 8, 9, 10, 2, 3, 4, 5}, s.Rows())
        Assert.Equal(0.5F, s.Mix.Volume(9))
        Assert.Equal(0.3F, At(s, 9, 2), 3)
        Assert.Equal(Lang.T("Μπότα", "Kick"), s.TrackName(1))
        Using m As New MixEngine(s.StemFiles())
            Dim b(199) As Single
            Assert.Equal(100, m.Read(b, 100))
        End Using
        ' cutting everything also cuts the new tracks and moves the time
        e.Delete(Sel(1, 2, s.Rows().ToArray()), "d", None)
        Assert.Equal(5, s.Seconds, 2)
        Assert.Equal(5, s.Analysis.Beats.Count)
        ' toms copied from here have no place in a song without them
        Assert.Equal({-1, 6}, SongEditor.PasteTargets(New List(Of Integer) From {9, 6}, -1, {0, 1, 2, 3, 4, 5}.ToList()))
        Dim again = SongLibrary.LoadAll().Single()
        Assert.Equal(s.Files, again.Files)
        e.Undo() : e.Undo()
        Assert.Equal(6, s.Rows().Count)
        Assert.False(e.IsChanged)
        ' a song file from before there were extra tracks
        Dim j = System.Text.Json.Nodes.JsonNode.Parse("{}")
        j("Title") = "old" : j("Seconds") = 6
        j("Files") = New System.Text.Json.Nodes.JsonArray("vocals.pcm", "drums.pcm", "bass.pcm", "guitar.pcm", "piano.pcm", "other.pcm")
        j("Mix") = System.Text.Json.Nodes.JsonNode.Parse("{""Volume"":[0.5,1,1,1,1,1,1],""Mute"":[true,false,false,false,false,false,false]}")
        File.WriteAllText(Path.Combine(s.Folder, "song.json"), j.ToJsonString())
        Dim o = SongLibrary.LoadAll().Single()
        Assert.Equal(6, o.Rows().Count)
        Assert.Equal(Stems.Tracks, o.Files.Count)
        Assert.True(o.Mix.Mute(0))
        Assert.Equal(0.5F, o.Mix.Volume(0))
        Assert.Equal(1.0F, o.Mix.Volume(10))
    End Sub

    <Fact> Public Sub CountIn_FourClicksThenTheSong()
        Dim s = MakeSong(4)
        Using m As New MixEngine(s.StemFiles())
            m.Position = R
            m.CountIn(0.5)
            Assert.Equal(4, m.Counting)
            Dim b(R * 2 * 2 - 1) As Single
            Assert.Equal(R * 2, m.Read(b, R * 2))
            Assert.Equal(0, m.Counting)
            For click = 0 To 3
                Assert.True(b.Skip(click * R).Take(2000).Max() > 0.3)
                Assert.True(b.Skip(click * R + 20000).Take(2000).Max() < 0.001)
            Next
            Assert.Equal(CLng(R), m.Position)
            m.Read(b, 100)
            Assert.True(b(50) > 0.1)
            m.CountIn(0.5)
            m.Position = 0            ' moving or stopping ends the count
            Assert.Equal(0, m.Counting)
        End Using
    End Sub

    <Fact> Public Sub Shapes_HaveTheRightNotes()
        For root = 0 To 11
            For Each kind In {"", "m", "7", "maj7", "m7", "sus2", "sus4", "6", "add9", "dim", "m7b5", "aug", "5"}
                Dim name = Analyzer.Compose(root, kind, root), frets = Shapes.Guitar(name)
                Assert.True(frets IsNot Nothing, name)
                Dim r0 = root
                Dim want = Analyzer.TonesOf(kind).Select(Function(t) (r0 + t) Mod 12).ToHashSet()
                Dim got = frets.Select(Function(f, i) If(f < 0, -1, (Shapes.Strings(i) + f) Mod 12)).Where(Function(x) x >= 0).ToList()
                Assert.True(got.All(Function(x) want.Contains(x)), $"{name} {String.Join(" ", frets)} has a wrong note")
                ' the fifth may be missing, everything else must be there
                Assert.True(want.Where(Function(x) x <> (r0 + 7) Mod 12 OrElse kind = "5").All(Function(x) got.Contains(x)), $"{name} {String.Join(" ", frets)} misses a note")
                Dim held = frets.Where(Function(f) f > 0).ToList()
                Assert.True(held.Max() <= 14 AndAlso held.Max() - held.Min() <= 4, name & " cannot be reached")
                Assert.Equal(want, Shapes.Piano(name).Select(Function(x) x Mod 12).ToHashSet())
            Next
        Next
        Assert.Equal({4, 12, 16, 19}, Shapes.Piano("C/E"))
        Dim hard = {"Bb", "Gm", "Eb", "F"}.Select(Function(c, i) New ChordSpan With {.Start = i, .Finish = i + 1, .Name = c})
        Assert.Equal(3, Shapes.BestCapo(hard, "Bb"))          ' G Em C D
        Dim simple = {"G", "Em", "C", "D"}.Select(Function(c, i) New ChordSpan With {.Start = i, .Finish = i + 1, .Name = c})
        Assert.Equal(0, Shapes.BestCapo(simple, "G"))
    End Sub

    <Fact> Public Sub Voice_PitchRangeAndShift()
        ' a scale from A2 (45) to E4 (64), sung with overtones
        Dim x As New List(Of Single)
        For midi = 45 To 64
            Dim hz = 440 * Math.Pow(2, (midi - 69) / 12)
            For i = 0 To R \ 3 - 1
                Dim t = i / CDbl(R)
                x.Add(CSng(0.2 * Math.Sin(2 * Math.PI * hz * t) + 0.15 * Math.Sin(4 * Math.PI * hz * t) + 0.1 * Math.Sin(6 * Math.PI * hz * t)))
            Next
        Next
        Dim range = Voice.RangeOf(Voice.FollowPitch(x.ToArray(), None))
        Assert.InRange(range.Low, 44.8, 47)
        Assert.InRange(range.High, 62, 64.2)
        Assert.Equal("A2", VoiceRange.NoteName(45))
        Assert.Null(Voice.RangeOf(Voice.FollowPitch(New Single(R * 3) {}, None)))
        Dim song As New VoiceRange With {.Low = 57, .High = 74}
        Assert.Equal(0, Voice.BestShift(song, New VoiceRange With {.Low = 50, .High = 76}))
        Assert.Equal(-4, Voice.BestShift(song, New VoiceRange With {.Low = 50, .High = 70}))
        ' a man an octave lower: 45..62 fits as it is
        Assert.Equal(0, Voice.BestShift(song, New VoiceRange With {.Low = 43, .High = 64}))
    End Sub

    <Fact> Public Sub Mashup_BeatsMeetAndKeyFits()
        Assert.Equal(2, Mashup.KeyShift("C", "D"))
        Assert.Equal(0, Mashup.KeyShift("Am", "C"))
        Assert.Equal(-3, Mashup.KeyShift("C", "F#m"))
        Dim v = MakeSong(20), folder = Paths.BaseDir
        ' the voice: a short tone on every beat, 120 BPM and a little uneven
        Dim beats = Enumerable.Range(0, 38).Select(Function(i) 0.4 + i * 0.5 + 0.015 * Math.Sin(i)).ToList()
        Dim x(20 * R - 1) As Single
        For Each b In beats
            For i = 0 To 2999 : x(CInt(b * R) + i) = CSng(0.5 * Math.Sin(i * 0.06) * Math.Exp(-i / 800)) : Next
        Next
        Using w As New PcmWriter(v.TrackFile(0)) : w.Write(x, x, 0, x.Length) : End Using
        v.Title = "a" : v.Analysis.Beats = beats : v.Analysis.Bpm = 120 : v.Analysis.Key = "C"
        v.Lyrics = New List(Of LyricLine) From {LyricLine.FromText(beats(8), beats(10), "one two")}
        Dim m As New Song With {.Title = "b", .Seconds = 20, .Folder = Path.Combine(Paths.Library, "music")}
        Directory.CreateDirectory(m.Folder)
        For k = 0 To 5 : File.Copy(v.TrackFile(Math.Max(1, k)), m.TrackFile(k)) : Next
        Dim other = Enumerable.Range(0, 32).Select(Function(i) 0.9 + i * 0.58).ToList()
        m.Analysis.Beats = other : m.Analysis.Bpm = 60 / 0.58 : m.Analysis.Key = "D"
        Dim plan = Mashup.Plan(v.Analysis, m.Analysis, 0)
        Assert.Equal(2, plan.Semitones)
        Assert.InRange(plan.Speed, 0.84, 0.88)
        Dim res = Mashup.Create(v, m, plan, Nothing, None)
        Assert.Single(SongLibrary.LoadAll().Where(Function(q) q.Title = "a × b"))
        Assert.Equal(CLng(20 * R) * 4, New FileInfo(res.TrackFile(0)).Length)
        Dim l() As Single = Nothing, rr() As Single = Nothing
        SongEditor.ReadPart(res.TrackFile(0), 0, 20 * R, l, rr)
        Dim off As New List(Of Double)
        For i = 4 To 28
            Dim a = CInt((other(i) - 0.25) * R), top = 0
            For j = 0 To R \ 2 - 1
                If Math.Abs(l(a + j)) > Math.Abs(l(a + top)) Then top = j
            Next
            off.Add(Math.Abs(top / R - 0.25))
        Next
        Assert.True(off.OrderBy(Function(q) q).ElementAt(22) < 0.04, "beats are off by " & String.Join(" ", off.Select(Function(q) q.ToString("0.000"))))
        Assert.Equal(other(8), res.Lyrics(0).Start, 2)
        Assert.Throws(Of InvalidOperationException)(Sub() Mashup.Plan(New SongAnalysis, m.Analysis, 0))
    End Sub

    <Fact> Public Sub Recording_GoesToItsOwnTrack()
        Dim s = MakeSong(4), e As New SongEditor(s)
        Dim x = Enumerable.Repeat(0.5F, R).ToArray()
        e.AddRecording(x, x, 2L * R, "rec", None)
        Assert.Equal(7, s.Rows().Count)
        Assert.Equal(0F, At(s, 6, 1.5), 3)
        Assert.Equal(0.5F, At(s, 6, 2.5), 3)
        e.AddRecording(x, x, -R \ 2, "rec", None)     ' started before the song did
        Assert.Equal(0.5F, At(s, 6, 0.25), 3)
        Assert.Equal(0F, At(s, 6, 0.75), 3)
        Assert.Equal(0.5F, At(s, 6, 2.5), 3)
        e.Shift(6, 500, "s", None)
        Assert.Equal(0F, At(s, 6, 2.2), 3)
        Assert.Equal(0.5F, At(s, 6, 3.2), 3)
        e.Shift(6, -500, "s", None)
        Assert.Equal(0.5F, At(s, 6, 2.2), 3)
        Using m As New MixEngine(s.StemFiles())
            Assert.Equal(Stems.Tracks, m.Tracks)
        End Using
        For i = 1 To 4 : e.Undo() : Next
        Assert.Equal(6, s.Rows().Count)
        Assert.Throws(Of InvalidOperationException)(Sub() e.AddRecording({0F}, {0F}, 0, "rec", None))
    End Sub

    <Fact> Public Sub Effects_ChangeOnlyTheSelection()
        For Each fx In Effect.All()
            Dim s = MakeSong(6), e As New SongEditor(s)
            Dim outside = At(s, 1, 0.5), other = File.ReadAllBytes(s.TrackFile(0))
            e.Apply(Sel(1, 3, 1), fx, fx.Defaults(), fx.Name, Nothing, None)
            Assert.Equal(outside, At(s, 1, 0.5))
            Assert.Equal(other, File.ReadAllBytes(s.TrackFile(0)))
            Assert.Equal(6, s.Seconds, 2)
            e.Undo()
            Assert.False(e.IsChanged)
        Next
    End Sub

    Private Shared Function Sine(hz As Double, level As Double, n As Integer) As Single()
        Return Enumerable.Range(0, n).Select(Function(i) CSng(level * Math.Sin(2 * Math.PI * hz * i / R))).ToArray()
    End Function

    Private Shared Function Rms(x() As Single, Optional a As Integer = 0, Optional z As Integer = -1) As Double
        If z < 0 Then z = x.Length
        Return Math.Sqrt(x.Skip(a).Take(z - a).Average(Function(v) CDbl(v) * v))
    End Function

    <Theory, InlineData(80.0, 0), InlineData(1000.0, 2), InlineData(16000.0, 4)>
    Public Sub Eq_ChangesItsOwnBand(hz As Double, band As Integer)
        For Each db In {6.0, -6.0}
            Dim x = Sine(hz, 0.2, R), y = Sine(hz, 0.2, R)
            Dim v(4) As Double
            v(band) = db
            Dsp.Equalize(x, y, v, None)
            Dim got = 20 * Math.Log10(Rms(x, 8000) / (0.2 / Math.Sqrt(2)))
            Assert.InRange(got / db, If(band = 2, 0.95, 0.45), 1.05)
            Dim far = Sine(If(band = 4, 200, 12000), 0.2, R), f2 = CType(far.Clone(), Single())
            If band <> 2 Then
                Dsp.Equalize(far, f2, v, None)
                Assert.InRange(20 * Math.Log10(Rms(far, 8000) / (0.2 / Math.Sqrt(2))), -0.6, 0.6)
            End If
        Next
    End Sub

    <Fact> Public Sub Denoise_RemovesHiss_KeepsMusic()
        Dim rnd As New Random(3)
        Dim n = R * 6
        Dim hiss = Enumerable.Range(0, n).Select(Function(i) CSng((rnd.NextDouble() - 0.5) * 0.02)).ToArray()
        Dim tone = Sine(440, 0.3, n)
        For i = 0 To n - 1 : If (i \ R) Mod 2 = 0 Then tone(i) = 0
        Next
        Dim x = hiss.Select(Function(h, i) h + tone(i)).ToArray(), y = CType(x.Clone(), Single())
        Dsp.Denoise(x, y, {20, 2.2}, None)
        Assert.Equal(n, x.Length)
        Assert.InRange(20 * Math.Log10(Rms(x, R \ 4, R * 3 \ 4) / Rms(hiss)), -30.0, -14.0)
        Assert.InRange(20 * Math.Log10(Rms(x, R + 9000, 2 * R - 9000) / (0.3 / Math.Sqrt(2))), -0.5, 0.3)
    End Sub

    <Fact> Public Sub Compressor_Normalize_Echo_Reverb()
        Dim a = Sine(500, 0.8, R), b = CType(a.Clone(), Single())
        Dsp.Compress(a, b, {-20, 4, 0}, None)
        Dim want = -20 + (20 * Math.Log10(0.8) + 20) / 4
        Assert.InRange(20 * Math.Log10(a.Skip(R \ 2).Max()), want - 1, want + 1.5)
        a = Sine(500, 0.1, R) : b = CType(a.Clone(), Single())
        Dsp.Normalize(a, b, {-1}, None)
        Assert.Equal(Math.Pow(10, -1 / 20), a.Max(), 2)
        a = New Single(999) {} : a(0) = 1 : b = CType(a.Clone(), Single())
        Dsp.Echo(a, b, {100, 50, 50}, None)
        Assert.Equal(0.5F, a(4410), 3)
        Assert.Equal(0.25F, a(8820), 3)
        a = Sine(300, 0.5, R) : b = CType(a.Clone(), Single())
        Dsp.Reverb(a, b, {50, 100}, None)
        Assert.True(a.Length > R * 2)
        Assert.All(a, Sub(v) Assert.InRange(v, -1.9F, 1.9F))
        Assert.True(Rms(a, R + 2000, R + 12000) > 0.005)
        Assert.InRange(Rms(a, a.Length - 400), 0, 0.001)
    End Sub

    <Fact> Public Sub ChordSheet_ChordsStandAboveTheirWords()
        Dim song As New Song With {.Title = "T"}
        song.Seconds = 40
        song.Lyrics.Add(LyricLine.FromText(10, 14, "one two three four"))
        song.Lyrics.Add(LyricLine.FromText(15, 19, "five six seven eight"))
        song.Analysis.Parts = New List(Of SongPart) From {New SongPart With {.Start = 0, .Finish = 10, .Kind = "intro"}, New SongPart With {.Start = 10, .Finish = 40, .Kind = "verse"}}
        Dim w = song.Lyrics(0).Words
        Dim chords As New List(Of ChordSpan) From {
            New ChordSpan With {.Start = 0, .Finish = 5, .Name = "Am"}, New ChordSpan With {.Start = 5, .Finish = w(2).Start, .Name = "F"},
            New ChordSpan With {.Start = w(2).Start, .Finish = 15, .Name = "C"}, New ChordSpan With {.Start = 15, .Finish = 28, .Name = "G"}, New ChordSpan With {.Start = 28, .Finish = 40, .Name = "Em"}}
        Dim rows = ChordSheet.Build(song, chords)
        Assert.Equal(2, rows.Where(Function(r) r.Heading <> "").Count())
        Dim first = rows.First(Function(r) r.Words.Count > 0 AndAlso r.Words(0) = "one")
        Assert.Equal((0, "F"), first.Chords(0))
        Assert.Equal((2, "C"), first.Chords(1))
        ' every chord is on the sheet
        Dim all = rows.SelectMany(Function(r) r.Chords).Select(Function(c) c.Name).ToList()
        For Each c In chords : Assert.Contains(c.Name, all) : Next
        Dim text = ChordSheet.ToText(rows, "T", "").Split({vbCrLf, vbLf}, StringSplitOptions.None)
        Dim at = Array.FindIndex(text, Function(x) x.StartsWith("one two"))
        Assert.Equal(text(at).IndexOf("three"), text(at - 1).IndexOf("C"c))
        ' without lyrics: only the chords
        song.Lyrics.Clear()
        Assert.Equal(5, ChordSheet.Build(song, chords).Sum(Function(r) r.Chords.Count))
    End Sub

    <Fact> Public Sub ChordSheet_PdfOffsetsAreRight()
        Dim f = Path.GetTempFileName()
        ChordSheet.WritePdf(f, New List(Of Byte()) From {New Byte() {1, 2, 3}, New Byte() {4, 5}}, 10, 20)
        Dim t = Text.Encoding.Latin1.GetString(File.ReadAllBytes(f))
        File.Delete(f)
        Dim xref = Integer.Parse(t.Substring(t.LastIndexOf("startxref") + 9).Trim().Split({CChar(vbCr), CChar(vbLf)})(0))
        Assert.Equal("xref", t.Substring(xref, 4))
        Dim entries = t.Substring(xref).Split(CChar(vbLf)).Where(Function(x) x.Contains(" 00000 n")).ToList()
        Assert.Equal(8, entries.Count)
        For i = 0 To entries.Count - 1
            Assert.StartsWith((i + 1) & " 0 obj", t.Substring(Integer.Parse(entries(i).Substring(0, 10))))
        Next
    End Sub

    <Fact> Public Sub Undo_CoversSlidersAndLyrics()
        Dim folder = Path.Combine(Path.GetTempPath(), "ba-" & Guid.NewGuid().ToString("N"))
        Directory.CreateDirectory(folder)
        Try
            Dim song As New Song With {.Folder = folder, .Seconds = 1}
            For k = 0 To Stems.Count - 1
                song.Files(k) = Stems.Ids(k) & ".pcm"
                File.WriteAllBytes(Path.Combine(folder, song.Files(k)), New Byte(44100 * 4 - 1) {})
            Next
            Dim e As New SongEditor(song)
            Dim at = Function(v As Single, p As Double)
                         Dim x As New SoundState With {.Pitch = p}
                         x.Mix.Volume(1) = v
                         Return x
                     End Function
            e.NoteSound(at(1, 0))
            Assert.Null(e.UndoName)
            e.NoteSound(at(0.8F, 0)) : e.NoteSound(at(0.5F, 0))        ' one drag
            e.NoteSound(at(0.5F, 2))
            Assert.True(e.KeepsFiles(False))
            e.SetLyrics(New List(Of LyricLine) From {LyricLine.FromText(0, 1, "a b")}, "L")
            Assert.True(e.KeepsFiles(False))
            e.Undo() : Assert.Empty(song.Lyrics)
            Assert.Equal(2.0, e.Sound.Pitch)
            e.Undo() : Assert.Equal(0.0, e.Sound.Pitch) : Assert.Equal(0.5F, e.Sound.Mix.Volume(1))
            e.Undo() : Assert.Equal(1.0F, e.Sound.Mix.Volume(1)) : Assert.Null(e.UndoName)
            e.Redo() : e.Redo() : e.Redo()
            Assert.Single(song.Lyrics) : Assert.Equal(2.0, e.Sound.Pitch) : Assert.Null(e.RedoName)
            ' a drag that ends where it began is no step
            e.NoteSound(at(0.5F, 3)) : e.NoteSound(at(0.5F, 2))
            Assert.Equal("L", e.UndoName)
        Finally
            Directory.Delete(folder, True)
        End Try
    End Sub

    ''' <summary>A melody with a little vibrato, as pitches or as sound.</summary>
    Private Shared Function Melody(notes As Integer(), Optional move As Double = 0, Optional late As Double = 0) As Single()
        Dim x(CInt((notes.Length * 0.5 + 0.5) * 44100) - 1) As Single, phase = 0.0
        For i = 0 To x.Length - 1
            Dim t = i / 44100 - late, k = CInt(Math.Floor(t / 0.5))
            If t < 0 OrElse k >= notes.Length OrElse t - k * 0.5 > 0.42 Then Continue For
            phase += 440 * Math.Pow(2, (notes(k) + move - 69 + 0.15 * Math.Sin(t * 34)) / 12) / 44100
            Dim p = phase * 2 * Math.PI
            x(i) = CSng(0.25 * Math.Sin(p) + 0.1 * Math.Sin(2 * p) + 0.05 * Math.Sin(3 * p))
        Next
        Return x
    End Function

    <Fact> Public Sub Singing_ScoresAreFair()
        Dim notes = {57, 59, 60, 62, 64, 62, 60, 59, 57, 64, 65, 64, 62, 60, 59, 57}
        Dim follow = Function(x As Single()) Voice.FollowPitch(x, CancellationToken.None)
        Dim words As New List(Of LyricLine) From {LyricLine.FromText(0, 4, "first line"), LyricLine.FromText(4, 8, "second line"), LyricLine.FromText(20, 22, "later")}
        Dim singer = follow(Melody(notes))
        Dim right = Singing.Compare(singer, follow(Melody(notes, -12, 0.18)), words)          ' an octave lower, late microphone
        Assert.InRange(right.Score, 93, 100)
        Assert.Equal(-1, right.Lines(2).Score)
        Dim flat = Singing.Compare(singer, follow(Melody(notes, -0.6)), words)
        Assert.InRange(flat.Leaning, -0.75, -0.45)
        Assert.InRange(flat.Score, 80, 100)
        ' something else altogether
        Dim wrong = Singing.Compare(singer, follow(Melody({63, 54, 66, 57, 69, 56, 66, 54, 62, 70, 58, 68, 56, 66, 54, 63})), words)
        Assert.InRange(wrong.Score, 0, 35)
        ' only the first half
        Dim half = Singing.Compare(singer, follow(Melody(notes.Take(8).ToArray())), words)
        Assert.InRange(half.Score, 40, 72)
        Assert.True(half.Lines(0).Score > 90 AndAlso half.Lines(1).Score < 20)
        ' silence
        Assert.Equal(0, Singing.Compare(singer, New Double(singer.Length - 1) {}.Select(Function(v) Double.NaN).ToArray(), words).Score)
        Assert.Null(Singing.Compare(New Double(200) {}.Select(Function(v) Double.NaN).ToArray(), singer, words))
    End Sub

    <Fact> Public Sub Recording_ShiftFreshAndRemove()
        Dim x = Melody({57, 59, 60, 62, 64, 62, 60, 59})
        Dim up = SongEditor.Shifted(x, 3)
        Assert.Equal(x.Length, up.Length)
        Dim a = Voice.FollowPitch(x, CancellationToken.None), b = Voice.FollowPitch(up, CancellationToken.None)
        Dim both = Enumerable.Range(0, a.Length).Where(Function(i) Not Double.IsNaN(a(i)) AndAlso Not Double.IsNaN(b(i))).Select(Function(i) b(i) - a(i)).OrderBy(Function(v) v).ToList()
        Assert.True(both.Count > a.Length * 0.5)
        Assert.InRange(both(both.Count \ 2), 2.9, 3.1)
        Dim folder = Path.Combine(Path.GetTempPath(), "ba-" & Guid.NewGuid().ToString("N"))
        Directory.CreateDirectory(folder)
        Try
            Dim song As New Song With {.Folder = folder, .Seconds = 6}
            For k = 0 To Stems.Count - 1
                song.Files(k) = Stems.Ids(k) & ".pcm"
                File.WriteAllBytes(Path.Combine(folder, song.Files(k)), New Byte(6 * 44100 * 4 - 1) {})
            Next
            PcmWriterHelp(Path.Combine(folder, song.Files(0)), Melody({57, 59, 60, 62, 64, 62, 60, 59}))
            Dim e As New SongEditor(song)
            e.AddRecording(x, x, 0, "r", CancellationToken.None)
            Assert.InRange(Singing.Compare(song, CancellationToken.None).Score, 93, 100)
            ' a new, shorter karaoke take: nothing is left of the old one
            Dim small = x.Take(44100).ToArray()
            e.AddRecording(small, small, 0, "r", CancellationToken.None, True)
            Assert.Equal(44100L * 4, New FileInfo(song.TrackFile(Stems.Recording)).Length)
            e.RemoveTrack(Stems.Recording, "x")
            Assert.False(song.Has(Stems.Recording))
            e.Undo() : Assert.True(song.Has(Stems.Recording) AndAlso File.Exists(song.TrackFile(Stems.Recording)))
        Finally
            Directory.Delete(folder, True)
        End Try
    End Sub

    Private Shared Sub PcmWriterHelp(file As String, x As Single())
        Using f As New FileStream(file, FileMode.Create) : PcmWriter.WriteTo(f, x, x, 0, x.Length) : End Using
    End Sub

    ' ---------- notes ----------

    Private Shared Function NoteSong() As Song
        Dim song As New Song With {.Title = "T", .Seconds = 20}
        song.Analysis = New SongAnalysis With {.Bpm = 120, .Key = "Bb", .Beats = Enumerable.Range(0, 38).Select(Function(i) 0.7 + i * 0.5).ToList()}
        ' the first bar begins on the third beat
        For i = 0 To 7 : song.Analysis.Chords.Add(New ChordSpan With {.Start = 1.7 + i * 2, .Finish = 3.7 + i * 2, .Name = If(i Mod 2 = 0, "Bb", "Eb")}) : Next
        Return song
    End Function

    <Fact> Public Sub Score_BarsAreFullAndNotesOnTheirPlace()
        Dim song = NoteSong(), rnd As New Random(4)
        Dim notes As New List(Of NoteEvent)
        For i = 0 To 60
            Dim at = 1.7 + rnd.Next(0, 120) * 0.125
            notes.Add(New NoteEvent With {.Start = at + rnd.NextDouble() * 0.04 - 0.02, .Finish = at + 0.1 + rnd.NextDouble() * 1.5, .Pitch = rnd.Next(40, 85)})
        Next
        notes.Add(New NoteEvent With {.Start = 1.7, .Finish = 2.2, .Pitch = 70})
        For Each track In {0, 1, 2, 3, 4, 5}
            For Each finest In {1, 2}
                Dim s = ScoreMaker.Build(song, track, If(track = 1, notes.Select(Function(n) New NoteEvent With {.Start = n.Start, .Finish = n.Finish, .Pitch = {36, 38, 42, 45}(n.Pitch Mod 4)}).ToList(), notes), finest, 0, True)
                For Each b In s.Staves.SelectMany(Function(q) q.Bars)
                    Dim at = 0
                    For Each c In b
                        Assert.Equal(at, c.Start)
                        Assert.Contains(c.Length, If(c.IsRest, {1, 2, 4, 8, 16}, {1, 2, 3, 4, 6, 8, 12, 16}))
                        at += c.Length
                    Next
                    Assert.Equal(16, at)
                Next
                ' a tie always has two ends
                For Each st In s.Staves
                    Dim cells = st.Bars.SelectMany(Function(q) q).ToList()
                    For i = 0 To cells.Count - 1
                        If cells(i).TieOut Then Assert.True(cells(i + 1).TieIn AndAlso cells(i + 1).Pitches.SequenceEqual(cells(i).Pitches))
                    Next
                Next
                Assert.Equal(-2, If(track = 1, -2, s.Fifths))
                Assert.Contains(s.Chords, Function(c) c.Slot = 0 AndAlso c.Name = "Bb")
                If track <> 1 Then Assert.Contains(s.Staves(0).Bars(0)(0).Pitches, Function(p) p = 70)
                Dim pages = Engraver.Pages(s, 1654, 2339)
                For Each q In pages.SelectMany(Function(p) p)
                    For i = 0 To q.P.Length - 1 : Assert.InRange(q.P(i), 0, If(i Mod 2 = 0, 1654, 2339)) : Next
                Next
            Next
        Next
    End Sub

    <Fact> Public Sub Score_SpellsNotesInTheirKey()
        Dim name = Function(pitch As Integer, fifths As Integer, minor As Boolean) As String
                       Dim w = ScoreMaker.Spell(pitch, fifths, minor)
                       Return "CDEFGAB"(w.Place Mod 7) & {"b", "", "#"}(w.Alter + 1) & w.Place \ 7
                   End Function
        Assert.Equal("C4", name(60, 0, False))
        Assert.Equal("F#4", name(66, 0, False))
        Assert.Equal("Bb4", name(70, 0, False))
        Assert.Equal("Eb4", name(63, -3, False))
        Assert.Equal("G#4", name(68, 0, True))          ' A minor
        Assert.Equal("A#4", name(70, 5, False))         ' B major
        Assert.Equal("B3", name(59, 1, False))
        Assert.Equal("Cb4", name(59, -6, False))
        For f = -6 To 6
            For p = 21 To 108
                For Each minor In {True, False}
                    Dim w = ScoreMaker.Spell(p, f, minor)
                    Assert.Equal(p, (w.Place \ 7 + 1) * 12 + {0, 2, 4, 5, 7, 9, 11}(w.Place Mod 7) + w.Alter)
                Next
            Next
        Next
        Assert.Equal(1, ScoreMaker.FifthsOf("G")) : Assert.Equal(-1, ScoreMaker.FifthsOf("Dm")) : Assert.Equal(-3, ScoreMaker.FifthsOf("Eb"))
    End Sub

    <Fact> Public Sub Midi_RunsAlongWithTheSong()
        Dim song = NoteSong(), f = Path.GetTempFileName()
        Dim notes As New List(Of NoteEvent) From {New NoteEvent With {.Start = 0.21, .Finish = 0.6, .Pitch = 60}, New NoteEvent With {.Start = 1.7, .Finish = 2.2, .Pitch = 62}, New NoteEvent With {.Start = 7.93, .Finish = 8.4, .Pitch = 64}, New NoteEvent With {.Start = 8.2, .Finish = 9, .Pitch = 64}}
        ScoreFiles.WriteMidi(f, song, New List(Of (Track As Integer, Notes As List(Of NoteEvent))) From {(4, notes)}, False, 1, 0)
        Dim b = File.ReadAllBytes(f)
        File.Delete(f)
        ' a small reader: tempo from the first track, notes from the second
        Dim pos = 14, tempos As New List(Of (Tick As Integer, Micro As Integer)), heard As New List(Of (Tick As Integer, Pitch As Integer)), bars As New List(Of (Tick As Integer, Beats As Integer))
        For k = 0 To 1
            Dim finish = pos + 8 + (CInt(b(pos + 4)) << 24 Or CInt(b(pos + 5)) << 16 Or CInt(b(pos + 6)) << 8 Or b(pos + 7))
            pos += 8
            Dim tick = 0
            While pos < finish
                Dim d = 0
                Do
                    d = d << 7 Or (b(pos) And &H7F)
                    pos += 1
                Loop While (b(pos - 1) And &H80) <> 0
                tick += d
                Select Case b(pos)
                    Case &HFF
                        If b(pos + 1) = &H51 Then tempos.Add((tick, CInt(b(pos + 3)) << 16 Or CInt(b(pos + 4)) << 8 Or b(pos + 5)))
                        If b(pos + 1) = &H58 Then bars.Add((tick, b(pos + 3)))
                        pos += 3 + b(pos + 2)
                    Case &HC0 To &HCF : pos += 2
                    Case Else
                        If (b(pos) And &HF0) = &H90 Then heard.Add((tick, b(pos + 1)))
                        pos += 3
                End Select
            End While
            Assert.Equal(finish, pos)
        Next
        Dim seconds = Function(tick As Integer) As Double
                          Dim sum = 0.0
                          For i = 0 To tempos.Count - 1
                              Dim until = If(i + 1 < tempos.Count, Math.Min(tick, tempos(i + 1).Tick), tick)
                              If until > tempos(i).Tick Then sum += (until - tempos(i).Tick) / 480 * tempos(i).Micro / 1000000
                          Next
                          Return sum
                      End Function
        Assert.Equal(4, heard.Count)
        For i = 0 To 3 : Assert.InRange(seconds(heard(i).Tick) - notes(i).Start, -0.01, 0.01) : Next
        Assert.InRange(seconds(bars.Last().Tick) - 1.7, -0.01, 0.01)
    End Sub

    <Fact> Public Sub MusicXml_IsReadable()
        Dim song = NoteSong(), f = Path.GetTempFileName()
        song.Lyrics.Add(LyricLine.FromText(1.7, 3.7, "one & two <three>"))
        Dim notes = Enumerable.Range(0, 24).Select(Function(i) New NoteEvent With {.Start = 1.7 + i * 0.5, .Finish = 2.1 + i * 0.5, .Pitch = 58 + i Mod 9}).ToList()
        For Each track In {0, 1, 4}
            ScoreFiles.WriteMusicXml(f, ScoreMaker.Build(song, track, If(track = 1, notes.Select(Function(n) New NoteEvent With {.Start = n.Start, .Finish = n.Finish, .Pitch = 38}).ToList(), notes), 1, 0, True))
            Dim settings As New System.Xml.XmlReaderSettings With {.DtdProcessing = System.Xml.DtdProcessing.Ignore}
            Dim doc As System.Xml.Linq.XDocument
            Using r = System.Xml.XmlReader.Create(f, settings) : doc = System.Xml.Linq.XDocument.Load(r) : End Using
            For Each m In doc.Descendants("measure")
                Dim sum = m.Elements("note").Where(Function(n) n.Element("chord") Is Nothing).Sum(Function(n) CInt(n.Element("duration").Value))
                Assert.Equal(16 * Math.Max(1, m.Elements("backup").Count() + 1), sum)
            Next
            If track = 0 Then Assert.Equal("one & two <three>", String.Join(" ", doc.Descendants("text").Select(Function(x) x.Value)))
        Next
        File.Delete(f)
    End Sub

    <Fact> Public Sub Separator_NoticesResultsThatCannotBeTrue()
        Dim song = Enumerable.Range(0, 44100).Select(Function(i) CSng(Math.Sin(i * 0.05) * 0.2)).ToArray()
        Dim part = song.Select(Function(v) v * 1.1F).ToArray(), wrong = song.Select(Function(v) v * 5).ToArray(), hush(44099) As Single
        Assert.False(Separator.TooLoud(song, song, {part, hush}))
        Assert.True(Separator.TooLoud(song, song, {part, wrong}))
        Assert.False(Separator.TooLoud(hush, hush, {hush}))
    End Sub

    <Fact> Public Sub Transcriber_HearsMelodyChordsAndDrums()
        ' on Windows the engine is a download of the app; without it this is checked by the self-test, which has it
        If OperatingSystem.IsWindows() AndAlso Not File.Exists(Path.Combine(Paths.Tools, "onnxruntime", "DirectML.dll")) Then Return
        Dim folder = Path.Combine(Path.GetTempPath(), "ba-" & Guid.NewGuid().ToString("N"))
        Directory.CreateDirectory(folder)
        Try
            Dim song As New Song With {.Folder = folder, .Seconds = 9}
            For k = 0 To Stems.Count - 1 : song.Files(k) = Stems.Ids(k) & ".pcm" : Next
            Dim tune = {57, 59, 60, 62, 64, 62, 60, 59, 57, 64, 65, 64, 62, 60, 59, 57}
            PcmWriterHelp(song.TrackFile(0), Melody(tune))
            Dim n = 9 * 44100, keys(n - 1) As Single, bass(n - 1) As Single, drums(n - 1) As Single, rnd As New Random(2)
            Dim ring = Sub(x As Single(), at As Double, length As Double, pitch As Integer)
                           Dim f = 440 * Math.Pow(2, (pitch - 69) / 12)
                           For i = 0 To CInt(length * 44100) - 1
                               Dim t = i / 44100, a = Math.Min(1, t * 200) * Math.Exp(-t * 2) * 0.09, sum = 0.0
                               For h = 1 To 6 : sum += Math.Sin(2 * Math.PI * f * h * t) / (h * h) : Next
                               x(CInt(at * 44100) + i) += CSng(a * sum * 1.4)
                           Next
                       End Sub
            Dim chords = {({60, 64, 67}), ({57, 60, 64}), ({53, 57, 60}), ({55, 59, 62})}
            For i = 0 To 3
                For Each p In chords(i) : ring(keys, 0.5 + i * 2, 1.8, p) : Next
                For j = 0 To 3 : ring(bass, 0.5 + i * 2 + j * 0.5, 0.42, chords(i)(0) - 24) : Next
                For j = 0 To 3
                    Dim at = CInt((0.5 + i * 2 + j * 0.5) * 44100)
                    For q = 0 To 6000
                        Dim t = q / 44100
                        If j Mod 2 = 0 Then drums(at + q) += CSng(0.5 * Math.Sin(2 * Math.PI * (55 * t + 1.5 * (1 - Math.Exp(-t * 40)))) * Math.Exp(-t * 25)) Else drums(at + q) += CSng(((rnd.NextDouble() - 0.5) * 0.5 + 0.25 * Math.Sin(2 * Math.PI * 220 * t)) * Math.Exp(-t * 30))
                    Next
                Next
            Next
            PcmWriterHelp(song.TrackFile(4), keys) : PcmWriterHelp(song.TrackFile(2), bass) : PcmWriterHelp(song.TrackFile(1), drums)
            song.Analysis.Key = "C"
            Dim sung = Transcriber.Find(song, 0, 0, Nothing, CancellationToken.None)
            Assert.True(tune.SequenceEqual(sung.Select(Function(q) q.Pitch)), String.Join(" ", sung.Select(Function(q) $"{q.Pitch}:{q.Start:0.00}-{q.Finish:0.00}")))
            For i = 0 To tune.Length - 1 : Assert.InRange(sung(i).Start - i * 0.5, -0.1, 0.06) : Next
            Dim played = Transcriber.Find(song, 4, 0, Nothing, CancellationToken.None)
            For i = 0 To 3
                Dim at = 0.5 + i * 2
                Assert.Equal(chords(i), played.Where(Function(q) Math.Abs(q.Start - at) < 0.08).Select(Function(q) q.Pitch).Distinct().OrderBy(Function(q) q).Where(Function(q) q < 72).ToArray())
            Next
            Dim low = Transcriber.Find(song, 2, 0, Nothing, CancellationToken.None)
            Assert.InRange(low.Count, 14, 16)
            Assert.Equal({36, 33, 29, 31}, low.Select(Function(q) q.Pitch).Distinct().ToArray())
            Dim hits = Transcriber.Find(song, 1, 0, Nothing, CancellationToken.None)
            Assert.Equal(8, hits.Where(Function(q) q.Pitch = 36).Count())
            Assert.Equal(8, hits.Where(Function(q) q.Pitch = 38).Count())
            Assert.True(NoteSound.Wav(played, False, song.TrackFile(4), 0, 5, 0).Length = 44 + 5 * 22050 * 2)
        Finally
            Directory.Delete(folder, True)
        End Try
    End Sub

    ' ---------- auto-tune ----------

    Private Shared ReadOnly Tune As Integer() = {57, 59, 60, 62, 64, 62, 60, 59, 57, 64, 65, 64, 62, 60, 59, 57}

    ''' <summary>How far the held notes are from the tune, octaves aside: the middle value and the largest tenth.</summary>
    Private Shared Function Wrong(x As Single(), Optional late As Double = 0) As (Middle As Double, Tenth As Double)
        Dim longer(x.Length + 8191) As Single
        Array.Copy(x, longer, x.Length)
        Dim p = Voice.FollowPitch(longer, None), res As New List(Of Double)
        For i = 0 To p.Length - 1
            Dim t = i * Singing.Step_ + 0.026 - late, k = CInt(Math.Floor(t / 0.5)), inside = t - k * 0.5
            If k < 0 OrElse k >= Tune.Length OrElse inside < 0.06 OrElse inside > 0.34 OrElse Double.IsNaN(p(i)) Then Continue For
            Dim d = p(i) - Tune(k)
            res.Add(Math.Abs(d - 12 * Math.Round(d / 12)))
        Next
        res.Sort()
        Return (res(res.Count \ 2), res(CInt((res.Count - 1) * 0.9)))
    End Function

    <Fact> Public Sub AutoTune_BringsNotesToTheirPlace()
        Dim singer = Melody(Tune)
        ' by the key: 0.4 semitones flat; the vibrato stays when natural and goes when robot
        Dim flat = Melody(Tune, -0.4), l = CType(flat.Clone(), Single()), r = CType(flat.Clone(), Single())
        Assert.InRange(Wrong(flat).Middle, 0.3, 0.5)
        Tuner.Run(l, r, 0, Nothing, 0, None)
        Assert.InRange(Wrong(l).Middle, 0.03, 0.16)
        Assert.InRange(Rms(l) / Rms(flat), 0.9, 1.1)
        l = CType(flat.Clone(), Single()) : r = CType(flat.Clone(), Single())
        Tuner.Run(l, r, 1, Nothing, 0, None)
        Assert.InRange(Wrong(l).Tenth, 0, 0.09)
        ' by the singer: far off, an octave lower and late, where the key alone would choose other notes
        Dim far = Melody(Tune, -13.4, 0.12)
        l = CType(far.Clone(), Single()) : r = CType(far.Clone(), Single())
        Tuner.Run(l, r, 0.2, CType(singer.Clone(), Single()), 0, None)
        Assert.InRange(Wrong(l, 0.12).Tenth, 0, 0.25)
        ' still low: the octave of the user stays
        Dim p = Voice.FollowPitch(l, None).Where(Function(v) Not Double.IsNaN(v)).OrderBy(Function(v) v).ToList()
        Assert.InRange(p(p.Count \ 2), 46, 51)
        ' silence and noise go through
        Dim none_(44100) As Single, none2(44100) As Single
        Tuner.Run(none_, none2, 1, Nothing, 0, None)
        Assert.All(none_, Sub(v) Assert.Equal(0F, v))
    End Sub

    <Fact> Public Sub AutoTune_KeepsTheRealVoice()
        Dim s = MakeSong(9), e As New SongEditor(s), v As New Effect
        s.Analysis.Key = "C"
        Dim sung = Melody(Tune, -0.4)
        e.AddRecording(sung, sung, 0, "rec", None)
        Dim take = s.Files(6)
        e.TuneRecording({20, 1}, "t", None)
        Assert.True(s.IsTuned())
        Dim first = s.Files(6)
        e.TuneRecording({100, 1}, "t", None)
        Assert.Equal(take, s.RawTake)
        Assert.NotEqual(first, s.Files(6))
        e.Undo()
        Assert.Equal(first, s.Files(6))
        Assert.True(s.IsTuned())
        e.Redo()
        Assert.True(s.IsTuned())
        ' the program was closed: the history is gone, the real voice is not
        s.Save()
        Dim again = JsonSerializer.Deserialize(Of Song)(File.ReadAllText(Path.Combine(s.Folder, "song.json")))
        again.Folder = s.Folder
        e = New SongEditor(again)
        Assert.True(again.IsTuned())
        e.UntuneRecording("u")
        Assert.Equal(take, again.Files(6))
        Assert.True(File.Exists(again.TrackFile(6)))
        Assert.False(again.IsTuned())
        ' a new recording is a voice of its own
        e.TuneRecording({20, 1}, "t", None)
        e.AddRecording(sung, sung, 0, "rec", None, True)
        Assert.False(again.IsTuned())
        Assert.Equal(again.TrackFile(6), again.TakeFile())
    End Sub

    ' ---------- instruments in "Other" ----------

    <Fact> Public Sub Extras_TracksUndoAndSum()
        Assert.Equal(1025, Separator.InstrumentBands.Sum(Function(b) b.Size))
        Assert.Equal(Stems.Tracks, Stems.Extra + Stems.Extras)
        Assert.Equal(Stems.Tracks, Stems.Order.Distinct().Count())
        Assert.Equal(Stems.Tracks, Stems.Ids.Length)
        For Each i In Instrument.All
            Dim a = Asset.ById(i.AssetId())
            Assert.Equal(64, a.Sha256.Length)
            Assert.Contains("_" & i.Id & "_", a.Url)
        Next
        Dim s = MakeSong(3), e As New SongEditor(s)
        Dim whole() As Single = Nothing, r() As Single = Nothing, l() As Single = Nothing, sum(44099) As Single
        SongEditor.ReadPart(s.TrackFile(5), 44100, 44100, whole, r)
        s.Mix.Volume(5) = 0.7F
        ' halves of it as the found instrument and the rest
        Dim found As New FoundInstruments With {.Rest = Path.Combine(s.Folder, "rest.tmp")}
        found.Ids.Add("saxophone") : found.Files.Add(Path.Combine(s.Folder, "sax.tmp"))
        SongEditor.ReadPart(s.TrackFile(5), 0, 3 * 44100, l, r)
        For i = 0 To l.Length - 1 : l(i) *= 0.5F : r(i) *= 0.5F : Next
        PcmWriterHelp(found.Rest, l) : PcmWriterHelp(found.Files(0), l)
        e.TakeIn(found, "x")
        Assert.True(s.HasExtras())
        Assert.Equal("horn", s.TrackIcon(Stems.Extra))
        Assert.Equal(Lang.T("Σαξόφωνο", "Saxophone"), s.TrackName(Stems.Extra))
        Assert.Equal(0.7F, s.Mix.Volume(Stems.Extra))
        Assert.Equal(7, s.Rows().Count)
        Assert.True(File.Exists(Path.Combine(s.Folder, "other.pcm")))
        Dim buf(44099 * 2 + 1) As Short
        Using sumOf As New PcmReader(s.WholeStems()(5)), one As New PcmReader(Path.Combine(s.Folder, "other.pcm"))
            Dim b2(buf.Length - 1) As Short
            sumOf.Read(44100, buf, 44100) : one.Read(44100, b2, 44100)
            For i = 0 To 44099 : Assert.InRange(CInt(buf(i * 2)) - b2(i * 2), -2, 2) : Next
        End Using
        ' it is still there after a restart
        Dim again = JsonSerializer.Deserialize(Of Song)(File.ReadAllText(Path.Combine(s.Folder, "song.json")))
        Assert.Equal("saxophone", again.ExtraIds(0))
        e.Undo()
        Assert.False(s.HasExtras())
        Assert.Equal("", s.ExtraIds(0))
        e.Redo()
        Assert.Equal("saxophone", s.ExtraIds(0))
        e.Revert("r")
        Assert.False(s.HasExtras())
        ' songs of older versions
        Dim old = JsonSerializer.Deserialize(Of Song)("{""Title"":""x""}")
        Assert.Equal(4, old.ExtraIds.Length)
    End Sub
End Class
