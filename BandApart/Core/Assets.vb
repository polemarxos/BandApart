Imports System.IO
Imports System.IO.Compression
Imports System.Net
Imports System.Net.Http
Imports System.Net.Http.Headers
Imports System.Security.Cryptography
Imports System.Threading
Imports System.Threading.Tasks

''' <summary>A file the app needs, with its exact version and checksum.</summary>
Public Class Asset
    Public Property Id As String
    Public Property Title As String
    Public Property Url As String
    Public Property Sha256 As String
    Public Property Size As Long
    ''' <summary>Folder inside "tools".</summary>
    Public Property Folder As String
    ''' <summary>For archives: path inside the archive -> file name. Empty: the download itself is the file.</summary>
    Public Property Extract As Dictionary(Of String, String)
    Public Property FileName As String

    Public Function Target() As String
        Return Path.Combine(Paths.Tools, Folder, If(FileName, Extract.Values.First()))
    End Function

    Public Function IsInstalled() As Boolean
        Dim dir = Path.Combine(Paths.Tools, Folder)
        If Extract Is Nothing Then
            Dim f As New FileInfo(Path.Combine(dir, FileName))
            Return f.Exists AndAlso f.Length = Size
        End If
        Dim marker = Path.Combine(dir, Id & ".ok")
        Return Extract.Values.All(Function(v) File.Exists(Path.Combine(dir, v))) AndAlso File.Exists(marker) AndAlso File.ReadAllText(marker).Trim() = Sha256
    End Function

    Private Const Hf As String = "https://huggingface.co/"
    Private Const Nuget As String = "https://api.nuget.org/v3-flatcontainer/"

    Private Shared Function WhisperFiles(vulkan As Boolean) As Dictionary(Of String, String)
        Dim d As New Dictionary(Of String, String)
        Dim names As New List(Of String) From {"whisper.dll", "ggml-whisper.dll", "ggml-base-whisper.dll", "ggml-cpu-whisper.dll"}
        If vulkan Then names.Add("ggml-vulkan-whisper.dll")
        For Each n In names
            d("build/win-x64/" & n) = "runtimes/" & If(vulkan, "vulkan/", "") & "win-x64/" & n
        Next
        Return d
    End Function

    ''' <summary>The published models for one instrument each, at one exact version.</summary>
    Private Const Mega As String = "noblebarkrr/BS-Roformer-MVSep-Mega-53-stems/resolve/0677941f9cdfd891a6bc3336229244e197035327/v1/bs_mega_53stem_"

    Public Shared ReadOnly All As Asset() = {
        New Asset With {.Id = "inst-strings", .Title = Instrument.ById("strings").English, .Folder = "models", .FileName = "instrument-strings.ckpt", .Size = 77618398,
            .Url = Hf & Mega & "strings_mvsep.ckpt",
            .Sha256 = "2e8b76ff287f6127e1f3dd927b56946784d368d5a40e7f4f74b1373a647675c5"},
        New Asset With {.Id = "inst-saxophone", .Title = Instrument.ById("saxophone").English, .Folder = "models", .FileName = "instrument-saxophone.ckpt", .Size = 77619808,
            .Url = Hf & Mega & "saxophone_mvsep.ckpt",
            .Sha256 = "7027da3852828194f224f5f822582a38015b0afc452fe3e407229084c10de6a9"},
        New Asset With {.Id = "inst-brass", .Title = Instrument.ById("brass").English, .Folder = "models", .FileName = "instrument-brass.ckpt", .Size = 77616988,
            .Url = Hf & Mega & "brass_mvsep.ckpt",
            .Sha256 = "e7d7bf86a031f3253019ff9dc424485d8085946fc428ab66522c568ee17b8027"},
        New Asset With {.Id = "inst-flute", .Title = Instrument.ById("flute").English, .Folder = "models", .FileName = "instrument-flute.ckpt", .Size = 77616988,
            .Url = Hf & Mega & "flute_mvsep.ckpt",
            .Sha256 = "65dfa1e2c093165812cbdf8945715e7f71566bc3a8196ecad3edce1d29bb2e45"},
        New Asset With {.Id = "inst-clarinet", .Title = Instrument.ById("clarinet").English, .Folder = "models", .FileName = "instrument-clarinet.ckpt", .Size = 77619103,
            .Url = Hf & Mega & "clarinet_mvsep.ckpt",
            .Sha256 = "3c4ac033c03727943a491e05dc9c9aebbd92afc3d8e83b3484881e9ed3f3dde7"},
        New Asset With {.Id = "inst-accordion", .Title = Instrument.ById("accordion").English, .Folder = "models", .FileName = "instrument-accordion.ckpt", .Size = 77619808,
            .Url = Hf & Mega & "accordion_mvsep.ckpt",
            .Sha256 = "aafcbe186aaec0489d28e388d9d1d3c12660c5640a8494bdaf3cbfee60c08c78"},
        New Asset With {.Id = "inst-harmonica", .Title = Instrument.ById("harmonica").English, .Folder = "models", .FileName = "instrument-harmonica.ckpt", .Size = 77619808,
            .Url = Hf & Mega & "harmonica_mvsep.ckpt",
            .Sha256 = "90f9e794573c6492695efb18c5bd8967f28f7a1832aa9d237a2ebe53ffd7347c"},
        New Asset With {.Id = "inst-trumpet", .Title = Instrument.ById("trumpet").English, .Folder = "models", .FileName = "instrument-trumpet.ckpt", .Size = 77618398,
            .Url = Hf & Mega & "trumpet_mvsep.ckpt",
            .Sha256 = "47530e8c6ee14eb3f4469efc629b0a3942cfff062f3a7eb788cb15355fd7b724"},
        New Asset With {.Id = "inst-banjo", .Title = Instrument.ById("banjo").English, .Folder = "models", .FileName = "instrument-banjo.ckpt", .Size = 77616988,
            .Url = Hf & Mega & "banjo_mvsep.ckpt",
            .Sha256 = "7f9d0ad56db9289c767d41104156c2dce5b88631e05958bc78479b77e62e4f0d"},
        New Asset With {.Id = "inst-harp", .Title = Instrument.ById("harp").English, .Folder = "models", .FileName = "instrument-harp.ckpt", .Size = 77616219,
            .Url = Hf & Mega & "harp_mvsep.ckpt",
            .Sha256 = "5fde42f720b062391e5a62df3b0ab86244bb0a6471b4896db3677e88cbf90ef6"},
        New Asset With {.Id = "inst-synth", .Title = Instrument.ById("synth").English, .Folder = "models", .FileName = "instrument-synth.ckpt", .Size = 77616988,
            .Url = Hf & Mega & "synth_mvsep.ckpt",
            .Sha256 = "04749df7e2fab770a0d26bf9aa4850c1a6cd89547fc8bfe9c9d223602c0afb82"},
        New Asset With {.Id = "ffmpeg", .Title = "FFmpeg", .Folder = "ffmpeg", .Size = 38893844,
            .Url = "https://files.pythonhosted.org/packages/d9/07/73b19acba7237928a8199c5526d9370b842bf51db457c4cbe835d7d2b9cd/imageio_ffmpeg-0.8.2-py3-none-win_amd64.whl",
            .Sha256 = "c5d528e1daa9c17c71d7a600c31e1a0983ca739a20dd014159b2b7431b0b1ea7",
            .Extract = New Dictionary(Of String, String) From {{"imageio_ffmpeg/binaries/ffmpeg-win-x86_64-*.exe", "ffmpeg.exe"}}},
        New Asset With {.Id = "onnxruntime", .Title = "ONNX Runtime", .Folder = "onnxruntime", .Size = 0,
            .Url = Nuget & "microsoft.ml.onnxruntime.directml/1.24.4/microsoft.ml.onnxruntime.directml.1.24.4.nupkg",
            .Sha256 = "57e9f11b73437bef7a309496135d4c1f96b1a8e9ddba60013fa27bfc1d788681",
            .Extract = New Dictionary(Of String, String) From {{"runtimes/win-x64/native/onnxruntime.dll", "onnxruntime.dll"}, {"runtimes/win-x64/native/onnxruntime_providers_shared.dll", "onnxruntime_providers_shared.dll"}}},
        New Asset With {.Id = "directml", .Title = "DirectML", .Folder = "onnxruntime", .Size = 0,
            .Url = Nuget & "microsoft.ai.directml/1.15.4/microsoft.ai.directml.1.15.4.nupkg",
            .Sha256 = "4e7cb7ddce8cf837a7a75dc029209b520ca0101470fcdf275c1f49736a3615b9",
            .Extract = New Dictionary(Of String, String) From {{"bin/x64-win/DirectML.dll", "DirectML.dll"}}},
        New Asset With {.Id = "model-sw13", .Title = "BS-RoFormer SW", .Folder = "models", .FileName = "bs_roformer_sw.onnx", .Size = 709285114,
            .Url = Hf & "koidn/bs-roformer-sw-onnx/resolve/592bdba62edafd83e4c5e85d9f9b51d69c47653d/bs_roformer_sw6.onnx",
            .Sha256 = "f8b5d6cf72a4ee6e16e007dca423e9fcab0f64bcafd0b77f55cbb2b34cd72169"},
        New Asset With {.Id = "model-sw4", .Title = "BS-RoFormer SW Lite", .Folder = "models", .FileName = "bs_roformer_sw_lite.onnx", .Size = 352778874,
            .Url = Hf & "elicwhite/bs-roformer-sw-6stem-onnx/resolve/a744f80957374e1735ad70fa122670b7961da8cc/bs_roformer_sw_6stem_fp16.onnx",
            .Sha256 = "d3d2bac77a7023282cb5f35a5807179e34076b60589867b572275f1a8ec36444"},
        New Asset With {.Id = "model-demucs", .Title = "Demucs 6s", .Folder = "models", .FileName = "htdemucs_6s.onnx", .Size = 284797240,
            .Url = Hf & "kramp/htdemucs-6s-webgpu-onnx/resolve/0c850a01007f48d94900b21b49a0d0ae1a17239f/htdemucs_6s.onnx",
            .Sha256 = "a3f5050696cda4b2344d465123acb21ee699dad7d0634dba1d282497a04ac86a"},
        New Asset With {.Id = "model-vocals", .Title = "Kim Vocal 2", .Folder = "models", .FileName = "kim_vocal_2.onnx", .Size = 66759214,
            .Url = Hf & "seanghay/uvr_models/resolve/6f4fc0cfb0717c9033ffed12471a53008f145b20/Kim_Vocal_2.onnx",
            .Sha256 = "ce74ef3b6a6024ce44211a07be9cf8bc6d87728cc852a68ab34eb8e58cde9c8b"},
        New Asset With {.Id = "model-vocals-big", .Title = "Mel-RoFormer", .Folder = "models", .FileName = "melband_roformer_vocals.onnx", .Size = 953292899,
            .Url = Hf & "smank/mel-band-roformer-vocals-onnx/resolve/60cb6b4b97e41b42f7ff16c2e386f47a8cc7e50a/melband_roformer_vocals.onnx",
            .Sha256 = "64a4f3bee48fbe7d971b23875adc924ed004c3533f49672592641dddc0f6f561"},
        New Asset With {.Id = "model-kara", .Title = "UVR KARA 2", .Folder = "models", .FileName = "uvr_mdxnet_kara_2.onnx", .Size = 52786726,
            .Url = Hf & "TheDailyOWO/splitwave-models/resolve/195447d741329f217f9d253fce6a22892c1a165f/mdx_kara_2.onnx",
            .Sha256 = "bf32e15105a09c0f7dddd2b67346146334d6f3ecb399ed7638eba2ab07cbf5f4"},
        New Asset With {.Id = "model-drums", .Title = "MDX23C DrumSep", .Folder = "models", .FileName = "mdx23c_drumsep.onnx", .Size = 437702626,
            .Url = Hf & "scragnog/HOT-Step-CPP-SuperSep/resolve/440487b8300dcd61453cc52ec244a38150b03456/mdx23c_drumsep.onnx",
            .Sha256 = "dd94f6605e1ff42b11b6d7232117fb25ae24870613d25d8a6d083e2fd868b01d"},
        New Asset With {.Id = "whisper-model", .Title = "Whisper large-v3-turbo", .Folder = "models", .FileName = "ggml-large-v3-turbo-q5_0.bin", .Size = 574041195,
            .Url = Hf & "ggerganov/whisper.cpp/resolve/5359861c739e955e79d9a303bcbc70fb988958b1/ggml-large-v3-turbo-q5_0.bin",
            .Sha256 = "394221709cd5ad1f40c46e6031ca61bce88931e6e088c188294c6d5a55ffa7e2"},
        New Asset With {.Id = "whisper-vulkan", .Title = "Whisper (GPU)", .Folder = "whisper-gpu", .Size = 38798245,
            .Url = Nuget & "whisper.net.runtime.vulkan/1.9.6/whisper.net.runtime.vulkan.1.9.6.nupkg",
            .Sha256 = "d2fcb589269d1a70ae164f1402adba977aad3504579dfb50fe993674527be11e", .Extract = WhisperFiles(True)},
        New Asset With {.Id = "whisper-cpu", .Title = "Whisper (CPU)", .Folder = "whisper-cpu", .Size = 22328333,
            .Url = Nuget & "whisper.net.runtime/1.9.6/whisper.net.runtime.1.9.6.nupkg",
            .Sha256 = "7c5b1c3891393123a7e6daa0bb9831d6aeb809e28fceeb917517e2b64ba0ff75", .Extract = WhisperFiles(False)}}

    Public Shared Function ById(id As String) As Asset
        Return All.First(Function(a) a.Id = id)
    End Function

    Public Shared Function Missing(ids As IEnumerable(Of String)) As List(Of Asset)
        Return ids.Select(Function(i) ById(i)).Where(Function(a) Not a.IsInstalled()).ToList()
    End Function
