Imports System.Threading

''' <summary>Everything the user can set for one song in the mixer.</summary>
Public Class MixState
    Public Property Volume As Single() = Enumerable.Repeat(1.0F, Stems.Tracks).ToArray()
    Public Property Pan As Single() = New Single(Stems.Tracks - 1) {}
    Public Property Mute As Boolean() = New Boolean(Stems.Tracks - 1) {}
    Public Property Solo As Boolean() = New Boolean(Stems.Tracks - 1) {}

    Public Function Gain(k As Integer) As Single
        If Mute(k) Then Return 0
        If Solo.Any(Function(s) s) AndAlso Not Solo(k) Then Return 0
        Return Volume(k)
    End Function

    Public Function Copy() As MixState
        Return New MixState With {.Volume = CType(Volume.Clone(), Single()), .Pan = CType(Pan.Clone(), Single()), .Mute = CType(Mute.Clone(), Boolean()), .Solo = CType(Solo.Clone(), Boolean())}
    End Function

    Private Shared Function Fit(Of T)(x As T(), fill As T) As T()
        If x IsNot Nothing AndAlso x.Length = Stems.Tracks Then Return x
        Return If(x, Array.Empty(Of T)()).Concat(Enumerable.Repeat(fill, Stems.Tracks)).Take(Stems.Tracks).ToArray()
    End Function

    ''' <summary>Repairs values read from a file.</summary>
    Public Sub Fix()
        ' songs from older versions know fewer tracks
        Volume = Fit(Volume, 1.0F)
        Pan = Fit(Pan, 0F)
        Mute = Fit(Mute, False)
        Solo = Fit(Solo, False)
        For i = 0 To Stems.Tracks - 1
            Volume(i) = If(Single.IsFinite(Volume(i)), Math.Clamp(Volume(i), 0F, 1.5F), 1.0F)
            Pan(i) = If(Single.IsFinite(Pan(i)), Math.Clamp(Pan(i), -1.0F, 1.0F), 0F)
        Next
    End Sub
End Class

