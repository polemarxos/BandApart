Imports System.IO
Imports System.Threading
Imports System.Threading.Tasks

''' <summary>
''' Two networks listened to the same song. Where the vocals of the first one contain clearly more than the second one
''' hears as a voice, the surplus is an instrument that leaked in. It is taken out of the vocals and given back to the
''' instruments that play at that moment and pitch, so nothing of the song is lost.
''' </summary>
Public Module VocalCleaner
    Private Const N As Integer = 2048
    Private Const Hop As Integer = 512
    Private Const Half As Integer = N \ 2
    Private Const Part As Integer = Hop * 400          ' about 4.6 s at a time
    ''' <summary>The two may differ by 4 dB before anything is taken out; otherwise the voice itself would get thinner.</summary>
    Private Const Tolerance As Double = 1.6

    ''' <param name="files">The six stems of the first network.</param>
    ''' <param name="targets">Where the new stems go; may be the same files.</param>
    ''' <param name="second">The vocals of the second network.</param>
    Public Sub Clean(files As String(), second As String, targets As String(), ct As CancellationToken)
        Dim readers(Stems.Count) As PcmReader
        Dim writers(Stems.Count - 1) As PcmWriter
        Dim done = False
        Try
            For k = 0 To Stems.Count - 1
                readers(k) = New PcmReader(files(k))
                writers(k) = New PcmWriter(targets(k) & ".new")
            Next
            readers(Stems.Count) = New PcmReader(second)
            Dim total = readers.Take(Stems.Count).Max(Function(r) r.Frames)
            Dim parts = CInt((total + Part - 1) \ Part)
            Dim fft As New Fft(N), win = BandApart.Fft.Hann(N)
            Dim batch = Math.Max(1, Environment.ProcessorCount)
            For first = 0 To parts - 1 Step batch
                ct.ThrowIfCancellationRequested()
                Dim count = Math.Min(batch, parts - first)
                Dim results(count - 1)()() As Single
                Dim from = first
                Parallel.For(0, count, Sub(i) results(i) = OnePart(readers, CLng(from + i) * Part, fft, win))
                For i = 0 To count - 1
                    Dim n_ = CInt(Math.Min(Part, total - CLng(first + i) * Part))
                    For k = 0 To Stems.Count - 1
                        writers(k).Write(results(i)(k * 2), results(i)(k * 2 + 1), 0, n_)
                    Next
                Next
            Next
            done = True
        Finally
            For Each r In readers : r?.Dispose() : Next
            For Each w In writers : w?.Dispose() : Next
            If Not done Then
                For Each f In targets
                    If File.Exists(f & ".new") Then File.Delete(f & ".new")
                Next
            End If
        End Try
        For Each f In targets : File.Move(f & ".new", f, True) : Next
    End Sub

    ''' <summary>All stems together again, as input for the second network.</summary>
    Public Sub Join(files As String(), target As String, ct As CancellationToken)
        Const block As Integer = 65536
        Dim readers = files.Select(Function(f) New PcmReader(f)).ToArray()
        Try
            Using dst As New FileStream(target, FileMode.Create)
                Dim total = readers.Max(Function(r) r.Frames)
                Dim buf(block * 2 - 1) As Short, sum(block * 2 - 1) As Single, bytes(block * 8 - 1) As Byte
                Dim p = 0L
                While p < total
                    ct.ThrowIfCancellationRequested()
                    Dim n_ = CInt(Math.Min(block, total - p))
                    Array.Clear(sum)
                    For Each r In readers
                        r.Read(p, buf, n_)
                        For i = 0 To n_ * 2 - 1 : sum(i) += buf(i) * (Pcm.Headroom / 32767.0F) : Next
                    Next
                    Buffer.BlockCopy(sum, 0, bytes, 0, n_ * 8)
                    dst.Write(bytes, 0, n_ * 8)
                    p += n_
                End While
            End Using
        Finally
            For Each r In readers : r.Dispose() : Next
        End Try
    End Sub

    Private Function OnePart(readers() As PcmReader, start As Long, fft As Fft, win() As Single) As Single()()
        Const k0 As Single = Pcm.Headroom / 32767.0F
        ' one window more on both sides, so that the parts fit together exactly
        Dim len = Part + 2 * N
        Dim x(Stems.Count)() As Single
        Dim buf(len * 2 - 1) As Short
        For k = 0 To Stems.Count
            SyncLock readers(k)
                readers(k).Read(start - N, buf, len)
            End SyncLock
            Dim s(len * 2 - 1) As Single
            For i = 0 To s.Length - 1 : s(i) = buf(i) * k0 : Next
            x(k) = s
        Next
        Dim res(Stems.Count * 2 - 1)() As Single
        For k = 0 To Stems.Count - 1
            Dim l(Part - 1) As Single, r(Part - 1) As Single
            For i = 0 To Part - 1
                l(i) = x(k)((N + i) * 2)
                r(i) = x(k)((N + i) * 2 + 1)
            Next
            res(k * 2) = l
            res(k * 2 + 1) = r
        Next

        Dim re(Stems.Count)() As Single, im(Stems.Count)() As Single
        For k = 0 To Stems.Count : re(k) = New Single(N - 1) {} : im(k) = New Single(N - 1) {} : Next
        Dim keep(Half) As Double, smooth(Half) As Double
        Dim outRe(N - 1) As Single, outIm(N - 1) As Single
        Dim share(Stems.Count - 1, Half) As Single
        For f = 0 To (len - N) \ Hop
            Dim at = f * Hop
            For k = 0 To Stems.Count
                For i = 0 To N - 1
                    re(k)(i) = x(k)((at + i) * 2) * win(i)
                    im(k)(i) = x(k)((at + i) * 2 + 1) * win(i)
                Next
                fft.Forward(re(k), im(k))
            Next
            Dim any = False
            For b = 0 To Half
                Dim mine = Power(re(0), im(0), b), other = Power(re(Stems.Count), im(Stems.Count), b)
                keep(b) = If(mine < 0.0000000001, 1, Math.Min(1, Math.Sqrt(other / mine) * Tolerance))
            Next
            For b = 0 To Half
                smooth(b) = (keep(Math.Max(0, b - 1)) + 2 * keep(b) + keep(Math.Min(Half, b + 1))) / 4
                If smooth(b) < 0.999 Then any = True
            Next
            If Not any Then Continue For

            For b = 0 To Half
                Dim sum = 0.000000000001
                For k = 1 To Stems.Count - 1 : sum += Power(re(k), im(k), b) : Next
                Dim gone = 1 - smooth(b)
                share(0, b) = CSng(-gone)
                Dim given = 0.0
                For k = 1 To Stems.Count - 2
                    Dim w = gone * Power(re(k), im(k), b) / sum
                    share(k, b) = CSng(w)
                    given += w
                Next
                share(Stems.Count - 1, b) = CSng(gone - given)       ' "other" also gets what belongs to nobody
            Next
            For k = 0 To Stems.Count - 1
                For b = 0 To Half
                    Dim g = share(k, b)
                    outRe(b) = re(0)(b) * g
                    outIm(b) = im(0)(b) * g
                    If b > 0 AndAlso b < Half Then
                        outRe(N - b) = re(0)(N - b) * g
                        outIm(N - b) = im(0)(N - b) * g
                    End If
                Next
                fft.Inverse(outRe, outIm)
                Dim l = res(k * 2), r = res(k * 2 + 1)
                For i = Math.Max(0, N - at) To Math.Min(N, N + Part - at) - 1
                    Dim p = at + i - N
                    l(p) += outRe(i) * win(i) / 1.5F
                    r(p) += outIm(i) * win(i) / 1.5F
                Next
            Next
        Next
        Return res
    End Function

    ''' <summary>Energy of both channels at one frequency (left is the real part of the signal, right the imaginary part).</summary>
    Private Function Power(re() As Single, im() As Single, b As Integer) As Double
        Dim m = (N - b) And (N - 1)
        Return (CDbl(re(b)) * re(b) + CDbl(im(b)) * im(b) + CDbl(re(m)) * re(m) + CDbl(im(m)) * im(m)) / 2
    End Function
End Module
