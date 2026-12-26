Imports System.Drawing
Imports System.Drawing.Imaging
Imports System.Drawing.Printing
Imports System.IO
Imports System.Media
Imports System.Threading
Imports System.Threading.Tasks
Imports System.Windows.Forms

''' <summary>The notes of an instrument: sheet music to read, print and save, and MIDI for other programs.</summary>
Public Class NotesDialog
    Inherits DialogBase

    Private ReadOnly _song As Song, _info As String, _semitones As Integer, _at As Double
    Private ReadOnly _track As New Choice, _amount As New Choice, _finest As New Choice, _names As Btn
    Private ReadOnly _box As New Panel, _paper As New Paper, _state As Label
    Private ReadOnly _listen As Btn, _print As Btn, _save As Btn
    Private ReadOnly _found As New Dictionary(Of (Track As Integer, Amount As Integer), List(Of NoteEvent))
    Private _pages As New List(Of List(Of PageShape)), _score As Score
    Private _cts As CancellationTokenSource, _sound As SoundPlayer, _fraction As Double

    ''' <summary>Many pages under each other; only what is seen is drawn.</summary>
    Private Class Paper
        Inherits Control
        Public Pages As New List(Of List(Of PageShape))
        Private _shown As New Dictionary(Of Integer, Bitmap)

        Public Sub New()
            SetStyle(ControlStyles.UserPaint Or ControlStyles.AllPaintingInWmPaint Or ControlStyles.OptimizedDoubleBuffer, True)
            SetStyle(ControlStyles.Selectable, False)
        End Sub

        Public Function PageHeight() As Integer
            Return CInt(Width * CLng(ScorePainter.PageH) \ ScorePainter.PageW)
        End Function

        Public Sub Forget()
            For Each b In _shown.Values : b.Dispose() : Next
            _shown.Clear()
        End Sub

        Protected Overrides Sub OnPaint(e As PaintEventArgs)
            e.Graphics.Clear(Theme.Back)
            Dim h = PageHeight() + Dip(12)
            For i = 0 To Pages.Count - 1
                Dim r = New Rectangle(0, i * h, Width, PageHeight())
                If Not r.IntersectsWith(e.ClipRectangle) Then Continue For
                Dim b As Bitmap = Nothing
                If Not _shown.TryGetValue(i, b) Then
                    ' pages far away give their memory back
                    Dim here = i
                    For Each k In _shown.Keys.Where(Function(q) Math.Abs(q - here) > 1).ToList() : _shown(k).Dispose() : _shown.Remove(k) : Next
                    b = New Bitmap(r.Width, r.Height, PixelFormat.Format24bppRgb)
                    Using g = Graphics.FromImage(b)
                        g.Clear(Color.White)
                        g.ScaleTransform(CSng(r.Width / ScorePainter.PageW), CSng(r.Width / ScorePainter.PageW))
                        ScorePainter.Draw(g, Pages(i))
                    End Using
                    _shown(i) = b
                End If
                e.Graphics.DrawImageUnscaled(b, r.Location)
                If Not Theme.Dark Then
                    ' white paper needs an edge on a light window
                    Using edge As New Pen(Color.FromArgb(205, 208, 216)) : e.Graphics.DrawRectangle(edge, r.X, r.Y, r.Width - 1, r.Height - 1) : End Using
                End If
            Next
        End Sub

        Protected Overrides Sub Dispose(disposing As Boolean)
            If disposing Then Forget()
            MyBase.Dispose(disposing)
        End Sub
    End Class

    Public Sub New(song As Song, info As String, semitones As Integer, at As Double, prefer As Integer)
        MyBase.New(Lang.T("Νότες: παρτιτούρα και MIDI", "Notes: sheet music and MIDI"), 820, 660)
        _song = song
        _info = info
        _semitones = semitones
        _at = at
        For Each k In song.Rows()
            ' the pieces of the drums are written together
            If k = Stems.Snare OrElse k = Stems.Toms OrElse k = Stems.Cymbals Then Continue For
            _track.Add(k.ToString(), ScoreMaker.NameOf_(song, k))
        Next
        _track.Value = If(song.Has(prefer), prefer, song.Rows()(0)).ToString()
        _amount.Add("-1", Lang.T("Μόνο οι καθαρές νότες", "Only the clear notes"))
        _amount.Add("0", Lang.T("Κανονικά", "Normal"))
        _amount.Add("1", Lang.T("Και οι αδύναμες νότες", "The faint notes too"))
        _amount.Value = "0"
        _finest.Add("2", Lang.T("Απλός ρυθμός (όγδοα)", "Simple rhythm (eighths)"))
        _finest.Add("1", Lang.T("Λεπτομερής ρυθμός (δέκατα έκτα)", "Detailed rhythm (sixteenths)"))
        _finest.Value = "1"
        _names = New Btn(Lang.T("Συγχορδίες", "Chords"), "check") With {.Checked = True}
        Dim x = Dip(24)
        For Each c In New Btn() {_track, _amount, _finest, _names}
            If c IsNot _names Then c.Width = Dip(If(c Is _track, 170, If(c Is _amount, 190, 250)))
            c.Location = New Point(x, Dip(14))
            x = c.Right + Dip(8)
            Body.Controls.Add(c)
        Next
        _box.Bounds = New Rectangle(Dip(24), Dip(58), Dip(772), Dip(494))
        _box.BackColor = Theme.Back
        _box.AutoScroll = True
        _box.Controls.Add(_paper)
        Body.Controls.Add(_box)
        Theme.Native(_box)
        _state = AddLabel("", 24, 560, 772, 24, True, 9)
        _save = AddButton(Lang.T("Αποθήκευση…", "Save…"), Look.Primary, DialogResult.None)
        _print = AddButton(Lang.T("Εκτύπωση…", "Print…"), Look.Normal, DialogResult.None)
        _listen = AddButton(Lang.T("Άκουσε τις νότες", "Listen to the notes"), Look.Normal, DialogResult.None)
        AddButton(Lang.T("Κλείσιμο", "Close"), Look.Normal, DialogResult.Cancel)
        AddHandler Body.Paint, Sub(s, e)
                                   If _cts Is Nothing Then Return
                                   Dim r = New Rectangle(Dip(24), Dip(586), Dip(772), Dip(4))
                                   Theme.Fill(e.Graphics, r, Dip(2), Theme.Hover)
                                   Theme.Fill(e.Graphics, New Rectangle(r.X, r.Y, CInt(r.Width * _fraction), r.Height), Dip(2), Theme.Accent)
                               End Sub
        AddHandler _track.Changed, Sub() Refresh_()
        AddHandler _amount.Changed, Sub() Refresh_()
        AddHandler _finest.Changed, Sub() Compose()
        AddHandler _names.Click, Sub()
                                     _names.Checked = Not _names.Checked
                                     Compose()
                                 End Sub
        AddHandler _save.Click, Async Sub() Await SaveAs()
        AddHandler _print.Click, Sub() Print()
        AddHandler _listen.Click, Async Sub() Await Listen()
        UpdateButtons()
    End Sub

    Protected Overrides Async Sub OnShown(e As EventArgs)
        MyBase.OnShown(e)
        If _pages.Count = 0 AndAlso _cts Is Nothing Then Await FindNotes()
    End Sub

    Private Function Track() As Integer
        Return Integer.Parse(_track.Value)
    End Function

    Private Async Sub Refresh_()
        Await FindNotes()
    End Sub

    Private Function Notes() As List(Of NoteEvent)
        Dim n As List(Of NoteEvent) = Nothing
        _found.TryGetValue((Track(), Integer.Parse(_amount.Value)), n)
        Return n
    End Function

    ''' <summary>Listens to the chosen instrument unless that was done before.</summary>
    Friend Async Function FindNotes() As Task
        StopSound()
        _cts?.Cancel()
        If Notes() Is Nothing Then
            Dim mine As New CancellationTokenSource, key = (Track:=Track(), Amount:=Integer.Parse(_amount.Value))
            _cts = mine
            _fraction = 0
            _state.ForeColor = Theme.Dim_
            _state.Text = Lang.T("Ακούω ποιες νότες παίζει…", "Listening to which notes it plays…")
            UpdateButtons()
            Dim report As IProgress(Of Double) = New Progress(Of Double)(Sub(v)
                                                                             If _cts IsNot mine Then Return
                                                                             _fraction = v
                                                                             Body.Invalidate(New Rectangle(0, Dip(584), Body.Width, Dip(8)))
                                                                         End Sub)
            Dim failure As Exception = Nothing, found As List(Of NoteEvent) = Nothing
            Try
                Dim ct = mine.Token
                found = Await Task.Run(Function() Transcriber.Find(_song, key.Track, key.Amount, Sub(v) report.Report(v), ct))
            Catch ex As OperationCanceledException
            Catch ex As Exception
                Log.Write("Notes", ex)
                failure = ex
            End Try
            mine.Dispose()
            If IsDisposed Then Return
            If found IsNot Nothing Then _found(key) = found
            If _cts IsNot mine Then Return              ' another instrument was chosen in the meantime
            _cts = Nothing
            Body.Invalidate()
            If failure IsNot Nothing Then
                UpdateButtons()
                _state.Text = Lang.T("Οι νότες δεν βρέθηκαν: ", "The notes were not found: ") & failure.Message.Split({CChar(vbCr), CChar(vbLf)})(0)
                Return
            End If
        Else
            _cts = Nothing
        End If
        Compose()
    End Function

    Private Sub Compose()
        Dim n = Notes()
        If n Is Nothing Then Return
        _names.Enabled = Not ScoreMaker.IsDrum(Track())
        _score = ScoreMaker.Build(_song, Track(), n, Integer.Parse(_finest.Value), _semitones, _names.Checked AndAlso _names.Enabled)
        _score.Info = _info
        _pages = If(n.Count = 0, New List(Of List(Of PageShape)), Engraver.Pages(_score, ScorePainter.PageW, ScorePainter.PageH))
        _paper.Forget()
        _paper.Pages = _pages
        _box.AutoScrollPosition = Point.Empty
        _paper.Location = New Point(0, 0)
        _paper.Width = _box.ClientSize.Width - If(_pages.Count > 0 AndAlso Not _box.VerticalScroll.Visible, SystemInformation.VerticalScrollBarWidth, 0)
        _paper.Height = Math.Max(1, _pages.Count * (_paper.PageHeight() + Dip(12)))
        _paper.Invalidate()
        _state.Text = Verdict(n)
        UpdateButtons()
    End Sub

    Private Function Verdict(n As List(Of NoteEvent)) As String
        If n.Count = 0 Then Return Lang.T("Δεν ακούστηκαν νότες σε αυτό το όργανο. Διάλεξε άλλο.", "No notes were heard in this instrument. Choose another one.")
        Dim t = n.Count & Lang.T(" νότες. ", " notes. ")
        Select Case Track()
            Case StemKind.Other : Return t & Lang.T("Εδώ παίζουν πολλά όργανα μαζί, γι' αυτό θα έχει αρκετά λάθη.", "Several instruments play here together, so expect many mistakes.")
            Case StemKind.Drums : Return t & If(_song.Has(Stems.Snare), "", Lang.T("Πιο σωστά βγαίνουν αν πρώτα χωρίσεις τα ντραμς (Εργαλεία).", "They come out better if you split the drums first (Tools)."))
            Case StemKind.Guitar : Return t & Lang.T("Σε γεμάτες συγχορδίες μπορεί να λείπουν νότες. Άκουσέ τες για να ελέγξεις.", "Notes may be missing from full chords. Listen to check them.")
            Case StemKind.Vocals : Return t & Lang.T("Η φωνή γλιστρά ανάμεσα στις νότες, γι' αυτό ο ρυθμός είναι κατά προσέγγιση.", "A voice slides between the notes, so the rhythm is approximate.")
            Case Else : Return t & Lang.T("Τις βρήκε ο υπολογιστής: άκουσέ τες για να ελέγξεις.", "The computer found them: listen to check them.")
        End Select
    End Function

    Private Sub UpdateButtons()
        Dim ready = _cts Is Nothing AndAlso _pages.Count > 0
        _save.Enabled = ready
        _print.Enabled = ready
        _listen.Enabled = ready
        _finest.Enabled = _cts Is Nothing
        _listen.Text = If(_sound Is Nothing, Lang.T("Άκουσε τις νότες", "Listen to the notes"), Lang.T("Σταμάτα", "Stop"))
        _listen.Invalidate()
    End Sub

    Private Async Function Listen() As Task
        If _sound IsNot Nothing Then
            StopSound()
            Return
        End If
        Dim n = Notes(), drums = ScoreMaker.IsDrum(Track())
        If n Is Nothing OrElse n.Count = 0 Then Return
        ' from where the song stands, or from the first note
        Dim from = If(n.Any(Function(q) q.Start >= _at AndAlso q.Start < _at + 20), _at, Math.Max(0, n(0).Start - 0.5))
        Dim original = If(drums AndAlso _song.Has(Stems.Snare), "", _song.TrackFile(Track())), key = _track.Value & _amount.Value
        _listen.Enabled = False
        Try
            Dim wav = Await Task.Run(Function() NoteSound.Wav(n, drums, original, from, Math.Min(120, _song.Seconds - from), If(drums, 0, _semitones)))
            If IsDisposed OrElse key <> _track.Value & _amount.Value Then Return
            Dim mine As New SoundPlayer(New MemoryStream(wav))
            _sound = mine
            UpdateButtons()
            mine.Load()
            mine.Play()
            Dim until = Date.UtcNow.AddSeconds((wav.Length - 44) / 2 / 22050 + 0.3)
            While _sound Is mine AndAlso Date.UtcNow < until : Await Task.Delay(100) : End While
            If _sound Is mine Then _sound = Nothing
            mine.Dispose()
        Catch ex As Exception
            Log.Write("Listen", ex)
            _sound = Nothing
        End Try
        If Not IsDisposed Then UpdateButtons()
    End Function

    Private Sub StopSound()
        Dim s = _sound
        _sound = Nothing
        s?.Stop()
        UpdateButtons()
    End Sub

    Private Sub Print()
        Try
            Using doc As New PrintDocument With {.DocumentName = _song.Display()}, ask As New PrintDialog With {.Document = doc, .UseEXDialog = True}
                If ask.ShowDialog(Me) <> DialogResult.OK Then Return
                Dim n = 0
                AddHandler doc.PrintPage, Sub(s, e)
                                              Dim to_ = e.PageBounds
                                              e.Graphics.TranslateTransform(-e.PageSettings.HardMarginX, -e.PageSettings.HardMarginY)
                                              Dim k = CSng(Math.Min(to_.Width / ScorePainter.PageW, to_.Height / ScorePainter.PageH))
                                              e.Graphics.ScaleTransform(k, k)
                                              ScorePainter.Draw(e.Graphics, _pages(n))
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

    Private Async Function SaveAs() As Task
        Dim name = Fmt.SafeName(_song.Display() & " - " & _score.Instrument)
        Using d As New SaveFileDialog With {.FileName = name, .Filter = Lang.T("Παρτιτούρα PDF|*.pdf|MIDI, αυτό το όργανο|*.mid|MIDI, όλα τα όργανα|*.mid|MusicXML για MuseScore (για διορθώσεις)|*.musicxml",
                                                                             "Sheet music PDF|*.pdf|MIDI, this instrument|*.mid|MIDI, all instruments|*.mid|MusicXML for MuseScore (to correct it)|*.musicxml")}
            If d.ShowDialog(Me) <> DialogResult.OK Then Return
            Try
                Await Save(d.FileName, d.FilterIndex)
                If _cts Is Nothing Then _state.Text = Lang.T("Αποθηκεύτηκε: ", "Saved: ") & Path.GetFileName(d.FileName)
            Catch ex As OperationCanceledException
            Catch ex As Exception
                Log.Write("Save notes", ex)
                MsgDialog.Fail(Me, Lang.T("Δεν αποθηκεύτηκε", "It was not saved"), ex.Message)
            End Try
        End Using
    End Function

    ''' <summary>1 PDF, 2 MIDI of this instrument, 3 MIDI of all, 4 MusicXML.</summary>
    Friend Async Function Save(target As String, kind As Integer) As Task
        Dim finest = Integer.Parse(_finest.Value), amount = Integer.Parse(_amount.Value)
        Select Case kind
            Case 1
                Dim jpeg = ImageCodecInfo.GetImageEncoders().First(Function(c) c.FormatID = ImageFormat.Jpeg.Guid)
                Dim made As New List(Of Byte())
                Using p As New EncoderParameters(1)
                    p.Param(0) = New EncoderParameter(Encoder.Quality, 90L)
                    For Each q In _pages
                        Using b = ScorePainter.Picture(q), m As New MemoryStream
                            b.Save(m, jpeg, p)
                            made.Add(m.ToArray())
                        End Using
                    Next
                End Using
                ChordSheet.WritePdf(target, made, ScorePainter.PageW, ScorePainter.PageH)
            Case 2
                ScoreFiles.WriteMidi(target, _song, New List(Of (Track As Integer, Notes As List(Of NoteEvent))) From {(Track(), Notes())}, True, finest, _semitones)
            Case 3
                Dim mine As New CancellationTokenSource
                _cts = mine
                UpdateButtons()
                Try
                    Dim parts As New List(Of (Track As Integer, Notes As List(Of NoteEvent)))
                    For i = 0 To _track.Count - 1
                        Dim k = Integer.Parse(_track.KeyAt(i)), n As List(Of NoteEvent) = Nothing, ct = mine.Token
                        If k = Stems.Recording Then Continue For
                        _fraction = i / _track.Count
                        Body.Invalidate(New Rectangle(0, Dip(584), Body.Width, Dip(8)))
                        _state.Text = Lang.T("Ακούω: ", "Listening: ") & _track.NameAt(i)
                        If Not _found.TryGetValue((k, amount), n) Then
                            n = Await Task.Run(Function() Transcriber.Find(_song, k, amount, Nothing, ct))
                            _found((k, amount)) = n
                        End If
                        ct.ThrowIfCancellationRequested()
                        If n.Count > 0 Then parts.Add((k, n))
                    Next
                    ScoreFiles.WriteMidi(target, _song, parts, True, finest, _semitones)
                Finally
                    If _cts Is mine Then _cts = Nothing
                    mine.Dispose()
                    If Not IsDisposed Then
                        Body.Invalidate()
                        UpdateButtons()
                    End If
                End Try
            Case Else
                ScoreFiles.WriteMusicXml(target, _score)
        End Select
    End Function

    Friend ReadOnly Property PageCount As Integer
        Get
            Return _pages.Count
        End Get
    End Property
    Friend Sub Choose(track As Integer)
        _track.Value = track.ToString()
    End Sub

    Protected Overrides Sub OnFormClosing(e As FormClosingEventArgs)
        _cts?.Cancel()
        StopSound()
        MyBase.OnFormClosing(e)
    End Sub
End Class
