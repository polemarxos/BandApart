Imports System.Threading
Imports System.Threading.Tasks

''' <summary>The lowest and highest comfortable note, as MIDI numbers (60 = middle C).</summary>
Public Class VoiceRange
    Public Property Low As Double
    Public Property High As Double

    Public Shared Function NoteName(midi As Double) As String
        Dim n = CInt(Math.Round(midi))
        Return {"C", "C#", "D", "Eb", "E", "F", "F#", "G", "Ab", "A", "Bb", "B"}((n Mod 12 + 12) Mod 12) & (n \ 12 - 1)
    End Function

    Public Overrides Function ToString() As String
        Return NoteName(Low) & " – " & NoteName(High)
    End Function
End Class

''' <summary>Follows the pitch of one voice and finds the key that suits a singer.</summary>
Public Module Voice
    Private Const Down As Integer = 4                          ' 11 kHz is enough for a voice
    Private Const Slower As Integer = Pcm.Rate \ Down
    Private Const Window As Integer = 512
    Private Const MinLag As Integer = Slower \ 1100
    Private Const MaxLag As Integer = Slower \ 65

    ''' <summary>The pitch every 20 ms as a MIDI number; NaN where nobody sings a clear note (YIN).</summary>
    Public Function FollowPitch(mono() As Single, ct As CancellationToken) As Double()
        Dim n = mono.Length \ Down
        Dim x(Math.Max(0, n - 1)) As Single
        For i = 0 To n - 1
            Dim s = 0.0F
            For j = 0 To Down - 1 : s += mono(i * Down + j) : Next
            x(i) = s / Down
        Next
        Const hop As Integer = Slower \ 50
        Dim frames = Math.Max(0, (n - Window - MaxLag) \ hop)
        Dim loud(Math.Max(0, frames - 1)) As Double, res(Math.Max(0, frames - 1)) As Double
        If frames = 0 Then Return Array.Empty(Of Double)()
        For f = 0 To frames - 1
            For i = 0 To Window - 1 : loud(f) += CDbl(x(f * hop + i)) * x(f * hop + i) : Next
        Next
        Dim strong = loud.OrderBy(Function(v) v).ElementAt(CInt((frames - 1) * 0.95))
        Parallel.For(0, frames, New ParallelOptions With {.CancellationToken = ct},
            Sub(f)
                res(f) = Double.NaN
                If loud(f) < strong * 0.005 OrElse loud(f) < 0.0001 Then Return
                Dim d(MaxLag) As Double, sum = 0.0, at = f * hop
                Dim norm(MaxLag) As Double
                norm(0) = 1
                For lag = 1 To MaxLag
                    Dim e = 0.0F
                    For i = 0 To Window - 1
                        Dim v = x(at + i) - x(at + i + lag)
                        e += v * v
                    Next
                    d(lag) = e
                    sum += e
                    norm(lag) = If(sum <= 0, 1, e * lag / sum)
                Next
                Dim pick = -1
                For lag = MinLag To MaxLag - 1
                    If norm(lag) < 0.15 Then
                        While lag + 1 < MaxLag AndAlso norm(lag + 1) < norm(lag) : lag += 1 : End While
                        pick = lag
                        Exit For
                    End If
                Next
                If pick < 1 Then Return
                Dim a = norm(pick - 1), b = norm(pick), c = norm(pick + 1), bend = a - 2 * b + c
                Dim exact = pick + If(bend > 0, Math.Clamp(0.5 * (a - c) / bend, -0.5, 0.5), 0)
                res(f) = 69 + 12 * Math.Log(Slower / exact / 440, 2)
            End Sub)
        Return res
    End Function

    ''' <summary>The range that is really used: single wrong notes at the ends do not count. Nothing when there is too little singing.</summary>
    Public Function RangeOf(track_() As Double) As VoiceRange
        ' a note counts when it is held for 80 ms; where hardly any are (two voices, half-spoken singing), 40 ms will do
        Dim held = Steady(track_, 2, 1.5)
        If held.Count < 40 Then held = Steady(track_, 1, 2)
        If held.Count < 40 Then Return Nothing
        held.Sort()
        Return New VoiceRange With {.Low = held(CInt((held.Count - 1) * 0.05)), .High = held(CInt((held.Count - 1) * 0.95))}
    End Function

    Private Function Steady(track_() As Double, around As Integer, most As Double) As List(Of Double)
        Dim res As New List(Of Double)
        For i = around To track_.Length - 1 - around
            Dim low = Double.MaxValue, high = Double.MinValue, whole = True
            For j = i - around To i + around
                If Double.IsNaN(track_(j)) Then whole = False : Exit For
                low = Math.Min(low, track_(j)) : high = Math.Max(high, track_(j))
            Next
            If whole AndAlso high - low <= most Then res.Add(track_(i))
        Next
        Return res
    End Function

    ''' <summary>The range of a track of a song.</summary>
    Public Function RangeOfFile(file As String, ct As CancellationToken) As VoiceRange
        Dim frames As Integer
        Using r As New PcmReader(file) : frames = CInt(Math.Min(r.Frames, 20L * 60 * Pcm.Rate)) : End Using
        Dim l() As Single = Nothing, rr() As Single = Nothing
        SongEditor.ReadPart(file, 0, frames, l, rr)
        For i = 0 To l.Length - 1 : l(i) = (l(i) + rr(i)) * 0.5F : Next
        Return RangeOf(FollowPitch(l, ct))
    End Function

    ''' <summary>
    ''' Semitones (-6..6) that bring the song into the singer's range. A man can sing a woman's song an octave lower, so whole
    ''' octaves are free; too high is worse than too low.
    ''' </summary>
    Public Function BestShift(song As VoiceRange, singer As VoiceRange) As Integer
        Dim best = 0, least = Double.MaxValue
        For shift = -6 To 6
            For Each octave In {0, -12, 12}
                Dim low = song.Low + shift + octave, high = song.High + shift + octave
                Dim cost = Math.Max(0, high - singer.High) * 1.5 + Math.Max(0, singer.Low - low) + Math.Abs(shift) * 0.12 + If(octave = 0, 0, 0.3)
                If cost < least - 0.0001 Then least = cost : best = shift
            Next
        Next
        Return best
    End Function
End Module
