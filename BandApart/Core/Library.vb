Imports System.IO
Imports System.Text.Json
Imports System.Text.Json.Serialization
Imports System.Threading
Imports System.Threading.Tasks

''' <summary>A separated song in the library folder.</summary>
Public Class Song
    Public Property Title As String = ""
    Public Property Artist As String = ""
    Public Property Source As String = ""
    Public Property Seconds As Double
    Public Property ModelName As String = ""
    ''' <summary>0 = split by a version before 1.2.1, which calculated wrongly on graphics cards.</summary>
    Public Property Splitter As Integer
    Public Property Added As DateTime
    Public Property Analysis As New SongAnalysis
    Public Property Lyrics As New List(Of LyricLine)
    Public Property Mix As New MixState

    ''' <summary>File name of each track; after an edit it is a new version of the track.</summary>
    Public Property Files As List(Of String) = Originals()

    ''' <summary>The files that the separation makes, and no other tracks.</summary>
    Public Shared Function Originals() As List(Of String)
        Return Enumerable.Range(0, Stems.Tracks).Select(Function(k) If(k < Stems.Count, Stems.Ids(k) & ".pcm", "")).ToList()
    End Function

    Public Function Has(k As Integer) As Boolean
        Return k >= 0 AndAlso k < Files.Count AndAlso Files(k) <> ""
    End Function

    ''' <summary>The tracks of this song from top to bottom.</summary>
    Public Function Rows() As List(Of Integer)
        Return Stems.Order.Where(Function(k) Has(k)).ToList()
    End Function

    ''' <summary>After a split the first track keeps only the main part, so it gets another name.</summary>
    Public Function TrackName(k As Integer) As String
        If k = StemKind.Vocals AndAlso Has(Stems.Backing) Then Return Lang.T("Κύρια φωνή", "Lead vocals")
        If k = StemKind.Drums AndAlso Has(Stems.Snare) Then Return Lang.T("Μπότα", "Kick")
        If k >= Stems.Extra Then Return If(Instrument.ById(ExtraIds(k - Stems.Extra))?.Name(), Stems.Name(k))
        Return Stems.Name(k)
    End Function

    ''' <summary>What the instruments that were found in "Other" are.</summary>
    Public Property ExtraIds As String() = {"", "", "", ""}

    Public Function TrackIcon(k As Integer) As String
        If k >= Stems.Extra Then Return If(Instrument.ById(ExtraIds(k - Stems.Extra))?.Icon, "other")
        Return Stems.Ids(k)
    End Function

    Public Function HasExtras() As Boolean
        Return Enumerable.Range(Stems.Extra, Stems.Extras).Any(Function(k) Has(k))
    End Function

    ''' <summary>
    ''' The files of the six stems as the separation made them, for listening to the song. Where a stem was split
    ''' further, all its pieces, with | between them (PcmReader adds them up).
    ''' </summary>
    Public Function WholeStems() As String()
        Dim more = Function(first As Integer, others As IEnumerable(Of Integer)) String.Join("|", {first}.Concat(others.Where(Function(k) Has(k))).Select(Function(k) TrackFile(k)))
        Dim res = StemFiles().Take(Stems.Count).ToArray()
        res(StemKind.Vocals) = more(StemKind.Vocals, {Stems.Backing})
        res(StemKind.Drums) = more(StemKind.Drums, {Stems.Snare, Stems.Toms, Stems.Cymbals})
        res(StemKind.Other) = more(StemKind.Other, Enumerable.Range(Stems.Extra, Stems.Extras))
        Return res
    End Function

    ''' <summary>Gives the found instruments their tracks; "Other" becomes what is left.</summary>
    Public Sub TakeIn(found As FoundInstruments)
        Dim put = Sub(k As Integer, file As String)
                      Dim name = Stems.Ids(k) & "." & Guid.NewGuid().ToString("N").Substring(0, 10) & ".pcm"
                      IO.File.Move(file, Path.Combine(Folder, name))
                      Files(k) = name
                  End Sub
        Dim ids = {"", "", "", ""}
        For i = 0 To found.Ids.Count - 1
            Dim k = Stems.Extra + i
            ids(i) = found.Ids(i)
            put(k, found.Files(i))
            ' the new tracks sound like the whole did in the mixer
            Mix.Volume(k) = Mix.Volume(StemKind.Other)
            Mix.Pan(k) = Mix.Pan(StemKind.Other)
            Mix.Mute(k) = Mix.Mute(StemKind.Other)
            Mix.Solo(k) = Mix.Solo(StemKind.Other)
        Next
        ExtraIds = ids
        put(StemKind.Other, found.Rest)
    End Sub

    ''' <summary>The recording as it was sung, and the version with auto-tune that was made from it.</summary>
    Public Property RawTake As String = ""
    Public Property TunedTake As String = ""

    ''' <summary>True while the recording is the version with auto-tune. Any other change of it ends that.</summary>
    Public Function IsTuned() As Boolean
        Return Has(Stems.Recording) AndAlso RawTake <> "" AndAlso Files(Stems.Recording) = TunedTake AndAlso RawTake = Path.GetFileName(RawTake) AndAlso File.Exists(Path.Combine(Folder, RawTake))
    End Function

    ''' <summary>The recording as it was really sung.</summary>
    Public Function TakeFile() As String
        Return If(IsTuned(), Path.Combine(Folder, RawTake), TrackFile(Stems.Recording))
    End Function

    <JsonIgnore> Public Property Folder As String
    ''' <summary>Something the user should know after the separation.</summary>
    <JsonIgnore> Public Property Warning As String = ""

    Public Function TrackFile(k As Integer) As String
        Return If(Has(k), Path.Combine(Folder, Files(k)), "")
    End Function

    ''' <summary>One for each kind of track; empty where the song has none.</summary>
    Public Function StemFiles() As String()
        Return Enumerable.Range(0, Files.Count).Select(Function(k) TrackFile(k)).ToArray()
    End Function

    Public Function IsComplete() As Boolean
        Return StemFiles().All(Function(f) f = "" OrElse File.Exists(f))
    End Function

    Public Sub Save()
        JsonFile.Save(Path.Combine(Folder, "song.json"), Me)
    End Sub

    Public Function Display() As String
        Return If(Artist <> "", Artist & " – " & Title, Title)
    End Function
End Class

Public Module SongLibrary
    Public Function LoadAll() As List(Of Song)
        Dim res As New List(Of Song)
        For Each d In Directory.GetDirectories(Paths.Library)
            Dim name = Path.GetFileName(d)
            Try
                If name.EndsWith(".new") Then
                    ' left behind when the program was closed in the middle of a separation
                    Directory.Delete(d, True)
                    Continue For
                End If
                If name.StartsWith(".") Then Continue For
                Dim f = Path.Combine(d, "song.json")
                If Not File.Exists(f) Then Continue For
                Dim s = JsonSerializer.Deserialize(Of Song)(File.ReadAllText(f))
                If s Is Nothing Then Continue For
                s.Folder = d
                If s.Mix Is Nothing Then s.Mix = New MixState
                If s.Analysis Is Nothing Then s.Analysis = New SongAnalysis
                If s.Lyrics Is Nothing Then s.Lyrics = New List(Of LyricLine)
                s.Mix.Fix()
                If s.ExtraIds Is Nothing OrElse s.ExtraIds.Length <> Stems.Extras OrElse s.ExtraIds.Contains(Nothing) Then s.ExtraIds = {"", "", "", ""}
                ' songs that were added before Greek titles were repaired
                Dim title = GreekText.Fix(s.Title), artist = GreekText.Fix(s.Artist)
                If title <> s.Title OrElse artist <> s.Artist Then
                    s.Title = title
                    s.Artist = artist
                    s.Save()
                End If
                If s.Files Is Nothing OrElse s.Files.Count < Stems.Count OrElse s.Files.Count > Stems.Tracks OrElse s.Files.Any(Function(x) x Is Nothing OrElse x <> Path.GetFileName(x)) OrElse s.Files.Take(Stems.Count).Contains("") Then s.Files = Song.Originals()
                While s.Files.Count < Stems.Tracks : s.Files.Add("") : End While
                If s.IsComplete() Then res.Add(s)
            Catch ex As Exception
                Log.Write("Could not read " & d, ex)
            End Try
        Next
        Return res.OrderByDescending(Function(s) s.Added).ToList()
    End Function

    Public Function NewFolder(title As String) As String
        Dim base = Path.Combine(Paths.Library, DateTime.Now.ToString("yyyyMMdd-HHmmss") & " " & Fmt.SafeName(If(title.Length > 40, title.Substring(0, 40), title)))
        Dim r = base
        Dim i = 2
        While Directory.Exists(r) OrElse Directory.Exists(r & ".new")
            r = base & " " & i
            i += 1
        End While
        Return r
    End Function

    Public Function SizeOnDisk(s As Song) As Long
        Try
            Return Directory.GetFiles(s.Folder).Sum(Function(f) New FileInfo(f).Length)
        Catch
            Return 0
        End Try
    End Function
End Module

Public Class JobProgress
    Public Property Stage As String
    Public Property Fraction As Double
    Public Property Detail As String = ""
End Class

''' <summary>The whole way from a file to a song in the library.</summary>
Public Module Job
    Public Async Function SeparateAsync(file As String, spec As ModelSpec, cleaner As ModelSpec, gpuIndex As Integer, progress As Action(Of JobProgress), ct As CancellationToken, Optional instruments As Boolean = False) As Task(Of Song)
        Dim report = Sub(stage As String, f As Double, detail As String) progress?.Invoke(New JobProgress With {.Stage = stage, .Fraction = f, .Detail = detail})
        report(Lang.T("Ανάγνωση αρχείου", "Reading the file"), 0, "")
        Dim info = Await Ffmpeg.ProbeAsync(file, ct).ConfigureAwait(False)
        If Not info.HasAudio Then Throw New InvalidDataException(Lang.T("Το αρχείο δεν περιέχει ήχο ή δεν υποστηρίζεται.", "The file has no audio or is not supported."))
        Dim song As New Song With {
            .Title = If(info.Title <> "", info.Title, Path.GetFileNameWithoutExtension(file)), .Artist = info.Artist,
            .Source = file, .ModelName = spec.Name, .Splitter = 1, .Added = DateTime.Now}
        Dim final = SongLibrary.NewFolder(song.Title)
        song.Folder = final & ".new"
        CheckSpace(info.Seconds)
        Directory.CreateDirectory(song.Folder)
        Dim raw = Path.Combine(song.Folder, "input.f32")
        Dim ok = False
        Try
            Await Ffmpeg.DecodeAsync(file, raw, ct).ConfigureAwait(False)
            song.Seconds = New FileInfo(raw).Length / 8.0 / Pcm.Rate
            Dim share = If(instruments, 0.55, 1.0), first = Sub(stage As String, f As Double, detail As String) report(stage, f * share, detail)
            Await Task.Run(Sub() Split(song, raw, spec, cleaner, gpuIndex, first, ct), ct).ConfigureAwait(False)
            If instruments Then
                Try
                    Dim found = Await Task.Run(Function() InstrumentFinder.Find(song, gpuIndex, Sub(stage, f, detail) report(stage, 0.52 + f * 0.4, detail), ct), ct).ConfigureAwait(False)
                    If found.Ids.Count > 0 Then song.TakeIn(found)
                Catch ex As Exception When TypeOf ex IsNot OperationCanceledException
                    ' the song itself is already split
                    Log.Write("The other instruments were not split", ex)
                    song.Warning = (song.Warning & " " & If(TypeOf ex Is GpuFailedException, Lang.T("Τα άλλα όργανα έμειναν μαζί: δεν έφτασε η κάρτα γραφικών.", "The other instruments stayed together: the graphics card could not do it."),
                                                            Lang.T("Τα άλλα όργανα έμειναν μαζί: ", "The other instruments stayed together: ") & ex.Message)).Trim()
                End Try
            End If
            report(Lang.T("Ρυθμός και συγχορδίες", "Tempo and chords"), 0.93, "")
            Try
                song.Analysis = Await Task.Run(Function() Analyzer.Analyze(song.WholeStems(), ct), ct).ConfigureAwait(False)
            Catch ex As Exception When TypeOf ex IsNot OperationCanceledException
                Log.Write("The analysis failed", ex)     ' the stems are still useful without it
            End Try
            ct.ThrowIfCancellationRequested()
            IO.File.Delete(raw)
            song.Save()
            Directory.Move(song.Folder, final)
            song.Folder = final
            ok = True
            Return song
        Finally
            If Not ok Then
                Try
                    Directory.Delete(song.Folder, True)
                Catch ex As Exception
                    Log.Write("Could not remove " & song.Folder, ex)
                End Try
            End If
        End Try
    End Function

    Private Sub Split(song As Song, raw As String, spec As ModelSpec, cleaner As ModelSpec, gpuIndex As Integer, report As Action(Of String, Double, String), ct As CancellationToken)
        Engines.UseOnnx()
        Dim files = song.StemFiles().Take(Stems.Count).ToArray()
        RunOne(spec, raw, files, gpuIndex, Lang.T("Διαχωρισμός", "Separating"), 0.02, If(cleaner IsNot Nothing, 0.48, 0.92), report, ct)
        If cleaner Is Nothing Then Return
        Dim second = Path.Combine(song.Folder, "second.tmp")
        Try
            RunOne(cleaner, raw, {second}, gpuIndex, CheckName(gpuIndex), 0.48, 0.88, report, ct)
            report(Lang.T("Καθαρισμός φωνής", "Cleaning the vocals"), 0.89, "")
            VocalCleaner.Clean(files, second, files, ct)
            song.ModelName = spec.Name & Lang.T(" + καθαρή φωνή", " + clean vocals")
        Catch ex As GpuFailedException
            ' the song itself is already split
            Log.Write("The vocals model did not run", ex)
            song.Warning = Lang.T("Χωρίστηκε, αλλά χωρίς τον καθαρισμό της φωνής: δεν έφτασε η κάρτα γραφικών.", "It was split, but without cleaning the vocals: the graphics card could not do it.")
        End Try
        If File.Exists(second) Then File.Delete(second)
    End Sub

    ''' <summary>The second opinion on the vocals of a song that is already in the library. Returns a file for SongEditor.CleanVocals.</summary>
    Public Function SecondVocals(song As Song, cleaner As ModelSpec, gpuIndex As Integer, progress As Action(Of JobProgress), ct As CancellationToken) As String
        Dim report = Sub(stage As String, f As Double, detail As String) progress?.Invoke(New JobProgress With {.Stage = stage, .Fraction = f, .Detail = detail})
        CheckSpace(song.Seconds)
        Engines.UseOnnx()
        Dim raw = Path.Combine(song.Folder, "joined.tmp"), second = Path.Combine(song.Folder, "second.tmp")
        Dim ok = False
        Try
            VocalCleaner.Join(song.Rows().Where(Function(k) k <> Stems.Recording).Select(Function(k) song.TrackFile(k)).ToArray(), raw, ct)
            RunOne(cleaner, raw, {second}, gpuIndex, CheckName(gpuIndex), 0.02, 0.97, report, ct)
            ok = True
            Return second
        Finally
            If File.Exists(raw) Then File.Delete(raw)
            If Not ok AndAlso File.Exists(second) Then File.Delete(second)
        End Try
    End Function

    ''' <summary>What a track is split into; the first one takes the place of the whole.</summary>
    Public Function SplitKinds(track As Integer) As Integer()
        Return If(track = StemKind.Vocals, {CInt(StemKind.Vocals), Stems.Backing}, {CInt(StemKind.Drums), Stems.Snare, Stems.Toms, Stems.Cymbals})
    End Function

    ''' <summary>Lead and backing vocals, or the pieces of the drums. Together the new tracks are exactly the old one. For SongEditor.ApplySplit.</summary>
    Public Function SplitTrack(song As Song, track As Integer, gpuIndex As Integer, progress As Action(Of JobProgress), ct As CancellationToken) As String()
        Dim report = Sub(stage As String, f As Double, detail As String) progress?.Invoke(New JobProgress With {.Stage = stage, .Fraction = f, .Detail = detail})
        CheckSpace(song.Seconds)
        Engines.UseOnnx()
        Dim spec = If(track = StemKind.Vocals, ModelSpec.LeadBacking, ModelSpec.DrumPieces)
        Dim source = song.TrackFile(track), raw = Path.Combine(song.Folder, "joined.tmp")
        Dim made = spec.Order.Select(Function(o, i) Path.Combine(song.Folder, $"made{i}.tmp")).ToArray()
        Dim res = SplitKinds(track).Select(Function(k) Path.Combine(song.Folder, $"split{k}.tmp")).ToArray()
        Dim ok = False
        Try
            Dim gain = WriteLevelled(source, raw, ct)
            If gain = 0 Then Throw New InvalidDataException(Lang.T("Το κανάλι δεν έχει ήχο.", "The track has no sound."))
            Dim stage = If(track = StemKind.Vocals, Lang.T("Κύρια και δεύτερες φωνές", "Lead and backing vocals"), Lang.T("Κομμάτια των ντραμς", "Pieces of the drums"))
            RunOne(spec, raw, made, gpuIndex, stage, 0.02, 0.95, report, ct)
            ' the network gives the backing vocals / kick, snare and toms; the remaining track is what is left
            If track = StemKind.Vocals Then TakeOut(source, made, gain, {res(1)}, res(0), ct) Else TakeOut(source, made.Take(3).ToArray(), gain, res.Take(3).ToArray(), res(3), ct)
            ok = True
            Return res
        Finally
            For Each f In made.Append(raw).Concat(If(ok, Array.Empty(Of String)(), res))
                If File.Exists(f) Then File.Delete(f)
            Next
        End Try
    End Function

    ''' <summary>The track as floats with its highest point at 1. Returns the gain, 0 for silence.</summary>
    Friend Function WriteLevelled(source As String, target As String, ct As CancellationToken) As Single
        Const block As Integer = 65536
        Dim buf(block * 2 - 1) As Short, x(block * 2 - 1) As Single, bytes(block * 8 - 1) As Byte
        Using src As New PcmReader(source)
            Dim top = 0
            For p = 0L To src.Frames - 1 Step block
                src.Read(p, buf, block)
                For Each v In buf : top = Math.Max(top, Math.Abs(CInt(v))) : Next
            Next
            If top < 30 Then Return 0
            Dim g = 1.0F / top
            Using dst As New FileStream(target, FileMode.Create)
                For p = 0L To src.Frames - 1 Step block
                    ct.ThrowIfCancellationRequested()
                    Dim n = CInt(Math.Min(block, src.Frames - p))
                    src.Read(p, buf, n)
                    For i = 0 To n * 2 - 1 : x(i) = buf(i) * g : Next
                    Buffer.BlockCopy(x, 0, bytes, 0, n * 8)
                    dst.Write(bytes, 0, n * 8)
                Next
            End Using
            Return 32767.0F / (top * Pcm.Headroom)
        End Using
    End Function

    ''' <summary>Writes the parts at their real level, and what the source has besides them.</summary>
    Friend Sub TakeOut(source As String, parts As String(), gain As Single, targets As String(), rest As String, ct As CancellationToken)
        Const block As Integer = 65536
        Const unit As Single = Pcm.Headroom / 32767.0F
        ' the file "parts" holds levelled sound: 1 in it was 1/gain in the song
        Dim readers = parts.Select(Function(f) New PcmReader(f)).ToArray()
        Dim writers = targets.Append(rest).Select(Function(f) New PcmWriter(f)).ToArray()
        Try
            Using src As New PcmReader(source)
                Dim buf(block * 2 - 1) As Short
                For p = 0L To src.Frames - 1 Step block
                    ct.ThrowIfCancellationRequested()
                    Dim n = CInt(Math.Min(block, src.Frames - p))
                    Dim l(n - 1) As Single, r(n - 1) As Single
                    src.Read(p, buf, n)
                    For i = 0 To n - 1 : l(i) = buf(i * 2) * unit : r(i) = buf(i * 2 + 1) * unit : Next
                    For k = 0 To readers.Length - 1
                        Dim a(n - 1) As Single, b(n - 1) As Single
                        readers(k).Read(p, buf, n)
                        For i = 0 To n - 1
                            a(i) = buf(i * 2) * unit / gain : b(i) = buf(i * 2 + 1) * unit / gain
                            l(i) -= a(i) : r(i) -= b(i)
                        Next
                        writers(k).Write(a, b, 0, n)
                    Next
                    writers(readers.Length).Write(l, r, 0, n)
                Next
            End Using
        Finally
            For Each x In readers : x.Dispose() : Next
            For Each x In writers : x.Dispose() : Next
        End Try
    End Sub

    Private Function CheckName(gpuIndex As Integer) As String
        Return Lang.T("Έλεγχος φωνής", "Checking the vocals") & If(gpuIndex >= 0, Lang.T(" στην κάρτα γραφικών", " on the graphics card"), "")
    End Function

    Private Sub RunOne(spec As ModelSpec, input As String, files As String(), gpuIndex As Integer, stage As String, from As Double, upTo As Double, report As Action(Of String, Double, String), ct As CancellationToken)
        report(Lang.T("Φόρτωση μοντέλου", "Loading the model"), from, spec.Name)
        Using sep As New Separator(spec, Asset.ById(spec.AssetId).Target(), gpuIndex)
            Dim clock = Stopwatch.StartNew()
            Dim firstDone = TimeSpan.Zero
            sep.Run(input, files,
                Sub(done, total)
                    Dim left = ""
                    If done = 1 Then firstDone = clock.Elapsed
                    If done >= 1 AndAlso done < total Then
                        ' the first piece also prepares the graphics card, so it does not count once there are more
                        Dim per = If(done > 1, (clock.Elapsed - firstDone).TotalSeconds / (done - 1), firstDone.TotalSeconds)
                        left = Lang.T("απομένουν ", "") & Fmt.Time(per * (total - done)) & Lang.T("", " left")
                    End If
                    report(stage, from + 0.01 + (upTo - from - 0.01) * done / total, left)
                End Sub, ct)
        End Using
    End Sub

    Friend Sub CheckSpace(seconds As Double)
        ' the stems, a second copy while cleaning, and the decoded song
        Dim need = CLng(seconds * Pcm.Rate * (18 * 4 + 16)) + (50L << 20)
        Dim free As Long
        Try
            free = New DriveInfo(Path.GetPathRoot(Path.GetFullPath(Paths.Library))).AvailableFreeSpace
        Catch
            Return
        End Try
        If free < need Then Throw New IOException(Lang.T($"Δεν υπάρχει αρκετός χώρος στον δίσκο: χρειάζονται {Fmt.Bytes(need)} και υπάρχουν {Fmt.Bytes(free)}.", $"Not enough disk space: {Fmt.Bytes(need)} needed, {Fmt.Bytes(free)} free."))
    End Sub
End Module

Public Module Exporter
    ''' <summary>Writes one file with the given mix, speed and pitch.</summary>
    Public Async Function WriteAsync(song As Song, mix As MixState, speed As Double, semitones As Double, format As String, target As String, title As String,
                                     progress As Action(Of Double), ct As CancellationToken) As Task
        Dim tmp = target & ".part"
        Dim args As New List(Of String) From {"-y", "-v", "error", "-f", "f32le", "-ar", "44100", "-ac", "2", "-i", "pipe:0",
            "-af", "alimiter=level=false:limit=0.98:attack=3:release=60", "-ar", "44100"}
        args.AddRange(Ffmpeg.CodecArgs(format))
        args.AddRange({"-metadata", "title=" & title})
        If song.Artist <> "" Then args.AddRange({"-metadata", "artist=" & song.Artist})
        args.AddRange({"-f", format, tmp})
        Dim ok = False
        Try
            Using engine As New MixEngine(song.StemFiles()) With {.State = mix.Copy()}, p = Ffmpeg.Start(args, True)
                engine.Speed = speed
                engine.Semitones = semitones
                Dim errors = p.StandardError.ReadToEndAsync()
                Try
                    Await Task.Run(
                        Sub()
                            Dim buf(16383) As Single, bytes(65535) As Byte
                            Dim expected = engine.Frames / engine.Speed, written = 0.0
                            Using dst = p.StandardInput.BaseStream
                                Do
                                    ct.ThrowIfCancellationRequested()
                                    Dim n = engine.Read(buf, 8192)
                                    If n > 0 Then Buffer.BlockCopy(buf, 0, bytes, 0, n * 8) : dst.Write(bytes, 0, n * 8)
                                    written += n
                                    progress?.Invoke(Math.Min(1, written / expected))
                                    If n < 8192 Then Exit Do
                                Loop
                            End Using
                        End Sub, ct).ConfigureAwait(False)
                    Await p.WaitForExitAsync(ct).ConfigureAwait(False)
                Catch ex As IOException
                    ' ffmpeg stopped reading: its own message says why
                    Ffmpeg.Kill(p)
                    Throw New IOException(Ffmpeg.LastLine(errors.Result & vbLf & ex.Message), ex)
                Catch
                    Ffmpeg.Kill(p)
                    Throw
                End Try
                Dim text = Await errors.ConfigureAwait(False)
                If p.ExitCode <> 0 Then
                    Log.Write("Export failed: " & text)
                    Throw New IOException(Ffmpeg.LastLine(text))
                End If
            End Using
            File.Move(tmp, target, True)
            ok = True
        Finally
            If Not ok Then
                Try
                    If File.Exists(tmp) Then File.Delete(tmp)
                Catch
                End Try
            End If
        End Try
    End Function

    Public Function OnlyStem(k As Integer) As MixState
        Dim m As New MixState
        For i = 0 To Stems.Tracks - 1 : m.Mute(i) = (i <> k) : Next
        Return m
    End Function
End Module
