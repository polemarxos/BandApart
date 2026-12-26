Imports System.Drawing
Imports System.Threading
Imports System.Threading.Tasks
Imports System.Windows.Forms
Imports NAudio.Wave

''' <summary>Settings of an effect, with a few seconds of preview.</summary>
Public Class EffectDialog
    Inherits DialogBase

    Private ReadOnly _fx As Effect, _song As Song, _sel As Selection
    Private ReadOnly _sliders As New List(Of Slider)
    Private ReadOnly _listen As Btn, _plain As Btn, _option As Choice
    Private ReadOnly _file As String, _useKey As Boolean
    Private _start As Long = -1, _playing As Btn
    Private _out As WaveOutEvent

    ''' <summary>file: listen to this instead of the first track. back: offer to go back to the voice without the effect.</summary>
    Public Sub New(fx As Effect, song As Song, sel As Selection, Optional file As String = "", Optional back As Boolean = False)
        MyBase.New(fx.Name, 460, 100)
        _fx = fx : _song = song : _sel = sel : _file = file
        Dim y = 20
        If fx.Hint <> "" Then
            AddLabel(fx.Hint, 24, y, 412, 54, True)
            y += 62
        End If
        ' only the user's own recording can follow the singer
        _useKey = fx.Options.Length > 0 AndAlso Not sel.Tracks.Contains(Stems.Recording)
        If fx.Options.Length > 0 AndAlso Not _useKey Then
            _option = New Choice With {.Bounds = New Rectangle(Dip(24), Dip(y), Dip(412), Dip(36))}
            For i = 0 To fx.Options.Length - 1 : _option.Add(i.ToString(), fx.Options(i)) : Next
            _option.Value = "0"
            Body.Controls.Add(_option)
            y += 50
        End If
        For Each p In fx.Params
            Dim q = p
            Dim s As New Slider With {.Caption = p.Name, .Minimum = p.Low, .Maximum = p.High, .StepSize = p.StepSize, .DefaultValue = p.Start,
                .Format = Function(v) If(q.Low < 0 AndAlso q.High > 0 AndAlso v > 0, "+", "") & v.ToString(If(q.StepSize < 1, "0.0", "0")) & q.Unit}
            s.Value = p.Start
            s.Bounds = New Rectangle(Dip(24), Dip(y), Dip(412), Dip(40))
            Body.Controls.Add(s)
            _sliders.Add(s)
            y += 52
        Next
        ClientSize = New Size(Dip(460), Dip(y) + Foot.Height)
        AddButton(Lang.T("Εφαρμογή", "Apply"), Look.Primary, DialogResult.OK)
        AddButton(Lang.T("Άκυρο", "Cancel"), Look.Normal, DialogResult.Cancel)
        _listen = New Btn(Lang.T("Άκουσέ το", "Listen"), "play") With {.Location = New Point(Dip(24), Dip(12))}
        AddHandler _listen.Click, AddressOf Listen
        Foot.Controls.Add(_listen)
        If fx.Id = "tune" Then
            ' before and after sit under the sliders, so that the buttons below have room
            _listen.Text = Lang.T("Άκου μετά", "Listen: after")
            _listen.Fit()
            _plain = New Btn(Lang.T("Άκου πριν", "Listen: before"), "play")
            ClientSize = New Size(ClientSize.Width, ClientSize.Height + Dip(50))
            Foot.Controls.Remove(_listen)
            _plain.Location = New Point(Dip(24), Dip(y))
            _listen.Location = New Point(_plain.Right + Dip(8), Dip(y))
            Body.Controls.Add(_plain)
            Body.Controls.Add(_listen)
            AddHandler _plain.Click, AddressOf Listen
            If back Then AddButton(Lang.T("Χωρίς auto-tune", "Without auto-tune"), Look.Normal, DialogResult.No)
        End If
    End Sub

    Public Function Values() As Double()
        Dim v = _sliders.Select(Function(s) s.Value)
        If _fx.Options.Length > 0 Then v = v.Append(If(_useKey, 1.0, CDbl(Integer.Parse(_option.Value))))
        Return v.ToArray()
    End Function

    Private Async Sub Listen(sender As Object, e As EventArgs)
        Dim button = DirectCast(sender, Btn), before = button Is _plain
        If _out IsNot Nothing Then
            Dim again = _playing Is button
            StopSound()
            If again Then Return
        End If
        _playing = button
        _listen.Enabled = False
        If _plain IsNot Nothing Then _plain.Enabled = False
        Dim v = Values()
        Try
            Dim data = Await Task.Run(Function() Render(v, before))
            If IsDisposed Then Return
            Dim o As New WaveOutEvent
            Dim src As New BufferedWaveProvider(New WaveFormat(Pcm.Rate, 16, 2)) With {.BufferLength = data.Length + 4, .ReadFully = False}
            src.AddSamples(data, 0, data.Length)
            o.Init(src)
            AddHandler o.PlaybackStopped, Sub() If o Is _out Then StopSound()
            _out = o
            o.Play()
            button.IconName = "pause"
        Catch ex As Exception
            Log.Write("Preview", ex)
            _out = Nothing
            If Not IsDisposed Then MsgDialog.Fail(Me, Lang.T("Δεν μπορώ να το παίξω", "It cannot be played"), ex.Message)
        End Try
        If IsDisposed Then Return
        For Each b In {_listen, _plain}
            If b IsNot Nothing Then b.Enabled = True : b.Invalidate()
        Next
    End Sub

    ''' <summary>Where a voice is worth listening to: the loudest seconds of the selection.</summary>
    Private Function Loudest(file As String, seconds As Integer) As Long
        Dim l() As Single = Nothing, r() As Single = Nothing
        SongEditor.ReadPart(file, _sel.From, CInt(_sel.Length), l, r)
        Dim n = l.Length \ Pcm.Rate, sum(n) As Double, best = 0, most = -1.0
        For i = 0 To n * Pcm.Rate - 1 : sum(i \ Pcm.Rate) += Math.Abs(l(i) + r(i)) : Next
        For s = 0 To Math.Max(0, n - seconds)
            Dim v = 0.0
            For j = s To Math.Min(n, s + seconds - 1) : v += sum(j) : Next
            If v > most * 1.02 Then most = v : best = s
        Next
        Return _sel.From + CLng(best) * Pcm.Rate
    End Function

    ''' <summary>Up to 8 seconds of the selected tracks with the effect. The noise remover first hears up to 40 s, to learn.</summary>
    Friend Function Render(v() As Double, Optional before As Boolean = False) As Byte()
        If _start < 0 Then _start = If(_fx.Id = "tune", Loudest(If(_file <> "", _file, _song.TrackFile(_sel.Tracks(0))), 8), _sel.From)
        Dim heard = CInt(Math.Min(_sel.Length, 8L * Pcm.Rate))
        Dim used = CInt(Math.Min(_sel.Length, If(_fx.Id = "noise" OrElse _fx.Id = "normalize", 40L, 8L) * Pcm.Rate))
        Dim sumL(heard - 1) As Single, sumR(heard - 1) As Single
        For Each k In _sel.Tracks
            Dim l() As Single = Nothing, r() As Single = Nothing
            SongEditor.ReadPart(If(_file <> "", _file, _song.TrackFile(k)), _start, used, l, r)
            _fx.Song = _song : _fx.From = _start : _fx.Track = k
            If Not before Then _fx.Run.Invoke(l, r, v, CancellationToken.None)
            For i = 0 To heard - 1
                sumL(i) += l(i)
                sumR(i) += r(i)
            Next
        Next
        Dim data(heard * 4 - 1) As Byte
        For i = 0 To heard - 1
            Dim a = CInt(Math.Clamp(sumL(i), -1.0F, 1.0F) * 32767), b = CInt(Math.Clamp(sumR(i), -1.0F, 1.0F) * 32767)
            data(i * 4) = CByte(a And 255) : data(i * 4 + 1) = CByte((a >> 8) And 255)
            data(i * 4 + 2) = CByte(b And 255) : data(i * 4 + 3) = CByte((b >> 8) And 255)
        Next
        Return data
    End Function

    Private Sub StopSound()
        Dim o = _out
        _out = Nothing
        o?.Dispose()
        If IsDisposed Then Return
        For Each b In {_listen, _plain}
            If b IsNot Nothing Then b.IconName = "play" : b.Invalidate()
        Next
    End Sub

    Protected Overrides Sub OnFormClosed(e As FormClosedEventArgs)
        StopSound()
        MyBase.OnFormClosed(e)
    End Sub
