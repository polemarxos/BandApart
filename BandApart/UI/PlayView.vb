Imports System.Drawing
Imports System.Drawing.Drawing2D
Imports System.Windows.Forms

''' <summary>For playing along: the chord of now and the next ones with pictures, the words, and the parts of the song.</summary>
Public Class PlayView
    Inherits Control

    Private _song As Song, _engine As MixEngine
    Private _chords As New List(Of ChordSpan)
    Private _shift As Integer, _full As Boolean, _capo As Integer, _piano As Boolean
    Private _pos As Double, _count As Integer
    Private _hot As Integer = -1

    Public Event SeekTo As EventHandler(Of Double)
    ''' <summary>A part was double-clicked: play it again and again.</summary>
    Public Event LoopPart As EventHandler(Of Integer)
    Public Event PartMenu As EventHandler(Of Integer)

    Public Sub New()
        SetStyle(ControlStyles.UserPaint Or ControlStyles.AllPaintingInWmPaint Or ControlStyles.OptimizedDoubleBuffer Or ControlStyles.ResizeRedraw, True)
        SetStyle(ControlStyles.Selectable, False)
    End Sub

    Public Sub Open(song As Song, engine As MixEngine)
        _song = song
        _engine = engine
        _pos = 0
        _count = 0
        If song Is Nothing Then _chords = New List(Of ChordSpan)
        Invalidate()
    End Sub

    ''' <summary>The chords are shown as they are held: with a capo they sound higher.</summary>
    Public Sub Configure(shift As Integer, full As Boolean, capo As Integer, piano As Boolean)
        _shift = shift : _full = full : _capo = If(piano, 0, capo) : _piano = piano
        If _song IsNot Nothing Then _chords = Analyzer.Shown(_song.Analysis, shift - _capo, full)
        Invalidate()
    End Sub

    Public Sub Tick(seconds As Double, counting As Integer)
        If _song Is Nothing OrElse (seconds = _pos AndAlso counting = _count) Then Return
        _pos = seconds
        _count = counting
        Invalidate()
    End Sub

    Private Function Upcoming() As Integer
        For i = 0 To _chords.Count - 1
            If _chords(i).Finish > _pos + 0.02 Then Return i
        Next
        Return _chords.Count
    End Function

    ' ---------- drawing ----------

    Private Function PartsTop() As Integer
        Return Height - Dip(66)
    End Function

    Private Function PartRect(i As Integer) As Rectangle
        Dim p = _song.Analysis.Parts(i), w = Width - Dip(40), all = Math.Max(1, _song.Seconds)
        Dim x0 = Dip(20) + CInt(w * p.Start / all), x1 = Dip(20) + CInt(w * Math.Min(p.Finish, all) / all)
        Return New Rectangle(x0, PartsTop() + Dip(20), Math.Max(2, x1 - x0 - Dip(2)), Dip(34))
    End Function

    Public Shared Function PartColor(kind As String) As Color
        Select Case kind
            Case "chorus" : Return Theme.StemColor(0)
            Case "verse" : Return Theme.StemColor(4)
            Case "bridge" : Return Theme.StemColor(1)
            Case "solo" : Return Theme.StemColor(3)
            Case Else : Return Theme.StemColor(5)
        End Select
    End Function

    Protected Overrides Sub OnPaint(e As PaintEventArgs)
        Dim g = e.Graphics
        g.Clear(Theme.Back)
        If _song Is Nothing Then Return
        Dim words = Dip(76)
        Dim area = New Rectangle(Dip(20), Dip(6), Width - Dip(40), PartsTop() - words - Dip(14))
        DrawChords(g, area)
        DrawWords(g, New Rectangle(Dip(20), area.Bottom + Dip(4), Width - Dip(40), words))
        DrawParts(g)
    End Sub

    Private Sub DrawChords(g As Graphics, area As Rectangle)
        If _chords.Count = 0 Then
            Theme.Text(g, Lang.T("Δεν βρέθηκαν συγχορδίες σε αυτό το τραγούδι.", "No chords were found in this song."), Theme.F(12), area, Theme.Dim_, CenterText)
            Return
        End If
        Dim i = Upcoming()
        Dim big = Math.Min(CInt(area.Width * 0.36), CInt(area.Height * 1.1))
        Dim now = New Rectangle(area.X, area.Y, big, area.Height)
        Theme.Fill(g, now, Dip(12), Theme.Panel)
        Dim c = If(i < _chords.Count, _chords(i), Nothing)
        Dim playing = c IsNot Nothing AndAlso c.Start <= _pos + 0.02
        If _count > 0 Then
            Theme.Text(g, _count.ToString(), Theme.F(64, True), now, Theme.Accent, CenterText)
        ElseIf playing Then
            Theme.Border(g, now, Dip(12), Theme.Accent)
            Card(g, New Rectangle(now.X, now.Y, now.Width, now.Height - If(_capo > 0, Dip(10), 0)), c.Name, 30, True)
            If _capo > 0 Then Theme.Text(g, Lang.T("με το καπό ακούγεται ", "with the capo it sounds as ") & Analyzer.Transpose(c.Name, _capo), Theme.F(9), New Rectangle(now.X, now.Bottom - Dip(36), now.Width, Dip(18)), Theme.Dim_, CenterText)
            ' how long it still sounds
            Dim part = Math.Clamp((_pos - c.Start) / Math.Max(0.1, c.Finish - c.Start), 0, 1)
            Dim bar = New Rectangle(now.X + Dip(16), now.Bottom - Dip(14), now.Width - Dip(32), Dip(5))
            Theme.Fill(g, bar, Dip(2), Theme.Hover)
            Theme.Fill(g, New Rectangle(bar.X, bar.Y, CInt(bar.Width * part), bar.Height), Dip(2), Theme.Accent)
        Else
            Theme.Text(g, "–", Theme.F(30, True), now, Theme.Dim_, CenterText)
        End If
        ' the next ones
        Dim x = now.Right + Dip(12)
        Dim w = Math.Max(Dip(104), (area.Right - x - Dip(24)) \ Math.Max(1, Math.Min(4, (area.Right - x) \ Dip(120))))
        Dim n = i + If(playing AndAlso _count = 0, 1, 0)
        Dim h = CInt(area.Height * 0.82), first = True
        While x + w <= area.Right + Dip(2) AndAlso n < _chords.Count
            Dim r = New Rectangle(x, area.Y + (area.Height - h) \ 2, w - Dip(8), h)
            Theme.Fill(g, r, Dip(10), Theme.Mix(Theme.Panel, Theme.Back, If(first, 0.0, 0.45)))
            Card(g, r, _chords(n).Name, If(first, 18, 15), first)
            Dim wait = _chords(n).Start - _pos
            If first AndAlso wait > 0 AndAlso wait < 60 Then Theme.Text(g, Lang.T("σε ", "in ") & Math.Ceiling(wait / _engine.Speed) & Lang.T(" δ.", " s"), Theme.F(8.5F), New Rectangle(r.X, r.Bottom - Dip(22), r.Width, Dip(18)), Theme.Dim_, CenterText)
            x += w
            n += 1
            first = False
        End While
    End Sub

    Private Sub Card(g As Graphics, r As Rectangle, name As String, size As Single, strong As Boolean)
        Dim head = Dip(size * 1.9)
        Dim f = Theme.F(size, True)
        While size > 9 AndAlso TextWidth(name, f) > r.Width - Dip(16)
            size -= 1
            f = Theme.F(size, True)
        End While
        Theme.Text(g, name, f, New Rectangle(r.X, r.Y + Dip(6), r.Width, head), If(strong, Theme.Ink, Theme.Dim_), CenterText)
        Dim body = New Rectangle(r.X + Dip(12), r.Y + head + Dip(10), r.Width - Dip(24), r.Height - head - Dip(38))
        If body.Height < Dip(50) OrElse body.Width < Dip(50) Then Return
        If _piano Then DrawKeys(g, body, name, strong) Else DrawFrets(g, body, name, strong)
    End Sub

    ''' <summary>A guitar neck from above: strings from low E on the left to high E on the right.</summary>
    Public Shared Sub DrawFrets(g As Graphics, area As Rectangle, chord As String, strong As Boolean)
        Dim frets = Shapes.Guitar(chord)
        If frets Is Nothing Then Return
        Dim held = frets.Where(Function(x) x > 0).ToList()
        Dim low = If(held.Count = 0 OrElse held.Max() <= 4, 1, held.Min())
        Dim rows = Math.Max(4, If(held.Count = 0, 1, held.Max()) - low + 1)
        Dim label = If(low > 1, Dip(26), 0)
        Dim top = Dip(16)
        Dim cell = Math.Min((area.Width - label) / 6.2, (area.Height - top) / (rows * 1.15 + 0.2))
        Dim gapX = CSng(cell), gapY = CSng(cell * 1.15)
        Dim x0 = area.X + label + (area.Width - label - gapX * 5) / 2.0F, y0 = area.Y + top + (area.Height - top - gapY * rows) / 2.0F
        Dim ink = If(strong, Theme.Ink, Theme.Dim_), soft = Theme.Mix(Theme.Dim_, Theme.Panel, 0.35)
        Dim old = g.SmoothingMode
        g.SmoothingMode = SmoothingMode.AntiAlias
        Using thin As New Pen(soft, Dip(1)), thick As New Pen(ink, Dip(4)), dot As New SolidBrush(If(strong, Theme.Accent, Theme.Mix(Theme.Accent, Theme.Panel, 0.35))), ring As New Pen(Theme.Dim_, Dip(1.4))
            For i = 0 To 5 : g.DrawLine(thin, x0 + i * gapX, y0, x0 + i * gapX, y0 + rows * gapY) : Next
            For i = 0 To rows : g.DrawLine(thin, x0, y0 + i * gapY, x0 + 5 * gapX, y0 + i * gapY) : Next
            If low = 1 Then g.DrawLine(thick, x0 - Dip(1), y0, x0 + 5 * gapX + Dip(1), y0)
            Dim radius = gapX * 0.36F
            ' one finger over several strings
            Dim least = If(held.Count = 0, 0, held.Min())
            Dim atLeast = Enumerable.Range(0, 6).Where(Function(i) frets(i) = least AndAlso least > 0).ToList()
            If atLeast.Count > 1 AndAlso held.Count > 4 AndAlso Not frets.Contains(0) Then
                Dim y = y0 + (least - low + 0.5F) * gapY
                Using bar As New Pen(dot.Color, radius * 2) With {.StartCap = LineCap.Round, .EndCap = LineCap.Round}
                    g.DrawLine(bar, x0 + atLeast.First() * gapX, y, x0 + atLeast.Last() * gapX, y)
                End Using
            End If
            For i = 0 To 5
                Dim x = x0 + i * gapX
                If frets(i) > 0 Then
                    Dim y = y0 + (frets(i) - low + 0.5F) * gapY
                    g.FillEllipse(dot, x - radius, y - radius, radius * 2, radius * 2)
                Else
                    Dim s = Math.Min(Dip(4), gapX * 0.24F), y = y0 - Dip(9)
                    If frets(i) = 0 Then
                        g.DrawEllipse(ring, x - s, y - s, s * 2, s * 2)
                    Else
                        g.DrawLine(ring, x - s, y - s, x + s, y + s)
                        g.DrawLine(ring, x - s, y + s, x + s, y - s)
                    End If
                End If
            Next
        End Using
        g.SmoothingMode = old
        If low > 1 Then Theme.Text(g, low.ToString(), Theme.F(10, True), New Rectangle(CInt(x0) - Dip(30), CInt(y0), Dip(20), CInt(gapY)), Theme.Dim_, RightText)
    End Sub

    Public Shared Sub DrawKeys(g As Graphics, area As Rectangle, chord As String, strong As Boolean)
        Dim on_ = Shapes.Piano(chord)
        Dim octaves = If(on_.Length > 0 AndAlso on_.Max() >= 24, 3, 2)
        Dim n = octaves * 7
        Dim w = CSng(area.Width / n), h = CSng(Math.Min(area.Height, w * 5.2)), y = area.Y + (area.Height - h) / 2
        Dim tone = If(strong, Theme.Accent, Theme.Mix(Theme.Accent, Theme.Panel, 0.35))
        Dim whites = {0, 2, 4, 5, 7, 9, 11}, blacks = {(1, 1), (3, 2), (6, 4), (8, 5), (10, 6)}
        Using light As New SolidBrush(If(Theme.Dark, Color.FromArgb(222, 226, 234), Color.White)), dark As New SolidBrush(Color.FromArgb(28, 32, 42)), hit As New SolidBrush(tone), edge As New Pen(Color.FromArgb(110, 120, 140))
            For i = 0 To n - 1
                Dim r = New RectangleF(area.X + i * w, y, w, h)
                g.FillRectangle(If(on_.Contains((i \ 7) * 12 + whites(i Mod 7)), hit, light), r)
                g.DrawRectangle(edge, r.X, r.Y, r.Width, r.Height)
            Next
            For o = 0 To octaves - 1
                For Each b In blacks
                    Dim r = New RectangleF(area.X + (o * 7 + b.Item2) * w - w * 0.3F, y, w * 0.6F, h * 0.62F)
                    g.FillRectangle(dark, r)
                    If on_.Contains(o * 12 + b.Item1) Then g.FillRectangle(hit, r.X + w * 0.08F, r.Y, r.Width - w * 0.16F, r.Height - w * 0.1F)
                Next
            Next
        End Using
    End Sub

    Private Sub DrawWords(g As Graphics, r As Rectangle)
        Dim lines = _song.Lyrics
        If lines.Count = 0 Then
            Theme.Text(g, Lang.T("Με στίχους θα φαίνονται και τα λόγια εδώ (καρτέλα «Στίχοι»).", "With lyrics the words appear here too (""Lyrics"" tab)."), Theme.F(9.5F), r, Theme.Dim_, CenterText)
            Return
        End If
        Dim cur = lines.FindLastIndex(Function(l) l.Start - 0.3 <= _pos)
        Dim half = r.Height \ 2
        Dim show = Sub(i As Integer, top As Integer, size As Single, c As Color)
                       If i < 0 OrElse i >= lines.Count Then Return
                       Dim text = lines(i).Text(), f = Theme.F(size, True)
                       While size > 8 AndAlso TextWidth(text, f) > r.Width
                           size -= 1
                           f = Theme.F(size, True)
                       End While
                       Theme.Text(g, text, f, New Rectangle(r.X, top, r.Width, half), c, CenterText)
                   End Sub
        show(cur, r.Y, 16, Theme.Ink)
        show(cur + 1, r.Y + half, 12, Theme.Dim_)
    End Sub

    Private Sub DrawParts(g As Graphics)
        Dim parts = _song.Analysis.Parts
        Dim y = PartsTop()
        Dim hint = If(parts.Count = 0, Lang.T("Δεν βρέθηκαν μέρη (κουπλέ, ρεφρέν).", "No parts were found (verse, chorus)."), Lang.T("Κλικ: πήγαινε εκεί  ·  Διπλό κλικ: επανάληψη  ·  Δεξί κλικ: όνομα", "Click: go there  ·  Double-click: loop  ·  Right-click: name"))
        Theme.Text(g, hint, Theme.F(8.5F), New Rectangle(Dip(20), y, Width - Dip(40), Dip(18)), Theme.Dim_, LeftText)
        For i = 0 To parts.Count - 1
            Dim r = PartRect(i), c = PartColor(parts(i).Kind)
            Dim now = _pos >= parts(i).Start AndAlso _pos < parts(i).Finish
            Theme.Fill(g, r, Dip(5), Theme.Mix(c, Theme.Back, If(now, 0.35, If(i = _hot, 0.55, 0.68))))
            Dim name = SongPart.Title(parts, i)
            If TextWidth(name, Theme.F(9, True)) > r.Width - Dip(6) Then name = SongPart.NameOf_(parts(i).Kind)
            ' too narrow for the word: the beginning of it, or nothing
            Dim full = name, left = name.Length
            While left > 0 AndAlso TextWidth(name, Theme.F(9, True)) > r.Width - Dip(4)
                left -= 1
                name = If(left < 2, "", full.Substring(0, left) & "…")
            End While
            Theme.Text(g, name, Theme.F(9, True), r, If(Theme.Dark, Color.White, Theme.Ink), CenterText)
        Next
        Dim bar = New Rectangle(Dip(20), y + Dip(20), Width - Dip(40), Dip(34))
        If parts.Count = 0 Then Theme.Fill(g, bar, Dip(5), Theme.Panel)
        If _engine.LoopOn AndAlso _engine.LoopEnd > _engine.LoopStart Then
            Dim a = bar.X + CInt(bar.Width * _engine.LoopStart / Pcm.Rate / _song.Seconds), b = bar.X + CInt(bar.Width * Math.Min(_song.Seconds, _engine.LoopEnd / Pcm.Rate) / _song.Seconds)
            Using p As New SolidBrush(Theme.Accent) : g.FillRectangle(p, a, bar.Bottom + Dip(2), Math.Max(2, b - a), Dip(3)) : End Using
        End If
        Dim x = bar.X + CInt(bar.Width * _pos / Math.Max(1, _song.Seconds))
        Using p As New SolidBrush(Theme.Ink) : g.FillRectangle(p, x - Dip(1), bar.Y - Dip(3), Math.Max(2, Dip(2)), bar.Height + Dip(6)) : End Using
    End Sub

    ' ---------- mouse ----------

    Private Function PartAt(p As Point) As Integer
        If _song Is Nothing Then Return -1
        For i = 0 To _song.Analysis.Parts.Count - 1
            If PartRect(i).Contains(p) Then Return i
        Next
        Return -1
    End Function

    ''' <summary>The middle of a part, for the self-test.</summary>
    Friend Function PartPoint(i As Integer) As Point
        Dim r = PartRect(i)
        Return New Point(r.X + r.Width \ 2, r.Y + r.Height \ 2)
    End Function

    Protected Overrides Sub OnMouseMove(e As MouseEventArgs)
        MyBase.OnMouseMove(e)
        Dim h = PartAt(e.Location)
        If h <> _hot Then _hot = h : Cursor = If(h >= 0, Cursors.Hand, Cursors.Default) : Invalidate()
    End Sub

    Protected Overrides Sub OnMouseLeave(e As EventArgs)
        MyBase.OnMouseLeave(e)
        _hot = -1
        Invalidate()
    End Sub

    Protected Overrides Sub OnMouseDown(e As MouseEventArgs)
        MyBase.OnMouseDown(e)
        Dim i = PartAt(e.Location)
        If i < 0 Then Return
        If e.Button = MouseButtons.Right Then
            RaiseEvent PartMenu(Me, i)
        ElseIf e.Button = MouseButtons.Left Then
            If e.Clicks = 2 Then RaiseEvent LoopPart(Me, i) Else RaiseEvent SeekTo(Me, _song.Analysis.Parts(i).Start)
        End If
    End Sub
End Class
