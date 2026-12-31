Imports System.Drawing
Imports System.IO
Imports System.Threading
Imports System.Threading.Tasks
Imports System.Windows.Forms

''' <summary>
''' BandApart.exe --selftest [folder for results] [song] [options]: downloads the tools, separates the song like a user
''' would, exports it, and takes pictures of every window. Used by the automatic build.
''' Options: gpu:N (DirectML adapter), model:ID, nolyrics, nosplit.
''' </summary>
Public Module Tester
    Private _out As String
    Private _failed As Integer

    Private Sub Say(ok As Boolean, text As String)
        If Not ok Then _failed += 1
        File.AppendAllText(Path.Combine(_out, "selftest.txt"), If(ok, "ok    ", "FAIL  ") & text & Environment.NewLine)
    End Sub

    Public Function Run(outDir As String, song As String, opts As String()) As Integer
        _out = Path.GetFullPath(outDir)
        Directory.CreateDirectory(_out)
        Dim spec = ModelSpec.ById(If(opts.FirstOrDefault(Function(o) o.StartsWith("model:")), "model:demucs").Substring(6))
        Dim gpuIndex = Integer.Parse(If(opts.FirstOrDefault(Function(o) o.StartsWith("gpu:")), "gpu:-1").Substring(4))
        Dim done As Song = Nothing
        Try
            Say(True, "graphics cards: " & String.Join(", ", Gpu.List().Select(Function(g) $"{g.Index} {g.Name} {g.VramGb:0.0} GB")))
            If Not opts.Contains("nosplit") Then
                Task.Run(Async Function()
                             Await Downloader.EnsureAsync({"ffmpeg", "onnxruntime", "directml", spec.AssetId}, Nothing, CancellationToken.None)
                             Say(Asset.Missing({"ffmpeg", "onnxruntime", "directml", spec.AssetId}).Count = 0, "tools downloaded")
                             Dim t = Stopwatch.StartNew()
                             Dim others = opts.FirstOrDefault(Function(o) o.StartsWith("others:"))
                             Instrument.Only = If(others, "others:strings").Substring(7).Split(","c)
                             If others IsNot Nothing Then Await Downloader.EnsureAsync(Instrument.Wanted().Select(Function(i) i.AssetId()), Nothing, CancellationToken.None)
                             done = Await Job.SeparateAsync(song, spec, Nothing, gpuIndex, Nothing, CancellationToken.None, others IsNot Nothing)
                             If others IsNot Nothing Then Say(done.HasExtras() AndAlso done.Warning = "", $"other instruments, found by itself: {String.Join(", ", done.ExtraIds.Where(Function(x) x <> ""))} in {t.Elapsed.TotalSeconds:0} s {done.Warning}")
                             Say(done.StemFiles().Where(Function(f) f <> "").All(Function(f) New FileInfo(f).Length = CLng(Math.Round(done.Seconds * Pcm.Rate)) * 4), $"separated {done.Seconds:0.0} s in {t.Elapsed.TotalSeconds:0.0} s with {spec.Id} on {gpuIndex}; {done.Analysis.Bpm} BPM, {done.Analysis.Key}, {done.Analysis.Chords.Count} chords: {String.Join(" ", done.Analysis.Chords.Take(16).Select(Function(c) c.Name))}")
                             Dim voice = opts.FirstOrDefault(Function(o) o.StartsWith("voice:"))
                             If voice IsNot Nothing Then
                                 ' the same song again with clean vocals, and both against the real voice
                                 Dim real = Path.Combine(_out, "voice.f32")
                                 Await Ffmpeg.DecodeAsync(voice.Substring(6), real, CancellationToken.None)
                                 Dim plain = Quality(real, done.StemFiles()(0))
                                 Dim cleaner = ModelSpec.Vocals(opts.Contains("big"))
                                 Await Downloader.EnsureAsync({cleaner.AssetId}, Nothing, CancellationToken.None)
                                 t.Restart()
                                 done = Await Job.SeparateAsync(song, spec, cleaner, gpuIndex, Nothing, CancellationToken.None)
                                 Dim better = Quality(real, done.StemFiles()(0))
                                 File.Delete(real)
                                 Say(done.Warning = "" AndAlso better.Item1 > plain.Item1 - 3 AndAlso better.Item2 < -70, $"{cleaner.Name}: vocals in {t.Elapsed.TotalSeconds:0} s: SDR {plain.Item1:0.0} -> {better.Item1:0.0} dB, piano before the voice starts {plain.Item2:0} -> {better.Item2:0} dB; {done.ModelName}")
                             End If
                             For Each f In {"mp3", "flac", "wav"}
                                 Dim target = Path.Combine(_out, "karaoke." & f)
                                 Dim m As New MixState
                                 m.Mute(0) = True
                                 Await Exporter.WriteAsync(done, m, 1, 0, f, target, "test", Nothing, CancellationToken.None)
                                 Say(New FileInfo(target).Length > 100000, "export " & f)
                             Next
                             If opts.Contains("split") Then Await Downloader.EnsureAsync({ModelSpec.LeadBacking.AssetId, ModelSpec.DrumPieces.AssetId}, Nothing, CancellationToken.None)
                             If opts.Contains("clean") Then Await Downloader.EnsureAsync({ModelSpec.VocalsOnly.AssetId}, Nothing, CancellationToken.None)
                             If Not opts.Contains("nolyrics") Then
                                 Await Downloader.EnsureAsync(Lyrics.Needs(False), Nothing, CancellationToken.None)
                                 done.Lyrics = Await Lyrics.TranscribeAsync(done.StemFiles()(0), "auto", False, Nothing, CancellationToken.None)
                                 done.Save()
                                 Say(done.Lyrics.Count > 0, "lyrics: " & String.Join(" / ", done.Lyrics.Select(Function(l) l.Text())))
                             End If
                             If Not opts.Contains("nowindows") Then Await Extras(done)
                         End Function).GetAwaiter().GetResult()
            End If
        Catch ex As Exception
            Say(False, ex.ToString())
        End Try
        ' DoEvents alone would run the code after an Await on other threads; the real program has a message loop
        WindowsFormsSynchronizationContext.AutoInstall = False
        SynchronizationContext.SetSynchronizationContext(New WindowsFormsSynchronizationContext())
        If opts.Contains("nowindows") Then Return If(_failed = 0, 0, 2)
        For Each look In {(True, True), (False, False)}
            Theme.Dark = look.Item1
            Lang.Greek = look.Item2
            Dim tag = If(look.Item1, "dark-el", "light-en")
            Try
                Windows(tag)
            Catch ex As Exception
                Say(False, "windows " & tag & ": " & ex.ToString())
            End Try
        Next
        If opts.Contains("demo") AndAlso done IsNot Nothing Then
            Try
                Demo(done)
            Catch ex As Exception
                Say(False, "demo: " & ex.ToString())
            End Try
        End If
        Return If(_failed = 0, 0, 2)
    End Function

    ''' <summary>
    ''' The pictures for the README: a longer song put together from the tracks of the test song, with words and notes made up
    ''' for this purpose.
    ''' </summary>
    Private Sub Demo(source As Song)
        Const Block As Integer = 8                                  ' seconds
        Dim plan = {"intro", "verse", "verse", "chorus", "chorus", "verse", "verse", "chorus", "chorus", "solo", "chorus", "chorus", "outro"}
        Dim words = {"Pack the car before the sun gets high", "Leave a note and never say goodbye", "Every window open to the sea", "Every mile is bringing you to me",
                     "Sing it loud, the road is ours tonight", "Every star is turning on its light", "Hold my hand, we're never going slow", "Sing it loud and let the whole world know",
                     "Coffee cups and maps we never read", "Little songs are running through my head", "Blue hills waking slowly in the rain", "One more turn and we are off again"}
        Dim song As New Song With {.Title = "Sunday Road", .Artist = "Demo song", .Seconds = plan.Length * Block, .ModelName = source.ModelName, .Added = Date.Now, .Folder = Path.Combine(Paths.Library, "demo-road")}
        Directory.CreateDirectory(song.Folder)
        song.Files(Stems.Recording) = "recording.pcm"
        Dim n = Block * Pcm.Rate
        For k = 0 To Stems.Tracks - 1
            If Not song.Has(k) Then Continue For
            ' the test song has no piano: a guitar part takes its place in the picture
            Dim from = If(k = Stems.Recording, 0, If(k = StemKind.Piano OrElse k = StemKind.Other, CInt(StemKind.Guitar), k))
            Using target As New FileStream(song.TrackFile(k), FileMode.Create)
                For b = 0 To plan.Length - 1
                    Dim l() As Single = Nothing, rr() As Single = Nothing, sung = plan(b) = "verse" OrElse plan(b) = "chorus"
                    SongEditor.ReadPart(source.TrackFile(from), If(from = 0, CLng(3.6 * Pcm.Rate), CLng((b Mod 3) * 8 + 4) * Pcm.Rate), n, l, rr)
                    Dim loud = 1.0
                    Select Case k
                        Case StemKind.Vocals, Stems.Recording : loud = If(sung, If(plan(b) = "chorus", 1, 0.75) * If(k = 0, 1, 0.8), 0)
                        Case StemKind.Drums : loud = If(plan(b) = "intro" OrElse plan(b) = "outro", 0.25, If(plan(b) = "verse", 0.65, 1))
                        Case StemKind.Bass : loud = If(b = 0, 0, If(plan(b) = "verse", 0.75, 0.95))
                        Case StemKind.Guitar : loud = If(plan(b) = "solo", 1, If(plan(b) = "chorus", 0.8, 0.45))
                        Case StemKind.Piano : loud = If(plan(b) = "chorus", 0.35, If(plan(b) = "solo", 0.2, 0.7))
                        Case StemKind.Other : loud = If(plan(b) = "chorus" OrElse plan(b) = "outro", 0.5, 0.06)
                    End Select
                    For i = 0 To n - 1
                        Dim t = i / Pcm.Rate, g = loud
                        If k = StemKind.Piano Then g *= Math.Exp(-(t Mod 1) * 2.2) * (0.6 + 0.4 * Math.Sin(b * 7 + Math.Floor(t) * 2.1))
                        If k = StemKind.Other Then g *= 0.55 + 0.45 * Math.Sin(t * 0.79 + b)
                        If k = StemKind.Guitar AndAlso loud < 1 Then g *= 0.75 + 0.25 * Math.Cos(t * Math.PI)
                        If plan(b) = "outro" Then g *= 1 - t / Block
                        l(i) *= CSng(g) : rr(i) *= CSng(g)
                    Next
                    PcmWriter.WriteTo(target, l, rr, 0, n)
                Next
            End Using
        Next
        Dim line = 0
        song.Analysis = New SongAnalysis With {.Bpm = 120, .Key = "C", .ChordVersion = Analyzer.ChordVersion, .PartsVersion = Analyzer.PartsVersion}
        For i = 0 To plan.Length * Block * 2 - 1 : song.Analysis.Beats.Add(i / 2) : Next
        For b = 0 To plan.Length - 1
            Dim kind = plan(b), names = If(kind = "chorus", {"F", "G", "C", "Am"}, {"C", "G", "Am", "F"})
            For i = 0 To 3 : song.Analysis.Chords.Add(New ChordSpan With {.Start = b * Block + i * 2, .Finish = b * Block + i * 2 + 2, .Name = names(i)}) : Next
            If b > 0 AndAlso plan(b - 1) = kind Then
                song.Analysis.Parts.Last().Finish = (b + 1) * Block
            Else
                song.Analysis.Parts.Add(New SongPart With {.Start = b * Block, .Finish = (b + 1) * Block, .Kind = kind})
                line = If(kind = "chorus", 4, If(b > 4, 8, 0))
            End If
            If kind <> "verse" AndAlso kind <> "chorus" Then Continue For
            For i = 0 To 1
                song.Lyrics.Add(LyricLine.FromText(b * Block + i * 4 + 0.3, b * Block + i * 4 + 3.5, words(line)))
                line += 1
            Next
        Next
        song.Save()
        ' two more names for the list, with the sound of the test song
        Dim second As New Song With {.Title = "Midnight Ferry", .Artist = "Demo song", .Seconds = source.Seconds, .Analysis = source.Analysis, .ModelName = source.ModelName, .Added = Date.Now.AddDays(-1), .Folder = Path.Combine(Paths.Library, "demo-1")}
        Directory.CreateDirectory(second.Folder)
        For k = 0 To Stems.Count - 1 : File.Copy(source.TrackFile(k), second.TrackFile(k), True) : Next
        second.Save()
        source.Title = "Blue Kitchen" : source.Artist = "Demo song" : source.Added = Date.Now.AddDays(-2)
        source.Save()
        ' how the made-up singer and the made-up user sang
        Dim frames = CInt(song.Seconds / Singing.Step_), singer(frames - 1) As Double, mine(frames - 1) As Double
        Array.Fill(singer, Double.NaN) : Array.Fill(mine, Double.NaN)
        Dim tune = {60, 62, 64, 64, 65, 64, 62, 60, 67, 65, 64, 62}
        For q = 0 To song.Lyrics.Count - 1
            Dim off = {0.1, -0.9, 0.2, -0.5, 0.1, 0.6, -1.25, 0.9, -0.2, 1.1, 0.1, -0.8}(q Mod 12)
            For w = 0 To song.Lyrics(q).Words.Count - 1
                Dim word = song.Lyrics(q).Words(w)
                For i = CInt(word.Start / Singing.Step_) To CInt((word.Finish - 0.05) / Singing.Step_)
                    singer(i) = tune((q * 3 + w) Mod 12) + 0.12 * Math.Sin(i * 0.6)
                    If i > CInt(word.Start / Singing.Step_) + 1 AndAlso Not (q Mod 12 = 9 AndAlso w > 5) Then mine(i) = singer(i) + off + 0.35 * Math.Sin(i * 0.13 + q)
                Next
            Next
        Next
        Dim report = Singing.Compare(singer, mine, song.Lyrics)
        For Each look In {(True, "dark"), (False, "light")}
            Theme.Dark = look.Item1
            Lang.Greek = False
            Dim settings As New AppSettings With {.WindowW = 1280, .WindowH = 800, .CountIn = True, .PlayInstrument = "guitar"}
            Using f As New MainForm(settings)
                f.Show()
                Say(f.TestList(), "every song of the list is written")
                Dim at = SongLibrary.LoadAll().FindIndex(Function(x) x.Title = song.Title)
                f.TestSelect(at, 43.4, 0)
                Wait(2500)
                f.TestSelect(at, 43.4, 0)
                Screen_(f, "readme-" & look.Item2 & "-mixer")
                f.TestSelect(at, 27, 3)
                Wait(300)
                f.TestSelect(at, 27, 3)
                Screen_(f, "readme-" & look.Item2 & "-play")
                f.DemoEdit(New Selection With {.From = 24 * 44100L, .UpTo = 40 * 44100L, .Tracks = New List(Of Integer) From {StemKind.Drums, StemKind.Bass, StemKind.Guitar}})
                Screen_(f, "readme-" & look.Item2 & "-edit")
                f.DemoKaraoke(26.2)
                Wait(1500)
                Screen_(f, "readme-" & look.Item2 & "-karaoke")
                f.DemoScore(report, 27.4)
                Screen_(f, "readme-" & look.Item2 & "-score")
                Using d = f.NotesWindow()
                    d.Show(f)
                    d.Choose(StemKind.Piano)
                    Dim found = d.FindNotes()
                    While Not found.IsCompleted : Wait(50) : End While
                    Screen_(d, "readme-" & look.Item2 & "-notes")
                    d.Choose(StemKind.Vocals)
                    found = d.FindNotes()
                    While Not found.IsCompleted : Wait(50) : End While
                    Screen_(d, "readme-" & look.Item2 & "-notes2")
                    d.Close()
                End Using
                Say(report.Score > 60 AndAlso report.Score < 98, "pictures for the README, score " & report.Score)
                f.Close()
            End Using
        Next
    End Sub

    ''' <summary>Item1: how close the vocals are to the real voice. Item2: how loud they are in the first 1.5 s, where nobody speaks.</summary>
    Private Function Quality(real As String, vocals As String) As Tuple(Of Double, Double)
        Using a As New FloatReader(real), b As New PcmReader(vocals)
            Dim n = CInt(Math.Min(a.Frames, b.Frames))
            Dim l(n - 1) As Single, r(n - 1) As Single, v(n * 2 - 1) As Short
            a.Read(0, l, r, n)
            b.Read(0, v, n)
            Dim sig = 0.0, err = 0.0, quiet = 0.0
            For i = 0 To n - 1
                Dim x = v(i * 2) / 32767.0 * Pcm.Headroom
                sig += l(i) * l(i)
                err += (x - l(i)) * (x - l(i))
                If i < 66150 Then quiet += x * x
            Next
            Return Tuple.Create(10 * Math.Log10(sig / err), 10 * Math.Log10(quiet / 66150 + 0.0000000001))
        End Using
    End Function

    Private Sub Wait(ms As Integer)
        Dim t = Stopwatch.StartNew()
        While t.ElapsedMilliseconds < ms
            Application.DoEvents()
            Thread.Sleep(10)
        End While
    End Sub

    Private Sub Shot(f As Form, name As String)
        Wait(500)
        Using b As New Bitmap(f.Width, f.Height)
            f.DrawToBitmap(b, New Rectangle(Point.Empty, b.Size))
            b.Save(Path.Combine(_out, name & ".png"))
        End Using
        CheckLayout(f, f, name)
    End Sub

    ''' <summary>What is really on the screen, without the frame of the window.</summary>
    Private Sub Screen_(f As Form, name As String)
        f.TopMost = True
        f.Activate()
        Cursor.Position = New Point(f.Right - 3, f.Bottom - 3)
        Wait(600)
        Using b As New Bitmap(f.ClientSize.Width, f.ClientSize.Height), g = Graphics.FromImage(b)
            g.CopyFromScreen(f.PointToScreen(Point.Empty), Point.Empty, b.Size)
            b.Save(Path.Combine(_out, name & ".png"))
        End Using
        CheckLayout(f, f, name)
    End Sub

    ''' <summary>Finds controls that stick out of their parent, overlap, or have text that does not fit.</summary>
    Private Sub CheckLayout(root As Form, c As Control, name As String)
        Dim shown = c.Controls.Cast(Of Control).Where(Function(k) k.Visible AndAlso k.Width > 0).ToList()
        For Each k In shown
            Dim id = $"{name}: {k.GetType().Name} '{k.Text}'"
            If k.Left < -1 OrElse k.Top < -1 OrElse k.Right > c.ClientSize.Width + 1 OrElse (k.Bottom > c.ClientSize.Height + 1 AndAlso Not If(TryCast(c, ScrollableControl)?.AutoScroll, False)) Then Say(False, id & $" sticks out {k.Bounds} of {c.ClientSize}")
            If TypeOf k Is Btn AndAlso k.Text <> "" AndAlso Not TypeOf k Is Choice Then
                Dim b = DirectCast(k, Btn)
                If TextWidth(b.Text, b.Font) + If(b.IconName Is Nothing, 0, Dip(b.IconSize + 8)) > b.Width - Dip(8) Then Say(False, id & " text is cut")
            End If
            If TypeOf k Is Label AndAlso k.Text <> "" AndAlso Not DirectCast(k, Label).AutoEllipsis Then
                Dim need = TextRenderer.MeasureText(k.Text, k.Font, New Size(k.Width, 9999), TextFormatFlags.WordBreak)
                If need.Height > k.Height + Dip(4) Then Say(False, id & $" needs {need.Height} px, has {k.Height}")
            End If
            CheckLayout(root, k, name)
        Next
        For i = 0 To shown.Count - 1
            For j = i + 1 To shown.Count - 1
                If shown(i).Bounds.IntersectsWith(shown(j).Bounds) Then Say(False, $"{name}: {shown(i).GetType().Name} '{shown(i).Text}' overlaps {shown(j).GetType().Name} '{shown(j).Text}'")
            Next
        Next
    End Sub

    ''' <summary>Looks at the drawn keys: exactly those of the chord have the accent colour.</summary>
    Private Function KeysAreRight() As Boolean
        For Each chord In {"C", "G", "Am", "F#m7", "B", "Bb7", "E/G#"}
            Using b As New Bitmap(840, 400), g = Graphics.FromImage(b)
                g.Clear(Theme.Panel)
                PlayView.DrawKeys(g, New Rectangle(0, 0, 840, 400), chord, True)
                Dim want = Shapes.Piano(chord), n = If(want.Max() >= 24, 21, 14), w = 840 / n, h = Math.Min(400, w * 5.2), y = (400 - h) / 2
                Dim whites = {0, 2, 4, 5, 7, 9, 11}, seen As New List(Of Integer)
                For i = 0 To n - 1
                    If b.GetPixel(CInt((i + 0.5) * w), CInt(y + h * 0.85)).ToArgb() = Theme.Accent.ToArgb() Then seen.Add((i \ 7) * 12 + whites(i Mod 7))
                    If i < n - 1 AndAlso i Mod 7 <> 2 AndAlso i Mod 7 <> 6 AndAlso b.GetPixel(CInt((i + 1) * w), CInt(y + h * 0.3)).ToArgb() = Theme.Accent.ToArgb() Then seen.Add((i \ 7) * 12 + whites(i Mod 7) + 1)
                Next
                If Not seen.OrderBy(Function(k) k).SequenceEqual(want.OrderBy(Function(k) k)) Then Return False
            End Using
        Next
        Return True
    End Function

    ''' <summary>The mashup window with the song and a copy of it that is a little faster on paper.</summary>
    Private Function Pair(songs As List(Of Song)) As MashupDialog
        Dim other As New Song With {.Title = "Second song", .Artist = "Somebody", .Analysis = New SongAnalysis With {.Bpm = 126, .Key = "D", .Beats = Enumerable.Range(0, 60).Select(Function(i) i * 0.476).ToList()}}
        Return New MashupDialog(songs.Take(1).Append(other).ToList(), songs(0))
    End Function

    ''' <summary>A real mashup of the song with a copy of itself, and a real video.</summary>
    Private Async Function Extras(song As Song) As Task
        Dim copy = Path.Combine(Paths.Library, "copy")
        Directory.CreateDirectory(copy)
        For Each f In Directory.GetFiles(song.Folder) : File.Copy(f, Path.Combine(copy, Path.GetFileName(f)), True) : Next
        Dim second = SongLibrary.LoadAll().First(Function(s) s.Folder = copy)
        second.Analysis.Key = Analyzer.Transpose(second.Analysis.Key, 2)
        Dim plan = Mashup.Plan(song.Analysis, second.Analysis, 0)
        Dim t = Stopwatch.StartNew()
        Dim made = Mashup.Create(song, second, plan, Nothing, CancellationToken.None)
        Say(made.IsComplete() AndAlso plan.Semitones = 2 AndAlso Math.Abs(plan.Speed - 1) < 0.01, $"mashup in {t.Elapsed.TotalSeconds:0.0} s, voice +{plan.Semitones}")
        Directory.Delete(made.Folder, True)
        Directory.Delete(copy, True)
        If song.Lyrics.Count = 0 Then song.Lyrics.Add(LyricLine.FromText(4, 7, "Δοκιμή στίχων καραόκε")) : song.Lyrics.Add(LyricLine.FromText(7.5, 9, "και δεύτερη γραμμή"))
        Dim video = Path.Combine(_out, "karaoke.mp4"), m As New MixState
        m.Volume(0) = 0
        t.Restart()
        Await KaraokeVideo.WriteAsync(song, m, 1, 0, 720, video, "test", Nothing, CancellationToken.None)
        Dim info = Await Ffmpeg.RunAsync({"-i", video}, CancellationToken.None, True)
        Dim seconds = Ffmpeg.ParseInfo(info).Seconds
        Say(info.Contains("h264") AndAlso info.Contains("aac") AndAlso info.Contains("1280x720") AndAlso Math.Abs(seconds - song.Seconds) < 0.3, $"karaoke video: {seconds:0.0} s in {t.Elapsed.TotalSeconds:0} s, {New FileInfo(video).Length \ 1024} KB")
        Dim l = song.Lyrics(0)
        For Each at In {(0.5, "start"), ((l.Start + l.Finish) / 2, "sung")}
            Await Ffmpeg.RunAsync({"-y", "-v", "error", "-ss", at.Item1.ToString("0.00", Globalization.CultureInfo.InvariantCulture), "-i", video, "-frames:v", "1", Path.Combine(_out, "video-" & at.Item2 & ".png")}, CancellationToken.None)
        Next
    End Function

    Private Sub Windows(tag As String)
        Dim settings As New AppSettings With {.WindowW = Dip(1280), .WindowH = Dip(800)}
        Using f As New MainForm(settings)
            f.Show()
            f.TestCard("Αγαπημένο τραγούδι", Lang.T("Διαχωρισμός · απομένουν 0:42", "Separating · 0:42 left"), 0.46)
            Shot(f, tag & "-0-empty")
            Dim songs = SongLibrary.LoadAll()
            If songs.Count = 0 Then Say(False, "no song in the library") : Return
            f.TestSelect(0, 9, 0)
            Wait(1500)
            f.TestEngine.LoopStart = 4 * 44100L : f.TestEngine.LoopEnd = 12 * 44100L : f.TestEngine.LoopOn = True
            Shot(f, tag & "-1-mixer")
            f.TestEngine.LoopOn = False
            f.TestSelect(0, 6, 2)
            Wait(1200)
            Shot(f, tag & "-2-lyrics")
            f.TestSelect(0, 9, 1)
            Wait(300)
            If Asset.Missing({ModelSpec.VocalsOnly.AssetId}).Count = 0 Then
                f.TestShot = Sub() Shot(f, tag & "-12-compare")
                Dim clean = f.TestClean()
                Dim watch = Stopwatch.StartNew()
                While Not clean.IsCompleted AndAlso watch.Elapsed.TotalMinutes < 15 : Wait(100) : End While
                Say(clean.IsCompletedSuccessfully AndAlso clean.Result, $"clean vocals from the menu, {watch.Elapsed.TotalSeconds:0} s")
            End If
            Dim karaShots = 0
            f.TestShot = Sub()
                             karaShots += 1
                             Shot(f, tag & "-23-karaoke-" & {"ready", "done", "tuned", "mixer"}(Math.Min(3, karaShots - 1)))
                         End Sub
            Dim kara = f.TestKaraoke(), karaClock = Stopwatch.StartNew()
            While Not kara.IsCompleted AndAlso karaClock.Elapsed.TotalSeconds < 120 : Wait(50) : End While
            Dim karaWrong = If(kara.IsCompletedSuccessfully, kara.Result, If(kara.IsFaulted, kara.Exception.ToString(), "it did not finish"))
            Say(karaWrong Is Nothing, "karaoke: lyrics, recording, delete, undo: " & If(karaWrong, "works, with a score"))
            f.TestScore()
            Shot(f, tag & "-24-score")
            Dim whole = f.Size
            f.Size = f.MinimumSize
            Shot(f, tag & "-24-score-small")
            f.Size = whole
            f.TestSelect(0, 2, 0)
            f.TestShot = Sub() Shot(f, tag & "-14-chords")
            Dim chords = f.TestChords()
            Say(chords Is Nothing, "chords: switch, click, change and undo: " & If(chords, "works"))
            Dim oldSong = f.TestOldSong()
            Dim oldClock = Stopwatch.StartNew()
            While Not oldSong.IsCompleted AndAlso oldClock.Elapsed.TotalSeconds < 60 : Wait(50) : End While
            Dim oldWrong = If(oldSong.IsCompletedSuccessfully, oldSong.Result, If(oldSong.IsFaulted, oldSong.Exception.ToString(), "it did not finish"))
            Say(oldWrong Is Nothing, "a song from an older version gets the new chords: " & If(oldWrong, "works"))
            f.TestShot = Sub()
                             Shot(f, tag & "-22-undo")
                             Dim big = f.Size
                             f.Size = f.MinimumSize
                             Shot(f, tag & "-22-undo-small")
                             f.Size = big
                         End Sub
            Dim undone = f.TestUndoButtons()
            Say(undone Is Nothing, "undo and redo buttons on every tab: " & If(undone, "works"))
            Dim shots = 0
            f.TestShot = Sub()
                             shots += 1
                             Shot(f, tag & "-16-play-" & If(shots = 1, "guitar", "piano"))
                             If shots = 1 Then
                                 Dim big = f.Size
                                 f.Size = f.MinimumSize
                                 Shot(f, tag & "-16-play-small")
                                 f.Size = big
                             End If
                         End Sub
            Say(KeysAreRight(), "piano pictures show the notes of the chord")
            Dim page = f.TestPlayPage()
            Say(page Is Nothing, "play page: parts, loop, rename, instruments: " & If(page, "works"))
            If Asset.Missing({ModelSpec.LeadBacking.AssetId, ModelSpec.DrumPieces.AssetId}).Count = 0 Then
                f.TestShot = Sub()
                                 Shot(f, tag & "-17-split")
                                 Dim big = f.Size
                                 f.Size = f.MinimumSize
                                 Shot(f, tag & "-17-split-small")
                                 f.Size = big
                             End Sub
                Dim splits = f.TestSplits()
                Dim splitClock = Stopwatch.StartNew()
                While Not splits.IsCompleted AndAlso splitClock.Elapsed.TotalMinutes < 12 : Wait(100) : End While
                Dim splitWrong = If(splits.IsCompletedSuccessfully, splits.Result, If(splits.IsFaulted, splits.Exception.ToString(), "it did not finish"))
                Say(splitWrong Is Nothing, $"lead/backing vocals and drum pieces in {splitClock.Elapsed.TotalSeconds:0} s: " & If(splitWrong, "works"))
            End If
            If f.HasOthers() Then
                f.TestShot = Sub()
                                 Shot(f, tag & "-28-others")
                                 Dim big = f.Size
                                 f.Size = f.MinimumSize
                                 Shot(f, tag & "-28-others-small")
                                 f.Size = big
                             End Sub
                Dim others = f.TestOthers(tag = "dark-el"), othersClock = Stopwatch.StartNew()
                While Not others.IsCompleted AndAlso othersClock.Elapsed.TotalMinutes < 25 : Wait(100) : End While
                Dim othersWrong = If(others.IsCompletedSuccessfully, others.Result, If(others.IsFaulted, others.Exception.ToString(), "it did not finish"))
                Say(othersWrong Is Nothing, $"other instruments in the window in {othersClock.Elapsed.TotalSeconds:0} s: " & If(othersWrong, "works"))
            End If
            f.TestSelect(0, 1, 1)
            f.TestShot = Sub() Shot(f, tag & "-13-paste")
            Dim paste = f.TestPaste()
            Dim pasteClock = Stopwatch.StartNew()
            While Not paste.IsCompleted AndAlso pasteClock.Elapsed.TotalSeconds < 120 : Wait(50) : End While
            Dim wrong = If(paste.IsCompletedSuccessfully, paste.Result, If(paste.IsFaulted, paste.Exception.ToString(), "it did not finish"))
            Say(wrong Is Nothing, "copy and paste with mouse and keys: " & If(wrong, "works"))
            Dim edit = f.TestEdit()
            Dim clock = Stopwatch.StartNew()
            While Not edit.IsCompleted AndAlso clock.Elapsed.TotalSeconds < 120 : Wait(50) : End While
            Dim problem = If(edit.IsCompletedSuccessfully, edit.Result, If(edit.IsFaulted, edit.Exception.ToString(), "editing did not finish"))
            Say(problem Is Nothing, "editing: " & If(problem, $"all steps in {clock.Elapsed.TotalSeconds:0.0} s"))
            Wait(1200)
            Shot(f, tag & "-8-edit")
            f.Size = f.MinimumSize
            Shot(f, tag & "-9-edit-small")
            f.TestSelect(0, 9, 0)
            Shot(f, tag & "-3-small")
            ' playing, if there is a sound device
            If NAudio.Wave.WaveInterop.waveOutGetNumDevs() > 0 Then
                f.TestPlay()
                Dim p0 = f.TestPosition
                Wait(3000)
                Dim p1 = f.TestPosition
                Say(p1 - p0 > 2.2 AndAlso p1 - p0 < 3.6, $"played {p1 - p0:0.00} s in 3 s")
                f.TestPlay()
            Else
                Say(True, "no sound device here, playing was not tested")
            End If
            Dim song = songs(0)
            For Each d In {(DirectCast(New SettingsDialog(settings, songs), Form), "4-settings"), (New ExportDialog(song, song.Mix, 0.8, 2, settings), "5-export"),
                           (New LyricsEditor(Lyrics.ToLrc(song.Lyrics, "", "")), "6-edit"), (New RenameDialog(song), "7-rename"), (New ChordDialog("F#m7b5/C", "G", 3), "15-chord"), (New ExportDialog(song, song.Mix, 0.8, 2, settings, 3), "18-video"),
                           (New KeyDialog(song, settings), "19-key"), (f.TestSheet(), "20-sheet"), (f.TuneWindow(), "26-tune"), (New EffectDialog(Effect.ById("tune"), song, New Selection With {.From = 0, .UpTo = 88200, .Tracks = New List(Of Integer) From {6}}, "", True), "27-tuned"), (f.NotesWindow(), "25-notes"), (Pair(songs), "21-mashup"),
                           (New EffectDialog(Effect.ById("eq"), song, New Selection With {.From = 0, .UpTo = 44100, .Tracks = New List(Of Integer) From {0}}), "10-eq"), (New EffectDialog(Effect.ById("noise"), song, New Selection With {.From = 0, .UpTo = 44100, .Tracks = New List(Of Integer) From {0}}), "11-noise")}
                Using d.Item1
                    d.Item1.Show(f)
                    Dim key = TryCast(d.Item1, KeyDialog)
                    If key IsNot Nothing Then
                        Dim measured = key.MeasureSong()
                        While Not measured.IsCompleted : Wait(50) : End While
                        Say(measured.IsCompletedSuccessfully, "range of the voice measured")
                    End If
                    Dim notes = TryCast(d.Item1, NotesDialog)
                    If notes IsNot Nothing Then
                        For Each k In {StemKind.Vocals, StemKind.Drums, StemKind.Piano, StemKind.Bass, StemKind.Guitar}
                            notes.Choose(k)
                            Dim watch_ = Stopwatch.StartNew(), found = notes.FindNotes()
                            While Not found.IsCompleted AndAlso watch_.Elapsed.TotalSeconds < 120 : Wait(50) : End While
                            Say(found.IsCompletedSuccessfully, $"notes of {k}: {notes.PageCount} pages in {watch_.Elapsed.TotalSeconds:0.0} s")
                        Next
                        For Each q In {(1, "notes.pdf"), (2, "notes.mid"), (3, "all.mid"), (4, "notes.musicxml")}
                            Dim target = Path.Combine(_out, tag & "-" & q.Item2), saved = notes.Save(target, q.Item1)
                            While Not saved.IsCompleted : Wait(50) : End While
                            Say(saved.IsCompletedSuccessfully AndAlso New FileInfo(target).Length > 200, "saved " & q.Item2)
                        Next
                    End If
                    Dim sheet = TryCast(d.Item1, SheetDialog)
                    If sheet IsNot Nothing Then
                        sheet.Save(Path.Combine(_out, tag & "-sheet.pdf"))
                        sheet.Save(Path.Combine(_out, tag & "-sheet.txt"))
                    End If
                    Shot(d.Item1, tag & "-" & d.Item2)
                End Using
            Next
        End Using
    End Sub
End Module
