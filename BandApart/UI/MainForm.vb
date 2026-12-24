Imports System.Drawing
Imports System.IO
Imports System.Threading
Imports System.Threading.Tasks
Imports System.Windows.Forms

Public Class MainForm
    Inherits Form

    Private ReadOnly _set As AppSettings
    Private _songs As List(Of Song)
    Private _song As Song
    Private _engine As MixEngine
    Private _player As Player
    Private ReadOnly _queue As New Queue(Of String)
    Private _job As CancellationTokenSource
    Private _lyricsJob As CancellationTokenSource
    Private _forceCpu As Boolean
    Public Property Rebuild As Boolean

    ' left
    Private ReadOnly _side As New Panel, _open As Btn, _list As New SongList, _card As New JobCard, _library As New Label
    ' right
    Private ReadOnly _main As New Panel, _empty As New EmptyView, _songPanel As New Panel, _head As New Panel, _content As New Panel, _bar As New Panel
    Private ReadOnly _tabMixer As Btn, _tabLyrics As Btn, _export As Btn, _settings As Btn
    Private ReadOnly _mixer As New MixerView, _lyricsPage As New Panel, _lyricsBar As New Panel, _lyrics As New LyricsView
    Private ReadOnly _makeLyrics As Btn, _lyricsLang As New Choice, _editLyrics As Btn, _saveLrc As Btn, _lyricsState As New Label
    ' player bar
    Private ReadOnly _play As Btn, _start As Btn, _back As Btn, _fwd As Btn, _loop As Btn, _ramp As Btn, _click As Btn, _karaoke As Btn
    Private ReadOnly _speed As New Slider, _pitch As New Slider, _volume As New Slider
    Private ReadOnly _tips As New ToolTip With {.InitialDelay = 500, .ReshowDelay = 100}
    Private ReadOnly _timer As New System.Windows.Forms.Timer With {.Interval = 33}
    Private ReadOnly _saveTimer As New System.Windows.Forms.Timer With {.Interval = 1200}
    Private _mixHint As String = ""
    Private _chordNow As String = ""
    Private _timeText As String = ""

    Public Sub New(settings As AppSettings)
        _set = settings
        AutoScaleMode = AutoScaleMode.None
        Text = "BandApart"
        Icon = Theme.AppIcon()
        Font = Theme.F(9.5F)
        BackColor = Theme.Back
        ForeColor = Theme.Ink
        KeyPreview = True
        AllowDrop = True
        DoubleBuffered = True
        Dim area = Screen.PrimaryScreen.WorkingArea
        MinimumSize = New Size(Math.Min(Dip(1080), area.Width), Math.Min(Dip(660), area.Height))
        Size = New Size(Math.Min(area.Width, Math.Max(MinimumSize.Width, If(settings.WindowW > 0, settings.WindowW, Dip(1280)))),
                        Math.Min(area.Height, Math.Max(MinimumSize.Height, If(settings.WindowH > 0, settings.WindowH, Dip(800)))))
        StartPosition = FormStartPosition.CenterScreen
        If settings.Maximized Then WindowState = FormWindowState.Maximized

        ' ---------- left side ----------
        _side.Dock = DockStyle.Left
        _side.Width = Dip(268)
        _side.BackColor = Theme.Panel
        Dim brand As New Panel With {.Dock = DockStyle.Top, .Height = Dip(66), .BackColor = Theme.Panel}
        Dim logo = Theme.Logo(Dip(32))
        AddHandler brand.Paint, Sub(s, e)
                                    e.Graphics.DrawImage(logo, Dip(16), Dip(17))
                                    Theme.Text(e.Graphics, "BandApart", Theme.F(14, True), New Rectangle(Dip(58), Dip(12), Dip(150), Dip(42)), Theme.Ink, LeftText)
                                End Sub
        _settings = New Btn("", "gear", Look.Ghost) With {.Width = Dip(36)}
        _settings.Location = New Point(_side.Width - Dip(48), Dip(15))
        brand.Controls.Add(_settings)
        Dim openBox As New Panel With {.Dock = DockStyle.Top, .Height = Dip(54), .BackColor = Theme.Panel, .Padding = New Padding(Dip(16), Dip(4), Dip(16), Dip(10))}
        _open = New Btn(Lang.T("Άνοιγμα τραγουδιού", "Open a song"), "plus", Look.Primary) With {.Dock = DockStyle.Fill}
        openBox.Controls.Add(_open)
        _library.Dock = DockStyle.Top
        _library.Height = Dip(30)
        _library.Font = Theme.F(8.5F, True)
        _library.ForeColor = Theme.Dim_
        _library.Padding = New Padding(Dip(18), Dip(8), 0, 0)
        _library.UseMnemonic = False
        _list.Dock = DockStyle.Fill
        _list.BackColor = Theme.Panel
        _card.Dock = DockStyle.Bottom
        _card.Visible = False
        _side.Controls.Add(_list)
        _side.Controls.Add(_card)
        _side.Controls.Add(_library)
        _side.Controls.Add(openBox)
        _side.Controls.Add(brand)

        ' ---------- song ----------
        _main.Dock = DockStyle.Fill
        _main.BackColor = Theme.Back
        _head.Dock = DockStyle.Top
        _head.Height = Dip(84)
        _head.BackColor = Theme.Back
        _tabMixer = New Btn(Lang.T("Μίκτης", "Mixer"), "mixer") With {.Checked = True}
        _tabLyrics = New Btn(Lang.T("Στίχοι", "Lyrics"), "lyrics")
        _export = New Btn(Lang.T("Εξαγωγή", "Export"), "export", Look.Primary)
        _head.Controls.Add(_tabMixer)
        _head.Controls.Add(_tabLyrics)
        _head.Controls.Add(_export)
        AddHandler _head.Resize, Sub() LayoutHead()
        AddHandler _head.Paint, AddressOf PaintHead

        _content.Dock = DockStyle.Fill
        _content.BackColor = Theme.Back
        _content.Padding = New Padding(0, 0, 0, Dip(4))
        _mixer.Dock = DockStyle.Fill
        _lyricsPage.Dock = DockStyle.Fill
        _lyricsPage.Visible = False
        _lyricsPage.BackColor = Theme.Back
        _lyrics.Dock = DockStyle.Fill
        _lyrics.EmptyText = Lang.T("Δεν υπάρχουν στίχοι ακόμη. Πάτησε «Δημιουργία στίχων» για να γραφτούν από τη φωνή του τραγουδιού.", "No lyrics yet. Press ""Create lyrics"" to write them down from the vocals of the song.")
        _lyricsBar.Dock = DockStyle.Top
        _lyricsBar.Height = Dip(46)
        _lyricsBar.BackColor = Theme.Back
        _makeLyrics = New Btn(Lang.T("Δημιουργία στίχων", "Create lyrics"), "vocals")
        For Each l In {("auto", Lang.T("Αυτόματη γλώσσα", "Detect language")), ("el", "Ελληνικά"), ("en", "English"), ("es", "Español"), ("it", "Italiano"), ("fr", "Français"), ("de", "Deutsch"), ("pt", "Português"), ("tr", "Türkçe"), ("ru", "Русский"), ("ja", "日本語"), ("ko", "한국어")}
            _lyricsLang.Add(l.Item1, l.Item2)
        Next
        _lyricsLang.Value = settings.LyricsLanguage
        _lyricsLang.Width = Dip(180)
        _editLyrics = New Btn(Lang.T("Επεξεργασία", "Edit"), "edit")
        _saveLrc = New Btn(Lang.T("Αποθήκευση LRC", "Save LRC"), "export")
        Dim x = Dip(20)
        For Each b In New Control() {_makeLyrics, _lyricsLang, _editLyrics, _saveLrc}
            b.Location = New Point(x, Dip(2))
            _lyricsBar.Controls.Add(b)
            x = b.Right + Dip(8)
        Next
        _lyricsState.AutoSize = False
        _lyricsState.Bounds = New Rectangle(x + Dip(4), Dip(2), Dip(200), Dip(36))
        _lyricsState.TextAlign = ContentAlignment.MiddleLeft
        _lyricsState.ForeColor = Theme.Dim_
        _lyricsState.AutoEllipsis = True
        _lyricsBar.Controls.Add(_lyricsState)
        AddHandler _lyricsBar.Resize, Sub() _lyricsState.Width = Math.Max(Dip(10), _lyricsBar.Width - _lyricsState.Left - Dip(8))
        _lyricsPage.Controls.Add(_lyrics)
        _lyricsPage.Controls.Add(_lyricsBar)
        _content.Controls.Add(_mixer)
        _content.Controls.Add(_lyricsPage)

        ' ---------- player ----------
        _bar.Dock = DockStyle.Bottom
        _bar.Height = Dip(84)
        _bar.BackColor = Theme.Panel
        _play = New Btn("", "play", Look.Primary) With {.Circle = True, .Size = New Size(Dip(50), Dip(50)), .IconSize = 22}
        _start = New Btn("", "start", Look.Ghost) With {.Width = Dip(36)}
        _back = New Btn("", "back", Look.Ghost) With {.Width = Dip(36)}
        _fwd = New Btn("", "forward", Look.Ghost) With {.Width = Dip(36)}
        _loop = New Btn("", "loop") With {.Width = Dip(40)}
        _ramp = New Btn("+5%") With {.Width = Dip(52)}
        _click = New Btn("", "metronome") With {.Width = Dip(40)}
        _karaoke = New Btn(Lang.T("Καραόκε", "Karaoke"), "vocals")
        _speed.Caption = Lang.T("Ταχύτητα", "Speed") : _speed.Minimum = 0.5 : _speed.Maximum = 1.5 : _speed.StepSize = 0.05 : _speed.DefaultValue = 1
        _speed.Format = Function(v) CInt(v * 100) & "%"
        _speed.Value = 1
        _pitch.Caption = Lang.T("Τόνος", "Pitch") : _pitch.Minimum = -6 : _pitch.Maximum = 6 : _pitch.StepSize = 1 : _pitch.DefaultValue = 0
        _pitch.Format = Function(v) If(v > 0, "+", "") & CInt(v)
        _volume.Caption = Lang.T("Ένταση", "Volume") : _volume.Maximum = 1.5 : _volume.StepSize = 0.05 : _volume.DefaultValue = 0.9
        _volume.Format = Function(v) CInt(v * 100) & "%"
        _volume.Value = settings.Volume
        For Each c In New Control() {_play, _start, _back, _fwd, _loop, _ramp, _click, _karaoke, _speed, _pitch, _volume}
            _bar.Controls.Add(c)
        Next
        AddHandler _bar.Resize, Sub() LayoutBar()
        AddHandler _bar.Paint, AddressOf PaintBar

        _songPanel.Dock = DockStyle.Fill
        _songPanel.BackColor = Theme.Back
        _songPanel.Visible = False
        _songPanel.Controls.Add(_content)
        _songPanel.Controls.Add(_head)
        _songPanel.Controls.Add(_bar)
        _empty.Dock = DockStyle.Fill
        _main.Controls.Add(_songPanel)
        _main.Controls.Add(_empty)
        Controls.Add(_main)
        Controls.Add(_side)

        ' the space bar belongs to play/pause, so no button may keep the focus
        For Each b In {_play, _start, _back, _fwd, _loop, _ramp, _click, _karaoke, _tabMixer, _tabLyrics, _export, _settings, _open, _makeLyrics, _lyricsLang, _editLyrics, _saveLrc}
            b.TabStop = False
        Next

        ' ---------- events ----------
        AddHandler _open.Click, Sub() PickFiles()
        AddHandler _empty.Click, Sub() PickFiles()
        AddHandler _settings.Click, Sub() ShowSettings()
        AddHandler _list.SelectedIndexChanged, Sub()
                                                    Dim s = TryCast(_list.SelectedItem, Song)
                                                    If s IsNot Nothing Then SelectSong(s)
                                                End Sub
        AddHandler _list.MouseUp, AddressOf ListMenu
        AddHandler _card.CancelClicked, Sub() CancelJob()
        AddHandler _tabMixer.Click, Sub() ShowTab(False)
        AddHandler _tabLyrics.Click, Sub() ShowTab(True)
        AddHandler _export.Click, Sub() ShowExport()
        AddHandler _play.Click, Sub() TogglePlay()
        AddHandler _start.Click, Sub() SeekTo(If(_engine IsNot Nothing AndAlso _engine.LoopOn, _engine.LoopStart / Pcm.Rate, 0))
        AddHandler _back.Click, Sub() Skip(-5)
        AddHandler _fwd.Click, Sub() Skip(5)
        AddHandler _loop.Click, Sub() ToggleLoop()
        AddHandler _ramp.Click, Sub() ToggleRamp()
        AddHandler _click.Click, Sub() ToggleClick()
        AddHandler _karaoke.Click, Sub() ToggleKaraoke()
        AddHandler _speed.Moved, Sub() If _engine IsNot Nothing Then _engine.Speed = _speed.Value
        AddHandler _pitch.Moved, Sub() SetPitch()
        AddHandler _volume.Moved, Sub()
                                      If _engine IsNot Nothing Then _engine.Master = CSng(_volume.Value)
                                      _set.Volume = CSng(_volume.Value)
                                  End Sub
        AddHandler _mixer.SeekTo, Sub(s, t) SeekTo(t)
        AddHandler _mixer.LoopDrawn, Sub()
                                         If _engine.LoopOn Then SeekTo(_engine.LoopStart / Pcm.Rate)
                                         UpdateButtons()
                                     End Sub
        AddHandler _mixer.MixChanged, Sub() MixChanged()
        AddHandler _mixer.MouseMove, Sub(s, e)
                                         Dim h = _mixer.HintAt(e.Location)
                                         If h <> _mixHint Then _mixHint = h : _tips.SetToolTip(_mixer, h)
                                     End Sub
        AddHandler _lyrics.SeekTo, Sub(s, t) SeekTo(t)
        AddHandler _makeLyrics.Click, Sub() MakeLyrics()
        AddHandler _lyricsLang.Changed, Sub()
                                            _set.LyricsLanguage = _lyricsLang.Value
                                            _set.Save()
                                        End Sub
        AddHandler _editLyrics.Click, Sub() EditLyrics()
        AddHandler _saveLrc.Click, Sub() SaveLrc()
        AddHandler _timer.Tick, Sub() Tick()
        AddHandler _saveTimer.Tick, Sub()
                                        _saveTimer.Stop()
                                        SaveSong()
                                    End Sub
        For Each tip In {(DirectCast(_play, Control), Lang.T("Αναπαραγωγή / παύση (Space)", "Play / pause (Space)")), (_start, Lang.T("Από την αρχή (Home)", "To the start (Home)")),
                         (_back, Lang.T("5 δευτερόλεπτα πίσω (←)", "5 seconds back (←)")), (_fwd, Lang.T("5 δευτερόλεπτα μπροστά (→)", "5 seconds forward (→)")),
                         (_loop, Lang.T("Επανάληψη τμήματος (L). Σύρε στον χάρακα για να το διαλέξεις.", "Loop a part (L). Drag the ruler to choose it.")),
                         (_ramp, Lang.T("Σε κάθε επανάληψη η ταχύτητα ανεβαίνει 5%, μέχρι το κανονικό", "Each repeat is 5% faster, up to normal speed")),
                         (_click, Lang.T("Μετρονόμος στον ρυθμό του τραγουδιού", "Metronome on the beat of the song")), (_karaoke, Lang.T("Χωρίς φωνή (K)", "Without vocals (K)")),
                         (_settings, Lang.T("Ρυθμίσεις", "Settings")), (_speed, Lang.T("Διπλό κλικ: κανονική ταχύτητα", "Double-click: normal speed")), (_pitch, Lang.T("Ημιτόνια. Διπλό κλικ: αρχικός τόνος", "Semitones. Double-click: original pitch"))}
            _tips.SetToolTip(tip.Item1, tip.Item2)
        Next

        LayoutHead()
        LayoutBar()
        _songs = SongLibrary.LoadAll()
        RefreshList(Nothing)
        UpdateButtons()
        _timer.Start()
    End Sub

    Protected Overrides Sub OnHandleCreated(e As EventArgs)
        MyBase.OnHandleCreated(e)
        Theme.TitleBar(Me)
    End Sub

    Protected Overrides Async Sub OnShown(e As EventArgs)
        MyBase.OnShown(e)
        Updater.RemoveOld()
        If Program.SelfTest IsNot Nothing Then Return
        Try
            Dim info = Await Updater.CheckAsync()
            If info Is Nothing OrElse IsDisposed OrElse _job IsNot Nothing Then Return
            If Not MsgDialog.Ask(Me, Lang.T("Νέα έκδοση ", "New version ") & info.Version.ToString(3), If(info.Notes <> "", info.Notes, Lang.T("Διορθώσεις και βελτιώσεις.", "Fixes and improvements.")), Lang.T("Ενημέρωση", "Update")) Then Return
            UseWaitCursor = True
            Await Updater.InstallAsync(info)
            UseWaitCursor = False
            If _job IsNot Nothing Then
                MsgDialog.Info(Me, Lang.T("Η ενημέρωση είναι έτοιμη", "The update is ready"), Lang.T("Θα ισχύσει στο επόμενο άνοιγμα.", "It takes effect at the next start."))
                Return
            End If
            Program.RestartAfterExit = True
            Close()
        Catch ex As Exception
            UseWaitCursor = False
            Log.Write("Update", ex)       ' no connection is not worth a message
        End Try
    End Sub

    ' ---------- layout ----------

    Private Sub LayoutHead()
        Dim x = _head.Width - Dip(16)
        For Each b In {_export, _tabLyrics, _tabMixer}
            x -= b.Width
            b.Location = New Point(x, Dip(24))
            x -= Dip(If(b Is _export, 20, 6))
        Next
        _head.Invalidate()
    End Sub

    Private Sub LayoutBar()
        Dim cy = _bar.Height \ 2
        Dim x = Dip(16)
        For Each b In {_start, _back, _play, _fwd}
            b.Location = New Point(x, cy - b.Height \ 2)
            x = b.Right + Dip(4)
        Next
        _timeX = x + Dip(8)
        x = _timeX + Dip(96)
        ' in a narrow window the karaoke button shows only its icon
        Dim wide = _bar.Width - x >= Dip(620)
        _karaoke.Text = If(wide, Lang.T("Καραόκε", "Karaoke"), "")
        _karaoke.Fit()
        If Not wide Then _karaoke.Width = Dip(40)
        For Each b In {_loop, _ramp, _click, _karaoke}
            b.Location = New Point(x, cy - b.Height \ 2)
            x = b.Right + Dip(6)
        Next
        ' the three sliders share what is left
        Dim room = _bar.Width - x - Dip(16)
        Dim w = Math.Clamp((room - Dip(34)) \ 3, Dip(56), Dip(170))
        x = _bar.Width - Dip(16)
        For Each s In {_volume, _pitch, _speed}
            x -= w
            s.Bounds = New Rectangle(x, cy - Dip(20), w, Dip(40))
            x -= Dip(16)
        Next
        _bar.Invalidate()
    End Sub
    Private _timeX As Integer

    Private Sub PaintHead(sender As Object, e As PaintEventArgs)
        If _song Is Nothing Then Return
        Dim g = e.Graphics
        Dim room = _tabMixer.Left - Dip(36)
        Theme.Text(g, _song.Title, Theme.F(16, True), New Rectangle(Dip(20), Dip(12), room, Dip(34)), Theme.Ink, LeftText)
        Dim x = Dip(20)
        If _song.Artist <> "" Then
            Dim w = Math.Min(TextWidth(_song.Artist, Theme.F(9.5F)) + Dip(4), room \ 3)
            Theme.Text(g, _song.Artist, Theme.F(9.5F), New Rectangle(x, Dip(50), w, Dip(22)), Theme.Dim_, LeftText)
            x += w + Dip(10)
        End If
        Dim shift = CInt(_pitch.Value)
        Dim chips As New List(Of String)
        If _song.Analysis.Bpm > 0 Then chips.Add(CInt(_song.Analysis.Bpm * _speed.Value) & " BPM")
        If _song.Analysis.Key <> "" Then chips.Add(Lang.T("Τονικότητα ", "Key ") & Analyzer.Transpose(_song.Analysis.Key, shift))
        chips.Add(_song.ModelName)
        For Each c In chips
            Dim w = TextWidth(c, Theme.F(8.5F, True)) + Dip(18)
            If x + w > room Then Exit For
            Theme.Fill(g, New Rectangle(x, Dip(50), w, Dip(22)), Dip(11), Theme.Raised)
            Theme.Text(g, c, Theme.F(8.5F, True), New Rectangle(x, Dip(50), w, Dip(22)), Theme.Dim_, CenterText)
            x += w + Dip(6)
        Next
    End Sub

    Private Sub PaintBar(sender As Object, e As PaintEventArgs)
        Using p As New Pen(Theme.Line)
            e.Graphics.DrawLine(p, 0, 0, _bar.Width, 0)
        End Using
        If _song Is Nothing Then Return
        Theme.Text(e.Graphics, _timeText, Theme.F(13, True), New Rectangle(_timeX, Dip(20), Dip(90), Dip(24)), Theme.Ink, LeftText)
        Dim second = If(_chordNow <> "", _chordNow & "  ·  ", "") & Fmt.Time(_song.Seconds)
        Theme.Text(e.Graphics, second, Theme.F(9), New Rectangle(_timeX, Dip(43), Dip(90), Dip(20)), Theme.Dim_, LeftText)
    End Sub

    Private Sub ShowTab(lyrics As Boolean)
        _tabMixer.Checked = Not lyrics
        _tabLyrics.Checked = lyrics
        _lyricsPage.Visible = lyrics
        _mixer.Visible = Not lyrics
    End Sub

    ' ---------- library ----------

    Private Sub RefreshList(choose As Song)
        _list.BeginUpdate()
        _list.Items.Clear()
        For Each s In _songs : _list.Items.Add(s) : Next
        _list.EndUpdate()
        _library.Text = Lang.T("ΒΙΒΛΙΟΘΗΚΗ", "LIBRARY") & If(_songs.Count > 0, "  ·  " & _songs.Count, "")
        If choose IsNot Nothing Then _list.SelectedItem = choose
        If _songs.Count = 0 Then SelectSong(Nothing)
    End Sub

    Private Async Sub SelectSong(song As Song)
        If song Is _song Then Return
        CloseSong()
        If song Is Nothing Then Return
        Try
            _engine = New MixEngine(song.StemFiles()) With {.State = song.Mix, .Master = CSng(_volume.Value), .Beats = song.Analysis.Beats.Select(Function(b) CLng(b * Pcm.Rate)).ToArray()}
        Catch ex As Exception
            Log.Write("Open " & song.Folder, ex)
            MsgDialog.Fail(Me, Lang.T("Το τραγούδι δεν άνοιξε", "The song could not be opened"), ex.Message)
            Return
        End Try
        _song = song
        _player = New Player(_engine)
        AddHandler _player.Ended, Sub()
                                      _engine.Position = 0
                                      UpdateButtons()
                                  End Sub
        AddHandler _player.Failed, Sub(s, ex)
                                       Log.Write("Playback", ex)
                                       UpdateButtons()
                                       MsgDialog.Fail(Me, Lang.T("Η αναπαραγωγή σταμάτησε", "Playback stopped"), ex.Message)
                                   End Sub
        _speed.Value = 1 : _pitch.Value = 0
        _mixer.ChordShift = 0
        _mixer.Open(song, _engine)
        _lyrics.Open(song.Lyrics)
        _songPanel.Visible = True
        _empty.Visible = False
        _head.Invalidate()
        UpdateButtons()
        Tick()
        Try
            Dim p = Await Task.Run(Function() Peaks.Load(song))
            If Not IsDisposed Then _mixer.SetPeaks(song, p)
        Catch ex As Exception
            Log.Write("Waveforms", ex)      ' the song can have been deleted meanwhile
        End Try
    End Sub

    Private Sub CloseSong()
        If _saveTimer.Enabled Then _saveTimer.Stop() : SaveSong()
        _player?.Dispose()
        _player = Nothing
        _mixer.Open(Nothing, Nothing)
        _lyrics.Open(Nothing)
        _engine?.Dispose()
        _engine = Nothing
        _song = Nothing
        _songPanel.Visible = False
        _empty.Visible = True
    End Sub

    Private Sub SaveSong()
        If _song Is Nothing Then Return
        Try
            _song.Save()
        Catch ex As Exception
            Log.Write("Save song", ex)
        End Try
    End Sub

    Private Sub ListMenu(sender As Object, e As MouseEventArgs)
        If e.Button <> MouseButtons.Right Then Return
        Dim i = _list.IndexAt(e.Location)
        If i < 0 Then Return
        _list.SelectedIndex = i
        Dim song = DirectCast(_list.Items(i), Song)
        Dim m As New ContextMenuStrip
        m.Items.Add(Lang.T("Μετονομασία…", "Rename…"), Nothing, Sub() Rename(song))
        m.Items.Add(Lang.T("Εξαγωγή…", "Export…"), Nothing, Sub() ShowExport())
        m.Items.Add(New ToolStripSeparator)
        m.Items.Add(Lang.T("Διαγραφή…", "Delete…"), Nothing, Sub() DeleteSong(song))
        Theme.StyleMenu(m)
        AddHandler m.Closed, Sub() BeginInvoke(Sub() m.Dispose())
        m.Show(_list, e.Location)
    End Sub

    Private Sub Rename(song As Song)
        Using d As New RenameDialog(song)
            If d.ShowDialog(Me) <> DialogResult.OK Then Return
            Try
                d.Apply(song)
            Catch ex As Exception
                Log.Write("Rename", ex)
                MsgDialog.Fail(Me, Lang.T("Η αλλαγή δεν αποθηκεύτηκε", "The change was not saved"), ex.Message)
            End Try
        End Using
        _list.Invalidate()
        _head.Invalidate()
    End Sub

    Private Sub DeleteSong(song As Song)
        If song Is _song AndAlso _lyricsJob IsNot Nothing Then
            MsgDialog.Info(Me, Lang.T("Γράφονται στίχοι", "Lyrics are being written"), Lang.T("Περίμενε να τελειώσουν ή ακύρωσέ τους πρώτα.", "Wait until they are ready or cancel them first."))
            Return
        End If
        If Not MsgDialog.Ask(Me, Lang.T("Διαγραφή από τη βιβλιοθήκη;", "Delete from the library?"), song.Display() & vbCrLf & vbCrLf &
                             Lang.T("Σβήνονται τα χωρισμένα όργανα και οι στίχοι. Το αρχικό αρχείο σου δεν πειράζεται.", "The separated stems and the lyrics are removed. Your original file is not touched."), Lang.T("Διαγραφή", "Delete"), True) Then Return
        If song Is _song Then CloseSong()
        Try
            Directory.Delete(song.Folder, True)
        Catch ex As Exception
            Log.Write("Delete " & song.Folder, ex)
            MsgDialog.Fail(Me, Lang.T("Δεν διαγράφηκε εντελώς", "It was not removed completely"), ex.Message)
            If File.Exists(Path.Combine(song.Folder, "song.json")) AndAlso song.StemFiles().All(Function(f) File.Exists(f)) Then
                RefreshList(song)
                Return
            End If
        End Try
        _songs.Remove(song)
        RefreshList(Nothing)
    End Sub

    ' ---------- separating ----------

    Private Sub PickFiles()
        Using d As New OpenFileDialog With {.Multiselect = True, .Title = Lang.T("Διάλεξε τραγούδια", "Choose songs"),
            .Filter = Lang.T("Ήχος και βίντεο", "Audio and video") & "|" & String.Join(";", Ffmpeg.Extensions.Select(Function(x) "*" & x)) & "|" & Lang.T("Όλα τα αρχεία", "All files") & "|*.*"}
            If d.ShowDialog(Me) = DialogResult.OK Then AddFiles(d.FileNames)
        End Using
    End Sub

    Public Sub AddFiles(files As IEnumerable(Of String))
        Dim added = 0
        For Each f In files
            If Directory.Exists(f) Then
                Try
                    For Each inner In Directory.GetFiles(f, "*", New EnumerationOptions With {.RecurseSubdirectories = True, .IgnoreInaccessible = True}).Where(Function(n) Ffmpeg.IsMedia(n)).OrderBy(Function(n) n)
                        _queue.Enqueue(inner) : added += 1
                    Next
                Catch ex As Exception
                    Log.Write("Folder " & f, ex)
                End Try
            ElseIf File.Exists(f) Then
                _queue.Enqueue(f) : added += 1
            End If
        Next
        If added = 0 Then Return
        _card.Waiting = _queue.Count
        _card.Invalidate()
        If _job Is Nothing Then RunQueue()
    End Sub

    Private Sub CancelJob()
        If _job Is Nothing Then Return
        If _queue.Count > 0 AndAlso Not MsgDialog.Ask(Me, Lang.T("Ακύρωση όλων;", "Cancel all?"), Lang.T($"Περιμένουν ακόμη {_queue.Count} τραγούδια.", $"{_queue.Count} more songs are waiting."), Lang.T("Ακύρωση όλων", "Cancel all"), True) Then Return
        _queue.Clear()
        If _job Is Nothing Then Return          ' it finished while the question was open
        _card.Detail = Lang.T("Ακύρωση…", "Cancelling…")
        _card.Invalidate()
        _job.Cancel()
    End Sub

    Private Sub PickModel(ByRef spec As ModelSpec, ByRef gpu As GpuInfo)
        gpu = If(_forceCpu, Nothing, BandApart.Gpu.Choose(_set.Device))
        spec = If(_set.Model = "auto", Nothing, ModelSpec.ById(_set.Model))
        If spec Is Nothing Then spec = ModelSpec.Best(If(gpu Is Nothing, 0, gpu.VramGb))
    End Sub

    Private Async Sub RunQueue()
        Dim problems As New List(Of String)
        _job = New CancellationTokenSource
        Try
            While _queue.Count > 0
                Dim spec As ModelSpec = Nothing, gpu As GpuInfo = Nothing
                PickModel(spec, gpu)
                Dim reason = Lang.T($"Για τον διαχωρισμό χρειάζεται το μοντέλο {spec.Name}. Μετά δουλεύει χωρίς ίντερνετ.", $"Separating needs the model {spec.Name}. After that it works without internet.")
                If spec.Spectral Then reason &= " " & Lang.T("Ο δημιουργός του δεν δηλώνει άδεια χρήσης: για προσωπική χρήση.", "Its author states no licence: for personal use.")
                If Not DownloadDialog.Ensure(Me, {"ffmpeg", "onnxruntime", "directml", spec.AssetId}, reason) Then
                    _queue.Clear()
                    Exit While
                End If
                Dim file = _queue.Dequeue()
                _card.Title = Path.GetFileNameWithoutExtension(file)
                _card.Detail = ""
                _card.Fraction = 0
                _card.Waiting = _queue.Count
                _card.Visible = True
                _card.Invalidate()
                Dim report As IProgress(Of JobProgress) = New Progress(Of JobProgress)(
                    Sub(p)
                        If _job Is Nothing OrElse _job.IsCancellationRequested Then Return
                        _card.Detail = p.Stage & If(p.Detail <> "", " · " & p.Detail, "")
                        _card.Fraction = p.Fraction
                        _card.Invalidate()
                    End Sub)
                Log.Write($"Separating with {spec.Id} on {If(gpu Is Nothing, "CPU", gpu.Name)}")
                Dim clock = Stopwatch.StartNew()
                Try
                    Dim song = Await Task.Run(Function() Job.SeparateAsync(file, spec, If(gpu Is Nothing, -1, gpu.Index), Sub(p) report.Report(p), _job.Token))
                    Log.Write($"Done in {clock.Elapsed.TotalSeconds:0} s for {song.Seconds:0} s of audio")
                    _songs.Insert(0, song)
                    ' do not interrupt someone who is listening
                    RefreshList(If(_player IsNot Nothing AndAlso _player.Playing, _song, song))
                Catch ex As OperationCanceledException
                    Exit While
                Catch ex As GpuFailedException
                    Log.Write("Graphics card", ex)
                    If Not AfterGpuFailure(spec, ex) Then
                        _queue.Clear()
                        Exit While
                    End If
                    ' the same song again, before the others
                    Dim rest = _queue.ToArray()
                    _queue.Clear()
                    _queue.Enqueue(file)
                    For Each r In rest : _queue.Enqueue(r) : Next
                Catch ex As Exception
                    Log.Write("Separation of " & file, ex)
                    problems.Add(Path.GetFileName(file) & ": " & ex.Message)
                End Try
            End While
        Catch ex As Exception
            Log.Write("Queue", ex)
            problems.Add(ex.Message)
        Finally
            _job.Dispose()
            _job = Nothing
            _card.Visible = False
        End Try
        If IsDisposed Then Return
        If _closing Then
            Close()
            Return
        End If
        If problems.Count > 0 Then MsgDialog.Fail(Me, Lang.T("Κάτι δεν πήγε καλά", "Something went wrong"), String.Join(vbCrLf & vbCrLf, problems.Take(5)) & If(problems.Count > 5, vbCrLf & "…", ""))
    End Sub

    ''' <summary>Offers a lighter model or the processor. True = try again.</summary>
    Private Function AfterGpuFailure(spec As ModelSpec, ex As Exception) As Boolean
        Dim lighter = spec.Lighter()
        Dim title = Lang.T("Η κάρτα γραφικών δεν τα κατάφερε", "The graphics card could not do it")
        Dim text = Lang.T("Συνήθως δεν φτάνει η ελεύθερη μνήμη της. Κλείσε παιχνίδια και άλλα βαριά προγράμματα, ή συνέχισε αλλιώς.", "Usually it does not have enough free memory. Close games and other heavy programs, or continue in another way.") & vbCrLf & vbCrLf & ex.Message.Split({CChar(vbCr), CChar(vbLf)})(0)
        If text.Length > 700 Then text = text.Substring(0, 700)
        If lighter Is Nothing Then
            If Not MsgDialog.Ask(Me, title, text, Lang.T("Με τον επεξεργαστή", "Use the processor")) Then Return False
            _forceCpu = True
            Return True
        End If
        Select Case MsgDialog.Ask3(Me, title, text, Lang.T("Επεξεργαστής", "Processor"), lighter.Name)
            Case DialogResult.OK
                _set.Model = lighter.Id
                _set.Save()
                Return True
            Case DialogResult.Retry
                _forceCpu = True
                If spec.Id <> "demucs" Then _set.Model = "auto" : _set.Save()
                Return True
        End Select
        Return False
    End Function

    ' ---------- playing ----------

    Private Function Position() As Double
        If _player Is Nothing Then Return 0
        Return _player.Position / Pcm.Rate
    End Function

    Private Sub TogglePlay()
        If _player Is Nothing Then Return
        Try
            If _player.Playing Then _player.Pause() Else _player.Play()
        Catch ex As Exception
            Log.Write("Sound device", ex)
            MsgDialog.Fail(Me, Lang.T("Δεν βρέθηκε συσκευή ήχου", "No sound device"), Lang.T("Έλεγξε ότι υπάρχουν ηχεία ή ακουστικά και ότι είναι ενεργά στα Windows.", "Check that speakers or headphones are connected and enabled in Windows.") & vbCrLf & vbCrLf & ex.Message)
        End Try
        UpdateButtons()
    End Sub

    Private Sub SeekTo(seconds As Double)
        If _player Is Nothing Then Return
        Try
            _player.Seek(CLng(Math.Clamp(seconds, 0, _song.Seconds) * Pcm.Rate))
        Catch ex As Exception
            Log.Write("Seek", ex)
        End Try
        Tick()
    End Sub

    Private Sub Skip(seconds As Double)
        SeekTo(Position() + seconds)
    End Sub

    Private Sub ToggleLoop()
        If _engine Is Nothing Then Return
        If Not _engine.LoopOn AndAlso _engine.LoopEnd <= _engine.LoopStart Then
            ' nothing chosen yet: 4 bars from here
            Dim p = Position()
            Dim beats = _song.Analysis.Beats
            Dim i = beats.FindIndex(Function(b) b >= p - 0.05)
            If i >= 0 AndAlso i + 16 < beats.Count Then
                _engine.LoopStart = CLng(beats(i) * Pcm.Rate) : _engine.LoopEnd = CLng(beats(i + 16) * Pcm.Rate)
            Else
                Dim start = Math.Max(0, Math.Min(p, _song.Seconds - 8))
                _engine.LoopStart = CLng(start * Pcm.Rate) : _engine.LoopEnd = CLng(Math.Min(_song.Seconds, start + 8) * Pcm.Rate)
            End If
        End If
        _engine.LoopOn = Not _engine.LoopOn
        If _engine.LoopOn AndAlso (Position() * Pcm.Rate < _engine.LoopStart OrElse Position() * Pcm.Rate >= _engine.LoopEnd) Then SeekTo(_engine.LoopStart / Pcm.Rate)
        UpdateButtons()
        _mixer.Invalidate()
    End Sub

    Private Sub ToggleRamp()
        If _engine Is Nothing Then Return
        _engine.RampUp = Not _engine.RampUp
        If _engine.RampUp Then
            If Not _engine.LoopOn Then ToggleLoop()
            If _engine.Speed > 0.99 Then _engine.Speed = 0.7 : _speed.Value = 0.7
        End If
        UpdateButtons()
    End Sub

    Private Sub ToggleClick()
        If _engine Is Nothing Then Return
        _engine.Metronome = Not _engine.Metronome
        UpdateButtons()
    End Sub

    Private Sub ToggleKaraoke()
        If _engine Is Nothing Then Return
        _engine.State.Mute(0) = Not _engine.State.Mute(0)
        MixChanged()
        _mixer.Redraw()
    End Sub

    Private Sub SetPitch()
        If _engine Is Nothing Then Return
        _engine.Semitones = _pitch.Value
        If _mixer.ChordShift <> CInt(_pitch.Value) Then
            _mixer.ChordShift = CInt(_pitch.Value)
            _mixer.Redraw()
            _head.Invalidate()
        End If
    End Sub

    Private Sub MixChanged()
        _saveTimer.Stop()
        _saveTimer.Start()
        UpdateButtons()
    End Sub

    Private Sub UpdateButtons()
        Dim playing = _player IsNot Nothing AndAlso _player.Playing
        _play.IconName = If(playing, "pause", "play")
        _play.Invalidate()
        _loop.Checked = _engine IsNot Nothing AndAlso _engine.LoopOn
        _ramp.Checked = _engine IsNot Nothing AndAlso _engine.RampUp
        _click.Checked = _engine IsNot Nothing AndAlso _engine.Metronome
        _click.Enabled = _song IsNot Nothing AndAlso _song.Analysis.Beats.Count > 0
        _karaoke.Checked = _engine IsNot Nothing AndAlso _engine.State.Mute(0)
        Dim has = _song IsNot Nothing AndAlso _song.Lyrics.Count > 0
        _editLyrics.Enabled = has AndAlso _lyricsJob Is Nothing
        _saveLrc.Enabled = has
        _makeLyrics.Text = If(_lyricsJob IsNot Nothing, Lang.T("Ακύρωση", "Cancel"), Lang.T("Δημιουργία στίχων", "Create lyrics"))
        _makeLyrics.IconName = If(_lyricsJob IsNot Nothing, "close", "vocals")
        _makeLyrics.Invalidate()
    End Sub

    Private _lastSpeed As Double = 1

    Private Sub Tick()
        If _song Is Nothing OrElse _player Is Nothing Then Return
        Dim t = Position()
        Dim playing = _player.Playing
        If _mixer.Visible Then _mixer.Tick(t, playing) Else _lyrics.Tick(t)
        If _engine.RampUp AndAlso Math.Abs(_engine.Speed - _speed.Value) > 0.001 Then _speed.Value = _engine.Speed
        If Math.Abs(_lastSpeed - _speed.Value) > 0.001 Then _lastSpeed = _speed.Value : _head.Invalidate()
        Dim c = _song.Analysis.Chords.FirstOrDefault(Function(x) t >= x.Start AndAlso t < x.Finish)
        Dim name = If(c Is Nothing, "", Analyzer.Transpose(c.Name, CInt(_pitch.Value)))
        Dim text = Fmt.Time(t)
        If name <> _chordNow OrElse text <> _timeText Then
            _chordNow = name : _timeText = text
            _bar.Invalidate(New Rectangle(_timeX, 1, Dip(94), _bar.Height - 1))
        End If
    End Sub

    ' ---------- lyrics ----------

    Private Async Sub MakeLyrics()
        If _lyricsJob IsNot Nothing Then
            _lyricsJob.Cancel()
            Return
        End If
        If _song Is Nothing Then Return
        If _job IsNot Nothing Then
            MsgDialog.Info(Me, Lang.T("Γίνεται διαχωρισμός", "A song is being separated"), Lang.T("Οι στίχοι θέλουν κι αυτοί την κάρτα γραφικών. Δοκίμασε μόλις τελειώσει.", "Lyrics need the graphics card too. Try again when it is done."))
            Return
        End If
        Dim song = _song
        If song.Lyrics.Count > 0 AndAlso Not MsgDialog.Ask(Me, Lang.T("Να γραφτούν ξανά;", "Write them again?"), Lang.T("Οι τωρινοί στίχοι και οι διορθώσεις σου θα αντικατασταθούν.", "The current lyrics and your corrections are replaced."), Lang.T("Ξανά", "Again"), True) Then Return
        Dim useGpu = Not _forceCpu AndAlso Gpu.Choose(_set.Device) IsNot Nothing
        If Not DownloadDialog.Ensure(Me, Lyrics.Needs(useGpu), Lang.T("Οι στίχοι γράφονται από το Whisper, που ακούει μόνο τη φωνή του τραγουδιού.", "Lyrics are written by Whisper, which listens only to the vocals of the song.")) Then Return
        _lyricsJob = New CancellationTokenSource
        _lyricsState.Text = Lang.T("Ακούω τη φωνή…", "Listening to the vocals…")
        UpdateButtons()
        Dim message = ""
        Try
            Dim report As IProgress(Of Integer) = New Progress(Of Integer)(Sub(p) If _lyricsJob IsNot Nothing Then _lyricsState.Text = Lang.T("Γράφω τους στίχους… ", "Writing the lyrics… ") & p & "%")
            Dim lines = Await Task.Run(Function() Lyrics.TranscribeAsync(song.StemFiles()(0), _set.LyricsLanguage, useGpu, Sub(p) report.Report(p), _lyricsJob.Token))
            If lines.Count = 0 Then
                message = Lang.T("Δεν βρέθηκαν λόγια.", "No words were found.")
            Else
                song.Lyrics = lines
                song.Save()
                If song Is _song Then _lyrics.Open(lines)
                message = Lang.T("Έτοιμο. Έλεγξέ τους: στο τραγούδι γίνονται λάθη.", "Done. Check them: singing is easy to mishear.")
            End If
        Catch ex As OperationCanceledException
        Catch ex As Exception
            Log.Write("Lyrics", ex)
            If Not _closing Then MsgDialog.Fail(Me, Lang.T("Οι στίχοι δεν γράφτηκαν", "The lyrics could not be written"), ex.Message & If(useGpu, vbCrLf & vbCrLf & Lang.T("Αν συνεχιστεί, διάλεξε «Επεξεργαστής» στις ρυθμίσεις, κλείσε και άνοιξε ξανά το BandApart.", "If it keeps happening, choose ""Processor"" in the settings, then restart BandApart."), ""))
        End Try
        _lyricsJob.Dispose()
        _lyricsJob = Nothing
        If IsDisposed Then Return
        If _closing Then
            Close()
            Return
        End If
        _lyricsState.Text = message
        UpdateButtons()
    End Sub

    Private Sub EditLyrics()
        Dim song = _song
        If song Is Nothing Then Return
        Using d As New LyricsEditor(Lyrics.ToLrc(song.Lyrics, "", ""))
            If d.ShowDialog(Me) <> DialogResult.OK Then Return
            song.Lyrics = Lyrics.FromLrc(d.Lrc, song.Seconds, song.Lyrics)
        End Using
        SaveSong()
        _lyrics.Open(song.Lyrics)
        _lyricsState.Text = ""
        UpdateButtons()
    End Sub

    Private Sub SaveLrc()
        If _song Is Nothing Then Return
        Using d As New SaveFileDialog With {.Filter = "LRC|*.lrc", .FileName = Fmt.SafeName(_song.Display()) & ".lrc"}
            If d.ShowDialog(Me) <> DialogResult.OK Then Return
            Try
                File.WriteAllText(d.FileName, Lyrics.ToLrc(_song.Lyrics, _song.Title, _song.Artist), New System.Text.UTF8Encoding(True))
                _lyricsState.Text = Lang.T("Αποθηκεύτηκε: ", "Saved: ") & Path.GetFileName(d.FileName)
            Catch ex As Exception
                Log.Write("LRC", ex)
                MsgDialog.Fail(Me, Lang.T("Δεν αποθηκεύτηκε", "It was not saved"), ex.Message)
            End Try
        End Using
    End Sub

    ' ---------- dialogs ----------

    Private Sub ShowExport()
        If _song Is Nothing Then Return
        If Not DownloadDialog.Ensure(Me, {"ffmpeg"}, Lang.T("Η εξαγωγή χρειάζεται το FFmpeg.", "Exporting needs FFmpeg.")) Then Return
        Using d As New ExportDialog(_song, _engine.State, _speed.Value, _pitch.Value, _set)
            d.ShowDialog(Me)
        End Using
    End Sub

    Private Sub ShowSettings()
        Using d As New SettingsDialog(_set, _songs)
            If d.ShowDialog(Me) <> DialogResult.OK Then Return
            _forceCpu = False
            If Not d.Apply() Then Return
        End Using
        If _job IsNot Nothing OrElse _lyricsJob IsNot Nothing Then
            MsgDialog.Info(Me, Lang.T("Αποθηκεύτηκε", "Saved"), Lang.T("Η νέα εμφάνιση ή γλώσσα θα ισχύσει στο επόμενο άνοιγμα, για να μη διακοπεί η εργασία που τρέχει.", "The new appearance or language takes effect at the next start, so that the running job is not interrupted."))
            Return
        End If
        Rebuild = True
        Close()
    End Sub

    ' ---------- window ----------

    Protected Overrides Function ProcessCmdKey(ByRef msg As Message, keyData As Keys) As Boolean
        Select Case keyData
            Case Keys.Space : TogglePlay() : Return True
            Case Keys.Left : Skip(-5) : Return True
            Case Keys.Right : Skip(5) : Return True
            Case Keys.Home : SeekTo(0) : Return True
            Case Keys.L : ToggleLoop() : Return True
            Case Keys.K : ToggleKaraoke() : Return True
            Case Keys.Control Or Keys.O : PickFiles() : Return True
            Case Keys.Delete
                If _list.Focused AndAlso _song IsNot Nothing Then DeleteSong(_song) : Return True
            Case Keys.D1 To Keys.D6, Keys.Shift Or Keys.D1 To Keys.Shift Or Keys.D6
                If _engine IsNot Nothing Then
                    Dim k = (keyData And Keys.KeyCode) - Keys.D1
                    If (keyData And Keys.Shift) <> 0 Then _engine.State.Solo(k) = Not _engine.State.Solo(k) Else _engine.State.Mute(k) = Not _engine.State.Mute(k)
                    MixChanged()
                    _mixer.Redraw()
                End If
                Return True
        End Select
        Return MyBase.ProcessCmdKey(msg, keyData)
    End Function

    Protected Overrides Sub OnDragEnter(e As DragEventArgs)
        MyBase.OnDragEnter(e)
        If e.Data.GetDataPresent(DataFormats.FileDrop) Then
            e.Effect = DragDropEffects.Copy
            _empty.Dropping = True : _empty.Invalidate()
        End If
    End Sub
    Protected Overrides Sub OnDragLeave(e As EventArgs)
        MyBase.OnDragLeave(e)
        _empty.Dropping = False : _empty.Invalidate()
    End Sub
    Protected Overrides Sub OnDragDrop(e As DragEventArgs)
        MyBase.OnDragDrop(e)
        _empty.Dropping = False : _empty.Invalidate()
        Dim files = TryCast(e.Data.GetData(DataFormats.FileDrop), String())
        ' let the drag finish first, a question on screen would freeze Explorer
        If files IsNot Nothing Then BeginInvoke(Sub() AddFiles(files))
    End Sub

    Private _closing As Boolean

    Protected Overrides Sub OnFormClosing(e As FormClosingEventArgs)
        MyBase.OnFormClosing(e)
        If e.Cancel Then Return
        If (_job IsNot Nothing OrElse _lyricsJob IsNot Nothing) AndAlso e.CloseReason = CloseReason.UserClosing Then
            e.Cancel = True
            If _closing Then Return
            If Not MsgDialog.Ask(Me, Lang.T("Κλείσιμο τώρα;", "Close now?"), Lang.T("Μια εργασία δεν έχει τελειώσει και θα χαθεί.", "A job has not finished and will be lost."), Lang.T("Κλείσιμο", "Close"), True) Then Return
            _closing = True
            _queue.Clear()
            _job?.Cancel()
            _lyricsJob?.Cancel()
            If _job Is Nothing AndAlso _lyricsJob Is Nothing Then BeginInvoke(Sub() Close())
            Return
        End If
        _set.Maximized = WindowState = FormWindowState.Maximized
        Dim b = If(WindowState = FormWindowState.Normal, Bounds, RestoreBounds)
        _set.WindowW = b.Width : _set.WindowH = b.Height
        _set.Save()
        _timer.Stop()
        CloseSong()
    End Sub

    ' ---------- used by the screenshots of the automatic test ----------

    Friend Sub TestSelect(i As Integer, seconds As Double, lyricsTab As Boolean)
        _list.SelectedIndex = i
        ShowTab(lyricsTab)
        SeekTo(seconds)
    End Sub

    Friend ReadOnly Property TestEngine As MixEngine
        Get
            Return _engine
        End Get
    End Property

    Friend Sub TestPlay()
        TogglePlay()
    End Sub

    Friend ReadOnly Property TestPosition As Double
        Get
            Return Position()
        End Get
    End Property

    Friend Sub TestCard(title As String, detail As String, f As Double)
        _card.Title = title : _card.Detail = detail : _card.Fraction = f : _card.Waiting = 2 : _card.Visible = True
    End Sub
End Class
