Imports System.Drawing
Imports System.Drawing.Drawing2D
Imports System.IO
Imports System.Threading.Tasks
Imports System.Windows.Forms

''' <summary>Loudness of each track per 1024 frames, for drawing the waveforms.</summary>
Public Class Peaks
    Public Data()() As Byte
    Public Highest As Byte = 1

    Public Shared Function Load(files As String()) As Peaks
        Dim r As New Peaks With {.Data = New Byte(files.Length - 1)() {}}
        Parallel.For(0, files.Length, Sub(k) r.Data(k) = If(files(k) = "", Array.Empty(Of Byte)(), LoadOne(files(k))))
        For Each d In r.Data
            For Each b In d
                If b > r.Highest Then r.Highest = b
            Next
        Next
        Return r
    End Function

    Private Shared Function LoadOne(file As String) As Byte()
        Dim n = CInt((New FileInfo(file).Length \ 4 + Pcm.PeakBlock - 1) \ Pcm.PeakBlock)
        Dim cache = file & ".peaks"
        Try
            If IO.File.Exists(cache) AndAlso New FileInfo(cache).Length = n Then Return IO.File.ReadAllBytes(cache)
        Catch ex As IOException
            Log.Write("Peaks cache", ex)
        End Try
        Dim d(n - 1) As Byte
        Const many As Integer = 64
        Dim buf(Pcm.PeakBlock * 2 * many - 1) As Short
        Using rd As New PcmReader(file)
            For first = 0 To n - 1 Step many
                rd.Read(CLng(first) * Pcm.PeakBlock, buf, Pcm.PeakBlock * many)
                For b = 0 To Math.Min(many, n - first) - 1
                    Dim top = 0
                    For i = b * Pcm.PeakBlock * 2 To (b + 1) * Pcm.PeakBlock * 2 - 1
                        Dim a = Math.Abs(CInt(buf(i)))
                        If a > top Then top = a
                    Next
                    d(first + b) = CByte(Math.Min(255, top \ 128))
                Next
            Next
        End Using
        Try
            IO.File.WriteAllBytes(cache, d)
        Catch ex As Exception
            Log.Write("Peaks cache could not be saved", ex)
        End Try
        Return d
    End Function
End Class

''' <summary>Time ruler, chords and one lane per instrument with its volume, mute, solo and pan.</summary>
Public Class MixerView
    Inherits Control

    Private Enum Part
        None
        Mute
        Solo
        Remove
        Volume
        Pan
        Wave
        Ruler
        Chord
        ChordMode
    End Enum

    Private _song As Song, _engine As MixEngine, _peaks As Peaks
    Private _context As BufferedGraphicsContext, _cache As BufferedGraphics, _cacheSize As Size, _dirty As Boolean = True
    Private _from As Double, _to As Double = 1          ' visible part in seconds
    Private _hotPart As Part, _hotLane As Integer = -1
    Private _dragPart As Part, _dragLane As Integer, _dragStart As Double
    Private ReadOnly _level(Stems.Tracks - 1) As Single
    Private _pos As Double
    Public Property ChordShift As Integer
    ''' <summary>All chord types, or only major and minor.</summary>
    Public Property FullChords As Boolean
    Private _chords As New List(Of ChordSpan)            ' as shown
    ''' <summary>A chord was clicked. Its name is empty where there is none.</summary>
    Public Event ChordWanted As EventHandler(Of ChordClick)
    Public Event ChordModeChanged As EventHandler

    Public Class ChordClick
        Public Span As ChordSpan
        Public At As Point
        Public Seconds As Double
    End Class

    Public Function ShownChords() As List(Of ChordSpan)
        Return _chords
    End Function

    Private Sub AskChord(p As Point)
        Dim t = SecondsAt(p.X)
        Dim hit = _chords.FirstOrDefault(Function(c) t >= c.Start AndAlso t < c.Finish)
        If hit Is Nothing Then
            Dim a = _chords.Where(Function(c) c.Finish <= t).Select(Function(c) c.Finish).DefaultIfEmpty(0).Max()
            Dim b = _chords.Where(Function(c) c.Start > t).Select(Function(c) c.Start).DefaultIfEmpty(_song.Seconds).Min()
            If b - a < 0.1 Then Return
            hit = New ChordSpan With {.Start = a, .Finish = b, .Name = ""}
        End If
        RaiseEvent ChordWanted(Me, New ChordClick With {.Span = hit, .At = p, .Seconds = t})
    End Sub

    Private _onChord As Boolean                          ' the button went down on a chord

    Private Function ModeRect() As Rectangle
        Return New Rectangle(HeadWidth() - Dip(144), RulerHeight() + Dip(2), Dip(132), Dip(22))
    End Function
    Private _editing As Boolean
    ''' <summary>The selected part while editing, or Nothing.</summary>
    Public Property Chosen As Selection
    Private _dragLane0 As Integer
    Private _whole As Boolean = True         ' the whole song is visible, not a zoomed part
    Public Event SelectionChanged As EventHandler

    ''' <summary>While editing, dragging over the waveforms selects instead of moving the play position.</summary>
    Public Property Editing As Boolean
        Get
            Return _editing
        End Get
        Set(value As Boolean)
            _editing = value
            Redraw()
        End Set
    End Property

    Private _rows As List(Of Integer) = Stems.Order.Take(1).ToList()

    ''' <summary>The tracks from top to bottom; everywhere else a track is known by its kind.</summary>
    Public Function Rows() As List(Of Integer)
        Return _rows
    End Function

    ''' <summary>After an edit: the same song with new files. The visible part stays.</summary>
    Public Sub Reopen(engine As MixEngine)
        _engine = engine
        _rows = _song.Rows()
        If _whole Then _from = 0 : _to = Math.Max(1, _song.Seconds)
        Dim span = _to - _from
        _to = Math.Min(_to, Math.Max(1, _song.Seconds))
        _from = Math.Max(0, _to - span)
        If _to - _from < 1 Then _from = 0 : _to = Math.Max(1, _song.Seconds)
        Redraw()
    End Sub

    Public Event SeekTo As EventHandler(Of Double)
    Public Event LoopDrawn As EventHandler
    Public Event MixChanged As EventHandler
    Public Event DeleteRecording As EventHandler

    Public Sub New()
        SetStyle(ControlStyles.UserPaint Or ControlStyles.AllPaintingInWmPaint Or ControlStyles.OptimizedDoubleBuffer Or ControlStyles.ResizeRedraw, True)
        SetStyle(ControlStyles.Selectable, False)
    End Sub

    Public Sub Open(song As Song, engine As MixEngine)
        _song = song
        _engine = engine
        If song IsNot Nothing Then _rows = song.Rows()
        _peaks = Nothing
        _from = 0
        _to = If(song Is Nothing, 1, Math.Max(1, song.Seconds))
        _whole = True
        _pos = 0
        Chosen = Nothing
        Array.Clear(_level)
        Redraw()
    End Sub

    Public Sub SetPeaks(song As Song, p As Peaks)
        If song Is _song Then _peaks = p : Redraw()
    End Sub

    Public Sub Redraw()
        _dirty = True
        Invalidate()
    End Sub

    ''' <summary>Called about 30 times a second while playing.</summary>
    Public Sub Tick(seconds As Double, playing As Boolean)
        If _engine Is Nothing Then Return
        Dim old = _pos
        _pos = seconds
        If playing AndAlso _dragPart = Part.None Then
            Dim span = _to - _from
            If span < _song.Seconds - 0.01 AndAlso (seconds > _to - span * 0.08 OrElse seconds < _from) Then
                SetRange(seconds - span * 0.1, span)
            End If
        End If
        Dim levels = False
        For Each s In _rows
            Dim p = If(playing, _engine.TakePeak(s), 0F)
            Dim v = Math.Max(p, _level(s) * 0.82F)
            If v < 0.002F Then v = 0
            If v <> _level(s) Then _level(s) = v : levels = True
        Next
        If levels OrElse old <> seconds Then Invalidate()
    End Sub

    ' ---------- geometry ----------

    Private Function HeadWidth() As Integer
        Return Dip(264)
    End Function
    Private Function RulerHeight() As Integer
        Return Dip(26)
    End Function
    Private Function TopHeight() As Integer
        Return RulerHeight() + Dip(30)
    End Function
    Private Function LaneHeight() As Integer
        Return Math.Clamp((Height - TopHeight() - Dip(8)) \ _rows.Count, Dip(26), Dip(120))
    End Function
    Private Function Lane(k As Integer) As Rectangle
        Return New Rectangle(0, TopHeight() + Math.Max(0, _rows.IndexOf(k)) * LaneHeight(), Width, LaneHeight())
    End Function
    Private Function MuteRect(k As Integer) As Rectangle
        Dim l = Lane(k)
        Return New Rectangle(HeadWidth() - Dip(74), l.Y + LineOne(l), Dip(28), Dip(22))
    End Function
    Private Function SoloRect(k As Integer) As Rectangle
        Dim r = MuteRect(k)
        r.X += Dip(34)
        Return r
    End Function
    ''' <summary>With many tracks in a small window everything goes on one line.</summary>
    Private Shared Function OneLine(l As Rectangle) As Boolean
        Return l.Height < Dip(46)
    End Function
    Private Shared Function LineOne(l As Rectangle) As Integer
        If OneLine(l) Then Return (l.Height - Dip(22)) \ 2
        Return Math.Max(Dip(1), l.Height \ 2 - Dip(23))
    End Function
    Private Function VolumeRect(k As Integer) As Rectangle
        Dim l = Lane(k)
        If OneLine(l) Then Return New Rectangle(Dip(124), l.Y + LineOne(l) + Dip(2), Dip(If(k = Stems.Recording, 32, 58)), Dip(18))
        Return New Rectangle(Dip(46), l.Y + LineOne(l) + Dip(25), Dip(126), Dip(18))
    End Function
    ''' <summary>The small bin next to the name of the user's recording.</summary>
    Private Function RemoveRect(k As Integer) As Rectangle
        If k <> Stems.Recording Then Return Rectangle.Empty
        Dim r = MuteRect(k)
        Return New Rectangle(r.X - Dip(28), r.Y, Dip(22), r.Height)
    End Function
    Private Function PanRect(k As Integer) As Rectangle
        Dim r = VolumeRect(k)
        If OneLine(Lane(k)) Then Return Rectangle.Empty         ' no room; it keeps its value
        Return New Rectangle(HeadWidth() - Dip(74), r.Y, Dip(62), r.Height)
    End Function
    Private Function WaveWidth() As Integer
        Return Math.Max(1, Width - HeadWidth() - Dip(12))
    End Function
    Private Function XOf(seconds As Double) As Integer
        Return HeadWidth() + CInt(Math.Clamp((seconds - _from) / (_to - _from) * WaveWidth(), -100000.0, 100000.0))
    End Function
    Private Function SecondsAt(x As Integer) As Double
        Return Math.Clamp(_from + (x - HeadWidth()) / CDbl(WaveWidth()) * (_to - _from), 0, _song.Seconds)
    End Function

    Private Sub SetRange(from As Double, span As Double)
        span = Math.Clamp(span, Math.Min(4, _song.Seconds), _song.Seconds)
        _from = Math.Clamp(from, 0, _song.Seconds - span)
        _to = _from + span
        _whole = span >= _song.Seconds - 0.01
        Redraw()
    End Sub

    ' ---------- drawing ----------

    Protected Overrides Sub OnPaint(e As PaintEventArgs)
        Dim g = e.Graphics
        If _song Is Nothing OrElse _engine Is Nothing OrElse Width < HeadWidth() + Dip(40) OrElse Height < Dip(60) Then
            g.Clear(Theme.Back)
            Return
        End If
        If _cache Is Nothing OrElse _cacheSize <> Size Then
            _cache?.Dispose()
            ' not a Bitmap: Windows draws text on those with dark edges
            _context?.Dispose()
            _context = New BufferedGraphicsContext With {.MaximumBuffer = New Size(Width + 1, Height + 1)}
            _cache = _context.Allocate(g, New Rectangle(Point.Empty, Size))
            _cacheSize = Size
            _dirty = True
        End If
        If _dirty Then
            DrawStatic(_cache.Graphics)
            _dirty = False
        End If
        _cache.Render(g)
        DrawLive(g)
    End Sub

    Private Sub DrawStatic(g As Graphics)
        g.Clear(Theme.Back)
        Dim hw = HeadWidth(), ww = WaveWidth()
        ' ruler
        Dim span = _to - _from
        Dim gap = {0.5, 1.0, 2.0, 5.0, 10.0, 15.0, 30.0, 60.0, 120.0, 300.0, 600.0, 1800.0}.FirstOrDefault(Function(x) x / span * ww > Dip(70), 3600.0)
        Dim t = Math.Ceiling(_from / gap) * gap
        Using pen As New Pen(Theme.Line)
            While t <= _to
                Dim x = XOf(t)
                g.DrawLine(pen, x, Dip(18), x, Height)
                Dim label = If(gap < 1, Fmt.Time(t) & "." & CInt((t - Math.Floor(t)) * 10), Fmt.Time(t))
                If x + Dip(40) < Width Then Theme.Text(g, label, Theme.F(8), New Rectangle(x + Dip(4), 0, Dip(60), RulerHeight()), Theme.Dim_, LeftText)
                t += gap
            End While
        End Using
        Theme.Text(g, If(_editing, Lang.T("Σύρε σε κανάλι ή στον χάρακα", "Drag on a track or the ruler"), Lang.T("Σύρε στον χάρακα για επανάληψη", "Drag the ruler to loop")), Theme.F(8), New Rectangle(Dip(16), 0, hw - Dip(24), RulerHeight()), Theme.Dim_, LeftText)
        ' chords
        Theme.Text(g, Lang.T("Συγχορδίες", "Chords"), Theme.F(9, True), New Rectangle(Dip(16), RulerHeight(), hw - Dip(24), Dip(26)), Theme.Dim_, LeftText)
        Dim mode = ModeRect()
        Theme.Fill(g, mode, Dip(6), Theme.Raised)
        For i = 0 To 1
            Dim half = New Rectangle(mode.X + i * mode.Width \ 2, mode.Y, mode.Width \ 2, mode.Height)
            Dim active = (i = 1) = FullChords
            If active Then Theme.Fill(g, half, Dip(6), Theme.Mix(Theme.Accent, Theme.Back, 0.7))
            Theme.Text(g, If(i = 0, Lang.T("Απλές", "Simple"), Lang.T("Πλήρεις", "Full")), Theme.F(8.5F, active), half, If(active, Theme.Ink, Theme.Dim_), CenterText)
        Next
        _chords = Analyzer.Shown(_song.Analysis, ChordShift, FullChords)
        g.SetClip(New Rectangle(hw, 0, ww, Height))
        For Each c In _chords
            If c.Finish < _from OrElse c.Start > _to Then Continue For
            Dim x0 = XOf(c.Start), x1 = XOf(c.Finish)
            Dim r = New Rectangle(x0 + 1, RulerHeight() + Dip(1), Math.Max(1, x1 - x0 - 2), Dip(23))
            Theme.Fill(g, r, Dip(4), Theme.Raised)
            For Each pt In {9.0F, 7.5F}
                If TextWidth(c.Name, Theme.F(pt, True)) > r.Width - Dip(2) Then Continue For
                Theme.Text(g, c.Name, Theme.F(pt, True), r, Theme.Ink, CenterText)
                Exit For
            Next
        Next
        g.ResetClip()
        ' lanes
        For Each k In _rows
            Dim l = Lane(k)
            Dim area = New Rectangle(hw, l.Y + Dip(3), ww, l.Height - Dip(6))
            Theme.Fill(g, area, Dip(6), Theme.Panel)
            Dim on_ = _engine.State.Gain(k) > 0
            Dim col = If(on_, Theme.StemColor(k), Theme.Mix(Theme.Dim_, Theme.Panel, 0.6))
            If _peaks IsNot Nothing AndAlso k < _peaks.Data.Length Then DrawWave(g, area, _peaks.Data(k), Theme.Mix(col, Theme.Panel, 0.12))
        Next
    End Sub

    Private Sub DrawWave(g As Graphics, area As Rectangle, data() As Byte, c As Color)
        Dim perSecond = Pcm.Rate / CDbl(Pcm.PeakBlock)
        Dim mid = area.Y + area.Height / 2.0
        Dim half = (area.Height - Dip(8)) / 2.0
        Dim top As Double = Math.Max(24, CInt(_peaks.Highest))
        Using b As New SolidBrush(c)
            Dim bar = Math.Max(2, Dip(2)), stride = bar + Math.Max(1, Dip(1))
            For x = 0 To area.Width - bar Step stride
                Dim a = CInt(Math.Floor((_from + (_to - _from) * x / area.Width) * perSecond))
                Dim z = CInt(Math.Ceiling((_from + (_to - _from) * (x + stride) / area.Width) * perSecond))
                Dim m = 0
                For i = Math.Max(0, a) To Math.Min(data.Length, Math.Max(z, a + 1)) - 1
                    If data(i) > m Then m = data(i)
                Next
                Dim h = Math.Max(0.5, half * Math.Pow(m / top, 0.8))
                g.FillRectangle(b, CSng(area.X + x), CSng(mid - h), bar, CSng(h * 2))
            Next
        End Using
    End Sub

    Private Sub DrawLive(g As Graphics)
        Dim hw = HeadWidth()
        Dim wave = New Rectangle(hw, 0, WaveWidth(), Lane(_rows.Last()).Bottom)
        ' loop
        If _engine.LoopEnd > _engine.LoopStart Then
            Dim x0 = Math.Max(hw, XOf(_engine.LoopStart / Pcm.Rate)), x1 = Math.Min(wave.Right, XOf(_engine.LoopEnd / Pcm.Rate))
            If x1 > x0 Then
                Dim c = If(_engine.LoopOn, Theme.Accent, Theme.Dim_)
                Using b As New SolidBrush(Color.FromArgb(If(_engine.LoopOn, 40, 18), c)), edge As New SolidBrush(c)
                    g.FillRectangle(b, x0, 0, x1 - x0, wave.Bottom)
                    g.FillRectangle(edge, x0, 0, x1 - x0, Dip(3))
                    g.FillRectangle(edge, x0, 0, Dip(2), wave.Bottom)
                    g.FillRectangle(edge, x1 - Dip(2), 0, Dip(2), wave.Bottom)
                End Using
            End If
        End If
        ' selection
        If _editing AndAlso Chosen IsNot Nothing AndAlso Chosen.Length = 0 Then
            Dim xc = XOf(Chosen.From / Pcm.Rate)
            If xc >= hw AndAlso xc <= wave.Right Then
                Using b As New SolidBrush(Theme.Accent)
                    For Each k In Chosen.Tracks
                        If _rows.Contains(k) Then g.FillRectangle(b, xc - Dip(1), Lane(k).Y + Dip(3), Dip(3), Lane(k).Height - Dip(6))
                    Next
                End Using
            End If
        End If
        If _editing AndAlso Chosen IsNot Nothing AndAlso Chosen.Length > 0 Then
            Dim x0 = Math.Max(hw, XOf(Chosen.From / Pcm.Rate)), x1 = Math.Min(wave.Right, XOf(Chosen.UpTo / Pcm.Rate))
            If x1 > x0 Then
                Using b As New SolidBrush(Color.FromArgb(If(Theme.Dark, 60, 50), Theme.Ink)), edge As New SolidBrush(Theme.Ink)
                    For Each k In Chosen.Tracks
                        If Not _rows.Contains(k) Then Continue For
                        Dim l = Lane(k)
                        g.FillRectangle(b, x0, l.Y + Dip(3), x1 - x0, l.Height - Dip(6))
                        g.FillRectangle(edge, x0, l.Y + Dip(3), Dip(1), l.Height - Dip(6))
                        g.FillRectangle(edge, x1 - Dip(1), l.Y + Dip(3), Dip(1), l.Height - Dip(6))
                    Next
                End Using
            End If
        End If
        ' lane controls
        For Each k In _rows
            Dim l = Lane(k)
            Dim st = _engine.State
            Dim col = Theme.StemColor(k)
            Dim audible = st.Gain(k) > 0
            Dim y1 = l.Y + LineOne(l)
            Theme.Fill(g, New Rectangle(Dip(8), l.Y + Dip(6), Dip(4), l.Height - Dip(12)), Dip(2), If(audible, col, Theme.Hover))
            Icons.Draw(g, _song.TrackIcon(k), New Rectangle(Dip(18), y1, Dip(22), Dip(22)), If(audible, col, Theme.Dim_))
            Theme.Text(g, _song.TrackName(k), Theme.F(If(OneLine(l), 8.5F, 10), True), New Rectangle(Dip(46), y1, If(OneLine(l), Dip(74), hw - Dip(If(k = Stems.Recording, 150, 126))), Dip(22)), If(audible, Theme.Ink, Theme.Dim_), LeftText)
            Toggle(g, MuteRect(k), "M", st.Mute(k), Theme.Danger, _hotLane = k AndAlso _hotPart = Part.Mute)
            Toggle(g, SoloRect(k), "S", st.Solo(k), If(Theme.Dark, Color.FromArgb(255, 200, 60), Color.FromArgb(200, 130, 0)), _hotLane = k AndAlso _hotPart = Part.Solo)
            If k = Stems.Recording Then Icons.Draw(g, "trash", Rectangle.Inflate(RemoveRect(k), -Dip(2), -Dip(2)), If(_hotLane = k AndAlso _hotPart = Part.Remove, Theme.Danger, Theme.Dim_))
            ' volume, with the current level inside
            Dim v = VolumeRect(k)
            Dim bar = New Rectangle(v.X, v.Y + v.Height \ 2 - Dip(3), v.Width, Dip(6))
            Theme.Fill(g, bar, Dip(3), Theme.Hover)
            Dim px = CInt(v.Width * st.Volume(k) / 1.5)
            Theme.Fill(g, New Rectangle(bar.X, bar.Y, px, bar.Height), Dip(3), Theme.Mix(If(audible, col, Theme.Dim_), Theme.Back, 0.55))
            Dim lv = CInt(v.Width * Math.Min(1, Math.Sqrt(_level(k))))
            If lv > Dip(3) Then Theme.Fill(g, New Rectangle(bar.X, bar.Y, lv, bar.Height), Dip(3), col)
            Dim old = g.SmoothingMode
            g.SmoothingMode = SmoothingMode.AntiAlias
            Using b As New SolidBrush(If(Theme.Dark, Color.White, Theme.Ink))
                g.FillEllipse(b, bar.X + px - Dip(6), v.Y + v.Height \ 2 - Dip(6), Dip(12), Dip(12))
            End Using
            g.SmoothingMode = old
            ' pan
            Dim p = PanRect(k)
            If p.IsEmpty Then Continue For
            Dim pc = p.X + p.Width \ 2, py = p.Y + p.Height \ 2
            Theme.Fill(g, New Rectangle(p.X, py - Dip(1), p.Width, Dip(3)), Dip(1), Theme.Hover)
            Theme.Fill(g, New Rectangle(pc - Dip(1), py - Dip(4), Dip(2), Dip(9)), 0, Theme.Dim_)
            Dim pp = pc + CInt((p.Width \ 2 - Dip(5)) * st.Pan(k))
            Theme.Fill(g, New Rectangle(pp - Dip(4), py - Dip(4), Dip(9), Dip(9)), Dip(4), If(st.Pan(k) = 0, Theme.Dim_, col))
        Next
        ' play position
        Dim xp = XOf(_pos)
        If xp >= hw AndAlso xp <= wave.Right Then
            Using b As New SolidBrush(Theme.Ink)
                g.FillRectangle(b, xp - Dip(1), 0, Math.Max(2, Dip(2)), wave.Bottom)
                g.SmoothingMode = SmoothingMode.AntiAlias
                g.FillPolygon(b, {New Point(xp - Dip(6), 0), New Point(xp + Dip(6), 0), New Point(xp, Dip(9))})
                g.SmoothingMode = SmoothingMode.Default
            End Using
        End If
    End Sub

    Private Shared Sub Toggle(g As Graphics, r As Rectangle, t As String, isOn As Boolean, c As Color, hot As Boolean)
        Theme.Fill(g, r, Dip(5), If(isOn, c, If(hot, Theme.Hover, Theme.Raised)))
        Theme.Text(g, t, Theme.F(8.5F, True), r, If(isOn, If(t = "S" AndAlso Theme.Dark, Color.Black, Color.White), Theme.Dim_), CenterText)
    End Sub

    ' ---------- mouse ----------

    Private Function Find(p As Point, ByRef laneNo As Integer) As Part
        laneNo = -1
        If _song Is Nothing Then Return Part.None
        If ModeRect().Contains(p) Then Return Part.ChordMode
        If p.Y < TopHeight() Then Return If(p.X < HeadWidth(), Part.None, If(p.Y >= RulerHeight() AndAlso p.Y < RulerHeight() + Dip(26), Part.Chord, Part.Ruler))
        For Each k In _rows
            If Not Lane(k).Contains(p) Then Continue For
            laneNo = k
            If MuteRect(k).Contains(p) Then Return Part.Mute
            If SoloRect(k).Contains(p) Then Return Part.Solo
            If RemoveRect(k).Contains(p) Then Return Part.Remove
            If Rectangle.Inflate(VolumeRect(k), Dip(6), Dip(2)).Contains(p) Then Return Part.Volume
            If Not PanRect(k).IsEmpty AndAlso Rectangle.Inflate(PanRect(k), Dip(4), Dip(2)).Contains(p) Then Return Part.Pan
            Return If(p.X >= HeadWidth(), Part.Wave, Part.None)
        Next
        Return Part.None
    End Function

    Public Function HintAt(p As Point) As String
        Dim k As Integer
        Select Case Find(p, k)
            Case Part.ChordMode : Return Lang.T("Απλές: μόνο ματζόρε και μινόρε. Πλήρεις: και 7, sus, dim και άλλο μπάσο.", "Simple: only major and minor. Full: also 7, sus, dim and other bass notes.")
            Case Part.Chord : Return Lang.T("Κλικ για αλλαγή της συγχορδίας", "Click to change the chord") & If(_editing, Lang.T(" (δεξί κλικ)", " (right-click)"), "")
            Case Part.Mute : Return Lang.T("Σίγαση", "Mute") & $" ({_rows.IndexOf(k) + 1})"
            Case Part.Solo : Return Lang.T("Μόνο αυτό", "Solo") & $" (Shift+{_rows.IndexOf(k) + 1})"
            Case Part.Remove : Return Lang.T("Διαγραφή της ηχογράφησης", "Delete the recording")
            Case Part.Volume : Return Lang.T("Ένταση: ", "Volume: ") & CInt(_engine.State.Volume(k) * 100) & "%"
            Case Part.Pan
                Dim v = CInt(_engine.State.Pan(k) * 100)
                Return Lang.T("Αριστερά / δεξιά: ", "Left / right: ") & If(v = 0, Lang.T("κέντρο", "centre"), If(v < 0, Lang.T("Α ", "L ") & -v, Lang.T("Δ ", "R ") & v))
            Case Else : Return ""
        End Select
    End Function

    Private Sub Follow(p As Point)
        Dim st = _engine.State
        Select Case _dragPart
            Case Part.Volume
                Dim r = VolumeRect(_dragLane)
                Dim v = Math.Clamp((p.X - r.X) / CSng(r.Width) * 1.5F, 0F, 1.5F)
                If Math.Abs(v - 1) < 0.035F Then v = 1
                Dim was = st.Volume(_dragLane) > 0
                st.Volume(_dragLane) = v
                If was <> (v > 0) Then Redraw() Else Invalidate()
            Case Part.Pan
                Dim r = PanRect(_dragLane)
                Dim v = Math.Clamp((p.X - r.X - r.Width / 2.0F) / (r.Width / 2.0F - Dip(5)), -1.0F, 1.0F)
                If Math.Abs(v) < 0.12F Then v = 0
                st.Pan(_dragLane) = v
                Invalidate()
            Case Part.Wave, Part.Ruler
                If _editing Then
                    SelectTo(p)
                    Return
                End If
                If _dragPart = Part.Wave Then
                    RaiseEvent SeekTo(Me, SecondsAt(p.X))
                    Return
                End If
                Dim t = SecondsAt(p.X)
                If Math.Abs(XOf(t) - XOf(_dragStart)) > Dip(5) Then
                    Dim a = Snap(Math.Min(t, _dragStart)), b = Snap(Math.Max(t, _dragStart))
                    If b - a >= 0.25 Then
                        _engine.LoopOn = False
                        _engine.LoopStart = CLng(a * Pcm.Rate)
                        _engine.LoopEnd = CLng(b * Pcm.Rate)
                        Invalidate()
                    End If
                End If
        End Select
    End Sub

    Private Sub SelectTo(p As Point)
        Dim t = SecondsAt(p.X)
        ' a hand is never perfectly still during a click
        If Not HasLength() AndAlso Math.Abs(XOf(t) - XOf(_dragStart)) <= Dip(6) Then Return
        Dim free = (ModifierKeys And Keys.Alt) <> 0
        Dim a = Math.Min(t, _dragStart), b = Math.Max(t, _dragStart)
        If Not free AndAlso _to - _from > 12 Then a = Snap(a) : b = Snap(b)
        Dim sel As New Selection With {.From = CLng(a * Pcm.Rate), .UpTo = CLng(b * Pcm.Rate)}
        If _dragPart = Part.Ruler Then
            sel.Tracks = _rows.ToList()
        Else
            ' the next track joins only when the mouse is well inside it, not when it slips over the edge
            Dim edge = CInt(LaneHeight() * 0.35)
            Dim home = Lane(_dragLane0)
            Dim y = If(p.Y > home.Bottom, Math.Max(home.Bottom - 1, p.Y - edge), If(p.Y < home.Y, Math.Min(home.Y, p.Y + edge), p.Y))
            Dim row = Math.Clamp((y - TopHeight()) \ LaneHeight(), 0, _rows.Count - 1), row0 = Math.Max(0, _rows.IndexOf(_dragLane0))
            sel.Tracks = _rows.Skip(Math.Min(row, row0)).Take(Math.Abs(row - row0) + 1).ToList()
        End If
        Chosen = sel
        Invalidate()
        RaiseEvent SelectionChanged(Me, EventArgs.Empty)
    End Sub

    Private Function HasLength() As Boolean
        Return Chosen IsNot Nothing AndAlso Chosen.Length > 0
    End Function

    ''' <summary>Moves the visible part so that the selection can be seen.</summary>
    Public Sub ShowChosen()
        If _song Is Nothing OrElse Chosen Is Nothing Then Return
        Dim a = Chosen.From / Pcm.Rate, b = Chosen.UpTo / Pcm.Rate, span = _to - _from
        If a < _from OrElse b > _to Then SetRange(a - Math.Max(0, (span - (b - a)) / 2), Math.Max(span, (b - a) * 1.2))
    End Sub

    ''' <summary>The middle of a track at a moment, in pixels. For the self-test.</summary>
    Friend Function PointAt(track As Integer, seconds As Double) As Point
        Dim l = Lane(track)
        Return New Point(XOf(seconds), l.Y + l.Height \ 2)
    End Function

    Friend Function ChordPoint(seconds As Double) As Point
        Return New Point(XOf(seconds), RulerHeight() + Dip(12))
    End Function

    Friend Function ModePoint() As Point
        Dim r = ModeRect()
        Return New Point(r.X + r.Width \ 2, r.Y + r.Height \ 2)
    End Function

    Public Event MenuWanted As EventHandler(Of Point)

    Public Sub SetChosen(sel As Selection)
        Chosen = sel
        Invalidate()
        RaiseEvent SelectionChanged(Me, EventArgs.Empty)
    End Sub

    ''' <summary>The nearest beat, if there is one close by.</summary>
    Private Function Snap(t As Double) As Double
        Dim near = _song.Analysis.Beats.OrderBy(Function(b) Math.Abs(b - t)).FirstOrDefault(-1)
        Return If(near >= 0 AndAlso Math.Abs(XOf(near) - XOf(t)) < Dip(14), near, t)
    End Function

    Protected Overrides Sub OnMouseDown(e As MouseEventArgs)
        MyBase.OnMouseDown(e)
        If _song Is Nothing Then Return
        Dim k As Integer
        Dim hit = Find(e.Location, k)
        If hit = Part.ChordMode Then
            If e.Button = MouseButtons.Left Then
                FullChords = Not FullChords
                Redraw()
                RaiseEvent ChordModeChanged(Me, EventArgs.Empty)
            End If
            Return
        End If
        If hit = Part.Chord Then
            If e.Button = MouseButtons.Right Then
                AskChord(e.Location)
                Return
            End If
            ' dragging over the chords does the same as on the ruler
            hit = Part.Ruler
            _onChord = Not _editing
        Else
            _onChord = False
        End If
        If e.Button = MouseButtons.Right AndAlso _editing AndAlso (hit = Part.Wave OrElse hit = Part.Ruler) Then
            ' a right-click inside the selection keeps it, elsewhere it first puts the cursor there
            Dim t = CLng(SecondsAt(e.X) * Pcm.Rate)
            Dim inside = HasLength() AndAlso t >= Chosen.From AndAlso t <= Chosen.UpTo AndAlso (k < 0 OrElse Chosen.Tracks.Contains(k))
            If Not inside Then SetChosen(New Selection With {.From = t, .UpTo = t, .Tracks = If(hit = Part.Ruler, _rows.ToList(), New List(Of Integer) From {k})})
            RaiseEvent MenuWanted(Me, e.Location)
            Return
        End If
        If e.Button <> MouseButtons.Left Then Return
        Dim st = _engine.State
        Select Case hit
            Case Part.Mute
                st.Mute(k) = Not st.Mute(k)
                Changed_()
            Case Part.Solo
                st.Solo(k) = Not st.Solo(k)
                Changed_()
            Case Part.Remove
                RaiseEvent DeleteRecording(Me, EventArgs.Empty)
            Case Part.Volume, Part.Pan
                If e.Clicks = 2 Then
                    If hit = Part.Volume Then st.Volume(k) = 1 Else st.Pan(k) = 0
                    Changed_()
                    Return
                End If
                _dragPart = hit : _dragLane = k
                Follow(e.Location)
            Case Part.Wave, Part.Ruler
                If _editing Then
                    If e.Clicks = 2 Then
                        SetChosen(New Selection With {.From = 0, .UpTo = _engine.Frames, .Tracks = If(hit = Part.Ruler, _rows.ToList(), New List(Of Integer) From {k})})
                        Return
                    End If
                    ' Shift moves the nearer end of the selection
                    If (ModifierKeys And Keys.Shift) <> 0 AndAlso Chosen IsNot Nothing AndAlso Chosen.Length > 0 Then
                        Dim t = CLng(SecondsAt(e.X) * Pcm.Rate)
                        Dim near = Math.Abs(t - Chosen.From) < Math.Abs(t - Chosen.UpTo)
                        Dim fixedEnd = If(near, Chosen.UpTo, Chosen.From)
                        If t <> fixedEnd Then SetChosen(New Selection With {.From = Math.Min(t, fixedEnd), .UpTo = Math.Max(t, fixedEnd), .Tracks = Chosen.Tracks.ToList()})
                        Return
                    End If
                    _dragPart = hit
                    _dragLane0 = Math.Max(0, k)
                    _dragStart = SecondsAt(e.X)
                    ' a click only puts the cursor on this track; where a paste goes
                    SetChosen(New Selection With {.From = CLng(_dragStart * Pcm.Rate), .UpTo = CLng(_dragStart * Pcm.Rate), .Tracks = If(hit = Part.Ruler, _rows.ToList(), New List(Of Integer) From {k})})
                    RaiseEvent SeekTo(Me, _dragStart)
                    Return
                End If
                _dragPart = hit
                _dragStart = SecondsAt(e.X)
                If hit = Part.Wave Then Follow(e.Location)
        End Select
    End Sub

    Private Sub Changed_()
        Redraw()
        RaiseEvent MixChanged(Me, EventArgs.Empty)
    End Sub

    Protected Overrides Sub OnMouseMove(e As MouseEventArgs)
        MyBase.OnMouseMove(e)
        If _song Is Nothing Then Return
        If _dragPart <> Part.None Then
            Follow(e.Location)
            Return
        End If
        Dim k As Integer
        Dim h = Find(e.Location, k)
        If h <> _hotPart OrElse k <> _hotLane Then
            _hotPart = h : _hotLane = k
            Cursor = If(h = Part.None, Cursors.Default, If(h = Part.Wave OrElse h = Part.Ruler, Cursors.IBeam, Cursors.Hand))
            Invalidate()
        End If
    End Sub

    Protected Overrides Sub OnMouseUp(e As MouseEventArgs)
        MyBase.OnMouseUp(e)
        Dim was = _dragPart
        _dragPart = Part.None
        If was = Part.Volume OrElse was = Part.Pan Then Changed_()
        If was = Part.Ruler AndAlso Not _editing Then
            If Math.Abs(XOf(SecondsAt(e.X)) - XOf(_dragStart)) <= Dip(5) Then
                RaiseEvent SeekTo(Me, _dragStart)
                If _onChord AndAlso e.Button = MouseButtons.Left Then AskChord(e.Location)
            Else
                _engine.LoopOn = _engine.LoopEnd > _engine.LoopStart
                RaiseEvent LoopDrawn(Me, EventArgs.Empty)
            End If
        End If
    End Sub

    Protected Overrides Sub OnMouseLeave(e As EventArgs)
        MyBase.OnMouseLeave(e)
        _hotPart = Part.None : _hotLane = -1
        Invalidate()
    End Sub

    Protected Overrides Sub OnMouseWheel(e As MouseEventArgs)
        MyBase.OnMouseWheel(e)
        If _song Is Nothing OrElse e.X < HeadWidth() Then Return
        Dim span = _to - _from
        If (ModifierKeys And Keys.Shift) <> 0 Then
            SetRange(_from - Math.Sign(e.Delta) * span * 0.15, span)
        Else
            Dim t = SecondsAt(e.X)
            Dim n = Math.Clamp(span * If(e.Delta > 0, 0.8, 1.25), Math.Min(4, _song.Seconds), _song.Seconds)
            SetRange(t - (t - _from) * n / span, n)
        End If
    End Sub

    Protected Overrides Sub Dispose(disposing As Boolean)
        If disposing Then
            _cache?.Dispose()
            _context?.Dispose()
        End If
        MyBase.Dispose(disposing)
    End Sub
End Class
