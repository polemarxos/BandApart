Imports System.Drawing
Imports System.Drawing.Drawing2D
Imports System.Drawing.Imaging

''' <summary>Draws the pages of the Engraver.</summary>
Public Module ScorePainter
    ''' <summary>A4 with 200 dots per inch.</summary>
    Public Const PageW As Integer = 1654, PageH As Integer = 2339
    Private ReadOnly Symbols As New Dictionary(Of String, GraphicsPath)

    Private Function Symbol(name As String) As GraphicsPath
        Dim p As GraphicsPath = Nothing
        If Symbols.TryGetValue(name, p) Then Return p
        p = New GraphicsPath(FillMode.Winding)
        Dim at As PointF
        For Each o In Engraver.Outline(name)
            Dim q = Function(i As Integer) New PointF(CSng(o.P(i)), CSng(o.P(i + 1)))
            Select Case o.Op
                Case "M"c : p.StartFigure() : at = q(0)
                Case "L"c : p.AddLine(at, q(0)) : at = q(0)
                Case "C"c : p.AddBezier(at, q(0), q(2), q(4)) : at = q(4)
                Case "Z"c : p.CloseFigure()
            End Select
        Next
        Symbols(name) = p
        Return p
    End Function

    Public Sub Draw(g As Graphics, page As List(Of PageShape))
        g.SmoothingMode = SmoothingMode.AntiAlias
        g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAlias
        g.PixelOffsetMode = PixelOffsetMode.HighQuality
        Using black As New SolidBrush(Color.FromArgb(18, 20, 26)), grey As New SolidBrush(Color.FromArgb(100, 106, 122)), purple As New SolidBrush(Color.FromArgb(88, 60, 200)), f As New StringFormat(StringFormat.GenericTypographic)
            f.FormatFlags = f.FormatFlags Or StringFormatFlags.NoWrap Or StringFormatFlags.NoClip
            For Each s In page
                Dim p = s.P.Select(Function(v) CSng(v)).ToArray()
                Select Case s.Kind
                    Case ShapeKind.Glyph
                        Dim keep = g.Save()
                        g.TranslateTransform(p(0), p(1))
                        g.ScaleTransform(CSng(s.Size), CSng(s.Size))
                        g.FillPath(black, Symbol(s.Name))
                        g.Restore(keep)
                    Case ShapeKind.Line
                        Using pen As New Pen(black.Color, CSng(s.Size)) : g.DrawLine(pen, p(0), p(1), p(2), p(3)) : End Using
                    Case ShapeKind.Area
                        g.FillPolygon(black, Enumerable.Range(0, p.Length \ 2).Select(Function(i) New PointF(p(i * 2), p(i * 2 + 1))).ToArray())
                    Case ShapeKind.Arc
                        Dim d = CSng(s.Size)
                        Using path As New GraphicsPath
                            path.AddBezier(p(0), p(1), p(2), p(3), p(4), p(5), p(6), p(7))
                            path.AddBezier(p(6), p(7), p(4), p(5) - d, p(2), p(3) - d, p(0), p(1))
                            g.FillPath(black, path)
                        End Using
                    Case ShapeKind.Text
                        Using font As New Font(If(s.Bold, "Segoe UI Semibold", "Segoe UI"), CSng(s.Size), GraphicsUnit.Pixel)
                            Dim x = p(0)
                            If s.Align > 0 Then x -= g.MeasureString(s.Name, font, New SizeF(100000, 1000), f).Width * If(s.Align = 1, 0.5F, 1.0F)
                            g.DrawString(s.Name, font, If(s.Ink = 0, black, If(s.Ink = 1, grey, purple)), x, p(1) - CSng(s.Size) * 0.2F, f)
                        End Using
                End Select
            Next
        End Using
    End Sub

    Public Function Picture(page As List(Of PageShape)) As Bitmap
        Dim b As New Bitmap(PageW, PageH, PixelFormat.Format24bppRgb)
        Using g = Graphics.FromImage(b)
            g.Clear(Color.White)
            Draw(g, page)
        End Using
        Return b
    End Function
End Module
