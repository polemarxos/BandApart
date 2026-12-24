''' <summary>
''' Changes speed and pitch independently. Speed: overlapping slices are placed closer or further apart, each one shifted
''' slightly to where it matches the previous slice best. Pitch: the result is then played faster or slower.
''' </summary>
Public NotInheritable Class Stretcher
    Public Delegate Function SourceFn(buffer() As Single, frames As Integer) As Integer

    Private Const Slice As Integer = 3528      ' 80 ms
    Private Const Fade As Integer = 530        ' 12 ms
    Private Const Seek As Integer = 1100       ' 25 ms

    Private ReadOnly _source As SourceFn
    Private _in(65535) As Single               ' interleaved input waiting to be used
    Private _inCount As Integer
    Private _tail(Fade * 2 - 1) As Single
    Private _hasTail As Boolean
    Private _skipFraction As Double
    Private _mid(65535) As Single              ' stretched, before the pitch step
    Private _midCount As Integer
    Private _readPos As Double
    Private _ended As Boolean
    Private _drained As Boolean

    Public Property Speed As Double = 1
    Public Property Semitones As Double = 0

    Public Sub New(source As SourceFn)
        _source = source
    End Sub

    ''' <summary>Input frames that were read but not heard yet.</summary>
    Public ReadOnly Property Buffered As Integer
        Get
            Return CInt(_inCount + Math.Max(0, _midCount - _readPos) * Tempo())
        End Get
    End Property

    Private Function PitchRatio() As Double
        Return Math.Pow(2, Semitones / 12)
    End Function

    Private Function Tempo() As Double
        Return Speed / PitchRatio()
    End Function

    Public Sub Clear()
        _inCount = 0 : _midCount = 0 : _readPos = 0 : _hasTail = False : _skipFraction = 0 : _ended = False : _drained = False
    End Sub

    Private ReadOnly Property Neutral As Boolean
        Get
            Return Math.Abs(Speed - 1) < 0.001 AndAlso Math.Abs(Semitones) < 0.001
        End Get
    End Property

    ''' <summary>Fills the buffer; fewer frames than asked means the song has ended.</summary>
    Public Function Read(output() As Single, frames As Integer) As Integer
        If Neutral AndAlso _inCount = 0 AndAlso _midCount = 0 Then Return _source(output, frames)
        Dim ratio = PitchRatio()
        Dim done = 0
        While done < frames
            Dim i0 = CInt(Math.Floor(_readPos))
            If i0 + 1 >= _midCount Then
                If _drained Then Exit While
                CompactMid(i0)
                Produce()
                Continue While
            End If
            Dim f = CSng(_readPos - i0)
            output(done * 2) = _mid(i0 * 2) * (1 - f) + _mid(i0 * 2 + 2) * f
            output(done * 2 + 1) = _mid(i0 * 2 + 1) * (1 - f) + _mid(i0 * 2 + 3) * f
            _readPos += ratio
            done += 1
        End While
        Return done
    End Function

    Private Sub CompactMid(used As Integer)
        used = Math.Min(used, _midCount)
        If used <= 0 Then Return
        Array.Copy(_mid, used * 2, _mid, 0, (_midCount - used) * 2)
        _midCount -= used
        _readPos -= used
    End Sub

    Private Sub Fill(need As Integer)
        If _in.Length < need * 2 Then Array.Resize(_in, need * 2 + 16384)
        While _inCount < need AndAlso Not _ended
            Dim want = need - _inCount
            Dim tmp(want * 2 - 1) As Single
            Dim got = _source(tmp, want)
            Array.Copy(tmp, 0, _in, _inCount * 2, got * 2)
            _inCount += got
            If got < want Then _ended = True
        End While
    End Sub

    Private Sub Emit(src() As Single, from As Integer, count As Integer)
        If count <= 0 Then Return
        If _mid.Length < (_midCount + count) * 2 Then Array.Resize(_mid, (_midCount + count) * 2 + 16384)
        Array.Copy(src, from * 2, _mid, _midCount * 2, count * 2)
        _midCount += count
    End Sub

    Private Sub Produce()
        Dim stepOut = Slice - Fade
        Dim advance = stepOut * Tempo() + _skipFraction
        Dim skip = CInt(Math.Floor(advance))
        Fill(Math.Max(Slice + Seek, skip))
        If _inCount < Math.Max(Slice + Seek, skip) Then
            ' the end of the song: play what is left as it is
            If _hasTail Then
                Dim n = Math.Min(Fade, _inCount)
                For i = 0 To n - 1
                    Dim g = CSng(i / Fade)
                    _in(i * 2) = _tail(i * 2) * (1 - g) + _in(i * 2) * g
                    _in(i * 2 + 1) = _tail(i * 2 + 1) * (1 - g) + _in(i * 2 + 1) * g
                Next
            End If
            Emit(_in, 0, _inCount)
            _inCount = 0
            _hasTail = False
            _drained = True
            Return
        End If
        Dim off = 0
        If _hasTail Then
            off = BestOffset()
            Dim mix(Fade * 2 - 1) As Single
            For i = 0 To Fade - 1
                Dim g = CSng(i / Fade)
                mix(i * 2) = _tail(i * 2) * (1 - g) + _in((off + i) * 2) * g
                mix(i * 2 + 1) = _tail(i * 2 + 1) * (1 - g) + _in((off + i) * 2 + 1) * g
            Next
            Emit(mix, 0, Fade)
        Else
            Emit(_in, 0, Fade)
        End If
        Emit(_in, off + Fade, Slice - 2 * Fade)
        Array.Copy(_in, (off + Slice - Fade) * 2, _tail, 0, Fade * 2)
        _hasTail = True
        _skipFraction = advance - skip
        Array.Copy(_in, skip * 2, _in, 0, (_inCount - skip) * 2)
        _inCount -= skip
    End Sub

    Private Function BestOffset() As Integer
        Dim best = 0
        Dim bestScore = Double.NegativeInfinity
        For off = 0 To Seek - 1 Step 6
            Dim s = Score(off, 4)
            If s > bestScore Then bestScore = s : best = off
        Next
        Dim centre = best
        bestScore = Double.NegativeInfinity
        For off = Math.Max(0, centre - 6) To Math.Min(Seek - 1, centre + 6)
            Dim s = Score(off, 1)
            If s > bestScore Then bestScore = s : best = off
        Next
        Return best
    End Function

    ''' <summary>Normalised similarity between the previous slice's end and the input at this offset.</summary>
    Private Function Score(off As Integer, stride As Integer) As Double
        Dim dot = 0.0F, energy = 0.0F
        For i = 0 To Fade - 1 Step stride
            Dim a = _tail(i * 2) + _tail(i * 2 + 1)
            Dim b = _in((off + i) * 2) + _in((off + i) * 2 + 1)
            dot += a * b
            energy += b * b
        Next
        Return dot / Math.Sqrt(energy + 0.000001)
    End Function
End Class
