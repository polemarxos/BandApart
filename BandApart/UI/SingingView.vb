Imports System.Drawing
Imports System.Drawing.Drawing2D
Imports System.Windows.Forms

''' <summary>"How well did I sing?": the score, every line of the lyrics, and the singer's notes next to the user's.</summary>
Public Class SingingView
    Inherits Control

    Private _report As SingingReport
    Private _pos As Double
    Private _scroll As Integer, _hot As Integer = -1

    ''' <summary>A line was clicked: play it.</summary>
    Public Event PlayFrom As EventHandler(Of Double)

    Friend ReadOnly Property Score As Integer
        Get
            Return If(_report Is Nothing, -1, _report.Score)
        End Get
    End Property

    Public Sub New()
        SetStyle(ControlStyles.UserPaint Or ControlStyles.AllPaintingInWmPaint Or ControlStyles.OptimizedDoubleBuffer Or ControlStyles.ResizeRedraw, True)
        SetStyle(ControlStyles.Selectable, False)
    End Sub

    Public Sub Open(report As SingingReport)
        _report = report
        _scroll = 0
        _pos = 0
        If report IsNot Nothing Then
            ' open on the first part that was sung
            Dim i = Array.FindIndex(report.Mine, Function(v) Not Double.IsNaN(v))
            If i > 0 Then _pos = i * Singing.Step_
        End If
        Invalidate()
    End Sub

    Public Sub Tick(seconds As Double)
        If _report Is Nothing OrElse seconds = _pos OrElse (seconds = 0 AndAlso _pos > 0) Then Return
        _pos = seconds
        ' keep the line that plays in view
        Dim i = _report.Lines.FindLastIndex(Function(l) l.Start <= seconds)
        If i >= 0 AndAlso _hot < 0 Then
            Dim top = i * RowHeight()
            If top < _scroll Then _scroll = top
            If top + RowHeight() > _scroll + ListArea().Height Then _scroll = top + RowHeight() - ListArea().Height
        End If
        Invalidate()
    End Sub

    Private Shared Function RowHeight() As Integer
        Return Dip(34)
    End Function
    Private Function ChartHeight() As Integer
        Return Math.Clamp(CInt(Height * 0.32), Dip(110), Dip(220))
    End Function
    Private Function ListArea() As Rectangle
        Return New Rectangle(Dip(292), Dip(40), Math.Max(10, Width - Dip(312)), Math.Max(10, Height - ChartHeight() - Dip(76)))
    End Function

    Public Shared Function Tone(score As Integer) As Color
        If score < 0 Then Return Theme.Dim_
        If score >= 70 Then Return Theme.StemColor(3)
        If score >= 40 Then Return Theme.StemColor(1)
        Return Theme.StemColor(0)
    End Function

    Private Function Verdict() As String
        Dim s = _report.Score
        If _report.Joined < 0.02 Then Return Lang.T("Δεν σε άκουσα", "I did not hear you")
        If s >= 90 Then Return Lang.T("Εξαιρετικά!", "Excellent!")
        If s >= 75 Then Return Lang.T("Πολύ καλά!", "Very good!")
        If s >= 55 Then Return Lang.T("Καλά", "Good")
        If s >= 35 Then Return Lang.T("Θέλει λίγη εξάσκηση", "A little more practice")
        Return Lang.T("Πάμε άλλη μία!", "Let's try again!")
    End Function

    Private Function Advice() As String
        If _report.Joined < 0.02 Then Return Lang.T("Έλεγξε ότι το σωστό μικρόφωνο είναι επιλεγμένο στα Windows και δεν είναι σε σίγαση.", "Check that the right microphone is chosen in Windows and that it is not muted.")
        If _report.Leaning < -0.35 Then Return Lang.T("Τραγουδάς συνήθως λίγο πιο χαμηλά από τη νότα.", "You usually sing a little below the note.")
        If _report.Leaning > 0.35 Then Return Lang.T("Τραγουδάς συνήθως λίγο πιο ψηλά από τη νότα.", "You usually sing a little above the note.")
        If _report.Joined < 0.6 Then Return Lang.T("Κάποια κομμάτια έμειναν χωρίς τη φωνή σου.", "Some parts were left without your voice.")
        If _report.Notes < 0.5 Then Return Lang.T("Αν το τραγούδι είναι πολύ ψηλό ή χαμηλό, δοκίμασε «Ο τόνος μου» στην καρτέλα «Παίξε».", "If the song is too high or too low, try ""My key"" on the ""Play"" tab.")
        Return Lang.T("Κλικ σε έναν στίχο για να τον ακούσεις.", "Click a line to listen to it.")
    End Function

    Protected Overrides Sub OnPaint(e As PaintEventArgs)
        Dim g = e.Graphics
        g.Clear(Theme.Back)
        If _report Is Nothing Then Return
        DrawScore(g, New Rectangle(Dip(20), Dip(6), Dip(252), Height - ChartHeight() - Dip(42)))
        DrawLines(g)
        DrawChart(g, New Rectangle(Dip(20), Height - ChartHeight() - Dip(8), Width - Dip(40), ChartHeight()))
    End Sub

    Private Sub DrawScore(g As Graphics, r As Rectangle)
        Theme.Fill(g, r, Dip(12), Theme.Panel)
        Theme.Text(g, Lang.T("Πόσο καλά τραγούδησα;", "How well did I sing?"), Theme.F(11, True), New Rectangle(r.X, r.Y + Dip(8), r.Width, Dip(24)), Theme.Ink, CenterText)
        Dim below = Dip(142)                                   ' words, two bars and the advice
        Dim d = Math.Clamp(r.Height - below - Dip(44), Dip(56), Dip(150))
        Dim ring = New Rectangle(r.X + (r.Width - d) \ 2, r.Y + Dip(38), d, d)
        Dim old = g.SmoothingMode
        g.SmoothingMode = SmoothingMode.AntiAlias
        Dim w = CSng(d * 0.09)
        Using back As New Pen(Theme.Hover, w), front As New Pen(Tone(_report.Score), w) With {.StartCap = LineCap.Round, .EndCap = LineCap.Round}
            Dim inner = RectangleF.Inflate(ring, -w / 2, -w / 2)
            g.DrawEllipse(back, inner)
            If _report.Score > 0 Then g.DrawArc(front, inner, -90, 3.6F * _report.Score)
        End Using
        g.SmoothingMode = old
        Theme.Text(g, _report.Score.ToString(), Theme.F(If(d < Dip(90), 18, 32), True), ring, Theme.Ink, CenterText)
        Dim y = ring.Bottom + Dip(4)
        Theme.Text(g, Verdict(), Theme.F(12, True), New Rectangle(r.X + Dip(8), y, r.Width - Dip(16), Dip(26)), Tone(_report.Score), CenterText)
        Bar(g, New Rectangle(r.X + Dip(16), y + Dip(28), r.Width - Dip(32), Dip(24)), Lang.T("Σωστές νότες", "Right notes"), _report.Notes)
        Bar(g, New Rectangle(r.X + Dip(16), y + Dip(52), r.Width - Dip(32), Dip(24)), Lang.T("Τραγούδησες", "Sung along"), _report.Joined)
        TextRenderer.DrawText(g, Advice(), Theme.F(8.5F), New Rectangle(r.X + Dip(12), y + Dip(80), r.Width - Dip(24), Math.Max(Dip(16), r.Bottom - y - Dip(82))), Theme.Dim_, TextFormatFlags.HorizontalCenter Or TextFormatFlags.WordBreak Or TextFormatFlags.NoPrefix)
    End Sub

    Private Shared Sub Bar(g As Graphics, r As Rectangle, name As String, part As Double)
        Theme.Text(g, name, Theme.F(9), New Rectangle(r.X, r.Y, Dip(94), r.Height), Theme.Dim_, LeftText)
        Dim b = New Rectangle(r.X + Dip(96), r.Y + r.Height \ 2 - Dip(3), r.Width - Dip(136), Dip(6))
        Theme.Fill(g, b, Dip(3), Theme.Hover)
        If part > 0.01 Then Theme.Fill(g, New Rectangle(b.X, b.Y, Math.Max(Dip(6), CInt(b.Width * part)), b.Height), Dip(3), Tone(CInt(part * 100)))
        Theme.Text(g, CInt(part * 100) & "%", Theme.F(9, True), New Rectangle(r.Right - Dip(40), r.Y, Dip(40), r.Height), Theme.Ink, RightText)
    End Sub

    Private Function LineRect(i As Integer) As Rectangle
        Dim a = ListArea()
        Return New Rectangle(a.X, a.Y + i * RowHeight() - _scroll, a.Width, RowHeight() - Dip(4))
    End Function

    Private Sub DrawLines(g As Graphics)
        Dim a = ListArea(), lines = _report.Lines
        Theme.Text(g, Lang.T("Στίχο στίχο", "Line by line"), Theme.F(10, True), New Rectangle(a.X, Dip(10), a.Width, Dip(24)), Theme.Ink, LeftText)
        If lines.Count = 0 Then
            Theme.Text(g, Lang.T("Χωρίς στίχους φαίνεται μόνο το σύνολο.", "Without lyrics there is only the total."), Theme.F(10), a, Theme.Dim_, CenterText)
            Return
        End If
        g.SetClip(a)
        For i = 0 To lines.Count - 1
            Dim r = LineRect(i), l = lines(i)
            If r.Bottom < a.Y OrElse r.Y > a.Bottom Then Continue For
            Dim now = _pos >= l.Start AndAlso _pos < l.Finish
            Theme.Fill(g, r, Dip(6), If(i = _hot, Theme.Hover, If(now, Theme.Raised, Theme.Panel)))
            Theme.Fill(g, New Rectangle(r.X, r.Y + Dip(5), Dip(4), r.Height - Dip(10)), Dip(2), Tone(l.Score))
            Theme.Text(g, l.Text, Theme.F(10), New Rectangle(r.X + Dip(14), r.Y, r.Width - Dip(72), r.Height), If(l.Score < 0, Theme.Dim_, Theme.Ink), LeftText Or TextFormatFlags.PreserveGraphicsClipping)
            Theme.Text(g, If(l.Score < 0, "–", l.Score.ToString()), Theme.F(10, True), New Rectangle(r.Right - Dip(54), r.Y, Dip(44), r.Height), Tone(l.Score), RightText Or TextFormatFlags.PreserveGraphicsClipping)
        Next
        g.ResetClip()
    End Sub

    ''' <summary>Eight seconds around the place that plays: wide bars are the singer, the thin line is the user.</summary>
    Private Sub DrawChart(g As Graphics, r As Rectangle)
        Theme.Fill(g, r, Dip(12), Theme.Panel)
        Dim legend = New Rectangle(r.X + Dip(14), r.Y + Dip(4), r.Width - Dip(28), Dip(20))
        Dim x = legend.X
        For Each k In {(Lang.T("Τραγουδιστής", "Singer"), Theme.Mix(Theme.Dim_, Theme.Panel, 0.35)), (Lang.T("Εσύ", "You"), Theme.Accent)}
            Theme.Fill(g, New Rectangle(x, legend.Y + Dip(8), Dip(16), Dip(5)), Dip(2), k.Item2)
            Dim tw = TextWidth(k.Item1, Theme.F(8.5F)) + Dip(6)
            Theme.Text(g, k.Item1, Theme.F(8.5F), New Rectangle(x + Dip(20), legend.Y, tw, legend.Height), Theme.Dim_, LeftText)
            x += Dip(20) + tw + Dip(12)
        Next
        Dim area = New Rectangle(r.X + Dip(10), r.Y + Dip(28), r.Width - Dip(20), r.Height - Dip(36))
        Const span As Double = 8
        Dim from = Math.Max(0, _pos - span * 0.35), n = _report.Singer.Length
        Dim i0 = CInt(from / Singing.Step_), i1 = Math.Min(n - 1, CInt((from + span) / Singing.Step_))
        Dim seen As New List(Of Double)
        For i = i0 To i1
            If Not Double.IsNaN(_report.Singer(i)) Then seen.Add(_report.Singer(i))
            If Not Double.IsNaN(_report.Mine(i)) Then seen.Add(_report.Mine(i))
        Next
        If seen.Count = 0 Then
            Theme.Text(g, Lang.T("Εδώ δεν τραγουδά κανείς", "Nobody sings here"), Theme.F(9.5F), area, Theme.Dim_, CenterText)
        Else
            seen.Sort()
            Dim mid = (seen(CInt((seen.Count - 1) * 0.03)) + seen(CInt((seen.Count - 1) * 0.97))) / 2
            Dim half = Math.Max(5, (seen(CInt((seen.Count - 1) * 0.97)) - seen(CInt((seen.Count - 1) * 0.03))) / 2 + 1.5)
            Dim px = Function(i As Integer) CSng(area.X + (i * Singing.Step_ - from) / span * area.Width)
            Dim py = Function(v As Double) CSng(area.Y + area.Height / 2 - Math.Clamp((v - mid) / half, -1, 1) * area.Height / 2)
            Dim old = g.SmoothingMode
            g.SmoothingMode = SmoothingMode.AntiAlias
            Dim semitone = area.Height / (2 * half)
            Using a As New Pen(Theme.Mix(Theme.Dim_, Theme.Panel, 0.35), CSng(Math.Max(Dip(5), semitone * 1.2))), b As New Pen(Theme.Accent, Dip(3))
                Curve(g, a, _report.Singer, i0, i1, px, py)
                Curve(g, b, _report.Mine, i0, i1, px, py)
            End Using
            g.SmoothingMode = old
        End If
        Dim xp = area.X + CInt((_pos - from) / span * area.Width)
        Using b As New SolidBrush(Theme.Ink) : g.FillRectangle(b, xp, area.Y, Math.Max(1, Dip(1)), area.Height) : End Using
    End Sub

    Private Shared Sub Curve(g As Graphics, pen As Pen, v As Double(), i0 As Integer, i1 As Integer, px As Func(Of Integer, Single), py As Func(Of Double, Single))
        Dim points As New List(Of PointF)
        For i = i0 To i1 + 1
            If i <= i1 AndAlso Not Double.IsNaN(v(i)) AndAlso (points.Count = 0 OrElse Math.Abs(v(i) - v(i - 1)) < 3) Then
                points.Add(New PointF(px(i), py(v(i))))
                Continue For
            End If
            If points.Count > 2 Then g.DrawLines(pen, points.ToArray())
            points.Clear()
        Next
    End Sub

    ' ---------- mouse ----------

    Private Function LineAt(p As Point) As Integer
        If _report Is Nothing OrElse Not ListArea().Contains(p) Then Return -1
        Dim i = (p.Y - ListArea().Y + _scroll) \ RowHeight()
        Return If(i < _report.Lines.Count, i, -1)
    End Function

    Protected Overrides Sub OnMouseMove(e As MouseEventArgs)
        MyBase.OnMouseMove(e)
        Dim h = LineAt(e.Location)
        If h <> _hot Then _hot = h : Cursor = If(h >= 0, Cursors.Hand, Cursors.Default) : Invalidate()
    End Sub

    Protected Overrides Sub OnMouseLeave(e As EventArgs)
        MyBase.OnMouseLeave(e)
        _hot = -1
        Invalidate()
    End Sub

    Protected Overrides Sub OnMouseClick(e As MouseEventArgs)
        MyBase.OnMouseClick(e)
        Dim i = LineAt(e.Location)
        If i >= 0 Then RaiseEvent PlayFrom(Me, Math.Max(0, _report.Lines(i).Start - 0.3))
    End Sub

    Protected Overrides Sub OnMouseWheel(e As MouseEventArgs)
        MyBase.OnMouseWheel(e)
        If _report Is Nothing Then Return
        _scroll = Math.Clamp(_scroll - e.Delta * RowHeight() \ 60, 0, Math.Max(0, _report.Lines.Count * RowHeight() - ListArea().Height))
        Invalidate()
    End Sub
End Class
