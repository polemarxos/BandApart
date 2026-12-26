Imports System.IO
Imports System.Text

''' <summary>Plays found notes with plain synthetic sounds, so that they can be checked by ear.</summary>
Public Module NoteSound
    Private Const Rate As Integer = 22050

    ''' <summary>A WAV file in memory: the notes, and the instrument they come from quietly behind them.</summary>
    Public Function Wav(notes As List(Of NoteEvent), drums As Boolean, original As String, from As Double, seconds As Double, semitones As Integer) As Byte()
        Dim n = CInt(seconds * Rate), x(Math.Max(0, n - 1)) As Single
        Dim noise As New Random(5)
        For Each q In notes
            If q.Finish < from OrElse q.Start > from + seconds Then Continue For
            Dim length = If(drums, If(q.Pitch = 42, 0.05, 0.16), Math.Min(q.Finish - q.Start + 0.08, 6)), first = CInt((q.Start - from) * Rate), loud = 0.1 + 0.12 * q.Strength
            Dim f = 440 * Math.Pow(2, (q.Pitch + semitones - 69) / 12), last = 0.0
            For i = Math.Max(0, -first) To CInt(length * Rate) - 1
                If first + i >= n Then Exit For
                Dim s = i / Rate, v As Double
                If Not drums Then
                    Dim p = 2 * Math.PI * f * s
                    v = (Math.Sin(p) + 0.45 * Math.Sin(2 * p) + If(f < 2000, 0.2 * Math.Sin(3 * p), 0)) * Math.Exp(-s * 1.6) * Math.Min(1, s * 200) * Math.Min(1, (length - s) * 25)
                    ' low notes need more of their overtones on small speakers
                    If f < 160 Then v += (0.5 * Math.Sin(3 * p) + 0.35 * Math.Sin(4 * p)) * Math.Exp(-s * 3) * Math.Min(1, (length - s) * 25)
                Else
                    Dim r = noise.NextDouble() * 2 - 1, high = r - last
                    last = r
                    Select Case q.Pitch
                        Case 36 : v = 2.6 * Math.Sin(2 * Math.PI * (50 * s + 2.2 * (1 - Math.Exp(-s * 40)))) * Math.Exp(-s * 22)
                        Case 38 : v = (1.1 * r + 0.8 * Math.Sin(2 * Math.PI * 190 * s)) * Math.Exp(-s * 26)
                        Case 45 : v = 2.0 * Math.Sin(2 * Math.PI * (110 * s + 1.0 * (1 - Math.Exp(-s * 25)))) * Math.Exp(-s * 18)
                        Case Else : v = 0.6 * high * Math.Exp(-s * 80)
                    End Select
                End If
                x(first + i) += CSng(v * loud)
            Next
        Next
        If original <> "" AndAlso semitones = 0 Then
            Dim l() As Single = Nothing, rr() As Single = Nothing
            SongEditor.ReadPart(original, CLng(from * Pcm.Rate), n * 2, l, rr)
            For i = 0 To n - 1 : x(i) += (l(i * 2) + rr(i * 2) + l(i * 2 + 1) + rr(i * 2 + 1)) * 0.05F : Next
        End If
        Dim top = 0.001F
        For Each v In x : top = Math.Max(top, Math.Abs(v)) : Next
        Dim k = Math.Min(2.5F, 0.85F / top)
        Using m As New MemoryStream, w As New BinaryWriter(m)
            w.Write(Encoding.ASCII.GetBytes("RIFF")) : w.Write(36 + n * 2) : w.Write(Encoding.ASCII.GetBytes("WAVEfmt "))
            w.Write(16) : w.Write(1S) : w.Write(1S) : w.Write(Rate) : w.Write(Rate * 2) : w.Write(2S) : w.Write(16S)
            w.Write(Encoding.ASCII.GetBytes("data")) : w.Write(n * 2)
            For Each v In x : w.Write(CShort(Math.Clamp(v * k, -1, 1) * 32767)) : Next
            w.Flush()
            Return m.ToArray()
        End Using
    End Function
End Module
