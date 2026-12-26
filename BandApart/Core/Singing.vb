Imports System.Threading

''' <summary>How one line of the lyrics was sung; Score is -1 where there was nothing to compare.</summary>
Public Class LineScore
    Public Property Text As String = ""
    Public Property Start As Double
    Public Property Finish As Double
    Public Property Score As Integer = -1
End Class

Public Class SingingReport
    ''' <summary>0–100.</summary>
    Public Property Score As Integer
    ''' <summary>0–1: right notes, and how much of the singing was joined in.</summary>
    Public Property Notes As Double
    Public Property Joined As Double
    ''' <summary>Semitones the voice usually lies above (+) or below (−) the note.</summary>
    Public Property Leaning As Double
    Public Property Lines As New List(Of LineScore)
    ''' <summary>The notes every Step seconds, NaN in silence. The user's own are moved to the octave of the singer.</summary>
    Public Property Singer As Double() = Array.Empty(Of Double)()
    Public Property Mine As Double() = Array.Empty(Of Double)()
End Class

''' <summary>Compares the user's recording with the singer of the song. An octave lower or higher is just as right.</summary>
Public Module Singing
    ''' <summary>Seconds between two values of Voice.FollowPitch.</summary>
    Public Const Step_ As Double = 880.0 / 44100
    Private Const Chance As Double = 0.23             ' what singing anything at all gets by luck

    ''' <summary>Nothing when the song has no clear voice in the recorded part.</summary>
    Public Function Compare(song As Song, ct As CancellationToken) As SingingReport
        Dim mine = Mono(song.TakeFile()), singer = Mono(song.TrackFile(StemKind.Vocals))
        Dim first = Array.FindIndex(mine, Function(v) v <> 0), last = Array.FindLastIndex(mine, Function(v) v <> 0)
        If first < 0 Then Return Nothing
        Dim a = Voice.FollowPitch(singer, ct), b = Voice.FollowPitch(mine, ct)
        ' only the recorded part counts
        For i = 0 To a.Length - 1
            If i * Step_ * Pcm.Rate < first OrElse i * Step_ * Pcm.Rate > last Then a(i) = Double.NaN
        Next
        Return Compare(a, b, song.Lyrics)
    End Function

    Private Function Mono(file As String) As Single()
        Dim frames As Integer
        Using r As New PcmReader(file) : frames = CInt(Math.Min(r.Frames, 20L * 60 * Pcm.Rate)) : End Using
        Dim l() As Single = Nothing, rr() As Single = Nothing
        SongEditor.ReadPart(file, 0, frames, l, rr)
        For i = 0 To l.Length - 1 : l(i) = (l(i) + rr(i)) * 0.5F : Next
        Return l
    End Function

    Public Function Compare(singer As Double(), mine As Double(), lyrics As List(Of LyricLine)) As SingingReport
        Dim n = singer.Length
        Dim held = Steady(singer)
        If held.Where(Function(v) v).Count() < 50 Then Return Nothing                     ' less than a second of singing
        Dim best = Delay(singer, mine)
        Dim r As New SingingReport With {.Singer = singer, .Mine = New Double(n - 1) {}}
        Dim off As New List(Of Double)
        For i = 0 To n - 1
            Dim v = At(mine, i + best)
            r.Mine(i) = v
            If Double.IsNaN(v) OrElse Double.IsNaN(singer(i)) Then Continue For
            Dim d = Fold(v - singer(i))
            r.Mine(i) = singer(i) + d
            If held(i) AndAlso Math.Abs(d) < 2 Then off.Add(d)
        Next
        ' between the singer's notes: near the octave used last
        Dim shift = 0.0
        For i = 0 To n - 1
            Dim v = At(mine, i + best)
            If Double.IsNaN(v) Then Continue For
            If Double.IsNaN(singer(i)) Then r.Mine(i) = v + shift Else shift = Math.Round((r.Mine(i) - v) / 12) * 12
        Next
        off.Sort()
        If off.Count > 25 Then r.Leaning = off(off.Count \ 2)
        Dim all = Judge(singer, r.Mine, held, 0, n - 1)
        r.Notes = all.Notes : r.Joined = all.Joined : r.Score = all.Score
        For Each l In lyrics
            Dim one As New LineScore With {.Text = l.Text(), .Start = l.Start, .Finish = l.Finish}
            Dim s = Judge(singer, r.Mine, held, CInt(l.Start / Step_), CInt(l.Finish / Step_))
            If s.Count >= 10 Then one.Score = s.Score
            r.Lines.Add(one)
        Next
        Return r
    End Function

    Private Function Steady(singer As Double()) As Boolean()
        Dim n = singer.Length, held(Math.Max(0, n - 1)) As Boolean
        ' slides between two notes are not judged
        For i = 2 To n - 3
            held(i) = Not Double.IsNaN(singer(i)) AndAlso Math.Abs(singer(i) - singer(i - 2)) < 1 AndAlso Math.Abs(singer(i) - singer(i + 2)) < 1
        Next
        Return held
    End Function

    ''' <summary>How many frames "mine" comes after the singer.</summary>
    Public Function Delay(singer As Double(), mine As Double()) As Integer
        Dim n = singer.Length, held = Steady(singer)
        ' microphones and sound cards come a little late: the delay that fits best is taken out
        Dim best = 0, most = -1.0
        For lag = -5 To 20
            Dim sum = 0.0
            For i = 0 To n - 1
                If held(i) Then sum += Credit(singer(i), At(mine, i + lag))
            Next
            sum *= 1 - Math.Abs(lag) * 0.002                  ' when it makes no difference: none
            If sum > most Then most = sum : best = lag
        Next
        Return best
    End Function

    Private Function Judge(singer As Double(), mine As Double(), held As Boolean(), from As Integer, upTo As Integer) As (Score As Integer, Notes As Double, Joined As Double, Count As Integer)
        Dim total = 0, sang = 0, joined = 0, credit_ = 0.0
        For i = Math.Max(0, from) To Math.Min(singer.Length - 1, upTo)
            If Not held(i) Then Continue For
            total += 1
            If Not Double.IsNaN(mine(i)) Then sang += 1 : credit_ += Credit(singer(i), mine(i))
            For j = Math.Max(0, i - 5) To Math.Min(mine.Length - 1, i + 5)
                If Not Double.IsNaN(mine(j)) Then joined += 1 : Exit For
            Next
        Next
        If total = 0 Then Return (0, 0, 0, 0)
        Dim notes = If(sang = 0, 0, Math.Clamp((credit_ / sang - Chance) / (0.98 - Chance), 0, 1))
        Dim with_ = Math.Clamp(joined / total / 0.95, 0, 1)
        Return (CInt(100 * notes * Math.Min(1, 0.1 + 0.9 * with_)), notes, with_, total)
    End Function

    Private Function At(x As Double(), i As Integer) As Double
        Return If(i < 0 OrElse i >= x.Length, Double.NaN, x(i))
    End Function

    ''' <summary>−6..6: the distance without whole octaves.</summary>
    Private Function Fold(d As Double) As Double
        Return d - 12 * Math.Round(d / 12)
    End Function

    ''' <summary>1 up to three quarters of a semitone away, 0 from two semitones on.</summary>
    Private Function Credit(singer As Double, mine As Double) As Double
        If Double.IsNaN(mine) Then Return 0
        Return Math.Clamp((2 - Math.Abs(Fold(mine - singer))) / 1.25, 0, 1)
    End Function
End Module
