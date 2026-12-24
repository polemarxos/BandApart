Imports System.Drawing
Imports System.Drawing.Imaging
Imports System.Drawing.Printing
Imports System.IO
Imports System.Threading
Imports System.Threading.Tasks
Imports System.Windows.Forms

''' <summary>Compares the range of the song with the range of the user's voice and suggests how to move the pitch.</summary>
Public Class KeyDialog
    Inherits DialogBase

    Private Shared ReadOnly Voices As (Id As String, El As String, En As String, Low As Integer, High As Integer)() = {
        ("bass", "Μπάσος", "Bass", 40, 60), ("baritone", "Βαρύτονος", "Baritone", 44, 64), ("tenor", "Τενόρος", "Tenor", 48, 69),
        ("alto", "Άλτο", "Alto", 53, 74), ("mezzo", "Μέτζο σοπράνο", "Mezzo-soprano", 57, 77), ("soprano", "Σοπράνο", "Soprano", 60, 81)}

    Private ReadOnly _song As Song, _set As AppSettings
    Private ReadOnly _voice As New Choice
    Private ReadOnly _sing As Btn, _songText As Label, _mineText As Label, _advice As Label, _level As Label, _apply As Btn
    Private ReadOnly _timer As New System.Windows.Forms.Timer With {.Interval = 60}
    Private _recorder As Recorder
    Private _range As VoiceRange, _measured As Boolean
    Public Property Shift As Integer

    Public Sub New(song As Song, settings As AppSettings)
        MyBase.New(Lang.T("Βρες τον τόνο μου", "Find my key"), 560, 420)
        _song = song
        _set = settings
        AddLabel(Lang.T("Το BandApart μετρά πόσο ψηλά και χαμηλά πάει το τραγούδι και προτείνει τόνο που ταιριάζει στη φωνή σου.", "BandApart measures how high and low the song goes and suggests a pitch that suits your voice."), 24, 18, 512, 44, True)
        AddLabel(Lang.T("Τραγούδι", "Song"), 24, 76, 110, 24, False, 9.5F, True)
        _songText = AddLabel(Lang.T("Ακούω τη φωνή…", "Listening to the vocals…"), 140, 76, 396, 24)
        AddLabel(Lang.T("Η φωνή σου", "Your voice"), 24, 119, 110, 24, False, 9.5F, True)
        _voice.Add("mine", Lang.T("Μετρημένη με το μικρόφωνο", "Measured with the microphone"))
        For Each v In Voices : _voice.Add(v.Id, Lang.T(v.El, v.En) & " (" & VoiceRange.NoteName(v.Low) & "–" & VoiceRange.NoteName(v.High) & ")") : Next
        _voice.Bounds = New Rectangle(Dip(140), Dip(112), Dip(300), Dip(36))
        _voice.Value = If(settings.SingerHigh > 0, "mine", "baritone")
        AddHandler _voice.Changed, Sub() Advise()
        Body.Controls.Add(_voice)
        _sing = New Btn(Lang.T("Τραγούδα για μέτρηση", "Sing to measure"), "recording") With {.Location = New Point(Dip(140), Dip(156))}
        AddHandler _sing.Click, Sub() ToggleSinging()
        Body.Controls.Add(_sing)
        _mineText = AddLabel("", 24, 202, 512, 24, True)
        _level = AddLabel(Lang.T("Πες «ααα» από την πιο χαμηλή ως την πιο ψηλή νότα που σου βγαίνει άνετα, περίπου 10 δευτερόλεπτα.", "Sing ""aah"" from the lowest to the highest note that feels comfortable, for about 10 seconds."), 24, 228, 512, 44, True, 9)
        _advice = AddLabel("", 24, 282, 512, 60, False, 12, True)
        _apply = AddButton(Lang.T("Βάλ' τον", "Use it"), Look.Primary, DialogResult.OK)
        _apply.Enabled = False
        AddButton(Lang.T("Κλείσιμο", "Close"), Look.Normal, DialogResult.Cancel)
        AddHandler _timer.Tick, Sub() Listening()
        Advise()
    End Sub

    Protected Overrides Async Sub OnShown(e As EventArgs)
        MyBase.OnShown(e)
        Await MeasureSong()
    End Sub

    Friend Async Function MeasureSong() As Task
        If _range IsNot Nothing Then Return
        Dim file = _song.TrackFile(StemKind.Vocals)
        Try
            _range = Await Task.Run(Function() Voice.RangeOfFile(file, CancellationToken.None))
            _measured = True
            If IsDisposed Then Return
            _songText.Text = If(_range Is Nothing, Lang.T("Δεν βρέθηκε καθαρή φωνή", "No clear voice was found"), _range.ToString())
        Catch ex As Exception
            Log.Write("Voice range", ex)
            If Not IsDisposed Then _songText.Text = ex.Message
        End Try
        If Not IsDisposed Then Advise()
    End Function

    Private Function Mine() As VoiceRange
        Dim v = Voices.FirstOrDefault(Function(x) x.Id = _voice.Value)
        If v.Id IsNot Nothing Then Return New VoiceRange With {.Low = v.Low, .High = v.High}
        Return If(_set.SingerHigh > 0, New VoiceRange With {.Low = _set.SingerLow, .High = _set.SingerHigh}, Nothing)
    End Function

    Private Sub Advise()
        Dim m = Mine()
        _mineText.Text = If(m Is Nothing, Lang.T("Δεν έχει μετρηθεί ακόμη.", "Not measured yet."), Lang.T("Από ", "From ") & VoiceRange.NoteName(m.Low) & Lang.T(" ως ", " to ") & VoiceRange.NoteName(m.High))
        _apply.Enabled = False
        If m Is Nothing OrElse _range Is Nothing Then
            _advice.Text = If(m Is Nothing OrElse Not _measured, "", Lang.T("Αν τραγουδούν πολλοί μαζί, χώρισε πρώτα τις δεύτερες φωνές (Εργαλεία).", "If several people sing together, split the backing vocals first (Tools)."))
            Return
        End If
        Shift = Voice.BestShift(_range, m)
        _advice.Text = If(Shift = 0, Lang.T("Ο αρχικός τόνος σου ταιριάζει ήδη.", "The original pitch already suits you."),
                          Lang.T("Πρόταση: ", "Suggestion: ") & Math.Abs(Shift) & If(Shift > 0, Lang.T(" ημιτόνια πιο ψηλά (+", " semitones higher (+"), Lang.T(" ημιτόνια πιο χαμηλά (−", " semitones lower (−")) & Math.Abs(Shift) & ")")
        _apply.Enabled = True
    End Sub

    Private Sub ToggleSinging()
        If _recorder IsNot Nothing Then
            StopSinging()
            Return
        End If
        Try
            _recorder = New Recorder()
        Catch ex As Exception
            Log.Write("Microphone", ex)
            MsgDialog.Fail(Me, Lang.T("Δεν άνοιξε το μικρόφωνο", "The microphone could not be opened"), Lang.T("Διάλεξε τον τύπο της φωνής σου από τη λίστα.", "Choose your kind of voice from the list instead.") & vbCrLf & vbCrLf & ex.Message)
            Return
        End Try
        _sing.Text = Lang.T("Τέλος", "Stop") : _sing.IconName = "stop" : _sing.Kind = Look.Danger
        _sing.Invalidate()
        _timer.Start()
    End Sub

    Private Sub Listening()
        If _recorder Is Nothing Then Return
        Dim bars = CInt(Math.Min(1, Math.Sqrt(_recorder.TakePeak())) * 24)
        _level.Text = Lang.T("Ακούω ", "Listening ") & Fmt.Time(_recorder.Seconds) & vbCrLf & New String("▮"c, bars) & New String("▯"c, 24 - bars)
        If _recorder.Seconds > 25 Then StopSinging()
    End Sub

    Private Sub StopSinging()
        _timer.Stop()
        Dim r = _recorder
        _recorder = Nothing
        _sing.Text = Lang.T("Τραγούδα για μέτρηση", "Sing to measure") : _sing.IconName = "recording" : _sing.Kind = Look.Normal
        _sing.Invalidate()
        If r Is Nothing Then Return
        Dim found As VoiceRange = Nothing
        Try
            Dim at = 0L
            found = Voice.RangeOf(Voice.FollowPitch(r.Finish(0, at), CancellationToken.None))
        Catch ex As Exception
            Log.Write("Recording", ex)
        Finally
            r.Dispose()
        End Try
        If found Is Nothing OrElse found.High - found.Low < 4 Then
            _level.Text = Lang.T("Δεν άκουσα αρκετές νότες. Δοκίμασε πιο δυνατά, από χαμηλά ως ψηλά.", "I did not hear enough notes. Try louder, from low to high.")
            Return
        End If
        _level.Text = ""
        _set.SingerLow = found.Low
        _set.SingerHigh = found.High
        _set.Save()
        _voice.Value = "mine"
        Advise()
    End Sub

    Protected Overrides Sub OnFormClosed(e As FormClosedEventArgs)
        _timer.Dispose()
        _recorder?.Dispose()
        _recorder = Nothing
        MyBase.OnFormClosed(e)
    End Sub
End Class

''' <summary>The voice of one song over the music of another.</summary>
Public Class MashupDialog
    Inherits DialogBase

    Private ReadOnly _songs As List(Of Song)
    Private ReadOnly _vocals As New Choice, _music As New Choice, _bars As New Choice
    Private ReadOnly _info As Label, _go As Btn, _cancel As Btn
    Private _cts As CancellationTokenSource
    Private _fraction As Double
    Public Property Result As Song

    Public Sub New(songs As List(Of Song), current As Song)
        MyBase.New("Mashup", 560, 380)
        _songs = songs
        AddLabel(Lang.T("Η φωνή ενός τραγουδιού πάνω στη μουσική ενός άλλου. Η ταχύτητα και ο τόνος ταιριάζουν μόνα τους.", "The voice of one song over the music of another. Speed and key are matched for you."), 24, 18, 512, 44, True)
        Row(76, Lang.T("Φωνή από", "Voice from"), _vocals)
        Row(124, Lang.T("Μουσική από", "Music from"), _music)
        Row(172, Lang.T("Η φωνή μπαίνει", "The voice starts"), _bars)
        For i = 0 To songs.Count - 1
            _vocals.Add(i.ToString(), songs(i).Display())
            _music.Add(i.ToString(), songs(i).Display())
        Next
        For Each b In {-16, -8, -4, 0, 4, 8, 16}
            _bars.Add(b.ToString(), If(b = 0, Lang.T("Όπως στο δικό της τραγούδι", "As in its own song"), If(b < 0, Lang.T($"{-b} μέτρα νωρίτερα", $"{-b} bars earlier"), Lang.T($"{b} μέτρα αργότερα", $"{b} bars later"))))
        Next
        Dim at = Math.Max(0, songs.IndexOf(current))
        _vocals.Value = at.ToString()
        _music.Value = If(at = 0, Math.Min(1, songs.Count - 1), 0).ToString()
        _bars.Value = "0"
        _info = AddLabel("", 24, 224, 512, 64, True)
        AddHandler Body.Paint, Sub(s, e)
                                   If _cts Is Nothing Then Return
                                   Dim r = New Rectangle(Dip(24), Dip(298), Dip(512), Dip(6))
                                   Theme.Fill(e.Graphics, r, Dip(3), Theme.Hover)
                                   Theme.Fill(e.Graphics, New Rectangle(r.X, r.Y, CInt(r.Width * _fraction), r.Height), Dip(3), Theme.Accent)
                               End Sub
        _go = AddButton(Lang.T("Δημιουργία", "Create"), Look.Primary, DialogResult.None)
        _cancel = AddButton(Lang.T("Άκυρο", "Cancel"), Look.Normal, DialogResult.None)
        CancelButton = _cancel
        AddHandler _go.Click, Async Sub() Await Make()
        AddHandler _cancel.Click, Sub() If _cts Is Nothing Then Close() Else _cts.Cancel()
        For Each c In {_vocals, _music, _bars}
            AddHandler c.Changed, Sub() Explain()
        Next
        Explain()
    End Sub

    Private Sub Row(y As Integer, caption As String, c As Choice)
        AddLabel(caption, 24, y + 7, 130, 24, False, 9.5F, True)
        c.Bounds = New Rectangle(Dip(160), Dip(y), Dip(376), Dip(36))
        Body.Controls.Add(c)
    End Sub

    Private Function PlanNow() As MashupPlan
        If _vocals.Value = _music.Value Then Throw New InvalidOperationException(Lang.T("Διάλεξε δύο διαφορετικά τραγούδια.", "Choose two different songs."))
        Return Mashup.Plan(_songs(Integer.Parse(_vocals.Value)).Analysis, _songs(Integer.Parse(_music.Value)).Analysis, Integer.Parse(_bars.Value))
    End Function

    Private Sub Explain()
        Try
            Dim p = PlanNow()
            Dim odd = p.Speed < 0.8 OrElse p.Speed > 1.25 OrElse Math.Abs(p.Semitones) > 4
            _info.Text = Lang.T($"Η φωνή θα τραγουδά στο {p.Speed * 100:0}% της ταχύτητάς της, {If(p.Semitones = 0, "στον ίδιο τόνο", $"{Math.Abs(p.Semitones)} ημιτόνια πιο {If(p.Semitones > 0, "ψηλά", "χαμηλά")}")}.",
                                $"The voice will sing at {p.Speed * 100:0}% of its speed, {If(p.Semitones = 0, "in the same key", $"{Math.Abs(p.Semitones)} semitones {If(p.Semitones > 0, "higher", "lower")}")}.") & vbCrLf &
                         If(odd, Lang.T("Τα δύο τραγούδια διαφέρουν πολύ: η φωνή θα ακούγεται αλλαγμένη.", "The two songs are far apart: the voice will sound changed."), Lang.T("Ταιριάζουν καλά.", "They fit well together."))
            _go.Enabled = _cts Is Nothing
        Catch ex As InvalidOperationException
            _info.Text = ex.Message
            _go.Enabled = False
        End Try
    End Sub

    Friend Async Function Make() As Task
        Dim vocals = _songs(Integer.Parse(_vocals.Value)), music = _songs(Integer.Parse(_music.Value)), plan = PlanNow()
        _cts = New CancellationTokenSource
        _go.Enabled = False
        For Each c In {_vocals, _music, _bars} : c.Enabled = False : Next
        Dim report As IProgress(Of Double) = New Progress(Of Double)(Sub(v)
                                                                         _fraction = v
                                                                         Body.Invalidate(New Rectangle(0, Dip(296), Body.Width, Dip(12)))
                                                                     End Sub)
        Dim failure As Exception = Nothing
        Try
            Dim ct = _cts.Token
            Result = Await Task.Run(Function() Mashup.Create(vocals, music, plan, Sub(v) report.Report(v), ct))
        Catch ex As OperationCanceledException
        Catch ex As Exception
            Log.Write("Mashup", ex)
            failure = ex
        End Try
        _cts.Dispose()
        _cts = Nothing
        If failure IsNot Nothing Then MsgDialog.Fail(Me, Lang.T("Το mashup δεν έγινε", "The mashup was not made"), failure.Message)
        If Result IsNot Nothing Then DialogResult = DialogResult.OK
        Close()
    End Function

    Protected Overrides Sub OnFormClosing(e As FormClosingEventArgs)
        If _cts IsNot Nothing Then
            _cts.Cancel()
            e.Cancel = True
        End If
        MyBase.OnFormClosing(e)
    End Sub
