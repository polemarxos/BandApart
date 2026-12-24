Imports System.Drawing
Imports System.Drawing.Drawing2D
Imports System.Drawing.Imaging
Imports System.Drawing.Text
Imports System.IO
Imports System.Runtime.InteropServices
Imports System.Threading
Imports System.Threading.Tasks

''' <summary>An MP4 with the lyrics on the screen; each word is coloured while it is sung.</summary>
Public Module KaraokeVideo
    Public Const PerSecond As Integer = 25

    ''' <summary>Draws one picture. The same picture is not drawn twice in a row, see Key.</summary>
    Public NotInheritable Class Painter
        Implements IDisposable

        Private ReadOnly _song As Song
        Private ReadOnly _w As Integer, _h As Integer
        Private ReadOnly _back As Bitmap
        Private ReadOnly _format As StringFormat
        Private ReadOnly _fonts As New Dictionary(Of Integer, Font)
        Private Shared ReadOnly White As Color = Color.FromArgb(238, 241, 246)
        Private Shared ReadOnly Sung As Color = Color.FromArgb(255, 92, 138)
        Private Shared ReadOnly Soft As Color = Color.FromArgb(125, 136, 158)

        Public Sub New(song As Song, height As Integer)
            _song = song
            _h = height
            _w = height * 16 \ 9
            _format = CType(StringFormat.GenericTypographic.Clone(), StringFormat)
            _format.FormatFlags = _format.FormatFlags Or StringFormatFlags.MeasureTrailingSpaces Or StringFormatFlags.NoWrap
            _back = New Bitmap(_w, _h, PixelFormat.Format32bppRgb)
            Using g = Graphics.FromImage(_back)
                Using b As New LinearGradientBrush(New Rectangle(0, 0, _w, _h), Color.FromArgb(24, 22, 48), Color.FromArgb(10, 12, 18), 65.0F)
                    g.FillRectangle(b, 0, 0, _w, _h)
                End Using
                Smooth(g)
                Dim small = FontOf(_h \ 36)
                Using b As New SolidBrush(Soft)
                    g.DrawString(song.Display(), small, b, _w * 0.04F, _h * 0.93F, _format)
                End Using
            End Using
        End Sub

        Public ReadOnly Property Width As Integer
            Get
                Return _w
            End Get
        End Property

        Private Shared Sub Smooth(g As Graphics)
            g.SmoothingMode = SmoothingMode.AntiAlias
            g.TextRenderingHint = TextRenderingHint.AntiAlias
        End Sub

        Private Function FontOf(pixels As Integer) As Font
            Dim f As Font = Nothing
            If Not _fonts.TryGetValue(pixels, f) Then
                f = New Font("Segoe UI Semibold", pixels, FontStyle.Regular, GraphicsUnit.Pixel)
                _fonts(pixels) = f
            End If
            Return f
        End Function

        Private Function WidthOf(g As Graphics, text As String, f As Font) As Single
            Return If(text = "", 0, g.MeasureString(text, f, New SizeF(100000, 1000), _format).Width)
        End Function

        ''' <summary>The line that is on now, or the next one during a pause.</summary>
        Private Function LineAt(t As Double) As Integer
            Dim lines = _song.Lyrics
            For i = 0 To lines.Count - 1
                ' a line stays until the next one begins, but not through a long solo
                Dim upTo = If(i + 1 < lines.Count, Math.Min(lines(i + 1).Start - 0.4, lines(i).Finish + 3), lines(i).Finish + 3)
                If t < Math.Max(upTo, lines(i).Finish) Then Return i
            Next
            Return -1
        End Function

        Private Shared Function SungPart(line As LyricLine, t As Double, ByRef word As Integer) As Double
            word = 0
            For i = 0 To line.Words.Count - 1
                If t < line.Words(i).Start Then Return 0
                word = i
                If t < line.Words(i).Finish Then Return (t - line.Words(i).Start) / Math.Max(0.05, line.Words(i).Finish - line.Words(i).Start)
                word = i + 1
            Next
            Return 0
        End Function

        ''' <summary>Two moments with the same key look the same.</summary>
        Public Function Key(t As Double) As String
            Dim i = LineAt(t)
            If i < 0 Then Return "end"
            Dim word = 0, part = SungPart(_song.Lyrics(i), t, word)
            Dim wait = _song.Lyrics(i).Start - t
            Return i & "/" & word & "/" & CInt(part * 60) & "/" & If(wait > 3, "wait", If(wait > 0, CStr(CInt(Math.Ceiling(wait))), "")) & If(i = 0 AndAlso wait > 5, "title", "")
        End Function

        Public Sub Draw(g As Graphics, t As Double)
            g.DrawImageUnscaled(_back, 0, 0)
            Smooth(g)
            Dim lines = _song.Lyrics
            Dim cur = LineAt(t)
            If cur < 0 Then Return
            Dim wait = lines(cur).Start - t
            If cur = 0 AndAlso wait > 5 Then
                Centre(g, _song.Title, _h \ 9, _h * 0.4F, White)
                Centre(g, _song.Artist, _h \ 20, _h * 0.55F, Soft)
                Return
            End If
            ' a pause: dots count down to the first word
            If wait > 0.3 AndAlso (cur = 0 OrElse wait > 1 AndAlso lines(cur).Start - lines(cur - 1).Finish > 4) Then
                Dim dots = CInt(Math.Min(3, Math.Ceiling(wait)))
                Using b As New SolidBrush(If(wait > 3, Soft, Sung))
                    For i = 0 To dots - 1 : g.FillEllipse(b, _w / 2.0F + (i - (dots - 1) / 2.0F) * _h * 0.05F - _h * 0.011F, _h * 0.2F, _h * 0.022F, _h * 0.022F) : Next
                End Using
            End If
            Dim word = 0, part = SungPart(lines(cur), t, word)
            Dim text = lines(cur).Text()
            Dim f = Fit(g, text, _h \ 10)
            Dim x = (_w - WidthOf(g, text, f)) / 2, y = _h * 0.36F
            Using b As New SolidBrush(White) : g.DrawString(text, f, b, x, y, _format) : End Using
            Dim before = String.Join(" ", lines(cur).Words.Take(word).Select(Function(w) w.Text)) & If(word > 0, " ", "")
            Dim done = WidthOf(g, before, f)
            If word < lines(cur).Words.Count Then done += WidthOf(g, lines(cur).Words(word).Text, f) * CSng(part)
            If done > 0.5 Then
                g.SetClip(New RectangleF(0, 0, x + done, _h))
                Using b As New SolidBrush(Sung) : g.DrawString(text, f, b, x, y, _format) : End Using
                g.ResetClip()
            End If
            If cur + 1 < lines.Count AndAlso lines(cur + 1).Start - lines(cur).Finish < 12 Then Centre(g, lines(cur + 1).Text(), _h \ 15, _h * 0.55F, Soft)
            If cur + 2 < lines.Count AndAlso lines(cur + 2).Start - lines(cur).Finish < 16 Then Centre(g, lines(cur + 2).Text(), _h \ 18, _h * 0.68F, Color.FromArgb(80, 88, 106))
        End Sub

        Private Function Fit(g As Graphics, text As String, pixels As Integer) As Font
            Dim f = FontOf(pixels)
            Dim w = WidthOf(g, text, f)
            Return If(w <= _w * 0.92F, f, FontOf(Math.Max(10, CInt(Math.Floor(pixels * _w * 0.92 / w)))))
        End Function

        Private Sub Centre(g As Graphics, text As String, pixels As Integer, y As Single, c As Color)
            If text = "" Then Return
            Dim f = Fit(g, text, pixels)
            Using b As New SolidBrush(c) : g.DrawString(text, f, b, (_w - WidthOf(g, text, f)) / 2, y, _format) : End Using
        End Sub

        Public Sub Dispose() Implements IDisposable.Dispose
            _back.Dispose()
            _format.Dispose()
            For Each f In _fonts.Values : f.Dispose() : Next
        End Sub
    End Class

    Public Async Function WriteAsync(song As Song, mix As MixState, speed As Double, semitones As Double, height As Integer, target As String, title As String, progress As Action(Of Double), ct As CancellationToken) As Task
        Dim sound = target & ".wav", part = target & ".part"
        Dim ok = False
        Try
            Await Exporter.WriteAsync(song, mix, speed, semitones, "wav", sound, title, Sub(v) progress?.Invoke(v * 0.15), ct).ConfigureAwait(False)
            Await Task.Run(Function() Pictures(song, speed, height, sound, part, title, progress, ct), ct).ConfigureAwait(False)
            File.Move(part, target, True)
            ok = True
        Finally
            For Each f In {sound, If(ok, sound, part)}
                Try
                    If File.Exists(f) Then File.Delete(f)
                Catch ex As IOException
                    Log.Write("Temporary file", ex)
                End Try
            Next
        End Try
    End Function

    Private Async Function Pictures(song As Song, speed As Double, height As Integer, sound As String, target As String, title As String, progress As Action(Of Double), ct As CancellationToken) As Task
        Using paint As New Painter(song, height), bmp As New Bitmap(paint.Width, height, PixelFormat.Format32bppRgb), g = Graphics.FromImage(bmp)
            Dim args = {"-y", "-v", "error", "-f", "rawvideo", "-pix_fmt", "bgr0", "-s", $"{paint.Width}x{height}", "-r", PerSecond.ToString(), "-i", "pipe:0", "-i", sound,
                "-c:v", "libx264", "-preset", "veryfast", "-crf", "20", "-pix_fmt", "yuv420p", "-c:a", "aac", "-b:a", "192k", "-metadata", "title=" & title, "-movflags", "+faststart", "-f", "mp4", target}
            Using p = Ffmpeg.Start(args, True)
                Dim errors = p.StandardError.ReadToEndAsync()
                Dim bytes(paint.Width * height * 4 - 1) As Byte
                Dim total = CInt(Math.Ceiling(song.Seconds / speed * PerSecond)), last As String = Nothing
                Try
                    Using dst = p.StandardInput.BaseStream
                        For i = 0 To total - 1
                            ct.ThrowIfCancellationRequested()
                            Dim t = i / PerSecond * speed
                            Dim key = paint.Key(t)
                            If key <> last Then
                                last = key
                                paint.Draw(g, t)
                                Dim d = bmp.LockBits(New Rectangle(0, 0, bmp.Width, bmp.Height), ImageLockMode.ReadOnly, bmp.PixelFormat)
                                Marshal.Copy(d.Scan0, bytes, 0, bytes.Length)
                                bmp.UnlockBits(d)
                            End If
                            dst.Write(bytes, 0, bytes.Length)
                            progress?.Invoke(0.15 + 0.85 * (i + 1) / total)
                        Next
                    End Using
                    Await p.WaitForExitAsync(ct).ConfigureAwait(False)
                Catch ex As IOException
                    Ffmpeg.Kill(p)
                    Throw New IOException(Ffmpeg.LastLine(errors.Result & vbLf & ex.Message), ex)
                Catch
                    Ffmpeg.Kill(p)
                    Throw
                End Try
                Dim text = Await errors.ConfigureAwait(False)
                If p.ExitCode <> 0 Then
                    Log.Write("Video failed: " & text)
                    Throw New IOException(Ffmpeg.LastLine(text))
                End If
            End Using
        End Using
    End Function
End Module
