Imports System.Drawing
Imports System.Windows.Forms

''' <summary>Large lyrics that follow the song; the sung part of the line is coloured. Click a line to go there.</summary>
Public Class LyricsView
    Inherits Control

    Private _lines As New List(Of LyricLine)
    Private _pos As Double
    Private _scroll As Double = -1
    Private _hot As Integer = -1
    Private _manualUntil As Long
    Public Property EmptyText As String = ""
    Public Event SeekTo As EventHandler(Of Double)

    Public Sub New()
        SetStyle(ControlStyles.UserPaint Or ControlStyles.AllPaintingInWmPaint Or ControlStyles.OptimizedDoubleBuffer Or ControlStyles.ResizeRedraw, True)
        SetStyle(ControlStyles.Selectable, False)
    End Sub

    Public Sub Open(lines As List(Of LyricLine))
        _lines = If(lines, New List(Of LyricLine))
        _scroll = -1
        _manualUntil = 0
        Invalidate()
    End Sub

    Private Function RowHeight() As Integer
        Return Dip(58)
    End Function

    Private Function CurrentLine() As Integer
        Dim r = -1
        For i = 0 To _lines.Count - 1
            If _lines(i).Start - 0.15 <= _pos Then r = i Else Exit For
        Next
        Return r
    End Function

    Public Sub Tick(seconds As Double)
        If _lines.Count = 0 Then Return
        Dim moved = _pos <> seconds
        _pos = seconds
        If Environment.TickCount64 >= _manualUntil Then
            Dim want = Math.Max(0, CurrentLine()) * RowHeight()
            If _scroll < 0 Then _scroll = want
            If Math.Abs(want - _scroll) > 0.5 Then _scroll += (want - _scroll) * 0.18 : moved = True Else _scroll = want
        End If
        If moved Then Invalidate()
    End Sub

    Private Function LineRect(i As Integer) As Rectangle
        Return New Rectangle(Dip(24), CInt(Height * 0.4 + i * RowHeight() - Math.Max(0, _scroll)), Width - Dip(48), RowHeight())
    End Function

    Protected Overrides Sub OnPaint(e As PaintEventArgs)
        Dim g = e.Graphics
        g.Clear(Theme.Back)
        If _lines.Count = 0 Then
            Icons.Draw(g, "lyrics", New Rectangle((Width - Dip(56)) \ 2, Height \ 2 - Dip(86), Dip(56), Dip(56)), Theme.Dim_)
            TextRenderer.DrawText(g, EmptyText, Theme.F(12), New Rectangle(Dip(40), Height \ 2 - Dip(16), Width - Dip(80), Dip(90)), Theme.Dim_, TextFormatFlags.HorizontalCenter Or TextFormatFlags.WordBreak Or TextFormatFlags.NoPrefix)
            Return
        End If
        Dim cur = CurrentLine()
        For i = 0 To _lines.Count - 1
            Dim r = LineRect(i)
            If r.Bottom < 0 OrElse r.Y > Height Then Continue For
            Dim text = _lines(i).Text()
            Dim size = If(i = cur, 21.0F, 16.0F)
            Dim f = Theme.F(size, True)
            ' long lines get smaller letters instead of being cut
            While size > 9 AndAlso TextWidth(text, f) > r.Width
                size -= 1
                f = Theme.F(size, True)
            End While
            If i <> cur Then
                Dim away = Math.Min(1, Math.Abs(i - Math.Max(0, cur)) / 6.0)
                Theme.Text(g, text, f, r, If(i = _hot, Theme.Ink, Theme.Mix(Theme.Dim_, Theme.Back, If(i < cur, 0.35, 0.1) + away * 0.3)), CenterText)
                Continue For
            End If
            ' draw the line twice: plain, and coloured up to the word that is sung now
            Dim total = TextWidth(text, f)
            Dim x = r.X + (r.Width - total) \ 2
            Dim box = New Rectangle(x, r.Y, total + Dip(4), r.Height)
            Theme.Text(g, text, f, box, Theme.Ink, LeftText)
            Dim sung = 0.0, sofar = ""
            For Each w In _lines(i).Words
                Dim before = TextWidth(sofar, f)
                sofar &= If(sofar = "", "", " ") & w.Text
                If _pos >= w.Finish Then
                    sung = TextWidth(sofar, f)
                ElseIf _pos > w.Start Then
                    sung = before + (TextWidth(sofar, f) - before) * (_pos - w.Start) / Math.Max(0.05, w.Finish - w.Start)
                    Exit For
                Else
                    Exit For
                End If
            Next
            If sung >= 1 Then
                Dim clip = New Rectangle(x, r.Y, CInt(sung), r.Height)
                Using part As New Bitmap(clip.Width, clip.Height, Imaging.PixelFormat.Format32bppRgb)
                    Using pg = Graphics.FromImage(part)
                        pg.Clear(Theme.Back)
                        Theme.Text(pg, text, f, New Rectangle(0, 0, total + Dip(4), r.Height), Theme.StemColor(0), LeftText)
                    End Using
                    g.DrawImageUnscaled(part, clip.Location)
                End Using
            End If
        Next
    End Sub

    Private Function LineAt(p As Point) As Integer
        For i = 0 To _lines.Count - 1
            If LineRect(i).Contains(p) Then Return i
        Next
        Return -1
    End Function

    Protected Overrides Sub OnMouseMove(e As MouseEventArgs)
        MyBase.OnMouseMove(e)
        Dim h = LineAt(e.Location)
        If h <> _hot Then _hot = h : Cursor = If(h >= 0, Cursors.Hand, Cursors.Default) : Invalidate()
    End Sub
    Protected Overrides Sub OnMouseLeave(e As EventArgs)
        MyBase.OnMouseLeave(e)
        _hot = -1 : Invalidate()
    End Sub
    Protected Overrides Sub OnMouseClick(e As MouseEventArgs)
        MyBase.OnMouseClick(e)
        Dim i = LineAt(e.Location)
        If i >= 0 Then _manualUntil = 0 : RaiseEvent SeekTo(Me, _lines(i).Start)
    End Sub
    Protected Overrides Sub OnMouseWheel(e As MouseEventArgs)
        MyBase.OnMouseWheel(e)
        If _lines.Count = 0 Then Return
        _manualUntil = Environment.TickCount64 + 4000
        _scroll = Math.Clamp(Math.Max(0, _scroll) - e.Delta / 120.0 * RowHeight(), 0, (_lines.Count - 1) * RowHeight())
        Invalidate()
    End Sub
End Class
