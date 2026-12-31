Imports System.IO
Imports System.IO.Compression
Imports System.Threading

''' <summary>An instrument that can be taken out of "Other instruments". Each has a small network of its own.</summary>
Public Class Instrument
    Public Property Id As String
    Public Property Greek As String
    Public Property English As String
    Public Property Icon As String
    ''' <summary>This part of the sound of the loudest place has to be the instrument before it gets a track.</summary>
    Public Property Least As Double = 0.12

    Public Function Name() As String
        Return Lang.T(Greek, English)
    End Function

    Public Function AssetId() As String
        Return "inst-" & Id
    End Function

    Public Function Spec() As ModelSpec
        Return New ModelSpec With {.Id = "instrument", .Name = "MVSep Mega 53 (" & English & ")", .AssetId = AssetId(), .Chunk = 440832, .HopLength = 352256, .Fade = 88576, .LeadIn = 88576,
            .Order = {StemKind.Vocals}, .Spectral = True, .WholeOnGpu = True}
    End Function

    Public Shared ReadOnly All As Instrument() = {
        New Instrument With {.Id = "strings", .Greek = "Έγχορδα", .English = "Strings", .Icon = "bowed"},
        New Instrument With {.Id = "saxophone", .Greek = "Σαξόφωνο", .English = "Saxophone", .Icon = "horn"},
        New Instrument With {.Id = "trumpet", .Greek = "Τρομπέτα", .English = "Trumpet", .Icon = "horn", .Least = 0.2},
        New Instrument With {.Id = "brass", .Greek = "Χάλκινα πνευστά", .English = "Brass", .Icon = "horn"},
        New Instrument With {.Id = "flute", .Greek = "Φλάουτο", .English = "Flute", .Icon = "pipe"},
        New Instrument With {.Id = "clarinet", .Greek = "Κλαρίνο", .English = "Clarinet", .Icon = "pipe"},
        New Instrument With {.Id = "accordion", .Greek = "Ακορντεόν", .English = "Accordion", .Icon = "bellows", .Least = 0.2},
        New Instrument With {.Id = "harmonica", .Greek = "Φυσαρμόνικα", .English = "Harmonica", .Icon = "bellows"},
        New Instrument With {.Id = "banjo", .Greek = "Μπάντζο", .English = "Banjo", .Icon = "guitar"},
        New Instrument With {.Id = "harp", .Greek = "Άρπα", .English = "Harp", .Icon = "bowed"},
        New Instrument With {.Id = "synth", .Greek = "Συνθεσάιζερ", .English = "Synthesizer", .Icon = "piano", .Least = 0.2}}

    Public Shared Function ById(id As String) As Instrument
        Return All.FirstOrDefault(Function(i) i.Id = id)
    End Function

    ''' <summary>Only these are looked for; the self-test sets it, because every one takes minutes without a graphics card.</summary>
    Friend Shared Property Only As String() = Nothing

    Public Shared Function Wanted() As Instrument()
        Return If(Only Is Nothing, All, All.Where(Function(i) Only.Contains(i.Id)).ToArray())
    End Function

    ''' <summary>
    ''' The published files hold the numbers of the network and how a Python program would load them. The app has its own
    ''' description of the network (the same for every instrument). This puts the numbers next to it as it expects them.
    ''' Nothing in the published file is run.
    ''' </summary>
    Friend Shared Function Prepare(weights As String) As String
        If Not File.Exists(weights) Then Throw New FileNotFoundException(weights)
        Dim folder = Path.GetDirectoryName(weights), map = Path.Combine(folder, "instrument-map.onnx")
        Using src = GetType(Instrument).Assembly.GetManifestResourceStream("instrument.onnx"), dst = File.Create(map) : src.CopyTo(dst) : End Using
        Using z = ZipFile.OpenRead(weights), dst = File.Create(Path.Combine(folder, "instrument-weights.bin"))
            Dim root = z.Entries(0).FullName.Split("/"c)(0)
            For i = 0 To 698
                Dim e = z.GetEntry(root & "/data/" & i)
                If e Is Nothing Then Throw New InvalidDataException("Block " & i & " is missing in " & Path.GetFileName(weights))
                Using s = e.Open() : s.CopyTo(dst) : End Using
            Next
            If dst.Length <> 77387160 Then Throw New InvalidDataException("Unexpected size of " & Path.GetFileName(weights))
        End Using
        Return map
    End Function

    Friend Shared Sub Forget(map As String)
        For Each f In {map, Path.Combine(Path.GetDirectoryName(map), "instrument-weights.bin")}
            Try
                File.Delete(f)
            Catch ex As Exception
                Log.Write("Temporary file", ex)
            End Try
        Next
    End Sub
End Class

