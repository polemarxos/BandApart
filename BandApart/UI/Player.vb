Imports NAudio.Wave

''' <summary>Plays a MixEngine through the default sound device and knows which part of the song is being heard.</summary>
Public NotInheritable Class Player
    Implements IDisposable

    Friend Class Feed
        Implements IWaveProvider

        Private ReadOnly _engine As MixEngine
        Private _floats(8191) As Single
        Private ReadOnly _marks As New Queue(Of Mark)
        Private _last As Mark
        Private _sent As Long
        Public Finished As Boolean

        Private Structure Mark
            Public OutFrame As Long
            Public SongFrame As Long
            Public Speed As Double
        End Structure

        Public Sub New(engine As MixEngine)
            _engine = engine
            _last = New Mark With {.SongFrame = engine.Position}
        End Sub

        Public ReadOnly Property WaveFormat As WaveFormat Implements IWaveProvider.WaveFormat
            Get
                Return New WaveFormat(Pcm.Rate, 16, 2)
            End Get
        End Property

        Public Function Read(buffer() As Byte, offset As Integer, count As Integer) As Integer Implements IWaveProvider.Read
            Dim frames = count \ 4
            If _floats.Length < frames * 2 Then _floats = New Single(frames * 2 - 1) {}
            Dim start = _engine.Position, waiting = _engine.Counting > 0        ' during the count the song stands still
            Dim n = _engine.Read(_floats, frames)
            If n < frames Then Finished = True
            SyncLock _marks
                _marks.Enqueue(New Mark With {.OutFrame = _sent, .SongFrame = start, .Speed = If(waiting, 0, _engine.Speed)})
            End SyncLock
            _sent += n
            For i = 0 To n * 2 - 1
                ' round off the peaks above 0.9 instead of cutting them
                Dim v = _floats(i), a = Math.Abs(v)
                If a > 0.9F Then v = CSng(Math.Sign(v) * (0.9 + 0.1 * Math.Tanh((a - 0.9) / 0.1)))
                Dim sample = CInt(v * 32767.0F)
                buffer(offset + i * 2) = CByte(sample And &HFF)
                buffer(offset + i * 2 + 1) = CByte((sample >> 8) And &HFF)
            Next
            Return n * 4
        End Function

        Public Function SongFrameAt(outFrame As Long) As Long
            SyncLock _marks
                While _marks.Count > 0 AndAlso _marks.Peek().OutFrame <= outFrame
                    _last = _marks.Dequeue()
                End While
                Return _last.SongFrame + CLng((outFrame - _last.OutFrame) * _last.Speed)
            End SyncLock
        End Function
    End Class

    Private ReadOnly _engine As MixEngine
    Private _out As WaveOutEvent
    Private _feed As Feed

    ''' <summary>The song reached its end.</summary>
    Public Event Ended As EventHandler
    ''' <summary>The sound device failed while playing.</summary>
    Public Event Failed As EventHandler(Of Exception)

    Public Sub New(engine As MixEngine)
        _engine = engine
    End Sub

    Public ReadOnly Property Playing As Boolean
        Get
            Return _out IsNot Nothing
        End Get
    End Property

    ''' <summary>Song position (frames) that comes out of the speakers now.</summary>
    Public ReadOnly Property Position As Long
        Get
            If _out Is Nothing Then Return _engine.Position
            Return Math.Clamp(_feed.SongFrameAt(_out.GetPosition() \ 4), 0, _engine.Frames)
        End Get
    End Property

    Public Sub Play()
        If _out IsNot Nothing Then Return
        If _engine.Position >= _engine.Frames - 100 Then _engine.Position = 0
        Dim o As New WaveOutEvent With {.DesiredLatency = 160, .NumberOfBuffers = 3}
        Dim f As New Feed(_engine)
        Try
            o.Init(f)
            AddHandler o.PlaybackStopped,
                Sub(sender, e)
                    If o IsNot _out Then Return       ' stopped by us
                    Dim done = f.Finished
                    StopDevice()
                    If e.Exception IsNot Nothing Then
                        RaiseEvent Failed(Me, e.Exception)
                    ElseIf done Then
                        RaiseEvent Ended(Me, EventArgs.Empty)
                    End If
                End Sub
            _feed = f
            _out = o
            o.Play()
        Catch
            _out = Nothing
            o.Dispose()
            Throw
        End Try
    End Sub

    Public Sub Pause()
        If _out Is Nothing Then Return
        Dim p = Position
        StopDevice()
        _engine.Position = p
    End Sub

    Public Sub Seek(frame As Long)
        Dim was = Playing
        If was Then StopDevice()
        _engine.Position = frame
        If was Then Play()
    End Sub

    Private Sub StopDevice()
        Dim o = _out
        _out = Nothing
        Try
            o?.Dispose()
        Catch ex As Exception
            Log.Write("Closing the sound device", ex)
        End Try
    End Sub

    Public Sub Dispose() Implements IDisposable.Dispose
        StopDevice()
    End Sub
End Class