''' <summary>Mixes the tracks of a song, with loop, metronome, speed and pitch. Used for playing and for exporting.</summary>
Public NotInheritable Class MixEngine
    Implements IDisposable

    Private ReadOnly _gate As New Object
    Private ReadOnly _readers() As PcmReader
    Public ReadOnly Tracks As Integer
    Private ReadOnly _gl(Stems.Tracks - 1) As Single
    Private ReadOnly _gr(Stems.Tracks - 1) As Single
    Private ReadOnly _peak(Stems.Tracks - 1) As Single
    Private ReadOnly _stretch As Stretcher
    Private _shorts() As Short = New Short(8191) {}
    Private _pos As Long
    Private _clickPhase As Integer = -1
    Private _disposed As Boolean

    Public ReadOnly Frames As Long
    Public Property State As New MixState
    Public Property Master As Single = 1
    Public Property LoopOn As Boolean
    Public Property LoopStart As Long
    Public Property LoopEnd As Long
    ''' <summary>Each time the loop repeats the speed goes up a little, until it is normal.</summary>
    Public Property RampUp As Boolean
    Public Property Metronome As Boolean
    ''' <summary>Beat positions in frames, ascending.</summary>
    Public Property Beats As Long() = Array.Empty(Of Long)()

    Public Sub New(files As String())
        Tracks = files.Length
        _readers = New PcmReader(Tracks - 1) {}
        Try
            For i = 0 To Tracks - 1
                If files(i) <> "" Then _readers(i) = New PcmReader(files(i))         ' else the song has no such track
            Next
        Catch
            For Each r In _readers : r?.Dispose() : Next
            Throw
        End Try
        Frames = _readers.Where(Function(r) r IsNot Nothing).Max(Function(r) r.Frames)
        _stretch = New Stretcher(AddressOf ReadSource)
        For i = 0 To Tracks - 1 : _gl(i) = -1 : Next
    End Sub

    Public Property Speed As Double
        Get
            Return _stretch.Speed
        End Get
        Set(value As Double)
            SyncLock _gate
                _stretch.Speed = Math.Clamp(value, 0.25, 2)
            End SyncLock
        End Set
    End Property

    Public Property Semitones As Double
        Get
            Return _stretch.Semitones
        End Get
        Set(value As Double)
            SyncLock _gate
                _stretch.Semitones = Math.Clamp(value, -12, 12)
            End SyncLock
        End Set
    End Property

    ''' <summary>The song position of the next frame that Read returns.</summary>
    Public Property Position As Long
        Get
            SyncLock _gate
                Dim p = _pos - _stretch.Buffered
                If LoopOn AndAlso LoopEnd > LoopStart AndAlso p < LoopStart AndAlso _pos >= LoopStart AndAlso _wrapped Then p += LoopEnd - LoopStart
                Return Math.Clamp(p, 0, Frames)
            End SyncLock
        End Get
        Set(value As Long)
            SyncLock _gate
                _pos = Math.Clamp(value, 0, Frames)
                _stretch.Clear()
                _clickPhase = -1
                _wrapped = False
                _countLeft = 0
            End SyncLock
        End Set
    End Property
    Private _wrapped As Boolean

    ''' <summary>Highest level of a stem since the last call.</summary>
    Public Function TakePeak(k As Integer) As Single
        Return Interlocked.Exchange(_peak(k), 0F)
    End Function

    ''' <summary>Interleaved stereo. Fewer frames than asked = the end of the song.</summary>
    Public Function Read(buffer() As Single, frames As Integer) As Integer
        SyncLock _gate
            If _disposed Then Return 0
            If _countLeft <= 0 Then Return _stretch.Read(buffer, frames)
            Dim c = CInt(Math.Min(frames, _countLeft))
            Array.Clear(buffer, 0, frames * 2)
            For i = 0 To c - 1
                Dim t = (_countAll - _countLeft) Mod _countBeat
                If t < 1800 Then
                    ' the first click is higher
                    Dim hz = If(_countAll - _countLeft < _countBeat, 2000, 1500)
                    Dim v = CSng(Math.Sin(2 * Math.PI * hz * t / Pcm.Rate) * Math.Exp(-t / 300.0) * 0.6) * Master
                    buffer(i * 2) = v
                    buffer(i * 2 + 1) = v
                End If
                _countLeft -= 1
            Next
            If c = frames Then Return frames
            Dim rest((frames - c) * 2 - 1) As Single
            Dim n = _stretch.Read(rest, frames - c)
            Array.Copy(rest, 0, buffer, c * 2, n * 2)
            Return c + n
        End SyncLock
    End Function

    Private _countLeft As Long, _countAll As Long, _countBeat As Long = 1

    ''' <summary>Four clicks before the song goes on from where it is.</summary>
    Public Sub CountIn(beatSeconds As Double)
        SyncLock _gate
            _countBeat = Math.Max(4410, CLng(beatSeconds * Pcm.Rate))
            _countAll = _countBeat * 4
            _countLeft = _countAll
        End SyncLock
    End Sub

    ''' <summary>Clicks that are still to come: 4, 3, 2, 1, or 0 while the song plays.</summary>
    Public ReadOnly Property Counting As Integer
        Get
            SyncLock _gate
                Return CInt((_countLeft + _countBeat - 1) \ _countBeat)
            End SyncLock
        End Get
    End Property

    Private Function ReadSource(buffer() As Single, frames As Integer) As Integer
        Dim done = 0
        Array.Clear(buffer, 0, frames * 2)
        While done < frames
            Dim limit = Me.Frames
            Dim looping = LoopOn AndAlso LoopEnd - LoopStart >= 2205 AndAlso _pos < LoopEnd
            If looping Then limit = Math.Min(limit, LoopEnd)
            Dim n = CInt(Math.Min(frames - done, limit - _pos))
            If n > 0 Then
                n = Math.Min(n, 4096)
                MixBlock(buffer, done, n)
                _pos += n
                done += n
            End If
            If _pos >= limit Then
                If Not looping Then Exit While
                _pos = LoopStart
                _wrapped = True
                If RampUp AndAlso _stretch.Speed < 0.999 Then _stretch.Speed = Math.Min(1, _stretch.Speed + 0.05)
            End If
        End While
        Return done
    End Function

    Private Sub MixBlock(buffer() As Single, offset As Integer, n As Integer)
        If _shorts.Length < n * 2 Then _shorts = New Short(n * 2 - 1) {}
        Const k As Single = Pcm.Headroom / 32767.0F
        For s = 0 To Tracks - 1
            If _readers(s) Is Nothing Then Continue For
            Dim g = State.Gain(s) * Master
            Dim pan = State.Pan(s)
            Dim tl = g * If(pan > 0, 1 - pan, 1.0F)
            Dim tr = g * If(pan < 0, 1 + pan, 1.0F)
            If _gl(s) < 0 Then _gl(s) = tl : _gr(s) = tr
            Dim l0 = _gl(s), r0 = _gr(s)
            _gl(s) = tl : _gr(s) = tr
            If l0 = 0 AndAlso r0 = 0 AndAlso tl = 0 AndAlso tr = 0 Then Continue For
            _readers(s).Read(_pos, _shorts, n)
            ' a changed volume is reached gradually, otherwise it clicks
            Dim dl = (tl - l0) / n, dr = (tr - r0) / n
            Dim peak = 0.0F
            For i = 0 To n - 1
                Dim a = _shorts(i * 2) * k * (l0 + dl * i)
                Dim b = _shorts(i * 2 + 1) * k * (r0 + dr * i)
                buffer((offset + i) * 2) += a
                buffer((offset + i) * 2 + 1) += b
                Dim m = Math.Max(Math.Abs(a), Math.Abs(b))
                If m > peak Then peak = m
            Next
            If peak > _peak(s) Then _peak(s) = peak
        Next
        If Metronome AndAlso Beats.Length > 0 Then AddClicks(buffer, offset, n)
    End Sub

    Private Sub AddClicks(buffer() As Single, offset As Integer, n As Integer)
        Const len As Integer = 1800
        Dim i = Array.BinarySearch(Beats, _pos)
        If i < 0 Then i = Not i
        Dim nextBeat = If(i < Beats.Length, Beats(i), Long.MaxValue)
        For f = 0 To n - 1
            If _pos + f = nextBeat Then
                _clickPhase = 0
                i += 1
                nextBeat = If(i < Beats.Length, Beats(i), Long.MaxValue)
            End If
            If _clickPhase >= 0 Then
                Dim v = CSng(Math.Sin(2 * Math.PI * 1500 * _clickPhase / Pcm.Rate) * Math.Exp(-_clickPhase / 300.0) * 0.5) * Master
                buffer((offset + f) * 2) += v
                buffer((offset + f) * 2 + 1) += v
                _clickPhase += 1
                If _clickPhase >= len Then _clickPhase = -1
            End If
        Next
    End Sub

    Public Sub Dispose() Implements IDisposable.Dispose
        SyncLock _gate
            If _disposed Then Return
            _disposed = True
            For Each r In _readers : r?.Dispose() : Next
        End SyncLock
    End Sub
End Class