End Class

''' <summary>The chord sheet on pages: preview, print, PDF, text.</summary>
Public Class SheetDialog
    Inherits DialogBase

    Private Const PageW As Integer = 1240, PageH As Integer = 1754       ' A4 at 150 dpi
    Private ReadOnly _song As Song, _rows As List(Of SheetRow), _info As String
    Private ReadOnly _pages As New List(Of Bitmap)
    Private _page As Integer
    Private ReadOnly _view As New Panel, _prev As Btn, _next As Btn, _where As Label

    Public Sub New(song As Song, chords As List(Of ChordSpan), info As String)
        MyBase.New(Lang.T("Φύλλο συγχορδιών", "Chord sheet"), 640, 620)
        _song = song
        _info = info
        _rows = ChordSheet.Build(song, chords)
        MakePages()
        _view.Bounds = New Rectangle(Dip(24), Dip(16), Dip(592), Dip(492))
        _view.BackColor = Theme.Back
        AddHandler _view.Paint, Sub(s, e)
                                    Dim b = _pages(_page), k = Math.Min((_view.Width - Dip(16)) / b.Width, (_view.Height - Dip(16)) / b.Height)
                                    e.Graphics.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic
                                    e.Graphics.DrawImage(b, CInt((_view.Width - b.Width * k) / 2), Dip(8), CInt(b.Width * k), CInt(b.Height * k))
                                End Sub
        Body.Controls.Add(_view)
        _prev = New Btn("", "back") With {.Location = New Point(Dip(24), Dip(514)), .Width = Dip(38)}
        _next = New Btn("", "forward") With {.Location = New Point(Dip(68), Dip(514)), .Width = Dip(38)}
        _where = AddLabel("", 116, 520, 300, 24, True)
        AddHandler _prev.Click, Sub() Turn(-1)
        AddHandler _next.Click, Sub() Turn(1)
        Body.Controls.Add(_prev)
        Body.Controls.Add(_next)
        AddHandler AddButton(Lang.T("Εκτύπωση…", "Print…"), Look.Primary, DialogResult.None).Click, Sub() Print()
        AddHandler AddButton(Lang.T("Αποθήκευση PDF…", "Save PDF…"), Look.Normal, DialogResult.None).Click, Sub() SaveAs("pdf")
        AddHandler AddButton(Lang.T("Κείμενο…", "Text…"), Look.Normal, DialogResult.None).Click, Sub() SaveAs("txt")
        AddButton(Lang.T("Κλείσιμο", "Close"), Look.Normal, DialogResult.Cancel)
        Turn(0)
    End Sub

    Private Sub Turn(by As Integer)
        _page = Math.Clamp(_page + by, 0, _pages.Count - 1)
        _prev.Enabled = _page > 0
        _next.Enabled = _page < _pages.Count - 1
        _where.Text = Lang.T("Σελίδα ", "Page ") & (_page + 1) & Lang.T(" από ", " of ") & _pages.Count
        _view.Invalidate()
    End Sub

    Private Sub MakePages()
        Dim g As Graphics = Nothing
        Dim y = 0.0F
        Const margin As Single = 90
        Using title As New Font("Segoe UI Semibold", 40, GraphicsUnit.Pixel), small As New Font("Segoe UI", 21, GraphicsUnit.Pixel), head As New Font("Segoe UI Semibold", 25, GraphicsUnit.Pixel),
            words As New Font("Segoe UI", 26, GraphicsUnit.Pixel), chord As New Font("Segoe UI Semibold", 25, GraphicsUnit.Pixel), purple As New SolidBrush(Color.FromArgb(88, 60, 200)), grey As New SolidBrush(Color.FromArgb(90, 98, 115)), black As New SolidBrush(Color.FromArgb(25, 28, 36)),
            f As New StringFormat(StringFormat.GenericTypographic)
            f.FormatFlags = f.FormatFlags Or StringFormatFlags.MeasureTrailingSpaces Or StringFormatFlags.NoWrap
            Dim fresh = Sub()
                            g?.Dispose()
                            Dim b As New Bitmap(PageW, PageH, PixelFormat.Format24bppRgb)
                            _pages.Add(b)
                            g = Graphics.FromImage(b)
                            g.Clear(Color.White)
                            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAlias
                            y = margin
                        End Sub
            Dim wide = Function(t As String, font As Font) g.MeasureString(t, font, New SizeF(100000, 1000), f).Width
            fresh()
            g.DrawString(_song.Display(), title, black, New RectangleF(margin, y, PageW - 2 * margin, 56), f)
            y += 60
            g.DrawString(_info, small, grey, margin, y, f)
            y += 54
            For i = 0 To _rows.Count - 1
                Dim r = _rows(i)
                If r.Heading <> "" Then
                    ' a heading never stands alone at the bottom
                    If y + 150 > PageH - margin Then fresh()
                    y += 14
                    g.DrawString(r.Heading, head, grey, margin, y, f)
                    y += 40
                    Continue For
                End If
                ' long lines go on in the next one
                Dim k = 0, more = True
                While more
                    If y + If(r.Words.Count > 0, 78, 44) > PageH - margin Then fresh()
                    Dim x = margin, chordEnd = margin
                    Dim began = k
                    While True
                        Dim word = k
                        For Each c In r.Chords.Where(Function(q) q.Word = word)
                            Dim at = Math.Max(x, chordEnd)
                            If r.Words.Count = 0 AndAlso at > PageW - margin - 60 Then at = margin : y += 44
                            g.DrawString(c.Name, chord, purple, at, y, f)
                            chordEnd = at + wide(c.Name, chord) + If(r.Words.Count = 0, 46, 12)
                        Next
                        If k >= r.Words.Count Then more = False : Exit While
                        Dim t = r.Words(k) & " ", w = wide(t, words)
                        If x + w > PageW - margin AndAlso k > began Then Exit While
                        g.DrawString(t, words, black, x, y + 32, f)
                        ' two chords on short words push the next word away
                        x += w
                        k += 1
                        Dim after = k
                        If chordEnd > x AndAlso r.Chords.Any(Function(q) q.Word = after) Then x = chordEnd
                    End While
                    y += If(r.Words.Count > 0, 78, 44)
                End While
            Next
        End Using
        g.Dispose()
    End Sub

    Private Sub Print()
        Try
            Using doc As New PrintDocument With {.DocumentName = _song.Display()}, ask As New PrintDialog With {.Document = doc, .UseEXDialog = True}
                If ask.ShowDialog(Me) <> DialogResult.OK Then Return
                Dim n = 0
                AddHandler doc.PrintPage, Sub(s, e)
                                              Dim page = e.PageBounds
                                              e.Graphics.DrawImage(_pages(n), New Rectangle(0, 0, page.Width, page.Height))
                                              n += 1
                                              e.HasMorePages = n < _pages.Count
                                          End Sub
                doc.Print()
            End Using
        Catch ex As Exception
            Log.Write("Print", ex)
            MsgDialog.Fail(Me, Lang.T("Η εκτύπωση δεν έγινε", "It was not printed"), ex.Message)
        End Try
    End Sub

    Private Sub SaveAs(kind As String)
        Using d As New SaveFileDialog With {.Filter = kind.ToUpperInvariant() & "|*." & kind, .FileName = Fmt.SafeName(_song.Display()) & "." & kind}
            If d.ShowDialog(Me) <> DialogResult.OK Then Return
            Try
                Save(d.FileName)
                _where.Text = Lang.T("Αποθηκεύτηκε", "Saved")
            Catch ex As Exception
                Log.Write("Chord sheet", ex)
                MsgDialog.Fail(Me, Lang.T("Δεν αποθηκεύτηκε", "It was not saved"), ex.Message)
            End Try
        End Using
    End Sub

    Friend Sub Save(target As String)
        If target.EndsWith(".txt", StringComparison.OrdinalIgnoreCase) Then
            File.WriteAllText(target, ChordSheet.ToText(_rows, _song.Display(), _info), New System.Text.UTF8Encoding(True))
            Return
        End If
        Dim jpeg = ImageCodecInfo.GetImageEncoders().First(Function(c) c.FormatID = ImageFormat.Jpeg.Guid)
        Using p As New EncoderParameters(1)
            p.Param(0) = New EncoderParameter(Encoder.Quality, 90L)
            ChordSheet.WritePdf(target, _pages.Select(Function(b)
                                                         Using ms As New MemoryStream
                                                             b.Save(ms, jpeg, p)
                                                             Return ms.ToArray()
                                                         End Using
                                                     End Function).ToList(), PageW, PageH)
        End Using
    End Sub

    Protected Overrides Sub OnFormClosed(e As FormClosedEventArgs)
        For Each b In _pages : b.Dispose() : Next
        MyBase.OnFormClosed(e)
    End Sub
End Class
