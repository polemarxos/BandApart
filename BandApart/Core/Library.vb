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
    Public Property Added As DateTime
    Public Property Analysis As New SongAnalysis
    Public Property Lyrics As New List(Of LyricLine)
    Public Property Mix As New MixState

    ''' <summary>File name of each track; after an edit it is a new version of the track.</summary>
    Public Property Files As List(Of String) = Stems.Ids.Take(Stems.Count).Select(Function(k) k & ".pcm").ToList()

    <JsonIgnore> Public Property Folder As String
    ''' <summary>Something the user should know after the separation.</summary>
    <JsonIgnore> Public Property Warning As String = ""

    Public Function TrackFile(k As Integer) As String
        Return Path.Combine(Folder, Files(k))
    End Function

    Public Function StemFiles() As String()
        Return Enumerable.Range(0, Files.Count).Select(Function(k) TrackFile(k)).ToArray()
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
                ' songs that were added before Greek titles were repaired
                Dim title = GreekText.Fix(s.Title), artist = GreekText.Fix(s.Artist)
                If title <> s.Title OrElse artist <> s.Artist Then
                    s.Title = title
                    s.Artist = artist
                    s.Save()
                End If
                If s.Files Is Nothing OrElse s.Files.Count < Stems.Count OrElse s.Files.Count > Stems.Tracks OrElse s.Files.Any(Function(x) x <> Path.GetFileName(x)) Then s.Files = New Song().Files
                If s.StemFiles().All(Function(x) File.Exists(x)) Then res.Add(s)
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
    Public Async Function SeparateAsync(file As String, spec As ModelSpec, cleaner As ModelSpec, gpuIndex As Integer, progress As Action(Of JobProgress), ct As CancellationToken) As Task(Of Song)
        Dim report = Sub(stage As String, f As Double, detail As String) progress?.Invoke(New JobProgress With {.Stage = stage, .Fraction = f, .Detail = detail})
        report(Lang.T("Ανάγνωση αρχείου", "Reading the file"), 0, "")
        Dim info = Await Ffmpeg.ProbeAsync(file, ct).ConfigureAwait(False)
        If Not info.HasAudio Then Throw New InvalidDataException(Lang.T("Το αρχείο δεν περιέχει ήχο ή δεν υποστηρίζεται.", "The file has no audio or is not supported."))
        Dim song As New Song With {
            .Title = If(info.Title <> "", info.Title, Path.GetFileNameWithoutExtension(file)), .Artist = info.Artist,
            .Source = file, .ModelName = spec.Name, .Added = DateTime.Now}
        Dim final = SongLibrary.NewFolder(song.Title)
        song.Folder = final & ".new"
        CheckSpace(info.Seconds)
        Directory.CreateDirectory(song.Folder)
        Dim raw = Path.Combine(song.Folder, "input.f32")
        Dim ok = False
        Try
            Await Ffmpeg.DecodeAsync(file, raw, ct).ConfigureAwait(False)
            song.Seconds = New FileInfo(raw).Length / 8.0 / Pcm.Rate
            Await Task.Run(Sub() Split(song, raw, spec, cleaner, gpuIndex, report, ct), ct).ConfigureAwait(False)
            report(Lang.T("Ρυθμός και συγχορδίες", "Tempo and chords"), 0.93, "")
            Try
                song.Analysis = Await Task.Run(Function() Analyzer.Analyze(song.StemFiles(), ct), ct).ConfigureAwait(False)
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
        Dim files = song.StemFiles()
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
            VocalCleaner.Join(song.StemFiles().Take(Stems.Count).ToArray(), raw, ct)
            RunOne(cleaner, raw, {second}, gpuIndex, CheckName(gpuIndex), 0.02, 0.97, report, ct)
            ok = True
            Return second
        Finally
            If File.Exists(raw) Then File.Delete(raw)
            If Not ok AndAlso File.Exists(second) Then File.Delete(second)
        End Try
    End Function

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

    Private Sub CheckSpace(seconds As Double)
        ' the stems, a second copy while cleaning, and the decoded song
        Dim need = CLng(seconds * Pcm.Rate * (13 * 4 + 8)) + (50L << 20)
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