End Class

''' <summary>Records the microphone and works out which moment of the song the recording began at.</summary>
Public NotInheritable Class Recorder
    Implements IDisposable

    Private ReadOnly _in As WaveInEvent
    Private ReadOnly _data As New IO.MemoryStream
    Private ReadOnly _clock As Stopwatch = Stopwatch.StartNew()
    Private _began As Double = -1             ' clock time of the first recorded sample
    Private _songAtZero As Double = Double.NaN  ' song position at clock time 0
    Private _peak As Single
    Private _failure As Exception

    Public Sub New()
        _in = New WaveInEvent With {.WaveFormat = New WaveFormat(Pcm.Rate, 16, 1), .BufferMilliseconds = 40}
        AddHandler _in.DataAvailable, AddressOf Got
        AddHandler _in.RecordingStopped, Sub(s, e) If e.Exception IsNot Nothing Then _failure = e.Exception
        Try
            _in.StartRecording()
        Catch
            _in.Dispose()
            Throw
        End Try
    End Sub

    Private Sub Got(sender As Object, e As WaveInEventArgs)
        SyncLock _data
            If _began < 0 Then _began = _clock.Elapsed.TotalSeconds - e.BytesRecorded / 2.0 / Pcm.Rate
            If _data.Length < 60L * 60 * Pcm.Rate * 2 Then _data.Write(e.Buffer, 0, e.BytesRecorded)      ' at most an hour
        End SyncLock
        Dim top = 0
        For i = 0 To e.BytesRecorded - 2 Step 2
            top = Math.Max(top, Math.Abs(CInt(BitConverter.ToInt16(e.Buffer, i))))
        Next
        _peak = Math.Max(_peak, top / 32768.0F)
    End Sub

    ''' <summary>Called while the song plays, to line the two clocks up.</summary>
    Public Sub Sync(songSeconds As Double)
        Dim z = songSeconds - _clock.Elapsed.TotalSeconds
        ' the reported position can only be late, so the largest difference is the true one
        If Double.IsNaN(_songAtZero) OrElse z > _songAtZero Then _songAtZero = z
    End Sub

    Public Function TakePeak() As Single
        Dim p = _peak
        _peak = 0
        Return p
    End Function

    Public ReadOnly Property Seconds As Double
        Get
            Return _clock.Elapsed.TotalSeconds
        End Get
    End Property

    ''' <summary>Stops and returns the sound and its place in the song (frames).</summary>
    Public Function Finish(fallback As Double, ByRef at As Long) As Single()
        _in.StopRecording()
        If _failure IsNot Nothing Then Throw New IO.IOException(_failure.Message, _failure)
        Dim bytes() As Byte
        SyncLock _data
            bytes = _data.ToArray()
        End SyncLock
        Dim x(bytes.Length \ 2 - 1) As Single
        For i = 0 To x.Length - 1 : x(i) = BitConverter.ToInt16(bytes, i * 2) / 32768.0F : Next
        at = CLng((If(Double.IsNaN(_songAtZero), fallback, _songAtZero + Math.Max(0, _began))) * Pcm.Rate)
        Return x
    End Function

    Public Sub Dispose() Implements IDisposable.Dispose
        _in.Dispose()
    End Sub
End Class
