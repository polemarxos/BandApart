Imports System.Threading

''' <summary>
''' Moves sung notes to the right pitch. The voice is taken apart into its single vibrations and put together again with
''' another distance between them (PSOLA), so that the sound of the voice stays and only the note changes.
''' </summary>
Public Module Tuner
    Private Const Low As Integer = 33, Count As Integer = 58          ' A1 to F#6
    ''' <summary>From the beginning of a frame of Voice.FollowPitch to the middle of what it listens to, in seconds.</summary>
    Private Const Middle As Double = 0.026
    Private Const Far As Double = 5

    ''' <summary>
    ''' robot 0..1: 0 moves whole notes and leaves vibrato and slides alone, 1 holds every note perfectly still.
    ''' guide: what the singer of the song sings in the same part, or Nothing. major: root of the major scale, -1 = every note.
    ''' </summary>
    Public Sub Run(ByRef left() As Single, ByRef right() As Single, robot As Double, guide() As Single, major As Integer, ct As CancellationToken)
        Dim n = left.Length, mono(n - 1) As Single
        For i = 0 To n - 1 : mono(i) = (left(i) + right(i)) * 0.5F : Next
        ' silence at the end, so that the last note is heard whole
        Dim longer(n + 8191) As Single
        Array.Copy(mono, longer, n)
        Dim pitch = Voice.FollowPitch(longer, ct)
        Mend(pitch)
        If pitch.All(Function(v) Double.IsNaN(v)) Then Return
        Dim led() As Double = Nothing
        If guide IsNot Nothing Then
            ReDim Preserve guide(n + 8191)
            led = Voice.FollowPitch(guide, ct)
            Mend(led)
            led = Late(led, Singing.Delay(led, pitch), pitch.Length)
        End If
        Dim move = Moves(pitch, Aims(pitch, led, major), Math.Clamp(robot, 0, 1))
        ct.ThrowIfCancellationRequested()
        Resing(left, right, mono, pitch, move, ct)
    End Sub

    Private Function Late(x() As Double, frames As Integer, length As Integer) As Double()
        Return Enumerable.Range(0, length).Select(Function(i) If(i - frames < 0 OrElse i - frames >= x.Length, Double.NaN, x(i - frames))).ToArray()
    End Function

    ''' <summary>Closes holes of up to 60 ms inside a note and takes out single wild values.</summary>
    Private Sub Mend(x() As Double)
        For i = 1 To x.Length - 2
            If Not Double.IsNaN(x(i - 1)) AndAlso Not Double.IsNaN(x(i + 1)) AndAlso Math.Abs(x(i - 1) - x(i + 1)) < 1.5 AndAlso (Double.IsNaN(x(i)) OrElse Math.Abs(x(i) - (x(i - 1) + x(i + 1)) / 2) > 3) Then x(i) = (x(i - 1) + x(i + 1)) / 2
        Next
        Dim last = -1
        For i = 0 To x.Length - 1
            If Double.IsNaN(x(i)) Then Continue For
            If last >= 0 AndAlso i - last > 1 AndAlso i - last <= 4 AndAlso Math.Abs(x(i) - x(last)) < 2 Then
                For j = last + 1 To i - 1 : x(j) = x(last) + (x(i) - x(last)) * (j - last) / (i - last) : Next
            End If
            last = i
        Next
        ' what lasts less than 60 ms is no note
        Dim from = 0
        For i = 0 To x.Length
            If i < x.Length AndAlso Not Double.IsNaN(x(i)) Then Continue For
            If i - from < 3 Then
                For j = from To i - 1 : x(j) = Double.NaN : Next
            End If
            from = i + 1
        Next
    End Sub

    ''' <summary>The note that each moment should have; NaN where nobody sings.</summary>
    Friend Function Aims(pitch() As Double, led() As Double, major As Integer) As Double()
        Dim n = pitch.Length, res(n - 1) As Double
        If n = 0 Then Return res
        Dim fits = Function(note As Integer) major < 0 OrElse {0, 2, 4, 5, 7, 9, 11}.Contains(((note - major) Mod 12 + 12) Mod 12)
        Dim extra = Enumerable.Range(0, Count).Select(Function(s) If(fits(Low + s), 0, 1.0)).ToArray()
        Dim wanted(n - 1) As Dictionary(Of Integer, Integer)
        If led IsNot Nothing Then
            Dim notes = Aims(led, Nothing, major)
            Dim gap = Enumerable.Range(0, n).Select(Function(i) If(Double.IsNaN(pitch(i)) OrElse i >= notes.Length OrElse Double.IsNaN(notes(i)), Double.NaN, pitch(i) - notes(i))).ToArray()
            For q = 0 To n - 1
                Dim i = q
                If Double.IsNaN(pitch(i)) Then Continue For
                ' in which octave this singer sings, judged by the seconds around
                Dim near = Enumerable.Range(Math.Max(0, i - 100), Math.Min(n, i + 101) - Math.Max(0, i - 100)).Select(Function(j) gap(j)).Where(Function(v) Not Double.IsNaN(v)).OrderBy(Function(v) v).ToList()
                If near.Count = 0 Then Continue For
                Dim octave = CInt(Math.Round(near(near.Count \ 2) / 12)) * 12
                ' nobody changes the note in the very same moment as the singer
                For away = 0 To 8
                    For Each j In {i - away, i + away}
                        If j < 0 OrElse j >= notes.Length OrElse Double.IsNaN(notes(j)) OrElse Math.Abs(notes(j) + octave - pitch(i)) >= Far Then Continue For
                        Dim note = CInt(notes(j)) + octave - Low
                        If wanted(i) Is Nothing Then wanted(i) = New Dictionary(Of Integer, Integer)
                        wanted(i).TryAdd(note, away)
                    Next
                Next
            Next
        End If
        Dim cost = Function(i As Integer, s As Integer) As Double
                       If Double.IsNaN(pitch(i)) Then Return 0
                       Dim d = Math.Abs(pitch(i) - (Low + s))
                       If wanted(i) IsNot Nothing Then
                           ' the note of this very moment counts more than one a little before or after it
                           Dim away = 0
                           Return Math.Min(d, 6) * 0.4 + If(wanted(i).TryGetValue(s, away), away * 0.1, 6)
                       End If
                       Return Math.Min(d * d * 1.7, 12) + extra(s)
                   End Function
        Dim path = Transcriber.Path_(n, Count, cost, 5)
        For i = 0 To n - 1 : res(i) = If(Double.IsNaN(pitch(i)), Double.NaN, Low + path(i)) : Next
        Return res
    End Function

    ''' <summary>Semitones to move each moment.</summary>
    Private Function Moves(pitch() As Double, aim() As Double, robot As Double) As Double()
        Dim n = pitch.Length, still(n - 1) As Double, whole(n - 1) As Double
        Dim around = 12
        For i = 0 To n - 1
            If Double.IsNaN(pitch(i)) Then Continue For
            still(i) = aim(i) - pitch(i)
            ' the middle of the note around this moment: a vibrato swings around it and stays
            Dim near As New List(Of Double)
            For j = i To Math.Max(0, i - around) Step -1
                If Double.IsNaN(pitch(j)) OrElse aim(j) <> aim(i) Then Exit For
                near.Add(pitch(j))
            Next
            For j = i + 1 To Math.Min(n - 1, i + around)
                If Double.IsNaN(pitch(j)) OrElse aim(j) <> aim(i) Then Exit For
                near.Add(pitch(j))
            Next
            near.Sort()
            whole(i) = aim(i) - near(near.Count \ 2)
        Next
        Dim res(n - 1) As Double, wide = CInt(Math.Round(4 * (1 - robot)))
        For i = 0 To n - 1
            If Double.IsNaN(pitch(i)) Then Continue For
            ' from one note to the next the natural voice slides
            Dim sum = 0.0, used = 0
            For j = Math.Max(0, i - wide) To Math.Min(n - 1, i + wide)
                If Not Double.IsNaN(pitch(j)) Then sum += whole(j) * (1 - robot) + still(j) * robot : used += 1
            Next
            res(i) = Math.Clamp(sum / used, -12, 12)
        Next
        Return res
    End Function

    ''' <summary>Value of a line of frames at a sample; the nearest one at the edges of a note.</summary>
    Private Function ValueAt(x() As Double, pitch() As Double, sample As Double) As Double
        Dim p = (sample / Pcm.Rate - Middle) / Singing.Step_, i = CInt(Math.Floor(p)), f = p - i
        Dim a = i >= 0 AndAlso i < x.Length AndAlso Not Double.IsNaN(pitch(i)), b = i + 1 >= 0 AndAlso i + 1 < x.Length AndAlso Not Double.IsNaN(pitch(i + 1))
        If a AndAlso b Then Return x(i) * (1 - f) + x(i + 1) * f
        If a Then Return x(i)
        If b Then Return x(i + 1)
        Return Double.NaN
    End Function

    Private Sub Resing(ByRef left() As Single, ByRef right() As Single, mono() As Single, pitch() As Double, move() As Double, ct As CancellationToken)
        Dim n = mono.Length, l = CType(left.Clone(), Single()), r = CType(right.Clone(), Single())
        Dim f = 0
        While f < pitch.Length
            If Double.IsNaN(pitch(f)) Then f += 1 : Continue While
            Dim e = f
            While e < pitch.Length AndAlso Not Double.IsNaN(pitch(e)) : e += 1 : End While
            ct.ThrowIfCancellationRequested()
            Dim from = Math.Max(0, CInt((f * Singing.Step_ + Middle - 0.01) * Pcm.Rate)), upTo = Math.Min(n - 1, CInt(((e - 1) * Singing.Step_ + Middle + 0.01) * Pcm.Rate))
            If upTo - from > 1500 Then Piece(left, right, l, r, mono, pitch, move, from, upTo)
            f = e
        End While
        left = l : right = r
    End Sub

    Private Function Period(pitch() As Double, sample As Double) As Double
        Return Pcm.Rate / (440 * Math.Pow(2, (ValueAt(pitch, pitch, sample) - 69) / 12))
    End Function

    ''' <summary>One stretch without a pause.</summary>
    Private Sub Piece(left() As Single, right() As Single, l() As Single, r() As Single, mono() As Single, pitch() As Double, move() As Double, from As Integer, upTo As Integer)
        ' one mark in every vibration, always at the same place of it
        Dim marks As New List(Of Integer), first = from + CInt(Period(pitch, from) / 2), top = 0.0F
        For i = from To Math.Min(upTo, from + CInt(Period(pitch, from)))
            If Math.Abs(mono(i)) > top Then top = Math.Abs(mono(i)) : first = i
        Next
        marks.Add(first)
        While True
            Dim at = marks(marks.Count - 1), p = Period(pitch, at)
            If at + p * 1.2 > upTo Then Exit While
            Dim half = CInt(p * 0.5), best = CInt(at + p), most = Double.NegativeInfinity
            For guess = CInt(at + p * 0.85) To CInt(at + p * 1.15)
                If guess + half >= mono.Length OrElse at - half < 0 Then Continue For
                Dim ab = 0.0, bb = 0.0000001
                For j = -half To half Step 2
                    ab += CDbl(mono(at + j)) * mono(guess + j) : bb += CDbl(mono(guess + j)) * mono(guess + j)
                Next
                Dim likeness = ab / Math.Sqrt(bb)
                If likeness > most Then most = likeness : best = guess
            Next
            marks.Add(best)
        End While
        If marks.Count < 4 Then Return
        Dim start = marks(0), finish = marks(marks.Count - 1)
        Dim a(finish - start) As Single, b(finish - start) As Single
        Dim place = CDbl(start), k = 0
        While place <= finish
            While k + 1 < marks.Count AndAlso Math.Abs(marks(k + 1) - place) <= Math.Abs(marks(k) - place) : k += 1 : End While
            Dim before = If(k > 0, marks(k) - marks(k - 1), marks(1) - marks(0)), after = If(k + 1 < marks.Count, marks(k + 1) - marks(k), marks(k) - marks(k - 1))
            Dim ratio = Math.Pow(2, ValueAt(move, pitch, place) / 12), into = CInt(Math.Round(place)) - start
            Dim gain = Math.Pow(ratio, -0.5)
            For j = -before To after
                Dim src = marks(k) + j, dst = into + j
                If src < 0 OrElse src >= mono.Length OrElse dst < 0 OrElse dst >= a.Length Then Continue For
                Dim w = CSng((0.5 + 0.5 * Math.Cos(Math.PI * j / If(j < 0, before, after))) * gain)
                a(dst) += left(src) * w
                b(dst) += right(src) * w
            Next
            place += (before + after) / 2 / ratio
        End While
        ' in and out within two vibrations
        Dim soft = Math.Min((finish - start) \ 3, (marks(2) - marks(0)))
        For i = 0 To finish - start
            Dim g = CSng(Math.Min(1, Math.Min(i, finish - start - i) / CDbl(soft)))
            l(start + i) = left(start + i) * (1 - g) + a(i) * g
            r(start + i) = right(start + i) * (1 - g) + b(i) * g
        Next
    End Sub
End Module
