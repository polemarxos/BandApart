Imports System.Drawing
Imports System.Drawing.Drawing2D
Imports System.Windows.Forms

''' <summary>Colours, fonts and drawing helpers shared by all windows.</summary>
Public NotInheritable Class Theme
    Private Declare Function DwmSetWindowAttribute Lib "dwmapi" (hwnd As IntPtr, attribute As Integer, ByRef value As Integer, size As Integer) As Integer
    Private Declare Unicode Function SetWindowTheme Lib "uxtheme" (hWnd As IntPtr, app As String, ids As String) As Integer

    Public Shared Property Dark As Boolean = True

    Private Shared Function Pick(d As Integer, l As Integer) As Color
        Return Color.FromArgb(255, Color.FromArgb(If(Dark, d, l)))
    End Function

    Public Shared ReadOnly Property Back As Color
        Get
            Return Pick(&H12151C, &HF1F3F7)
        End Get
    End Property
    Public Shared ReadOnly Property Panel As Color
        Get
            Return Pick(&H1A1F29, &HFFFFFF)
        End Get
    End Property
    Public Shared ReadOnly Property Raised As Color
        Get
            Return Pick(&H262D3A, &HE9ECF2)
        End Get
    End Property
    Public Shared ReadOnly Property Hover As Color
        Get
            Return Pick(&H333C4C, &HDCE1EA)
        End Get
    End Property
    Public Shared ReadOnly Property Line As Color
        Get
            Return Pick(&H2C3443, &HD9DEE7)
        End Get
    End Property
    Public Shared ReadOnly Property Ink As Color
        Get
            Return Pick(&HEEF1F6, &H1B2130)
        End Get
    End Property
    Public Shared ReadOnly Property Dim_ As Color
        Get
            Return Pick(&H9AA5B8, &H5A6579)
        End Get
    End Property
    Public Shared ReadOnly Property Accent As Color
        Get
            Return Pick(&H7C5CFF, &H6343E8)
        End Get
    End Property
    Public Shared ReadOnly Property AccentSoft As Color
        Get
            Return Pick(&H2D2850, &HE6E0FF)
        End Get
    End Property
    Public Shared ReadOnly Property Danger As Color
        Get
            Return Pick(&HF0566B, &HC92A42)
        End Get
    End Property

    Private Shared ReadOnly StemDark As Integer() = {&HFF5C8A, &HFFB020, &H9B7BFF, &H34D06F, &H38BDF8, &H9AA8BC, &HF97373, &HFF9BC2, &HFFD166, &HF08A3C, &HE8D9A0, &H4FD1C5, &HE879F9, &HA3E635, &HFCA5A5}
    Private Shared ReadOnly StemLight As Integer() = {&HD92C63, &HC97800, &H6A3FE0, &H129544, &H0B84C4, &H64748B, &HC53030, &HB84A7E, &HA88400, &HB4540A, &H857440, &H0F857A, &HA21CAF, &H4D7C0F, &HB45353}

    Public Shared Function StemColor(k As Integer) As Color
        Return Pick(StemDark(k), StemLight(k))
    End Function

    Public Shared Function Mix(a As Color, b As Color, t As Double) As Color
        Return Color.FromArgb(255, CInt(a.R + (CInt(b.R) - a.R) * t), CInt(a.G + (CInt(b.G) - a.G) * t), CInt(a.B + (CInt(b.B) - a.B) * t))
    End Function

    ' ---------- size ----------

    Private Shared ReadOnly _fonts As New Dictionary(Of String, Font)

    Public Shared Function F(points As Single, Optional bold As Boolean = False) As Font
        Dim key = points & If(bold, "b", "")
        Dim r As Font = Nothing
        If Not _fonts.TryGetValue(key, r) Then
            r = If(bold, New Font("Segoe UI Semibold", points), New Font("Segoe UI", points))
            _fonts(key) = r
        End If
        Return r
    End Function

    Private Shared _icon As Icon

    Public Shared Function AppIcon() As Icon
        If _icon Is Nothing Then
            Using st = GetType(Theme).Assembly.GetManifestResourceStream("app.ico")
                _icon = New Icon(st)
            End Using
        End If
        Return _icon
    End Function

    Public Shared Function Logo(size As Integer) As Bitmap
        Using ms = GetType(Theme).Assembly.GetManifestResourceStream("app.ico"), i = New Icon(ms, 256, 256), src = i.ToBitmap()
            Dim b As New Bitmap(size, size)
            Using g = Graphics.FromImage(b)
                g.InterpolationMode = InterpolationMode.HighQualityBicubic
                g.PixelOffsetMode = PixelOffsetMode.HighQuality
                g.DrawImage(src, 0, 0, size, size)
            End Using
            Return b
        End Using
    End Function

    Public Shared Function Round(r As Rectangle, radius As Integer) As GraphicsPath
        Dim p As New GraphicsPath
        Dim d = Math.Min(radius * 2, Math.Min(r.Width, r.Height))
        If d <= 1 Then
            p.AddRectangle(r)
            Return p
        End If
        p.AddArc(r.X, r.Y, d, d, 180, 90)
        p.AddArc(r.Right - d, r.Y, d, d, 270, 90)
        p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90)
        p.AddArc(r.X, r.Bottom - d, d, d, 90, 90)
        p.CloseFigure()
        Return p
    End Function

    Public Shared Sub Fill(g As Graphics, r As Rectangle, radius As Integer, c As Color)
        If r.Width <= 0 OrElse r.Height <= 0 Then Return
        Dim old = g.SmoothingMode
        g.SmoothingMode = SmoothingMode.AntiAlias
        Using p = Round(r, radius), b As New SolidBrush(c)
            g.FillPath(b, p)
        End Using
        g.SmoothingMode = old
    End Sub

    Public Shared Sub Border(g As Graphics, r As Rectangle, radius As Integer, c As Color)
        Dim old = g.SmoothingMode
        g.SmoothingMode = SmoothingMode.AntiAlias
        Using p = Round(New Rectangle(r.X, r.Y, r.Width - 1, r.Height - 1), radius), pen As New Pen(c)
            g.DrawPath(pen, p)
        End Using
        g.SmoothingMode = old
    End Sub


    Public Shared Sub Text(g As Graphics, t As String, font As Font, r As Rectangle, c As Color, flags As TextFormatFlags)
        TextRenderer.DrawText(g, t, font, r, c, flags)
    End Sub


    ' ---------- windows ----------

    Public Shared Sub TitleBar(form As Form)
        Try
            Dim v = If(Dark, 1, 0)
            DwmSetWindowAttribute(form.Handle, 20, v, 4)
        Catch
        End Try
    End Sub

    Public Shared Sub Native(c As Control)
        Try
            SetWindowTheme(c.Handle, If(Dark, "DarkMode_Explorer", "Explorer"), Nothing)
        Catch
        End Try
    End Sub

    Public Shared Sub StyleMenu(m As ContextMenuStrip)
        m.Renderer = New MenuRenderer
        m.BackColor = Raised
        m.ForeColor = Ink
        m.Font = F(9.5F)
        For Each i As ToolStripItem In m.Items
            i.ForeColor = Ink
            i.Padding = New Padding(0, Dip(3), 0, Dip(3))
        Next
    End Sub

    Private Class MenuRenderer
        Inherits ToolStripProfessionalRenderer

        Protected Overrides Sub OnRenderToolStripBackground(e As ToolStripRenderEventArgs)
            e.Graphics.Clear(Raised)
        End Sub
        Protected Overrides Sub OnRenderImageMargin(e As ToolStripRenderEventArgs)
        End Sub
        Protected Overrides Sub OnRenderToolStripBorder(e As ToolStripRenderEventArgs)
            Using p As New Pen(Line)
                e.Graphics.DrawRectangle(p, 0, 0, e.ToolStrip.Width - 1, e.ToolStrip.Height - 1)
            End Using
        End Sub
        Protected Overrides Sub OnRenderMenuItemBackground(e As ToolStripItemRenderEventArgs)
            If e.Item.Selected AndAlso e.Item.Enabled Then
                Using b As New SolidBrush(Hover)
                    e.Graphics.FillRectangle(b, New Rectangle(2, 0, e.Item.Width - 4, e.Item.Height))
                End Using
            End If
        End Sub
        Protected Overrides Sub OnRenderItemText(e As ToolStripItemTextRenderEventArgs)
            e.TextColor = If(e.Item.Enabled, Ink, Dim_)
            MyBase.OnRenderItemText(e)
        End Sub
        Protected Overrides Sub OnRenderSeparator(e As ToolStripSeparatorRenderEventArgs)
            Using p As New Pen(Line)
                e.Graphics.DrawLine(p, Dip(8), e.Item.Height \ 2, e.Item.Width - Dip(8), e.Item.Height \ 2)
            End Using
        End Sub
        Protected Overrides Sub OnRenderItemCheck(e As ToolStripItemImageRenderEventArgs)
            Dim h = e.Item.Height
            Icons.Draw(e.Graphics, "check", New Rectangle(Dip(6), (h - Dip(16)) \ 2, Dip(16), Dip(16)), Accent)
        End Sub
    End Class
End Class

''' <summary>Names used in all windows.</summary>
Public Module UiShort
    Private _scale As Single

    ''' <summary>Pixels for a size given at 100 % display scaling.</summary>
    Public Function Dip(n As Double) As Integer
        If _scale = 0 Then
            Using g = Graphics.FromHwnd(IntPtr.Zero)
                _scale = g.DpiX / 96.0F
            End Using
        End If
        Return CInt(Math.Round(n * _scale))
    End Function

    Public Const LeftText As TextFormatFlags = TextFormatFlags.Left Or TextFormatFlags.VerticalCenter Or TextFormatFlags.EndEllipsis Or TextFormatFlags.NoPrefix Or TextFormatFlags.NoPadding Or TextFormatFlags.SingleLine
    Public Const CenterText As TextFormatFlags = TextFormatFlags.HorizontalCenter Or TextFormatFlags.VerticalCenter Or TextFormatFlags.EndEllipsis Or TextFormatFlags.NoPrefix Or TextFormatFlags.NoPadding Or TextFormatFlags.SingleLine
    Public Const RightText As TextFormatFlags = TextFormatFlags.Right Or TextFormatFlags.VerticalCenter Or TextFormatFlags.EndEllipsis Or TextFormatFlags.NoPrefix Or TextFormatFlags.NoPadding Or TextFormatFlags.SingleLine

    Public Function TextWidth(t As String, font As Font) As Integer
        Return TextRenderer.MeasureText(t, font, New Size(9999, 99), TextFormatFlags.NoPadding Or TextFormatFlags.NoPrefix Or TextFormatFlags.SingleLine).Width
    End Function
End Module

''' <summary>Line icons on a 24 x 24 grid: P = open line, Z = closed line, F = filled shape, C = circle, D = filled circle, A = arc.</summary>
Public Module Icons
    Private ReadOnly Shapes As New Dictionary(Of String, String) From {
        {"play", "F 7 4 20 12 7 20"}, {"pause", "F 6 4 10 4 10 20 6 20;F 14 4 18 4 18 20 14 20"}, {"start", "P 6 5 6 19;F 19 5 9 12 19 19"},
        {"back", "P 11 6 5 12 11 18;P 18 6 12 12 18 18"}, {"forward", "P 6 6 12 12 6 18;P 13 6 19 12 13 18"},
        {"recording", "C 12 12 8;D 12 12 4"}, {"undo", "P 9 5 4 10 9 15;P 4 10 15 10 20 14 18 19"}, {"redo", "P 15 5 20 10 15 15;P 20 10 9 10 4 14 6 19"},
        {"cut", "C 6 18 2.7;C 6 6 2.7;P 8.2 7.7 20 17;P 8.2 16.3 20 7"}, {"copy", "Z 9 9 20 9 20 20 9 20;P 15 9 15 4 4 4 4 15 9 15"}, {"paste", "Z 5 5 19 5 19 21 5 21;F 9 3 15 3 15 7 9 7;P 12 11 12 17;P 9 14 15 14"},
        {"silence", "F 3 9 7 9 11 5 11 19 7 15 3 15;P 15 9 21 15;P 21 9 15 15"}, {"effects", "P 12 3 12 9;P 12 15 12 21;P 3 12 9 12;P 15 12 21 12;D 12 12 1.6"}, {"stop", "F 6 6 18 6 18 18 6 18"},
        {"loop", "P 7 7 17 7 20 10 20 12;P 14 4 17 7 14 10;P 17 17 7 17 4 14 4 12;P 10 14 7 17 10 20"},
        {"vocals", "A 8 3 8 8 180 180;P 8 7 8 11;P 16 7 16 11;A 8 7 8 8 0 180;A 5 5 14 13 0 180;P 12 18 12 21;P 8 21 16 21"},
        {"drums", "E 4 6 16 6;P 4 9 4 17;P 20 9 20 17;A 4 14 16 6 0 180;P 14 7 21 2;P 10 7 3 2"},
        {"backing", "C 8 8 3;C 16.5 9 2.5;A 2.5 13 11 12 180 180;A 12 14 9.5 10 200 160"}, {"snare", "E 4 8 16 5;P 4 10.5 4 16;P 20 10.5 20 16;A 4 13.5 16 5 0 180;P 8 13.5 8 18;P 12 14 12 18.5;P 16 13.5 16 18"},
        {"toms", "E 3 6 9 4;P 3 8 3 13;P 12 8 12 13;A 3 11 9 4 0 180;E 12 11 9 4;P 12 13 12 18;P 21 13 21 18;A 12 16 9 4 0 180"}, {"cymbals", "P 3 8 21 5;D 12 6.5 1.6;P 12 7 12 20;P 7 20 17 20"},
        {"play-along", "P 8 4 8 20;P 16 4 16 20;P 4 7 20 7;P 4 13 20 13;D 12 10 2;P 4 19 20 19"}, {"tools", "P 4 6 13 6;P 17 6 20 6;C 15 6 2;P 4 12 7 12;P 11 12 20 12;C 9 12 2;P 4 18 13 18;P 17 18 20 18;C 15 18 2"},
        {"count", "P 4 9 6 7 6 17;P 10 8 14 8 14 12 10 16 14 16;P 18 7 20 7 20 12 18 12;P 20 12 20 17 18 17"}, {"fork", "P 8 3 8 9 12 13 16 9 16 3;P 12 13 12 21"}, {"notes", "P 9 18 9 6 19 4 19 16;P 9 10 19 8;F 9 18 8 16 5 16 4 18 5 20 8 20;F 19 16 18 14 15 14 14 16 15 18 18 18"}, {"sheet", "Z 5 3 15 3 19 7 19 21 5 21;P 8 10 16 10;P 8 14 16 14;P 8 18 13 18"}, {"video", "Z 3 6 15 6 15 18 3 18;F 16 10 21 7 21 17 16 14"},
        {"split", "P 12 3 12 9;P 12 9 6 15 6 21;P 12 9 18 15 18 21"}, {"mashup", "P 4 5 9 5 15 19 20 19;P 4 19 9 19 15 5 20 5;P 17 2.5 20 5 17 7.5;P 17 16.5 20 19 17 21.5"},
        {"bass", "P 4 5 12 9 20 5;P 4 5 4 9 12 13 20 9 20 5;P 4 14 12 18 20 14"},
        {"guitar", "C 8.5 15.5 5;D 8.5 15.5 1.6;P 12 12 19 5;P 17 3 21 7"},
        {"piano", "Z 3 5 21 5 21 19 3 19;P 9 13 9 19;P 15 13 15 19;F 7.5 5 10.5 5 10.5 13 7.5 13;F 13.5 5 16.5 5 16.5 13 13.5 13"},
        {"bowed", "P 20 4 13 11;C 9 15 4.5;P 7 13 11 17;P 4 21 21 14"}, {"horn", "P 4 9 13 9 20 5 20 17 13 13 4 13;P 7 13 7 17 11 17 11 13"}, {"pipe", "P 4 18 18 4 20 6 6 20 4 18;D 10 14 1;D 13 11 1;D 16 8 1"}, {"bellows", "P 4 6 4 18 8 18 8 6 4 6;P 16 6 16 18 20 18 20 6 16 6;P 8 8 12 6 16 8;P 8 16 12 18 16 16;P 12 6 12 18"},
        {"other", "P 9 18 9 5 19 3 19 16;C 6.5 18 2.5;C 16.5 16 2.5"},
        {"plus", "P 12 5 12 19;P 5 12 19 12"}, {"close", "P 6 6 18 18;P 18 6 6 18"}, {"check", "P 5 12.5 10 17.5 19 7"}, {"down", "P 7 10 12 15 17 10"},
        {"gear", "P 4 7 20 7;P 4 12 20 12;P 4 17 20 17;D 9 7 2.6;D 15 12 2.6;D 8 17 2.6"},
        {"export", "P 12 4 12 15;P 7 10 12 15 17 10;P 5 20 19 20"}, {"folder", "Z 3 6 9 6 11 8 21 8 21 19 3 19"},
        {"trash", "P 5 7 19 7;P 9 7 9 4 15 4 15 7;P 7 7 8 20 16 20 17 7"}, {"edit", "Z 5 19 5.5 15 15.5 5 19 8.5 9 18.5"},
        {"metronome", "Z 9 4 15 4 19 20 5 20;P 12 16 18 6"}, {"mixer", "P 6 4 6 20;P 12 4 12 20;P 18 4 18 20;D 6 14 2.6;D 12 8 2.6;D 18 16 2.6"},
        {"lyrics", "P 4 6 20 6;P 4 11 16 11;P 4 16 20 16;P 4 21 12 21"}, {"info", "C 12 12 9;P 12 11 12 17;D 12 7.5 1.2"}, {"warning", "Z 12 3 22 20 2 20;P 12 10 12 14.5;D 12 17.3 1.1"},
        {"volume", "F 4 9 8 9 13 5 13 19 8 15 4 15;A 11 8 8 8 -60 120;A 9 5 13 14 -60 120"}, {"cancel", "P 6 6 18 18;P 18 6 6 18"}}

    Public Sub Draw(g As Graphics, name As String, r As Rectangle, c As Color)
        Dim shape As String = Nothing
        If name Is Nothing OrElse Not Shapes.TryGetValue(name, shape) Then Return
        Dim state = g.Save()
        g.SmoothingMode = SmoothingMode.AntiAlias
        g.TranslateTransform(r.X, r.Y)
        g.ScaleTransform(r.Width / 24.0F, r.Height / 24.0F)
        Using pen As New Pen(c, 1.9F) With {.StartCap = LineCap.Round, .EndCap = LineCap.Round, .LineJoin = LineJoin.Round}, b As New SolidBrush(c)
            For Each part In shape.Split(";"c)
                Dim v = part.Substring(2).Split(" "c).Select(Function(x) Single.Parse(x, Globalization.CultureInfo.InvariantCulture)).ToArray()
                Select Case part(0)
                    Case "C"c : g.DrawEllipse(pen, v(0) - v(2), v(1) - v(2), v(2) * 2, v(2) * 2)
                    Case "D"c : g.FillEllipse(b, v(0) - v(2), v(1) - v(2), v(2) * 2, v(2) * 2)
                    Case "E"c : g.DrawEllipse(pen, v(0), v(1), v(2), v(3))
                    Case "A"c : g.DrawArc(pen, v(0), v(1), v(2), v(3), v(4), v(5))
                    Case Else
                        Dim pts(v.Length \ 2 - 1) As PointF
                        For i = 0 To pts.Length - 1 : pts(i) = New PointF(v(i * 2), v(i * 2 + 1)) : Next
                        If part(0) = "F"c Then
                            g.FillPolygon(b, pts)
                        ElseIf part(0) = "Z"c Then
                            g.DrawPolygon(pen, pts)
                        Else
                            g.DrawLines(pen, pts)
                        End If
                End Select
            Next
        End Using
        g.Restore(state)
    End Sub
End Module
