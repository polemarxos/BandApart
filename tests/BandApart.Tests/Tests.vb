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

    <Fact> Public Sub Fft7680_MatchesTheDefinitionAndComesBack()
        Dim f As New Fft7680, a = Noise(7680, 1), b = Noise(7680, 2)
        Dim re = CType(a.Clone(), Single()), im = CType(b.Clone(), Single())
        f.Forward(re, im)
        For Each k In {0, 1, 511, 512, 3000, 7679}
            Dim x = 0.0, y = 0.0
            For i = 0 To 7679
                Dim w = -2 * Math.PI * (CLng(i) * k Mod 7680) / 7680
                x += a(i) * Math.Cos(w) - b(i) * Math.Sin(w)
                y += a(i) * Math.Sin(w) + b(i) * Math.Cos(w)
            Next
            Assert.InRange(re(k) - x, -0.002, 0.002)
            Assert.InRange(im(k) - y, -0.002, 0.002)
        Next
        f.Inverse(re, im)
        For i = 0 To 7679 : Assert.InRange(re(i) - a(i), -0.00001F, 0.00001F) : Next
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
        Assert.Equal({3, 4}, SongEditor.PasteTargets(New List(Of Integer) From {0, 1}, 3, 6))
        Assert.Equal({0, 1}, SongEditor.PasteTargets(New List(Of Integer) From {0, 1}, 5, 6))
        Assert.Equal({0, 1}, SongEditor.PasteTargets(New List(Of Integer) From {0, 1}, -1, 6))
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

    <Fact> Public Sub Recording_GoesToItsOwnTrack()
        Dim s = MakeSong(4), e As New SongEditor(s)
        Dim x = Enumerable.Repeat(0.5F, R).ToArray()
        e.AddRecording(x, x, 2L * R, "rec", None)
        Assert.Equal(7, s.Files.Count)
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
            Assert.Equal(7, m.Tracks)
        End Using
        For i = 1 To 4 : e.Undo() : Next
        Assert.Equal(6, s.Files.Count)
        Assert.Throws(Of InvalidOperationException)(Sub() e.AddRecording({0F}, {0F}, 0, "rec", None))
    End Sub

    <Fact> Public Sub Effects_ChangeOnlyTheSelection()
        For Each fx In Effect.All()
            Dim s = MakeSong(6), e As New SongEditor(s)
            Dim outside = At(s, 1, 0.5), other = File.ReadAllBytes(s.TrackFile(0))
            e.Apply(Sel(1, 3, 1), fx, fx.Params.Select(Function(p) p.Start).ToArray(), fx.Name, Nothing, None)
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
End Class