End Class

Public Class DownloadProgress
    Public Property Title As String
    Public Property Done As Long
    Public Property Total As Long
    Public Property BytesPerSecond As Double
    Public Property Checking As Boolean
End Class

Public Module Downloader
    Private ReadOnly Http As HttpClient = MakeClient()

    Private Function MakeClient() As HttpClient
        Dim c As New HttpClient(New SocketsHttpHandler With {.ConnectTimeout = TimeSpan.FromSeconds(30), .AutomaticDecompression = DecompressionMethods.None}) With {.Timeout = Timeout.InfiniteTimeSpan}
        c.DefaultRequestHeaders.UserAgent.ParseAdd("BandApart/1.0")
        Return c
    End Function

    ''' <summary>Downloads, checks and unpacks every file that is missing.</summary>
    Public Async Function EnsureAsync(ids As IEnumerable(Of String), progress As Action(Of DownloadProgress), ct As CancellationToken) As Task
        For Each a In Asset.Missing(ids)
            Await FetchAsync(a, progress, ct).ConfigureAwait(False)
        Next
    End Function

    Private Async Function FetchAsync(a As Asset, progress As Action(Of DownloadProgress), ct As CancellationToken) As Task
        Dim dir = Path.Combine(Paths.Tools, a.Folder)
        Directory.CreateDirectory(dir)
        ' the checksum in the name means that a half download of another version is never continued
        Dim part = Path.Combine(dir, a.Id & "-" & a.Sha256.Substring(0, 8) & ".part")
        CheckSpace(dir, a, If(File.Exists(part), New FileInfo(part).Length, 0L))
        Log.Write("Downloading " & a.Id & " from " & a.Url)
        Dim attempt = 0
        Do
            attempt += 1
            Dim failure As Exception = Nothing
            Try
                Await DownloadAsync(a, part, progress, ct).ConfigureAwait(False)
            Catch ex As OperationCanceledException When ct.IsCancellationRequested
                Throw
            Catch ex As Exception When TypeOf ex Is HttpRequestException OrElse TypeOf ex Is IOException OrElse TypeOf ex Is OperationCanceledException
                failure = ex
            End Try
            If failure Is Nothing Then
                progress?.Invoke(New DownloadProgress With {.Title = a.Title, .Done = 1, .Total = 1, .Checking = True})
                Dim actual = Await HashAsync(part, ct).ConfigureAwait(False)
                If actual = a.Sha256 Then Exit Do
                File.Delete(part)
                failure = New InvalidDataException(Lang.T("Το αρχείο που κατέβηκε δεν είναι σωστό: ", "The downloaded file is not correct: ") & a.Title)
            End If
            Log.Write($"Download of {a.Id}, attempt {attempt} failed", failure)
            If attempt >= 4 Then Throw New IOException(Lang.T("Δεν ολοκληρώθηκε η λήψη του ", "Could not download ") & a.Title & ". " & Lang.T("Έλεγξε τη σύνδεση και δοκίμασε ξανά: η λήψη θα συνεχίσει από εκεί που έμεινε.", "Check your connection and try again: the download continues where it stopped."), failure)
            Await Task.Delay(1500 * attempt, ct).ConfigureAwait(False)
        Loop
        Await Task.Run(Sub() Install(a, part, dir), ct).ConfigureAwait(False)
        Log.Write("Installed " & a.Id)
    End Function

    Private Sub CheckSpace(dir As String, a As Asset, already As Long)
        Dim free As Long
        Try
            free = New DriveInfo(Path.GetPathRoot(Path.GetFullPath(dir))).AvailableFreeSpace
        Catch
            Return
        End Try
        Dim need = Math.Max(a.Size, 60L << 20) * If(a.Extract Is Nothing, 1, 3) - already + (100L << 20)
        If free < need Then Throw New IOException(Lang.T($"Δεν υπάρχει αρκετός χώρος στον δίσκο: χρειάζονται {Fmt.Bytes(need)} και υπάρχουν {Fmt.Bytes(free)}.", $"Not enough disk space: {Fmt.Bytes(need)} needed, {Fmt.Bytes(free)} free."))
    End Sub

    Private Async Function DownloadAsync(a As Asset, part As String, progress As Action(Of DownloadProgress), ct As CancellationToken) As Task
        Dim have = If(File.Exists(part), New FileInfo(part).Length, 0L)
        If a.Extract Is Nothing AndAlso have = a.Size Then Return
        Using req As New HttpRequestMessage(HttpMethod.Get, a.Url)
            If have > 0 Then req.Headers.Range = New RangeHeaderValue(have, Nothing)
            Using resp = Await Http.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(False)
                If resp.StatusCode = HttpStatusCode.RequestedRangeNotSatisfiable Then Return ' already complete; the checksum decides
                resp.EnsureSuccessStatusCode()
                If resp.StatusCode <> HttpStatusCode.PartialContent Then have = 0
                Dim total = have + If(resp.Content.Headers.ContentLength, 0L)
                Dim clock = Stopwatch.StartNew()
                Dim lastShown = -1000L, got = 0L
                Using src = Await resp.Content.ReadAsStreamAsync(ct).ConfigureAwait(False),
                      dst As New FileStream(part, If(have > 0, FileMode.Append, FileMode.Create), FileAccess.Write, FileShare.None, 1 << 20)
                    Dim buf(131071) As Byte
                    Do
                        Dim n As Integer
                        ' a connection that goes quiet for 40 seconds counts as lost
                        Using quiet = CancellationTokenSource.CreateLinkedTokenSource(ct)
                            quiet.CancelAfter(TimeSpan.FromSeconds(40))
                            n = Await src.ReadAsync(buf.AsMemory(), quiet.Token).ConfigureAwait(False)
                        End Using
                        If n = 0 Then Exit Do
                        dst.Write(buf, 0, n)
                        got += n
                        If clock.ElapsedMilliseconds - lastShown > 200 Then
                            lastShown = clock.ElapsedMilliseconds
                            progress?.Invoke(New DownloadProgress With {.Title = a.Title, .Done = have + got, .Total = total, .BytesPerSecond = got / Math.Max(0.2, clock.Elapsed.TotalSeconds)})
                        End If
                    Loop
                End Using
                If total > 0 AndAlso have + got < total Then Throw New IOException("The connection closed early.")
            End Using
        End Using
    End Function

    Private Async Function HashAsync(file As String, ct As CancellationToken) As Task(Of String)
        Using fs As New FileStream(file, FileMode.Open, FileAccess.Read, FileShare.Read, 1 << 20, True)
            Return Convert.ToHexString(Await SHA256.HashDataAsync(fs, ct).ConfigureAwait(False)).ToLowerInvariant()
        End Using
    End Function

    Private Sub Install(a As Asset, part As String, dir As String)
        If a.Extract Is Nothing Then
            File.Move(part, Path.Combine(dir, a.FileName), True)
            Return
        End If
        Using z = ZipFile.OpenRead(part)
            For Each pair In a.Extract
                Dim star = pair.Key.IndexOf("*"c)
                Dim e = z.Entries.FirstOrDefault(Function(x) If(star < 0, x.FullName = pair.Key, x.FullName.StartsWith(pair.Key.Substring(0, star)) AndAlso x.FullName.EndsWith(pair.Key.Substring(star + 1))))
                If e Is Nothing Then Throw New InvalidDataException(pair.Key & " is missing from the download of " & a.Title)
                Dim target = Path.Combine(dir, pair.Value)
                Directory.CreateDirectory(Path.GetDirectoryName(target))
                e.ExtractToFile(target, True)
            Next
        End Using
        File.WriteAllText(Path.Combine(dir, a.Id & ".ok"), a.Sha256)
        File.Delete(part)
    End Sub
End Module