''' <summary>Instruments that were found in "Other", each in a file, and what is left of it.</summary>
Public Class FoundInstruments
    Public Property Ids As New List(Of String)
    Public Property Files As New List(Of String)
    Public Property Rest As String = ""

    Public Function Temporary() As String()
        Return Files.Append(Rest).Where(Function(f) f <> "").ToArray()
    End Function
End Class

''' <summary>Listens to "Other instruments", finds out what plays there and gives each its own track.</summary>
Public Module InstrumentFinder
    ''' <summary>report: what is going on, 0..1, how long still.</summary>
    Public Function Find(song As Song, gpuIndex As Integer, report As Action(Of String, Double, String), ct As CancellationToken) As FoundInstruments
        Engines.UseOnnx()
        Dim res As New FoundInstruments, source = song.TrackFile(StemKind.Other)
        Dim temp = Function(name As String) Path.Combine(song.Folder, "find-" & name & ".tmp")
        Dim raw = temp("raw"), probe = temp("probe"), heard = temp("heard"), ok = False
        Try
            If Not IsAudible(song, ct) Then ok = True : Return res
            Dim gain = Job.WriteLevelled(source, raw, ct)
            If gain = 0 Then ok = True : Return res
            Dim stage = Lang.T("Ποια όργανα υπάρχουν στα «Άλλα»", "Which instruments are in ""Other""")
            ' first only the places where the most is going on
            Dim part = WriteProbe(raw, probe, ct)
            Dim shares As New List(Of (What As Instrument, Share As Double)), wanted = Instrument.Wanted()
            For i = 0 To wanted.Length - 1
                Dim q = i
                RunOne(wanted(i), probe, heard, gpuIndex, Sub(f, left) report(stage & " · " & wanted(q).Name(), 0.4 * (q + f) / wanted.Length, ""), ct)
                Dim share = Loudest(heard, probe, part, ct)
                Log.Write($"{wanted(i).Id}: {share:0.000}")
                If share >= wanted(i).Least Then shares.Add((wanted(i), share))
            Next
            Dim chosen = shares.OrderByDescending(Function(s) s.Share).ToList(), whole = Power(raw, ct), n = 0
            For Each c In chosen
                If res.Ids.Count = Stems.Extras Then Exit For
                Dim q = n, target = temp("made" & res.Ids.Count)
                RunOne(c.What, raw, target, gpuIndex, Sub(f, left) report(Lang.T("Ξεχωρίζω: ", "Taking out: ") & c.What.Name(), 0.4 + 0.58 * (q + f) / chosen.Count, left), ct)
                n += 1
                ' what an earlier one took is gone: a violin that was already taken as strings leaves nothing
                Dim share = PcmPower(target, ct) / Math.Max(0.0000000001, whole)
                Log.Write($"{c.What.Id}: {share:0.000} of the whole song's other instruments")
                If share < 0.01 OrElse (res.Ids.Count > 0 AndAlso share < c.Share * 0.25) Then File.Delete(target) : Continue For
                TakeAway(raw, target, ct)
                res.Ids.Add(c.What.Id)
                res.Files.Add(target)
            Next
            If res.Ids.Count > 0 Then
                Dim made = res.Files.ToArray(), final = res.Ids.Select(Function(x, i) temp("extra" & i)).ToArray()
                res.Rest = temp("rest")
                Dim rest = res.Rest
                res.Files = made.Concat(final).ToList()        ' all of them are removed if this stops
                Job.TakeOut(source, made, gain, final, rest, ct)
                res.Files = final.ToList()
                For Each f In made : File.Delete(f) : Next
            End If
            ok = True
            Return res
        Finally
            For Each f In {raw, probe, heard}.Concat(If(ok, {}, res.Temporary().Append(temp("made" & res.Ids.Count))))
                If File.Exists(f) Then File.Delete(f)
            Next
        End Try
    End Function

    ''' <summary>False when "Other" holds only crumbs of the other tracks.</summary>
    Private Function IsAudible(song As Song, ct As CancellationToken) As Boolean
        Dim all = 0.0, other = 0.0
        For k = 0 To Stems.Count - 1
            Dim p = PcmPower(song.TrackFile(k), ct)
            all += p
            If k = StemKind.Other Then other = p
        Next
        Log.Write($"Other instruments: {10 * Math.Log10(Math.Max(0.0000000001, other) / Math.Max(0.0000000001, all)):0.0} dB of the song")
        Return other > all * 0.001
    End Function

    Private Sub RunOne(what As Instrument, input As String, target As String, gpuIndex As Integer, progress As Action(Of Double, String), ct As CancellationToken)
        progress(0, "")
        Using sep As New Separator(what.Spec(), Asset.ById(what.AssetId()).Target(), gpuIndex)
            Dim clock = Stopwatch.StartNew()
            sep.Run(input, {target}, Sub(done, total) progress(done / total, If(done > 0 AndAlso done < total, Lang.T("απομένουν ", "") & Fmt.Time(clock.Elapsed.TotalSeconds / done * (total - done)) & Lang.T("", " left"), "")), ct)
        End Using
    End Sub

    ''' <summary>The loudest 8 seconds of each third of the song, one after the other. Returns the length of one of them.</summary>
    Private Function WriteProbe(raw As String, target As String, ct As CancellationToken) As Integer
        Const part As Integer = 352256
        Using src As New FloatReader(raw), dst As New FileStream(target, FileMode.Create)
            Dim n = CInt((src.Frames + Pcm.Rate - 1) \ Pcm.Rate), loud(n - 1) As Double, l(Pcm.Rate - 1) As Single, r(Pcm.Rate - 1) As Single
            For s = 0 To n - 1
                ct.ThrowIfCancellationRequested()
                Dim have = CInt(Math.Min(Pcm.Rate, src.Frames - CLng(s) * Pcm.Rate))
                src.Read(CLng(s) * Pcm.Rate, l, r, have)
                For i = 0 To have - 1 : loud(s) += CDbl(l(i)) * l(i) + CDbl(r(i)) * r(i) : Next
            Next
            Dim places As New List(Of Long)
            If n < 30 Then
                For p = 0L To src.Frames - 1 Step part : places.Add(p) : Next
            Else
                For third = 0 To 2
                    Dim best = third * n \ 3, most = -1.0
                    For s = third * n \ 3 To (third + 1) * n \ 3 - 8
                        Dim sum = loud.Skip(s).Take(8).Sum()
                        If sum > most Then most = sum : best = s
                    Next
                    places.Add(CLng(best) * Pcm.Rate)
                Next
            End If
            Dim a(part - 1) As Single, b(part - 1) As Single, x(part * 2 - 1) As Single, bytes(part * 8 - 1) As Byte
            For Each p In places
                Array.Clear(a) : Array.Clear(b)
                src.Read(p, a, b, CInt(Math.Min(part, src.Frames - p)))
                For i = 0 To part - 1 : x(i * 2) = a(i) : x(i * 2 + 1) = b(i) : Next
                Buffer.BlockCopy(x, 0, bytes, 0, bytes.Length)
                dst.Write(bytes)
            Next
        End Using
        Return part
    End Function

    ''' <summary>How much of the probe is the instrument, in the part where that is the most.</summary>
    Private Function Loudest(heard As String, probe As String, part As Integer, ct As CancellationToken) As Double
        Dim best = 0.0, l(part - 1) As Single, r(part - 1) As Single, buf(part * 2 - 1) As Short
        Using a As New PcmReader(heard), b As New FloatReader(probe)
            For p = 0L To b.Frames - 1 Step part
                ct.ThrowIfCancellationRequested()
                Dim mine = 0.0, whole = 0.0
                a.Read(p, buf, part)
                b.Read(p, l, r, part)
                For i = 0 To part - 1
                    whole += CDbl(l(i)) * l(i) + CDbl(r(i)) * r(i)
                    mine += CDbl(buf(i * 2)) * buf(i * 2) + CDbl(buf(i * 2 + 1)) * buf(i * 2 + 1)
                Next
                If whole > part * 0.0000002 Then best = Math.Max(best, mine * Unit * Unit / whole)
            Next
        End Using
        Return best
    End Function

    Private Const Unit As Double = Pcm.Headroom / 32767.0

    Private Function PcmPower(file As String, ct As CancellationToken) As Double
        Const block As Integer = 65536
        Dim sum = 0.0, buf(block * 2 - 1) As Short
        Using src As New PcmReader(file)
            For p = 0L To src.Frames - 1 Step block
                ct.ThrowIfCancellationRequested()
                src.Read(p, buf, block)
                For Each v In buf : sum += CDbl(v) * v : Next
            Next
            Return sum * Unit * Unit / src.Frames
        End Using
    End Function

    Private Function Power(raw As String, ct As CancellationToken) As Double
        Const block As Integer = 65536
        Dim sum = 0.0, l(block - 1) As Single, r(block - 1) As Single
        Using src As New FloatReader(raw)
            For p = 0L To src.Frames - 1 Step block
                ct.ThrowIfCancellationRequested()
                Dim n = CInt(Math.Min(block, src.Frames - p))
                src.Read(p, l, r, n)
                For i = 0 To n - 1 : sum += CDbl(l(i)) * l(i) + CDbl(r(i)) * r(i) : Next
            Next
            Return sum / src.Frames
        End Using
    End Function

    ''' <summary>raw = raw without the part.</summary>
    Private Sub TakeAway(raw As String, part As String, ct As CancellationToken)
        Const block As Integer = 65536
        Dim fresh = raw & ".new", bytes(block * 8 - 1) As Byte, x(block * 2 - 1) As Single, l(block - 1) As Single, r(block - 1) As Single, buf(block * 2 - 1) As Short
        Try
            Using src As New FloatReader(raw), p As New PcmReader(part), dst As New FileStream(fresh, FileMode.Create)
                For at = 0L To src.Frames - 1 Step block
                    ct.ThrowIfCancellationRequested()
                    Dim n = CInt(Math.Min(block, src.Frames - at))
                    src.Read(at, l, r, n)
                    p.Read(at, buf, n)
                    For i = 0 To n - 1
                        x(i * 2) = CSng(l(i) - buf(i * 2) * Unit)
                        x(i * 2 + 1) = CSng(r(i) - buf(i * 2 + 1) * Unit)
                    Next
                    Buffer.BlockCopy(x, 0, bytes, 0, n * 8)
                    dst.Write(bytes, 0, n * 8)
                Next
            End Using
            File.Move(fresh, raw, True)
        Finally
            If File.Exists(fresh) Then File.Delete(fresh)
        End Try
    End Sub
End Module
