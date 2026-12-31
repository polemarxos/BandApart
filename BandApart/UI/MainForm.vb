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
    Private ReadOnly _tabMixer As Btn, _tabEdit As Btn, _tabLyrics As Btn, _tabPlay As Btn, _tools As Btn, _export As Btn, _settings As Btn
    Private ReadOnly _karaPage As New Panel, _karaBar As New Panel, _karaLyrics As New LyricsView, _karaResult As New SingingView, _karaState As New Label
    Private ReadOnly _karaStart As Btn, _karaScore As Btn, _karaVideo As Btn, _karaWords As Btn, _karaDelete As Btn, _karaTune As Btn
    Private ReadOnly _playPage As New Panel, _playBar As New Panel, _playView As New PlayView
    Private ReadOnly _instrument As New Choice, _capo As New Choice, _countBtn As Btn, _keyBtn As Btn, _sheetBtn As Btn, _notesBtn As Btn
    Private ReadOnly _mixer As New MixerView, _lyricsPage As New Panel, _lyricsBar As New Panel, _lyrics As New LyricsView
    Private ReadOnly _makeLyrics As Btn, _lyricsLang As New Choice, _editLyrics As Btn, _saveLrc As Btn, _lyricsState As New Label
    ' editing
    Private ReadOnly _editBar As New Panel, _undoBtn As Btn, _redoBtn As Btn, _cutBtn As Btn, _copyBtn As Btn, _pasteBtn As Btn, _deleteBtn As Btn, _silenceBtn As Btn, _fxBtn As Btn, _recBtn As Btn, _editState As New Label
    Private _editor As SongEditor
    ' what the vocal cleaning did, with before / after
    Private ReadOnly _result As New Panel, _beforeBtn As Btn, _afterBtn As Btn, _keepBtn As Btn, _dropBtn As Btn
    Private _resultText As String = "", _resultInfo As String = ""
    Private _soloBefore As Boolean()
    Private _toggling As Boolean
    Private _editing As Boolean          ' a change is being written
    Private _recorder As Recorder
    ' player bar
    Private ReadOnly _play As Btn, _start As Btn, _back As Btn, _fwd As Btn, _loop As Btn, _click As Btn, _karaoke As Btn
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
        Size = New Size(Math.Min(area.Width, Math.Max(MinimumSize.Width, If(settings.WindowW > 0, settings.WindowW, Dip(1360)))),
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
        _tabEdit = New Btn(Lang.T("Επεξεργασία", "Edit"), "cut")
        _tabPlay = New Btn(Lang.T("Παίξε", "Play"), "play-along")
        _tools = New Btn(Lang.T("Εργαλεία", "Tools"), "tools") With {.ShowArrow = True}
        _tools.Fit()
        _head.Controls.Add(_tabMixer)
        _head.Controls.Add(_tabPlay)
        _head.Controls.Add(_tools)
        _head.Controls.Add(_tabEdit)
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
        _undoBtn = New Btn("", "undo") : _redoBtn = New Btn("", "redo")
        _cutBtn = New Btn("", "cut") : _copyBtn = New Btn("", "copy") : _pasteBtn = New Btn("", "paste") : _deleteBtn = New Btn("", "trash") : _silenceBtn = New Btn("", "silence")
        _fxBtn = New Btn(Lang.T("Εφέ", "Effects"), "effects") With {.ShowArrow = True}
        _fxBtn.Fit()
        _recBtn = New Btn(Lang.T("Ηχογράφηση", "Record"), "recording")
        _editBar.Dock = DockStyle.Top
        _editBar.Height = Dip(46)
        _editBar.BackColor = Theme.Back
        _editBar.Visible = False
        x = Dip(20)
        For Each b In {_undoBtn, _redoBtn}
            b.Width = Dip(38)
            _head.Controls.Add(b)
        Next
        For Each b In {_cutBtn, _copyBtn, _pasteBtn, _deleteBtn, _silenceBtn, _fxBtn, _recBtn}
            If b.Text = "" Then b.Width = Dip(38)
            If b Is _fxBtn Then x += Dip(10)
            b.Location = New Point(x, Dip(2))
            _editBar.Controls.Add(b)
            x = b.Right + Dip(5)
        Next
        _editState.AutoSize = False
        _editState.Bounds = New Rectangle(x + Dip(6), Dip(2), Dip(100), Dip(36))
        _editState.TextAlign = ContentAlignment.MiddleLeft
        _editState.ForeColor = Theme.Dim_
        _editState.AutoEllipsis = True
        _editState.UseMnemonic = False
        _editBar.Controls.Add(_editState)
        AddHandler _editBar.Resize, Sub() _editState.Width = Math.Max(Dip(10), _editBar.Width - _editState.Left - Dip(8))
        _playPage.Dock = DockStyle.Fill
        _playPage.Visible = False
        _playPage.BackColor = Theme.Back
        _playView.Dock = DockStyle.Fill
        _playBar.Dock = DockStyle.Top
        _playBar.Height = Dip(46)
        _playBar.BackColor = Theme.Back
        _instrument.Add("guitar", Lang.T("Κιθάρα", "Guitar")) : _instrument.Add("piano", Lang.T("Πιάνο", "Piano"))
        _instrument.Value = settings.PlayInstrument
        _instrument.Width = Dip(108)
        _capo.Width = Dip(174)
        _countBtn = New Btn("1-2-3-4", "count") With {.Checked = settings.CountIn}
        _keyBtn = New Btn(Lang.T("Ο τόνος μου", "My key"), "vocals")
        _sheetBtn = New Btn(Lang.T("Φύλλο συγχορδιών", "Chord sheet"), "sheet")
        _notesBtn = New Btn(Lang.T("Νότες", "Notes"), "notes")
        x = Dip(20)
        For Each b In New Btn() {_instrument, _capo, _countBtn, _keyBtn, _sheetBtn, _notesBtn}
            b.TabStop = False
            b.Location = New Point(x, Dip(2))
            _playBar.Controls.Add(b)
            x = b.Right + Dip(8)
        Next
        _playPage.Controls.Add(_playView)
        _playPage.Controls.Add(_playBar)
        _content.Controls.Add(_mixer)
        _content.Controls.Add(_playPage)
        _karaPage.Dock = DockStyle.Fill
        _karaPage.Visible = False
        _karaPage.BackColor = Theme.Back
        _karaLyrics.Dock = DockStyle.Fill
        _karaLyrics.EmptyText = Lang.T("Αυτό το τραγούδι δεν έχει στίχους ακόμη.", "This song has no lyrics yet.")
        _karaResult.Dock = DockStyle.Fill
        _karaResult.Visible = False
        _karaBar.Dock = DockStyle.Top
        _karaBar.Height = Dip(76)
        _karaBar.BackColor = Theme.Back
        _karaStart = New Btn(Lang.T("Ξεκίνα", "Start"), "recording", Look.Primary)
        _karaScore = New Btn(Lang.T("Πόσο καλά τραγούδησα;", "How well did I sing?"), "check")
        _karaVideo = New Btn(Lang.T("Βίντεο καραόκε…", "Karaoke video…"), "video")
        _karaWords = New Btn(Lang.T("Δημιουργία στίχων", "Create lyrics"), "lyrics")
        _karaTune = New Btn("Auto-tune…", "fork")
        _karaDelete = New Btn("", "trash") With {.Width = Dip(38)}
        For Each b In {_karaStart, _karaScore, _karaTune, _karaVideo, _karaDelete, _karaWords}
            b.TabStop = False
            _karaBar.Controls.Add(b)
        Next
        _karaState.AutoSize = False
        _karaState.TextAlign = ContentAlignment.MiddleLeft
        _karaState.ForeColor = Theme.Dim_
        _karaState.AutoEllipsis = True
        _karaState.UseMnemonic = False
        _karaBar.Controls.Add(_karaState)
        AddHandler _karaBar.Resize, Sub() _karaState.Bounds = New Rectangle(Dip(20), Dip(44), Math.Max(Dip(10), _karaBar.Width - Dip(40)), Dip(26))
        AddHandler _karaBar.Resize, Sub() UpdateKaraoke()
        _karaPage.Controls.Add(_karaLyrics)
        _karaPage.Controls.Add(_karaResult)
        _karaPage.Controls.Add(_karaBar)
        _content.Controls.Add(_karaPage)
        _content.Controls.Add(_lyricsPage)
        _content.Controls.Add(_editBar)
        _beforeBtn = New Btn(Lang.T("Πριν", "Before"))
        _afterBtn = New Btn(Lang.T("Μετά", "After"))
        _keepBtn = New Btn(Lang.T("Κράτησέ το", "Keep"), "check", Look.Primary)
        _dropBtn = New Btn(Lang.T("Αναίρεση", "Undo"), "undo")
        _result.Dock = DockStyle.Top
        _result.Height = Dip(64)
        _result.BackColor = Theme.Panel         ' the buttons take it for their corners
        _result.Visible = False
        For Each b In {_beforeBtn, _afterBtn, _keepBtn, _dropBtn}
            b.TabStop = False
            _result.Controls.Add(b)
        Next
        AddHandler _result.Resize, Sub() LayoutResult()
        AddHandler _result.Paint, AddressOf PaintResult
        AddHandler _beforeBtn.Click, Sub() CompareVocals(False)
        AddHandler _afterBtn.Click, Sub() CompareVocals(True)
        AddHandler _keepBtn.Click, Sub() FinishCompare(True)
        AddHandler _dropBtn.Click, Sub() FinishCompare(False)
        _content.Controls.Add(_result)
        LayoutResult()

        ' ---------- player ----------
        _bar.Dock = DockStyle.Bottom
        _bar.Height = Dip(84)
        _bar.BackColor = Theme.Panel
        _play = New Btn("", "play", Look.Primary) With {.Circle = True, .Size = New Size(Dip(50), Dip(50)), .IconSize = 22}
        _start = New Btn("", "start", Look.Ghost) With {.Width = Dip(36)}
        _back = New Btn("", "back", Look.Ghost) With {.Width = Dip(36)}
        _fwd = New Btn("", "forward", Look.Ghost) With {.Width = Dip(36)}
        _loop = New Btn("", "loop") With {.Width = Dip(40)}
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
        For Each c In New Control() {_play, _start, _back, _fwd, _loop, _click, _karaoke, _speed, _pitch, _volume}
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
        For Each b In {_play, _start, _back, _fwd, _loop, _click, _karaoke, _tabMixer, _tabPlay, _tools, _tabLyrics, _export, _settings, _open, _makeLyrics, _lyricsLang, _editLyrics, _saveLrc, _tabEdit, _undoBtn, _redoBtn, _cutBtn, _copyBtn, _pasteBtn, _deleteBtn, _silenceBtn, _fxBtn, _recBtn}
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
        AddHandler _tabMixer.Click, Sub() ShowTab(0)
        AddHandler _tabEdit.Click, Sub() ShowTab(1)
        AddHandler _tabLyrics.Click, Sub() ShowTab(2)
        AddHandler _tabPlay.Click, Sub() ShowTab(3)
        AddHandler _karaStart.Click, Sub() If _recorder Is Nothing Then StartSinging() Else StopRecording(True)
        AddHandler _karaScore.Click, Sub() ShowScore()
        AddHandler _karaVideo.Click, Sub() ShowExport(3)
        AddHandler _karaWords.Click, Sub() MakeLyrics()
        AddHandler _karaDelete.Click, Sub() DeleteRecording()
        AddHandler _karaTune.Click, Sub() TuneRecording()
        AddHandler _karaLyrics.SeekTo, Sub(s, t) SeekTo(t)
        AddHandler _karaResult.PlayFrom, Sub(s, t)
                                             SeekTo(t)
                                             If Not _player.Playing Then TogglePlay()
                                         End Sub
        AddHandler _mixer.DeleteRecording, Sub() DeleteRecording()
        AddHandler _tools.Click, Sub() ToolsMenu()
        AddHandler _instrument.Changed, Sub()
                                            _set.PlayInstrument = _instrument.Value
                                            _set.Save()
                                            SetUpPlay()
                                        End Sub
        AddHandler _capo.Changed, Sub()
                                      _set.PlayCapo = _capo.Value
                                      _set.Save()
                                      SetUpPlay()
                                  End Sub
        AddHandler _countBtn.Click, Sub()
                                        _countBtn.Checked = Not _countBtn.Checked
                                        _set.CountIn = _countBtn.Checked
                                        _set.Save()
                                    End Sub
        AddHandler _keyBtn.Click, Sub() FindMyKey()
        AddHandler _sheetBtn.Click, Sub() ShowSheet()
        AddHandler _notesBtn.Click, Sub() ShowNotes()
        AddHandler _playBar.Resize, Sub()
                                        ' in a narrow window two buttons show only their icons
                                        Dim wide = _playBar.Width >= Dip(860), at = _countBtn.Right + Dip(8)
                                        _keyBtn.Text = If(wide, Lang.T("Ο τόνος μου", "My key"), "")
                                        _sheetBtn.Text = If(wide, Lang.T("Φύλλο συγχορδιών", "Chord sheet"), "")
                                        For Each b In {_keyBtn, _sheetBtn, _notesBtn}
                                            b.Fit()
                                            If b.Text = "" Then b.Width = Dip(40)
                                            b.Location = New Point(at, b.Top)
                                            at = b.Right + Dip(8)
                                        Next
                                    End Sub
        AddHandler _playView.SeekTo, Sub(s, t) SeekTo(t)
        AddHandler _playView.LoopPart, Sub(s, i) LoopPart(i)
        AddHandler _playView.PartMenu, Sub(s, i) PartMenu(i)
        AddHandler _undoBtn.Click, Sub() UndoEdit()
        AddHandler _redoBtn.Click, Sub() RedoEdit()
        AddHandler _cutBtn.Click, Sub() CutPart()
        AddHandler _copyBtn.Click, Sub() CopyPart()
        AddHandler _pasteBtn.Click, Sub() PastePart(False)
        AddHandler _mixer.MenuWanted, Sub(s, p) EditMenu(p)
        AddHandler _deleteBtn.Click, Sub() DeletePart()
        AddHandler _silenceBtn.Click, Sub() RunEffect("silence")
        AddHandler _fxBtn.Click, Sub() EffectsMenu()
        AddHandler _recBtn.Click, Sub() ToggleRecording()
        AddHandler _mixer.SelectionChanged, Sub() UpdateEditBar()
        AddHandler _export.Click, Sub() ShowExport()
        AddHandler _play.Click, Sub() TogglePlay()
        AddHandler _start.Click, Sub() SeekTo(If(_engine IsNot Nothing AndAlso _engine.LoopOn, _engine.LoopStart / Pcm.Rate, 0))
        AddHandler _back.Click, Sub() Skip(-5)
        AddHandler _fwd.Click, Sub() Skip(5)
        AddHandler _loop.Click, Sub() ToggleLoop()
        AddHandler _click.Click, Sub() ToggleClick()
        AddHandler _karaoke.Click, Sub() ToggleKaraoke()
        AddHandler _speed.Moved, Sub()
                                     If _engine IsNot Nothing Then _engine.Speed = _speed.Value : NoteSound()
                                 End Sub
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
        AddHandler _mixer.ChordWanted, Sub(s, c) ChordMenu(c)
        AddHandler _mixer.ChordModeChanged, Sub()
                                                _set.FullChords = _mixer.FullChords
                                                _set.Save()
                                                SetUpPlay()
                                                Tick()
                                            End Sub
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
                         (_click, Lang.T("Μετρονόμος στον ρυθμό του τραγουδιού", "Metronome on the beat of the song")), (_karaoke, Lang.T("Καραόκε: οι στίχοι, η ηχογράφησή σου και πόσο καλά τραγούδησες (K)", "Karaoke: the lyrics, your recording and how well you sang (K)")),
                         (_karaTune, Lang.T("Διορθώνει τις φάλτσες νότες της ηχογράφησής σου", "Corrects the notes of your recording that are off")), (_karaDelete, Lang.T("Διαγραφή της ηχογράφησης", "Delete the recording")), (_karaVideo, Lang.T("Αποθήκευση σε βίντεο MP4 με τους στίχους, και με τη δική σου φωνή αν θέλεις", "Save as an MP4 video with the lyrics, and with your own voice if you like")),
                         (_cutBtn, Lang.T("Αποκοπή (Ctrl+X)", "Cut (Ctrl+X)")), (_copyBtn, Lang.T("Αντιγραφή (Ctrl+C)", "Copy (Ctrl+C)")), (_pasteBtn, Lang.T("Επικόλληση εκεί που έκανες κλικ (Ctrl+V)" & vbCrLf & "Από πάνω, χωρίς να μετακινηθεί τίποτα: Ctrl+Shift+V", "Paste where you clicked (Ctrl+V)" & vbCrLf & "Paste over, nothing moves: Ctrl+Shift+V")),
                         (_deleteBtn, Lang.T("Διαγραφή (Delete): ό,τι ακολουθεί έρχεται μπροστά", "Delete (Del): what follows moves forward")), (_silenceBtn, Lang.T("Σίγαση του κομματιού: τίποτα δεν μετακινείται", "Silence the part: nothing moves")),
                         (_recBtn, Lang.T("Γράφει από το μικρόφωνο σε δικό του κανάλι, ενώ παίζει το τραγούδι (R)", "Records the microphone to its own track while the song plays (R)")),
                         (_countBtn, Lang.T("Τέσσερα χτυπήματα πριν ξεκινήσει το τραγούδι", "Four clicks before the song starts")), (_keyBtn, Lang.T("Βρες τον τόνο που ταιριάζει στη φωνή σου", "Find the pitch that suits your voice")), (_sheetBtn, Lang.T("Φύλλο συγχορδιών: οι στίχοι με τις συγχορδίες", "Chord sheet: the lyrics with the chords")), (_notesBtn, Lang.T("Οι νότες κάθε οργάνου: παρτιτούρα και αρχείο MIDI", "The notes of every instrument: sheet music and a MIDI file")),
                         (_capo, Lang.T("Το καπό κάνει τις δύσκολες συγχορδίες εύκολες", "A capo turns hard chords into easy ones")), (_tools, Lang.T("Εργαλεία: διαχωρισμοί, καθαρισμός φωνής, mashup", "Tools: splits, cleaning the vocals, mashup")), (_export, Lang.T("Εξαγωγή σε αρχείο", "Export to a file")),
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
        TellSplitAgain()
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
        ' in a narrow window these two show only their icons
        Dim wide = _head.Width >= Dip(960)
        _export.Text = If(wide, Lang.T("Εξαγωγή", "Export"), "")
        _export.Fit()
        If Not wide Then _export.Width = Dip(40)
        _tools.Text = If(wide, Lang.T("Εργαλεία", "Tools"), "")
        _tools.ShowArrow = wide
        _tools.Fit()
        If Not wide Then _tools.Width = Dip(40)
        Dim x = _head.Width - Dip(16)
        For Each b In {_export, _tools, _tabLyrics, _tabEdit, _tabPlay, _tabMixer, _redoBtn, _undoBtn}
            x -= b.Width
            b.Location = New Point(x, Dip(24))
            x -= Dip(If(b Is _tools OrElse b Is _tabMixer, If(wide, 16, 10), If(b Is _redoBtn, 4, 6)))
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
        ' in a narrow window this button shows only its icon
        Dim wide = _bar.Width - x >= Dip(560)
        _karaoke.Text = If(wide, Lang.T("Καραόκε", "Karaoke"), "")
        _karaoke.Fit()
        If Not wide Then _karaoke.Width = Dip(40)
        For Each b In {_loop, _click, _karaoke}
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
        Dim room = _undoBtn.Left - Dip(36)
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
        If _song.Analysis.Key <> "" Then chips.Add(Lang.T("Τονικότητα ", "Key ") & Analyzer.Spell(Analyzer.Transpose(_song.Analysis.Key, shift), Analyzer.Transpose(_song.Analysis.Key, shift)))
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
        If TextWidth(second, Theme.F(9)) > Dip(90) Then second = _chordNow
        Theme.Text(e.Graphics, second, Theme.F(9), New Rectangle(_timeX, Dip(43), Dip(90), Dip(20)), Theme.Dim_, LeftText)
    End Sub

    ''' <summary>0 mixer, 1 edit, 2 lyrics, 3 play along, 4 karaoke.</summary>
    Private Sub ShowTab(tab As Integer)
        If tab <> 1 Then StopRecording(True)
        If tab <> 4 Then LeaveKaraoke()
        _karaPage.Visible = tab = 4
        _tabMixer.Checked = tab = 0
        _tabEdit.Checked = tab = 1
        _tabLyrics.Checked = tab = 2
        _editBar.Visible = tab = 1
        _lyricsPage.Visible = tab = 2
        _tabPlay.Checked = tab = 3
        _playPage.Visible = tab = 3
        _mixer.Visible = tab < 2
        If tab = 3 Then SetUpPlay()
        _mixer.Editing = tab = 1
        UpdateEditBar()
    End Sub

    ' ---------- editing ----------

    Private Function HasPart() As Boolean
        Return _mixer.Chosen IsNot Nothing AndAlso _mixer.Chosen.Length > 0
    End Function

    ''' <summary>The two buttons at the top; the hint says what would be undone.</summary>
    Private Sub UpdateUndo()
        Dim ready = _song IsNot Nothing AndAlso Not _editing AndAlso _recorder Is Nothing
        Dim back = _editor?.UndoName, again = _editor?.RedoName
        _undoBtn.Enabled = ready AndAlso back IsNot Nothing
        _redoBtn.Enabled = ready AndAlso again IsNot Nothing
        Dim hint = Lang.T("Αναίρεση", "Undo") & If(back Is Nothing, "", ": " & back) & " (Ctrl+Z)"
        If _tips.GetToolTip(_undoBtn) <> hint Then _tips.SetToolTip(_undoBtn, hint)
        hint = Lang.T("Ξανά", "Redo") & If(again Is Nothing, "", ": " & again) & " (Ctrl+Y)"
        If _tips.GetToolTip(_redoBtn) <> hint Then _tips.SetToolTip(_redoBtn, hint)
    End Sub

    Private Function CurrentSound() As SoundState
        ' karaoke silences the singer only for as long as it is open
        Dim mix = _song.Mix.Copy()
        If _karaokeOn Then mix.Mute(0) = _singerMute
        Return New SoundState With {.Mix = mix, .Speed = _speed.Value, .Pitch = _pitch.Value}
    End Function

    ''' <summary>Puts a move of a slider or button into the undo history.</summary>
    Private Sub NoteSound()
        If _editor Is Nothing OrElse _engine Is Nothing OrElse _editing OrElse _soloBefore IsNot Nothing Then Return
        _editor.NoteSound(CurrentSound())
        UpdateUndo()
    End Sub

    ''' <summary>Undo or redo of something that is not in the audio files: the music goes on playing.</summary>
    Private Sub StepWithoutFiles(redo As Boolean)
        If Not _editor.IsSound(redo) AndAlso Not CanChangeChords() Then Return
        HideResult()
        NoteSound()
        If Not _editor.KeepsFiles(redo) Then Return
        If redo Then _editor.Redo() Else _editor.Undo()
        Dim s = _editor.Sound, m = _song.Mix
        s.Mix.Volume.CopyTo(m.Volume, 0) : s.Mix.Pan.CopyTo(m.Pan, 0) : s.Mix.Mute.CopyTo(m.Mute, 0) : s.Mix.Solo.CopyTo(m.Solo, 0)
        If _karaokeOn Then _singerMute = m.Mute(0) : m.Mute(0) = True
        If _speed.Value <> s.Speed Then _speed.Value = s.Speed : _engine.Speed = s.Speed
        If _pitch.Value <> s.Pitch Then _pitch.Value = s.Pitch : SetPitch()
        _engine.Beats = _song.Analysis.Beats.Select(Function(b) CLng(b * Pcm.Rate)).ToArray()
        _lyrics.Open(_song.Lyrics)
        _karaLyrics.Open(_song.Lyrics)
        _lyrics.Tick(Position())
        ChordsChanged()
        _head.Invalidate()
        MixChanged()
        UpdateEditBar()
    End Sub

    Private Sub UpdateEditBar()
        Dim ready = _song IsNot Nothing AndAlso Not _editing AndAlso _recorder Is Nothing
        Dim part = ready AndAlso HasPart()
        UpdateUndo()
        For Each b In {_cutBtn, _copyBtn, _deleteBtn, _silenceBtn} : b.Enabled = part : Next
        _pasteBtn.Enabled = ready AndAlso SongEditor.ClipTracks().Count > 0
        _fxBtn.Enabled = ready
        _recBtn.Enabled = _song IsNot Nothing AndAlso Not _editing
        _recBtn.Text = If(_recorder Is Nothing, Lang.T("Ηχογράφηση", "Record"), Lang.T("Τέλος", "Stop"))
        _recBtn.IconName = If(_recorder Is Nothing, "recording", "stop")
        _recBtn.Kind = If(_recorder Is Nothing, Look.Normal, Look.Danger)
        _recBtn.Invalidate()
        If _recorder IsNot Nothing OrElse _editing Then Return
        If HasPart() Then
            Dim c = _mixer.Chosen
            Dim names = If(_engine IsNot Nothing AndAlso c.Tracks.Count = _song.Rows().Count, Lang.T("όλα τα κανάλια", "all tracks"), String.Join(", ", c.Tracks.Select(Function(k) _song.TrackName(k))))
            _editState.Text = $"{Fmt.Time(c.From / Pcm.Rate)} – {Fmt.Time(c.UpTo / Pcm.Rate)} ({(c.Length / Pcm.Rate).ToString("0.0")} {Lang.T("δ.", "s")}) · {names}"
        Else
            _editState.Text = Lang.T("Διάλεξε ένα κομμάτι με το ποντίκι", "Select a part with the mouse")
        End If
    End Sub

    Private Sub MakePlayer()
        Dim p As New Player(_engine)
        _player = p
        AddHandler p.Ended, Sub()
                                If p IsNot _player Then Return
                                If _recorder IsNot Nothing Then StopRecording(True)
                                If _engine IsNot Nothing Then _engine.Position = 0
                                UpdateButtons()
                            End Sub
        AddHandler p.Failed, Sub(s, ex)
                                 Log.Write("Playback", ex)
                                 StopRecording(True)
                                 UpdateButtons()
                                 MsgDialog.Fail(Me, Lang.T("Η αναπαραγωγή σταμάτησε", "Playback stopped"), ex.Message)
                             End Sub
    End Sub

    Private Async Function LoadPeaks(song As Song) As Task
        Dim files = song.StemFiles()
        Dim p = Await Task.Run(Function() Peaks.Load(files))
        ' it may have been edited again meanwhile
        If Not IsDisposed AndAlso song Is _song AndAlso files.SequenceEqual(song.StemFiles()) Then _mixer.SetPeaks(song, p)
    End Function

    ''' <summary>Runs one change in the background and then plays the new version from the same place.</summary>
    Private Async Function EditAsync(name As String, work As Action(Of CancellationToken), chosenAfter As Selection) As Task
        If _song Is Nothing OrElse _editing OrElse _recorder IsNot Nothing Then Return
        If _lyricsJob IsNot Nothing Then
            MsgDialog.Info(Me, Lang.T("Γράφονται στίχοι", "Lyrics are being written"), Lang.T("Περίμενε να τελειώσουν ή ακύρωσέ τους πρώτα.", "Wait until they are ready or cancel them first."))
            Return
        End If
        _saveTimer.Stop()
        _player.Pause()
        Dim at = _engine.Position
        If Not _toggling Then HideResult()          ' another change: the comparison is over
        _editing = True
        _editState.Text = name & "…"
        UpdateEditBar()
        UpdateButtons()
        Dim failure As Exception = Nothing
        Try
            Await Task.Run(Sub() work(CancellationToken.None))
        Catch ex As Exception
            failure = ex
        End Try
        If failure Is Nothing Then _mixer.Chosen = chosenAfter
        Try
            Await ReopenAsync(at)
        Finally
            _editing = False
        End Try
        UpdateEditBar()
        If failure IsNot Nothing Then
            Log.Write("Edit: " & name, failure)
            MsgDialog.Fail(Me, Lang.T("Η αλλαγή δεν έγινε", "The change was not made"), failure.Message)
        End If
        If _closeAfterEdit Then BeginInvoke(Sub() Close())
    End Function

    Private Async Function ReopenAsync(at As Long) As Task
        Dim old = _engine
        For k = 0 To Stems.Tracks - 1
            ' a track that is gone can't stay the only one that is heard
            If Not _song.Has(k) Then _song.Mix.Solo(k) = False : _song.Mix.Mute(k) = False
        Next
        Dim fresh As New MixEngine(_song.StemFiles()) With {.State = _song.Mix, .Master = old.Master, .Speed = old.Speed, .Semitones = old.Semitones, .Metronome = old.Metronome,
            .Beats = _song.Analysis.Beats.Select(Function(b) CLng(b * Pcm.Rate)).ToArray()}
        fresh.Position = Math.Min(at, fresh.Frames)
        _player.Dispose()
        _engine = fresh
        MakePlayer()
        old.Dispose()
        If _karaokeOn Then _karaResult.Visible = False : _karaLyrics.Visible = True       ' the score was for something else
        _editor.Sound = CurrentSound()
        _editor.CleanUp()              ' versions that were still open a moment ago
        _mixer.Reopen(fresh)
        _playView.Open(_song, fresh)
        SetUpPlay()
        _lyrics.Open(_song.Lyrics)
        _karaLyrics.Open(_song.Lyrics)
        _head.Invalidate()
        _list.Invalidate()
        UpdateButtons()
        Try
            Await LoadPeaks(_song)
        Catch ex As Exception
            Log.Write("Waveforms", ex)
        End Try
    End Function

    Private Async Sub UndoEdit()
        If _editor?.UndoName Is Nothing OrElse _editing OrElse _recorder IsNot Nothing Then Return
        If _editor.KeepsFiles(False) Then
            StepWithoutFiles(False)
            Return
        End If
        Await EditAsync(Lang.T("Αναίρεση", "Undo"), Sub(ct) _editor.Undo(), Nothing)
    End Sub

    Private Async Sub RedoEdit()
        If _editor?.RedoName Is Nothing OrElse _editing OrElse _recorder IsNot Nothing Then Return
        If _editor.KeepsFiles(True) Then
            StepWithoutFiles(True)
            Return
        End If
        Await EditAsync(Lang.T("Ξανά", "Redo"), Sub(ct) _editor.Redo(), Nothing)
    End Sub

    Private Function CopyPart() As Boolean
        If Not HasPart() OrElse _editing OrElse _editor Is Nothing Then Return False
        Try
            _editor.Copy(_mixer.Chosen, CancellationToken.None)
            _copied = _mixer.Chosen
            UpdateEditBar()
            _editState.Text = Lang.T("Αντιγράφηκαν ", "Copied ") & Seconds(_copied.Length) & " · " & String.Join(", ", _copied.Tracks.Select(Function(k) _song.TrackName(k))) & Lang.T(". Κάνε κλικ εκεί που τα θέλεις και Ctrl+V.", ". Click where you want it, then Ctrl+V.")
            Return True
        Catch ex As Exception
            Log.Write("Copy", ex)
            MsgDialog.Fail(Me, Lang.T("Δεν αντιγράφηκε", "It was not copied"), ex.Message)
            Return False
        End Try
    End Function

    Private Sub CutPart()
        If CopyPart() Then
            _copied = Nothing          ' the original is gone, so nothing is "the same part" any more
            DeletePart()
        End If
    End Sub

    Private Async Sub DeletePart()
        If Not HasPart() Then Return
        Dim c = _mixer.Chosen, name = Lang.T("Διαγραφή", "Delete")
        Await EditAsync(name, Sub(ct) _editor.Delete(c, name, ct), New Selection With {.From = c.From, .UpTo = c.From, .Tracks = c.Tracks})
    End Sub

    Private Shared Sub ShowMenu(m As ContextMenuStrip, under As Control)
        Theme.StyleMenu(m)
        AddHandler m.Closed, Sub() under.BeginInvoke(Sub() m.Dispose())
        m.Show(under, 0, under.Height + 2)
    End Sub

    Private _copied As Selection            ' what the clipboard was taken from

    ''' <summary>
    ''' Pastes at the cursor. A selected part is replaced, except when it is the one that was just copied: then the copy
    ''' goes right after it, because replacing something with itself would look as if nothing happened.
    ''' </summary>
    Private Async Function PasteAsync(over As Boolean) As Task
        If _song Is Nothing OrElse _editing OrElse _recorder IsNot Nothing Then Return
        Dim frames = SongEditor.ClipLength()
        If frames = 0 Then
            _editState.Text = Lang.T("Αντίγραψε πρώτα ένα κομμάτι: σύρε πάνω του και πάτησε Ctrl+C", "Copy a part first: drag over it and press Ctrl+C")
            Return
        End If
        Dim c = _mixer.Chosen
        Dim at = If(c Is Nothing, CLng(Position() * Pcm.Rate), c.From), upTo = at
        Dim first = If(c Is Nothing OrElse c.Tracks.Count = 0 OrElse c.Tracks.Count = _song.Rows().Count, -1, c.Tracks(0))
        If HasPart() Then
            Dim same = _copied IsNot Nothing AndAlso _copied.From = c.From AndAlso _copied.UpTo = c.UpTo AndAlso _copied.Tracks.SequenceEqual(c.Tracks)
            If same Then at = c.UpTo : upTo = at Else upTo = c.UpTo
        End If
        If over Then upTo = at + frames
        Dim name = Lang.T("Επικόλληση", "Paste")
        Dim went As List(Of Integer) = Nothing
        Await EditAsync(name, Sub(ct) went = _editor.Paste(at, upTo, first, name, ct), c)
        If went Is Nothing OrElse _song Is Nothing Then Return
        ' show what came in and where
        _mixer.SetChosen(New Selection With {.From = at, .UpTo = at + frames, .Tracks = went})
        _mixer.ShowChosen()
        SeekTo(at / Pcm.Rate)
        _editState.Text = Lang.T("Μπήκαν ", "Pasted ") & Seconds(frames) & Lang.T(" στο ", " at ") & Fmt.Time(at / Pcm.Rate) & " · " & String.Join(", ", went.Select(Function(k) _song.TrackName(k)))
    End Function

    Private Async Sub PastePart(over As Boolean)
        Await PasteAsync(over)
    End Sub

    Private Shared Function Seconds(frames As Long) As String
        Return (frames / Pcm.Rate).ToString("0.0") & Lang.T(" δ.", " s")
    End Function

    ''' <summary>Right-click on the waveforms in the Edit tab.</summary>
    Private Sub EditMenu(at As Point)
        If _editing OrElse _recorder IsNot Nothing Then Return
        Dim m As New ContextMenuStrip
        Dim add = Sub(text As String, key As String, enabled As Boolean, work As Action)
                      Dim i As New ToolStripMenuItem(text, Nothing, Sub() work()) With {.ShortcutKeyDisplayString = key, .Enabled = enabled}
                      m.Items.Add(i)
                  End Sub
        Dim part = HasPart(), clip = SongEditor.ClipLength() > 0
        add(Lang.T("Αποκοπή", "Cut"), "Ctrl+X", part, Sub() CutPart())
        add(Lang.T("Αντιγραφή", "Copy"), "Ctrl+C", part, Sub() CopyPart())
        add(Lang.T("Επικόλληση εδώ", "Paste here"), "Ctrl+V", clip, Sub() PastePart(False))
        add(Lang.T("Επικόλληση από πάνω (τίποτα δεν μετακινείται)", "Paste over (nothing moves)"), "Ctrl+Shift+V", clip, Sub() PastePart(True))
        m.Items.Add(New ToolStripSeparator)
        add(Lang.T("Διαγραφή", "Delete"), "Del", part, Sub() DeletePart())
        add(Lang.T("Σίγαση", "Silence"), "", part, Sub() RunEffect("silence"))
        If _song.Has(Stems.Recording) Then add(Lang.T("Διαγραφή της ηχογράφησης", "Delete the recording"), "", True, Sub() DeleteRecording())
        Theme.StyleMenu(m)
        AddHandler m.Closed, Sub() BeginInvoke(Sub() m.Dispose())
        m.Show(_mixer, at)
    End Sub

    Private Sub EffectsMenu()
        Dim m As New ContextMenuStrip
        For Each fx In Effect.All()
            If fx.Id = "silence" Then Continue For
            Dim id = fx.Id
            m.Items.Add(fx.Name & If(fx.Params.Length > 0, "…", ""), Nothing, Sub() RunEffect(id))
            If id = "fadeout" OrElse id = "noise" Then m.Items.Add(New ToolStripSeparator)
        Next
        m.Items.Add(New ToolStripSeparator)
        Dim one = If(_mixer.Chosen IsNot Nothing AndAlso _mixer.Chosen.Tracks.Count = 1, _mixer.Chosen.Tracks(0), -1)
        For Each ms In {-50, -10, 10, 50}
            Dim d = ms
            Dim item = m.Items.Add(If(d < 0, Lang.T($"Κανάλι νωρίτερα κατά {-d} ms", $"Track {-d} ms earlier"), Lang.T($"Κανάλι αργότερα κατά {d} ms", $"Track {d} ms later")), Nothing, Sub() ShiftTrack(one, d))
            item.Enabled = one >= 0
        Next
        m.Items.Add(New ToolStripSeparator)
        m.Items.Add(CleanName(False), Nothing, Sub() CleanVocals(False))
        m.Items.Add(CleanName(True), Nothing, Sub() CleanVocals(True))
        Dim back = m.Items.Add(Lang.T("Επαναφορά του αρχικού διαχωρισμού", "Back to the original separation"), Nothing, Sub() RevertEdits())
        back.Enabled = _editor.IsChanged
        ShowMenu(m, _fxBtn)
    End Sub

    Private Shared Function CleanName(big As Boolean) As String
        Return Lang.T("Βγάλε όργανα από τη φωνή", "Remove instruments from the vocals") & If(big, Lang.T(" – μεγάλο μοντέλο (909 MB)…", " – big model (909 MB)…"), Lang.T(" – μικρό μοντέλο…", " – small model…"))
    End Function

    Private Sub LayoutResult()
        Dim x = _result.Width - Dip(28)
        For Each b In {_dropBtn, _keepBtn, _afterBtn, _beforeBtn}
            x -= b.Width
            b.Location = New Point(x, Dip(10))
            x -= Dip(If(b Is _keepBtn, 18, 6))
        Next
        _result.Invalidate()
    End Sub

    Private Sub PaintResult(sender As Object, e As PaintEventArgs)
        Dim r = New Rectangle(Dip(16), 0, _result.Width - Dip(28), Dip(56))
        e.Graphics.Clear(Theme.Back)
        Theme.Fill(e.Graphics, r, Dip(10), Theme.Panel)
        Theme.Border(e.Graphics, r, Dip(10), Theme.Accent)
        Dim w = _beforeBtn.Left - r.X - Dip(24)
        Theme.Text(e.Graphics, _resultText, Theme.F(10, True), New Rectangle(r.X + Dip(14), Dip(8), w, Dip(20)), Theme.Ink, LeftText)
        Theme.Text(e.Graphics, _resultInfo, Theme.F(9), New Rectangle(r.X + Dip(14), Dip(29), w, Dip(18)), Theme.Dim_, LeftText)
    End Sub

    ''' <summary>Shows what was moved out of the vocals and plays only them, at the moment where most was found.</summary>
    Private Sub ShowResult(report As CleanReport)
        If _engine Is Nothing Then Return
        Dim little = report.RemovedDb < -38
        Dim where = Enumerable.Range(1, Stems.Count - 1).OrderByDescending(Function(k) report.Share(k)).Where(Function(k) report.Share(k) >= 0.08).Take(3).Select(Function(k) $"{_song.TrackName(k)} {CInt(report.Share(k) * 100)}%")
        _resultText = If(little, Lang.T("Σχεδόν τίποτα δεν βρέθηκε μέσα στη φωνή", "Almost nothing was found in the vocals"),
                         Lang.T("Βγήκαν από τη φωνή: ", "Taken out of the vocals: ") & String.Join(", ", where))
        _resultInfo = Lang.T("Ακούς μόνο τη φωνή, από το ", "You hear only the vocals, from ") & Fmt.Time(report.BusiestSecond) & Lang.T(". Σύγκρινε πριν και μετά.", ". Compare before and after.")
        ShowTab(0)
        _soloBefore = CType(_engine.State.Solo.Clone(), Boolean())
        For k = 0 To _engine.State.Solo.Length - 1 : _engine.State.Solo(k) = (k = 0) : Next
        _beforeBtn.Checked = False
        _afterBtn.Checked = True
        _result.Visible = True
        _result.Invalidate()
        _mixer.Redraw()
        _head.Invalidate()
        SeekTo(report.BusiestSecond)
        If Program.SelfTest Is Nothing AndAlso Not _player.Playing Then TogglePlay()
    End Sub

    Private Sub HideResult()
        If Not _result.Visible AndAlso _soloBefore Is Nothing Then Return
        _result.Visible = False
        If _soloBefore IsNot Nothing AndAlso _song IsNot Nothing Then _song.Mix.Solo = _soloBefore
        _soloBefore = Nothing
        If _editor IsNot Nothing AndAlso _engine IsNot Nothing Then _editor.Sound = CurrentSound()
        _mixer.Redraw()
        SaveSong()
    End Sub

    ''' <summary>Switches between the vocals before and after, without losing the place in the song.</summary>
    Private Async Function CompareAsync(after As Boolean) As Task
        If _editor Is Nothing OrElse _editing OrElse after = _afterBtn.Checked Then Return
        Dim playing = _player.Playing
        _toggling = True
        Try
            If after Then
                Await EditAsync(Lang.T("Μετά", "After"), Sub(ct) _editor.Redo(), _mixer.Chosen)
            Else
                Await EditAsync(Lang.T("Πριν", "Before"), Sub(ct) _editor.Undo(), _mixer.Chosen)
            End If
        Finally
            _toggling = False
        End Try
        _afterBtn.Checked = after
        _beforeBtn.Checked = Not after
        If playing AndAlso _player IsNot Nothing AndAlso Not _player.Playing Then TogglePlay()
    End Function

    Private Async Sub CompareVocals(after As Boolean)
        Await CompareAsync(after)
    End Sub

    Private Async Sub FinishCompare(keep As Boolean)
        Await CompareAsync(keep)
        HideResult()
    End Sub

    ''' <summary>For a song where piano or guitar is heard in the vocals. Can be undone.</summary>
    Private Async Sub CleanVocals(big As Boolean)
        Dim song = _song
        If song Is Nothing OrElse _editing OrElse _recorder IsNot Nothing Then Return
        If _job IsNot Nothing OrElse _lyricsJob IsNot Nothing Then
            MsgDialog.Info(Me, Lang.T("Τρέχει ήδη μια εργασία", "Another job is running"), Lang.T("Δοκίμασε μόλις τελειώσει.", "Try again when it is done."))
            Return
        End If
        If song.Has(Stems.Backing) OrElse song.Has(Stems.Snare) Then
            MsgDialog.Info(Me, Lang.T("Πρώτα ο καθαρισμός, μετά οι διαχωρισμοί", "Cleaning first, splitting after"), Lang.T("Ο καθαρισμός της φωνής θέλει ολόκληρη τη φωνή και ολόκληρα τα ντραμς. Κάνε αναίρεση (Ctrl+Z) στους διαχωρισμούς, καθάρισε και χώρισε ξανά.", "Cleaning the vocals needs the whole vocals and the whole drums. Undo the splits (Ctrl+Z), clean, and split again."))
            Return
        End If
        Dim gpu = If(_forceCpu, Nothing, BandApart.Gpu.Choose(_set.Device))
        Dim cleaner = ModelSpec.Vocals(big)
        If big AndAlso gpu Is Nothing AndAlso Not _forceCpu AndAlso Not MsgDialog.Ask(Me, Lang.T("Χωρίς κάρτα γραφικών;", "Without a graphics card?"), Lang.T("Το μεγάλο μοντέλο στον επεξεργαστή θέλει πολλή ώρα για κάθε τραγούδι και περίπου 6 GB μνήμης. Το μικρό είναι πολύ πιο γρήγορο.", "On the processor the big model takes very long for each song and about 6 GB of memory. The small one is much faster."), Lang.T("Συνέχεια", "Continue")) Then Return
        If Not DownloadDialog.Ensure(Me, {"onnxruntime", "directml", cleaner.AssetId}, Lang.T("Ένα δεύτερο μοντέλο ακούει το τραγούδι. Ό,τι δεν ακούει κι αυτό σαν φωνή, γυρίζει στο όργανό του.", "A second model listens to the song. What it does not hear as a voice goes back to its instrument.")) Then Return
        _job = New CancellationTokenSource
        _card.Title = song.Title
        _card.Detail = "" : _card.Fraction = 0 : _card.Waiting = 0
        _card.Visible = True
        Dim report As IProgress(Of JobProgress) = New Progress(Of JobProgress)(
            Sub(p)
                If _job Is Nothing OrElse _job.IsCancellationRequested Then Return
                _card.Detail = p.Stage & If(p.Detail <> "", " · " & p.Detail, "")
                _card.Fraction = p.Fraction
                _card.Invalidate()
            End Sub)
        Dim second As String = Nothing, failure As Exception = Nothing
        Dim watch = Stopwatch.StartNew()
        Log.Write($"Clean vocals with {cleaner.Name} on {If(gpu Is Nothing, "CPU", gpu.Name)}")
        Dim files = String.Join("|", song.Files)
        Try
            Dim ct = _job.Token
            second = Await Task.Run(Function() Job.SecondVocals(song, cleaner, If(gpu Is Nothing, -1, gpu.Index), Sub(p) report.Report(p), ct))
        Catch ex As OperationCanceledException
        Catch ex As Exception
            Log.Write("Clean vocals", ex)
            failure = ex
        End Try
        _job.Dispose()
        _job = Nothing
        _card.Visible = False
        If IsDisposed Then Return
        If second IsNot Nothing AndAlso Not _closing Then
            If String.Join("|", song.Files) <> files OrElse _editing OrElse _recorder IsNot Nothing Then
                failure = New InvalidOperationException(Lang.T("Το τραγούδι άλλαξε στο μεταξύ. Δοκίμασε ξανά.", "The song was changed in the meantime. Try again."))
            Else
                Dim name = Lang.T("Καθαρισμός φωνής", "Clean vocals")
                If song Is _song Then
                    Dim report2 As CleanReport = Nothing
                    Await EditAsync(name, Sub(ct) report2 = _editor.CleanVocals(second, name, ct), _mixer.Chosen)
                    If report2 IsNot Nothing AndAlso song Is _song Then
                        Log.Write($"Clean vocals: {watch.Elapsed.TotalSeconds:0} s, removed {report2.RemovedDb:0.0} dB")
                        ShowResult(report2)
                    End If
                Else
                    Try
                        Await Task.Run(Sub() Call New SongEditor(song).CleanVocals(second, name, CancellationToken.None))
                        MsgDialog.Info(Me, Lang.T("Η φωνή καθαρίστηκε", "The vocals are clean"), song.Display() & vbCrLf & vbCrLf & Lang.T("Άνοιξέ το από τη βιβλιοθήκη για να το ακούσεις.", "Open it from the library to listen."))
                    Catch ex As Exception
                        Log.Write("Clean vocals", ex)
                        failure = ex
                    End Try
                End If
            End If
        End If
        Try
            If second IsNot Nothing Then File.Delete(second)
        Catch ex As Exception
            Log.Write("Temporary file", ex)
        End Try
        If _closing Then
            Close()
            Return
        End If
        If failure IsNot Nothing Then MsgDialog.Fail(Me, Lang.T("Η φωνή δεν καθαρίστηκε", "The vocals were not cleaned"), If(TypeOf failure Is GpuFailedException, Lang.T("Δεν έφτασε η μνήμη της κάρτας γραφικών. Κλείσε παιχνίδια και άλλα βαριά προγράμματα και δοκίμασε ξανά.", "The graphics card did not have enough memory. Close games and other heavy programs and try again.") & If(big, Lang.T(" Ή δοκίμασε το μικρό μοντέλο.", " Or try the small model."), "") & vbCrLf & vbCrLf, "") & failure.Message.Split({CChar(vbCr), CChar(vbLf)})(0))
        If _queue.Count > 0 AndAlso _job Is Nothing Then RunQueue()          ' songs that were added while this ran
    End Sub

    ' ---------- tools ----------

    Private Sub ToolsMenu()
        If _song Is Nothing OrElse _editing OrElse _recorder IsNot Nothing Then Return
        Dim m As New ContextMenuStrip
        Dim a = m.Items.Add(Lang.T("Χώρισε κύρια και δεύτερες φωνές…", "Split lead and backing vocals…"), Nothing, Sub() SplitTrack(StemKind.Vocals))
        a.Enabled = Not _song.Has(Stems.Backing)
        Dim b = m.Items.Add(Lang.T("Χώρισε τα ντραμς (μπότα, ταμπούρο, τομ, πιατίνια)…", "Split the drums (kick, snare, toms, cymbals)…"), Nothing, Sub() SplitTrack(StemKind.Drums))
        b.Enabled = Not _song.Has(Stems.Snare)
        Dim c = m.Items.Add(Lang.T("Ξεχώρισε τα άλλα όργανα", "Split the other instruments"), Nothing, Async Sub() Await SplitOtherAsync())
        c.Enabled = Not _song.HasExtras()
        m.Items.Add(CleanName(False), Nothing, Sub() CleanVocals(False))
        m.Items.Add(CleanName(True), Nothing, Sub() CleanVocals(True))
        m.Items.Add(New ToolStripSeparator)
        m.Items.Add(Lang.T("Χώρισε το τραγούδι ξανά…", "Split this song again…"), Nothing, Sub() SplitAgain())
        m.Items.Add(Lang.T("Mashup: φωνή από ένα, μουσική από άλλο…", "Mashup: voice of one, music of another…"), Nothing, Sub() MakeMashup())
        ShowMenu(m, _tools)
    End Sub

    ''' <summary>Splits the original file again as a new song. The one in the library stays as it is.</summary>
    Private Sub SplitAgain()
        If _song Is Nothing Then Return
        If Not File.Exists(_song.Source) Then
            MsgDialog.Info(Me, Lang.T("Το αρχείο δεν βρέθηκε", "The file was not found"), Lang.T("Το αρχικό αρχείο του τραγουδιού δεν είναι πια στη θέση του. Βρες το και πρόσθεσέ το ξανά στο BandApart.", "The original file of this song is no longer in its place. Find it and add it to BandApart again."))
            Return
        End If
        If Not MsgDialog.Ask(Me, Lang.T("Να χωριστεί ξανά;", "Split it again?"), Lang.T("Θα μπει στη βιβλιοθήκη σαν νέο τραγούδι. Το τωρινό, με τους στίχους και ό,τι άλλαξες, μένει όπως είναι μέχρι να το σβήσεις.", "It comes into the library as a new song. The present one, with its lyrics and your changes, stays as it is until you delete it."), Lang.T("Χώρισε ξανά", "Split again")) Then Return
        AddFiles({_song.Source})
    End Sub

    ''' <summary>Once after the update to 1.2.1: earlier versions calculated wrongly on graphics cards.</summary>
    Private Sub TellSplitAgain()
        If _set.ToldSplitAgain Then Return
        If _songs.Any(Function(s) s.Splitter = 0 AndAlso File.Exists(s.Source)) AndAlso BandApart.Gpu.Choose(_set.Device) IsNot Nothing Then MsgDialog.Info(Me, Lang.T("Χώρισε ξανά τα παλιά τραγούδια", "Split your older songs again"), Lang.T("Οι προηγούμενες εκδόσεις έκαναν λάθος υπολογισμούς στην κάρτα γραφικών. Διορθώθηκε, αλλά όσα τραγούδια έχεις ήδη μένουν όπως βγήκαν τότε. Άνοιξε ένα και πάτα Εργαλεία, «Χώρισε το τραγούδι ξανά».", "Earlier versions calculated wrongly on the graphics card. That is fixed, but the songs you already have stay as they came out then. Open one and choose Tools, ""Split this song again""."))
        _set.ToldSplitAgain = True
        _set.Save()
    End Sub

    ''' <summary>Splits the vocals or the drums further. Can be undone like an edit.</summary>
    Private Async Sub SplitTrack(track As Integer)
        Await SplitTrackAsync(track)
    End Sub

    Private Async Function SplitTrackAsync(track As Integer) As Task
        If Not CanSplit() Then Return
        Dim song = _song, vocals = track = StemKind.Vocals
        Dim spec = If(vocals, ModelSpec.LeadBacking, ModelSpec.DrumPieces)
        Dim reason = If(vocals, Lang.T("Ένα μικρό μοντέλο ξεχωρίζει τον κύριο τραγουδιστή από τις δεύτερες φωνές.", "A small model tells the lead singer from the backing vocals."),
                        Lang.T("Ένα μοντέλο χωρίζει τα ντραμς σε μπότα, ταμπούρο, τομ και πιατίνια. Για προσωπική χρήση.", "A model splits the drums into kick, snare, toms and cymbals. For personal use."))
        If Not DownloadDialog.Ensure(Me, {"onnxruntime", "directml", spec.AssetId}, reason) Then Return
        Dim name = If(vocals, Lang.T("Διαχωρισμός φωνών", "Split vocals"), Lang.T("Διαχωρισμός ντραμς", "Split drums"))
        Await SplitAsync(song, name, Function(gpu, report, ct)
                                         Dim made = Job.SplitTrack(song, track, gpu, report, ct)
                                         Return (Sub(e As SongEditor) e.ApplySplit(Job.SplitKinds(track), made, name), made)
                                     End Function)
    End Function

    Private Function CanSplit() As Boolean
        If _song Is Nothing OrElse _editing OrElse _recorder IsNot Nothing Then Return False
        If _job Is Nothing AndAlso _lyricsJob Is Nothing Then Return True
        MsgDialog.Info(Me, Lang.T("Τρέχει ήδη μια εργασία", "Another job is running"), Lang.T("Δοκίμασε μόλις τελειώσει.", "Try again when it is done."))
        Return False
    End Function

    ''' <summary>What new songs get by themselves, for a song that is already in the library.</summary>
    Private Async Function SplitOtherAsync() As Task
        If Not CanSplit() Then Return
        Dim song = _song, gpu = If(_forceCpu, Nothing, BandApart.Gpu.Choose(_set.Device))
        If gpu Is Nothing AndAlso Program.SelfTest Is Nothing AndAlso Not MsgDialog.Ask(Me, Lang.T("Χωρίς κάρτα γραφικών;", "Without a graphics card?"), Lang.T("Στον επεξεργαστή θα πάρει πολλή ώρα, ίσως πάνω από μία ώρα για ένα τραγούδι.", "On the processor this takes very long, perhaps more than an hour for one song."), Lang.T("Συνέχεια", "Continue")) Then Return
        If Not DownloadDialog.Ensure(Me, {"onnxruntime", "directml"}.Concat(InstrumentAssets()).ToArray(), OtherReason()) Then Return
        Dim name = Lang.T("Διαχωρισμός άλλων οργάνων", "Split other instruments"), some = False
        Dim worked = Await SplitAsync(song, name, Function(card, report, ct)
                                         Dim found = InstrumentFinder.Find(song, card, Sub(stage, f, detail) report(New JobProgress With {.Stage = stage, .Fraction = f, .Detail = detail}), ct)
                                         some = found.Ids.Count > 0
                                         Return (If(some, Sub(e As SongEditor) e.TakeIn(found, name), CType(Nothing, Action(Of SongEditor))), found.Temporary())
                                     End Function)
        If worked AndAlso Not some AndAlso Program.SelfTest Is Nothing Then MsgDialog.Info(Me, name, Lang.T("Δεν ακούστηκε καθαρά κάποιο όργανο που να το ξέρει η εφαρμογή. Το κανάλι «Άλλα όργανα» έμεινε όπως ήταν.", "No instrument that the app knows was clearly heard. The track ""Other"" stayed as it was."))
    End Function

    Private Shared Function InstrumentAssets() As String()
        Return Instrument.Wanted().Select(Function(i) i.AssetId()).ToArray()
    End Function

    Private Shared Function OtherReason() As String
        Return Lang.T("Για να ξεχωρίζουν και τα άλλα όργανα (έγχορδα, σαξόφωνο, κλαρίνο, ακορντεόν…) χρειάζεται ένα μικρό μοντέλο για το καθένα. Κατεβαίνουν μία φορά. Ο δημιουργός τους δεν δηλώνει άδεια χρήσης: για προσωπική χρήση.",
                      "To split the other instruments too (strings, saxophone, clarinet, accordion…) it needs a small model for each. They are downloaded once. Their author states no licence: for personal use.")
    End Function

    ''' <summary>Runs a split in the background and puts the result into the song. False when it failed or was stopped.</summary>
    Private Async Function SplitAsync(song As Song, name As String, work As Func(Of Integer, Action(Of JobProgress), CancellationToken, (Apply As Action(Of SongEditor), Temporary As String()))) As Task(Of Boolean)
        Dim gpu = If(_forceCpu, Nothing, BandApart.Gpu.Choose(_set.Device))
        _job = New CancellationTokenSource
        _card.Title = song.Title
        _card.Detail = "" : _card.Fraction = 0 : _card.Waiting = 0
        _card.Visible = True
        Dim report As IProgress(Of JobProgress) = New Progress(Of JobProgress)(
            Sub(p)
                If _job Is Nothing OrElse _job.IsCancellationRequested Then Return
                _card.Detail = p.Stage & If(p.Detail <> "", " · " & p.Detail, "")
                _card.Fraction = p.Fraction
                _card.Invalidate()
            End Sub)
        Dim made As (Apply As Action(Of SongEditor), Temporary As String()) = Nothing, failure As Exception = Nothing, worked = False
        Dim files = String.Join("|", song.Files), watch = Stopwatch.StartNew()
        Log.Write($"{name} on {If(gpu Is Nothing, "CPU", gpu.Name)}")
        Try
            Dim ct = _job.Token
            made = Await Task.Run(Function() work(If(gpu Is Nothing, -1, gpu.Index), Sub(p) report.Report(p), ct))
            worked = True
            Log.Write($"Split done in {watch.Elapsed.TotalSeconds:0} s")
        Catch ex As OperationCanceledException
        Catch ex As Exception
            Log.Write("Split", ex)
            failure = ex
        End Try
        _job.Dispose()
        _job = Nothing
        _card.Visible = False
        If IsDisposed Then Return False
        If made.Apply IsNot Nothing AndAlso Not _closing Then
            If String.Join("|", song.Files) <> files OrElse _editing OrElse _recorder IsNot Nothing Then
                failure = New InvalidOperationException(Lang.T("Το τραγούδι άλλαξε στο μεταξύ. Δοκίμασε ξανά.", "The song was changed in the meantime. Try again."))
            ElseIf song Is _song Then
                Await EditAsync(name, Sub(ct) made.Apply(_editor), Nothing)
                If song Is _song AndAlso Not _tabEdit.Checked Then ShowTab(0)
            Else
                Try
                    Await Task.Run(Sub() made.Apply(New SongEditor(song)))
                Catch ex As Exception
                    Log.Write("Split", ex)
                    failure = ex
                End Try
            End If
        End If
        For Each f In If(made.Temporary, Array.Empty(Of String)())
            Try
                If File.Exists(f) Then File.Delete(f)
            Catch ex As Exception
                Log.Write("Temporary file", ex)
            End Try
        Next
        If _closing Then
            Close()
            Return False
        End If
        If failure IsNot Nothing Then MsgDialog.Fail(Me, Lang.T("Ο διαχωρισμός δεν έγινε", "The split was not made"), If(TypeOf failure Is GpuFailedException, Lang.T("Δεν έφτασε η μνήμη της κάρτας γραφικών. Κλείσε παιχνίδια και άλλα βαριά προγράμματα και δοκίμασε ξανά.", "The graphics card did not have enough memory. Close games and other heavy programs and try again.") & vbCrLf & vbCrLf, "") & failure.Message.Split({CChar(vbCr), CChar(vbLf)})(0))
        If _queue.Count > 0 AndAlso _job Is Nothing Then RunQueue()
        Return worked AndAlso failure Is Nothing
    End Function

    Private Sub FindMyKey()
        If _song Is Nothing OrElse _editing OrElse _recorder IsNot Nothing Then Return
        _player.Pause()
        UpdateButtons()
        Using d As New KeyDialog(_song, _set)
            If d.ShowDialog(Me) <> DialogResult.OK Then Return
            _pitch.Value = d.Shift
        End Using
        SetPitch()
    End Sub

    Private Sub MakeMashup()
        If _songs.Count < 2 Then
            MsgDialog.Info(Me, "Mashup", Lang.T("Χρειάζονται δύο τραγούδια στη βιβλιοθήκη. Άνοιξε άλλο ένα πρώτα.", "It needs two songs in the library. Open another one first."))
            Return
        End If
        Using d As New MashupDialog(_songs, _song)
            If d.ShowDialog(Me) <> DialogResult.OK Then Return
            _songs.Insert(0, d.Result)
            RefreshList(d.Result)
        End Using
    End Sub

    ' ---------- playing along ----------

    Private _capoNow As Integer

    ''' <summary>Chords, instrument and capo of the Play page.</summary>
    Private Sub SetUpPlay()
        If _song Is Nothing Then Return
        Dim shift = CInt(_pitch.Value), piano = _instrument.Value = "piano"
        Dim best = Shapes.BestCapo(Analyzer.Shown(_song.Analysis, shift, False), Analyzer.Transpose(_song.Analysis.Key, shift))
        _capo.Clear()
        _capo.Add("auto", Lang.T("Καπό: αυτόματα", "Capo: auto") & " (" & If(best = 0, "–", best.ToString()) & ")")
        _capo.Add("0", Lang.T("Χωρίς καπό", "No capo"))
        For i = 1 To 7 : _capo.Add(i.ToString(), Lang.T("Καπό στο ", "Capo ") & i) : Next
        _capo.Value = _set.PlayCapo
        _capo.Enabled = Not piano
        _capoNow = If(piano, 0, If(_capo.Value = "auto", best, Integer.Parse(_capo.Value)))
        _playView.Configure(shift, _set.FullChords, _capoNow, piano)
    End Sub

    Private Sub LoopPart(i As Integer)
        Dim p = _song.Analysis.Parts(i)
        Dim a = CLng(p.Start * Pcm.Rate), b = CLng(Math.Min(p.Finish, _song.Seconds) * Pcm.Rate)
        If _engine.LoopOn AndAlso _engine.LoopStart = a AndAlso _engine.LoopEnd = b Then
            _engine.LoopOn = False
        Else
            _engine.LoopStart = a
            _engine.LoopEnd = b
            _engine.LoopOn = True
            SeekTo(p.Start)
        End If
        UpdateButtons()
        _mixer.Invalidate()
        _playView.Invalidate()
    End Sub

    Private Sub PartMenu(i As Integer)
        If Not CanChangeChords() Then Return
        Dim parts = _song.Analysis.Parts, m As New ContextMenuStrip With {.ShowImageMargin = True}
        For Each kind In SongPart.Kinds
            Dim k = kind
            m.Items.Add(New ToolStripMenuItem(SongPart.NameOf_(k), Nothing, Sub() ChangeParts(Sub(all) all(i).Kind = k)) With {.Checked = parts(i).Kind = k})
        Next
        m.Items.Add(New ToolStripSeparator)
        m.Items.Add(Lang.T("Επανάληψη", "Loop"), Nothing, Sub() LoopPart(i))
        If parts.Count > 1 Then m.Items.Add(If(i = 0, Lang.T("Ένωση με το επόμενο", "Join with the next"), Lang.T("Ένωση με το προηγούμενο", "Join with the one before")), Nothing,
            Sub() ChangeParts(Sub(all)
                                  Dim first = Math.Max(0, i - 1)
                                  all(first).Finish = all(first + 1).Finish
                                  all.RemoveAt(first + 1)
                              End Sub))
        If _pos > parts(i).Start + 1 AndAlso _pos < parts(i).Finish - 1 Then m.Items.Add(Lang.T("Κόψ' το εδώ που παίζει", "Split where it is playing"), Nothing,
            Sub() ChangeParts(Sub(all)
                                  Dim cut = _song.Analysis.Beats.OrderBy(Function(b) Math.Abs(b - _pos)).DefaultIfEmpty(_pos).First()
                                  all.Insert(i + 1, New SongPart With {.Start = cut, .Finish = all(i).Finish, .Kind = all(i).Kind})
                                  all(i).Finish = cut
                              End Sub))
        Theme.StyleMenu(m)
        AddHandler m.Closed, Sub() BeginInvoke(Sub() m.Dispose())
        m.Show(_playView, _playView.PartPoint(i))
    End Sub

    Private ReadOnly Property _pos As Double
        Get
            Return Position()
        End Get
    End Property

    Private Sub ChangeParts(change As Action(Of List(Of SongPart)))
        If Not CanChangeChords() Then Return
        HideResult()
        Dim parts = _song.Analysis.Parts.Select(Function(p) New SongPart With {.Start = p.Start, .Finish = p.Finish, .Kind = p.Kind}).ToList()
        change(parts)
        Try
            _editor.SetParts(parts, ChordName())
        Catch ex As Exception
            Log.Write("Parts", ex)
            MsgDialog.Fail(Me, Lang.T("Η αλλαγή δεν έγινε", "The change was not made"), ex.Message)
        End Try
        ChordsChanged()
    End Sub

    Private Function SheetInfo() As String
        Dim shift = CInt(_pitch.Value), key = Analyzer.Transpose(_song.Analysis.Key, shift)
        Dim info As New List(Of String)
        If key <> "" Then info.Add(Lang.T("Τονικότητα ", "Key ") & Analyzer.Spell(key, key))
        If _song.Analysis.Bpm > 0 Then info.Add(CInt(_song.Analysis.Bpm) & " BPM")
        If _capoNow > 0 Then info.Add(Lang.T("Καπό στο ", "Capo ") & _capoNow)
        Return String.Join("  ·  ", info)
    End Function

    ''' <summary>Sheet music and MIDI of one instrument.</summary>
    Private Sub ShowNotes()
        If _song Is Nothing OrElse _editing OrElse _recorder IsNot Nothing Then Return
        If Not DownloadDialog.Ensure(Me, {"onnxruntime", "directml"}, Lang.T("Χρειάζεται για να βρεθούν οι νότες.", "It is needed to find the notes.")) Then Return
        ' the licences of what is built in lie next to the other tools
        Try
            Using s = GetType(MainForm).Assembly.GetManifestResourceStream("licences.txt"), f = File.Create(Path.Combine(Paths.Tools, "licences.txt")) : s.CopyTo(f) : End Using
        Catch ex As IOException
        Catch ex As UnauthorizedAccessException
        End Try
        _player.Pause()
        UpdateButtons()
        Using d = NotesWindow()
            d.ShowDialog(Me)
        End Using
    End Sub

    Friend Function NotesWindow() As NotesDialog
        Dim key = Analyzer.Transpose(_song.Analysis.Key, CInt(_pitch.Value)), info As New List(Of String)
        If key <> "" Then info.Add(Lang.T("Τονικότητα ", "Key ") & Analyzer.Spell(key, key))
        If _song.Analysis.Bpm > 0 Then info.Add(CInt(_song.Analysis.Bpm) & " BPM")
        Return New NotesDialog(_song, String.Join("  ·  ", info), CInt(_pitch.Value), Position(), If(_instrument.Value = "piano", StemKind.Piano, StemKind.Guitar))
    End Function

    Private Sub ShowSheet()
        If _song Is Nothing OrElse _editing Then Return
        SetUpPlay()
        Dim chords = Analyzer.Shown(_song.Analysis, CInt(_pitch.Value) - _capoNow, _set.FullChords)
        If chords.Count = 0 Then
            MsgDialog.Info(Me, Lang.T("Φύλλο συγχορδιών", "Chord sheet"), Lang.T("Δεν βρέθηκαν συγχορδίες σε αυτό το τραγούδι.", "No chords were found in this song."))
            Return
        End If
        Using d As New SheetDialog(_song, chords, SheetInfo())
            d.ShowDialog(Me)
        End Using
    End Sub

    Private Async Sub ShiftTrack(track As Integer, ms As Integer)
        Dim name = Lang.T("Μετακίνηση", "Shift")
        Await EditAsync(name, Sub(ct) _editor.Shift(track, ms, name, ct), _mixer.Chosen)
    End Sub

    Private Async Sub RevertEdits()
        Dim name = Lang.T("Επαναφορά", "Revert")
        Await EditAsync(name, Sub(ct) _editor.Revert(name), Nothing)
    End Sub

    Private Async Sub RunEffect(id As String)
        If _song Is Nothing OrElse _editing OrElse _recorder IsNot Nothing Then Return
        Dim fx = Effect.ById(id)
        If Not HasPart() Then
            MsgDialog.Info(Me, Lang.T("Διάλεξε πρώτα ένα κομμάτι", "Select a part first"), Lang.T("Σύρε πάνω σε ένα κανάλι, ή στον χάρακα για όλα μαζί. Διπλό κλικ διαλέγει ολόκληρο το κανάλι.", "Drag over a track, or on the ruler for all of them. Double-click selects the whole track."))
            Return
        End If
        Dim c = _mixer.Chosen
        If id = "tune" Then
            ' only voices: with instruments it would make a mess
            Dim voices = c.Tracks.Where(Function(k) k = StemKind.Vocals OrElse k = Stems.Backing OrElse k = Stems.Recording).ToList()
            If voices.Count = 0 Then
                MsgDialog.Info(Me, "Auto-tune", Lang.T("Είναι μόνο για φωνή. Διάλεξε ένα κομμάτι από τη φωνή ή από την ηχογράφησή σου.", "It is only for voices. Select a part of the vocals or of your recording."))
                Return
            End If
            c = New Selection With {.From = c.From, .UpTo = c.UpTo, .Tracks = voices}
        End If
        Dim values = fx.Defaults()
        If fx.Params.Length > 0 Then
            _player.Pause()
            UpdateButtons()
            Using d As New EffectDialog(fx, _song, c)
                If d.ShowDialog(Me) <> DialogResult.OK Then Return
                values = d.Values()
            End Using
        End If
        Await EditAsync(fx.Name, Sub(ct) _editor.Apply(c, fx, values, fx.Name, Nothing, ct), c)
    End Sub

    ' ---------- chords ----------

    Private _chordStop As CancellationTokenSource, _chordTask As Task(Of SongAnalysis)

    Private Shared Function ChordName() As String
        Return Lang.T("Αλλαγή συγχορδίας", "Change chord")
    End Function

    Private Function CanChangeChords() As Boolean
        If _song Is Nothing OrElse _editing OrElse _recorder IsNot Nothing OrElse _chordTask IsNot Nothing Then Return False
        If _lyricsJob Is Nothing Then Return True
        MsgDialog.Info(Me, Lang.T("Γράφονται στίχοι", "Lyrics are being written"), Lang.T("Περίμενε να τελειώσουν ή ακύρωσέ τους πρώτα.", "Wait until they are ready or cancel them first."))
        Return False
    End Function

    Private Sub ChordMenu(c As MixerView.ChordClick)
        If Not CanChangeChords() Then Return
        Dim m As New ContextMenuStrip
        Dim span = c.Span
        If span.Name = "" Then
            m.Items.Add(Lang.T("Προσθήκη συγχορδίας…", "Add a chord…"), Nothing, Sub() AskChord(span, span.Start))
        Else
            m.Items.Add(Lang.T($"Αλλαγή του {span.Name}…", $"Change {span.Name}…"), Nothing, Sub() AskChord(span, span.Start))
            ' the beat nearest to the mouse, when the chord is long enough to be divided
            Dim beat = _song.Analysis.Beats.Where(Function(b) b > span.Start + 0.15 AndAlso b < span.Finish - 0.15).OrderBy(Function(b) Math.Abs(b - c.Seconds)).Select(Function(b) CType(b, Double?)).FirstOrDefault()
            If beat.HasValue Then m.Items.Add(Lang.T("Αλλαγή μόνο από εδώ και μετά…", "Change only from here on…"), Nothing, Sub() AskChord(span, beat.Value))
            m.Items.Add(Lang.T("Χωρίς συγχορδία εδώ", "No chord here"), Nothing, Sub() SetChords({(span.Start, span.Finish)}, ""))
        End If
        m.Items.Add(New ToolStripSeparator)
        Dim back = m.Items.Add(Lang.T("Αναίρεση αλλαγής (Ctrl+Z)", "Undo the change (Ctrl+Z)"), Nothing, Sub() UndoEdit())
        back.Enabled = _editor.UndoName = ChordName()
        m.Items.Add(Lang.T("Νέα εύρεση όλων των συγχορδιών", "Find all chords again"), Nothing, Async Sub() Await FindChordsAsync(True))
        Theme.StyleMenu(m)
        AddHandler m.Closed, Sub() BeginInvoke(Sub() m.Dispose())
        m.Show(_mixer, c.At)
    End Sub

    Private Sub AskChord(span As ChordSpan, from As Double)
        If Not CanChangeChords() Then Return
        Dim shift = CInt(_pitch.Value)
        Dim others = _mixer.ShownChords().Where(Function(x) span.Name <> "" AndAlso x.Name = span.Name AndAlso x.Start <> span.Start).Select(Function(x) (x.Start, x.Finish)).ToList()
        Dim chord As String, everywhere As Boolean
        Using d As New ChordDialog(span.Name, Analyzer.Transpose(_song.Analysis.Key, shift), If(from = span.Start, others.Count, 0))
            If d.ShowDialog(Me) <> DialogResult.OK Then Return
            chord = Analyzer.Transpose(d.Chord(), -shift)
            everywhere = d.Everywhere()
        End Using
        Dim parts As New List(Of (Double, Double)) From {(from, span.Finish)}
        If everywhere Then parts.AddRange(others)
        SetChords(parts, chord)
    End Sub

    Private Sub SetChords(parts As IEnumerable(Of (Double, Double)), chord As String)
        If Not CanChangeChords() Then Return
        HideResult()
        Try
            _editor.SetChords(parts, chord, ChordName())
        Catch ex As Exception
            Log.Write("Chord", ex)
            MsgDialog.Fail(Me, Lang.T("Η αλλαγή δεν έγινε", "The change was not made"), ex.Message)
        End Try
        ChordsChanged()
    End Sub

    Private Sub ChordsChanged()
        UpdateUndo()
        _mixer.Redraw()
        SetUpPlay()
        _head.Invalidate()
        UpdateEditBar()
        Tick()
    End Sub

    ''' <summary>Listens for the chords again: when the user asks, or once for a song from an older version.</summary>
    Private Async Function FindChordsAsync(asked As Boolean) As Task
        If _song Is Nothing OrElse _chordTask IsNot Nothing Then Return
        If asked AndAlso Not CanChangeChords() Then Return
        Dim song = _song, files = String.Join("|", song.Files), before = song.Analysis
        Dim stopper As New CancellationTokenSource
        _chordStop = stopper
        If asked Then UseWaitCursor = True
        Dim found As SongAnalysis = Nothing
        Try
            Dim names = song.WholeStems(), beats = song.Analysis.Beats
            _chordTask = Task.Run(Function() Analyzer.KeyAndChords(names, beats, stopper.Token))
            found = Await _chordTask
        Catch ex As OperationCanceledException
        Catch ex As Exception
            Log.Write("Chords", ex)
        End Try
        If _chordStop Is stopper Then _chordStop = Nothing : _chordTask = Nothing
        stopper.Dispose()
        If IsDisposed Then Return
        If asked Then UseWaitCursor = False
        ' a change in the meantime moved the sound: next time, then
        If found Is Nothing OrElse song IsNot _song OrElse _editing OrElse String.Join("|", song.Files) <> files OrElse song.Analysis IsNot before Then Return
        If asked Then
            HideResult()
            _editor.ReplaceChords(found, ChordName())
        Else
            ' chords that are already of the new kind may have been corrected by hand: they stay
            If song.Analysis.ChordVersion < found.ChordVersion Then
                song.Analysis.Key = found.Key
                song.Analysis.Chords = found.Chords
                song.Analysis.ChordVersion = found.ChordVersion
            End If
            If song.Analysis.PartsVersion < found.PartsVersion Then
                song.Analysis.Parts = found.Parts
                song.Analysis.PartsVersion = found.PartsVersion
            End If
            SaveSong()
        End If
        ChordsChanged()
    End Function

    ''' <summary>The search has the sound files open; they must be free before a song is deleted.</summary>
    Private Sub StopChordSearch()
        If _chordTask Is Nothing Then Return
        _chordStop.Cancel()
        Try
            _chordTask.Wait(5000)
        Catch ex As AggregateException
        End Try
        _chordStop = Nothing
        _chordTask = Nothing
    End Sub

    ' ---------- recording ----------

    Private _recordFrom As Double

    Private _recordShift As Double, _forKaraoke As Boolean, _takeMute As Boolean

    Private Sub ToggleRecording()
        If _recorder IsNot Nothing Then
            StopRecording(True)
            Return
        End If
        If _song Is Nothing OrElse _editing Then Return
        If _lyricsJob IsNot Nothing Then
            MsgDialog.Info(Me, Lang.T("Γράφονται στίχοι", "Lyrics are being written"), Lang.T("Περίμενε να τελειώσουν ή ακύρωσέ τους πρώτα.", "Wait until they are ready or cancel them first."))
            Return
        End If
        ' the recording is placed on the song's own time, so it plays at normal speed, straight through
        _player.Pause()
        _engine.Speed = 1 : _speed.Value = 1
        _engine.LoopOn = False
        _recordFrom = _engine.Position / Pcm.Rate
        Dim r As Recorder
        Try
            r = New Recorder()
        Catch ex As Exception
            Log.Write("Microphone", ex)
            _noMic = True
            UpdateButtons()
            MsgDialog.Fail(Me, Lang.T("Δεν άνοιξε το μικρόφωνο", "The microphone could not be opened"), Lang.T("Έλεγξε ότι είναι συνδεδεμένο και ότι τα Windows επιτρέπουν το μικρόφωνο στις εφαρμογές (Ρυθμίσεις › Απόρρητο › Μικρόφωνο).", "Check that it is connected and that Windows lets apps use it (Settings › Privacy › Microphone).") & vbCrLf & vbCrLf & ex.Message)
            Return
        End Try
        _recorder = r
        _noMic = False
        _recordShift = _pitch.Value
        _forKaraoke = _karaokeOn
        _takeMute = _song.Mix.Mute(Stems.Recording)
        If _forKaraoke Then _song.Mix.Mute(Stems.Recording) = True          ' the earlier take is not heard while singing
        Try
            _player.Play()
        Catch ex As Exception
            Log.Write("Sound device", ex)        ' recording works without hearing the song, from the cursor on
        End Try
        UpdateButtons()
        UpdateEditBar()
    End Sub

    Private Sub RecordingTick(t As Double, playing As Boolean)
        If playing Then _recorder.Sync(t)
        Dim level = CInt(Math.Min(1, Math.Sqrt(_recorder.TakePeak())) * 12)
        Dim text = Lang.T("Γράφει ", "Recording ") & Fmt.Time(_recorder.Seconds) & "  " & New String("▮"c, level) & New String("▯"c, 12 - level)
        If text <> _editState.Text Then _editState.Text = text : If _karaokeOn Then _karaState.Text = text
    End Sub

    Private Async Sub StopRecording(keep As Boolean)
        Await StopRecordingAsync(keep)
    End Sub

    Private Async Function StopRecordingAsync(keep As Boolean) As Task
        Dim r = _recorder
        If r Is Nothing Then Return
        _recorder = Nothing
        Dim x() As Single = Nothing, at = 0L
        Try
            If keep Then x = r.Finish(_recordFrom, at)
        Catch ex As Exception
            Log.Write("Recording", ex)
            MsgDialog.Fail(Me, Lang.T("Η ηχογράφηση απέτυχε", "The recording failed"), ex.Message)
        Finally
            r.Dispose()
        End Try
        _player?.Pause()
        If _forKaraoke AndAlso _song IsNot Nothing Then _song.Mix.Mute(Stems.Recording) = _takeMute
        UpdateButtons()
        UpdateEditBar()
        If x Is Nothing Then
            If _closeAfterEdit Then BeginInvoke(Sub() Close())
            Return
        End If
        Await KeepTakeAsync(x, at)
    End Function

    ''' <summary>Puts what was recorded into the song; after karaoke it also says how well it was sung.</summary>
    Private Async Function KeepTakeAsync(x As Single(), at As Long) As Task
        Dim name = Lang.T("Ηχογράφηση", "Recording"), shift = _recordShift, karaoke = _forKaraoke, song = _song
        If karaoke AndAlso x.Length < 2 * Pcm.Rate Then
            _karaState.Text = Lang.T("Πολύ σύντομο, δεν κρατήθηκε. Πάτησε «Ξεκίνα» για άλλη μία.", "Too short, it was not kept. Press Start for another go.")
            SeekTo(0)
            If _closeAfterEdit Then BeginInvoke(Sub() Close())
            Return
        End If
        If karaoke Then _song.Mix.Mute(Stems.Recording) = False
        ' the song was heard higher or lower, and playing it moves every track again: so the take is stored in the original key
        Await EditAsync(name, Sub(ct)
                                  Dim y = SongEditor.Shifted(x, -shift)
                                  _editor.AddRecording(y, y, at, name, ct, karaoke)
                              End Sub, Nothing)
        If karaoke AndAlso song Is _song AndAlso _karaokeOn AndAlso Not IsDisposed Then Await ShowScoreAsync()
    End Function

    Private Async Sub DeleteRecording()
        If _song Is Nothing OrElse _editing OrElse _recorder IsNot Nothing OrElse Not _song.Has(Stems.Recording) Then Return
        Dim name = Lang.T("Διαγραφή ηχογράφησης", "Delete recording")
        Await EditAsync(name, Sub(ct) _editor.RemoveTrack(Stems.Recording, name), Nothing)
        If _karaokeOn Then _karaState.Text = Lang.T("Η ηχογράφηση διαγράφηκε. Με το βέλος πάνω (Ctrl+Z) γυρίζει.", "The recording was deleted. The arrow at the top (Ctrl+Z) brings it back.")
    End Sub

    ''' <summary>Auto-tune for the user's recording. It can be opened again to change it or to take it away.</summary>
    Private Async Sub TuneRecording()
        If _song Is Nothing OrElse _editing OrElse _recorder IsNot Nothing OrElse _scoring OrElse Not _song.Has(Stems.Recording) Then Return
        _player.Pause()
        UpdateButtons()
        Dim name = "Auto-tune", values() As Double = Nothing, answer As DialogResult
        Using d = TuneWindow()
            answer = d.ShowDialog(Me)
            values = d.Values()
        End Using
        If answer = DialogResult.OK Then
            Await EditAsync(name, Sub(ct) _editor.TuneRecording(values, name, ct), Nothing)
            If _karaokeOn AndAlso _song IsNot Nothing AndAlso _song.IsTuned() Then _karaState.Text = Lang.T("Το auto-tune μπήκε. Play για να το ακούσεις με τη μουσική. Ο βαθμός σου μετρά τη φωνή όπως την τραγούδησες.", "Auto-tune is on. Press Play to hear it with the music. Your score still counts the voice as you sang it.")
        ElseIf answer = DialogResult.No Then
            name = Lang.T("Χωρίς auto-tune", "Without auto-tune")
            Await EditAsync(name, Sub(ct) _editor.UntuneRecording(name), Nothing)
            If _karaokeOn Then _karaState.Text = Lang.T("Η φωνή σου είναι πάλι όπως την τραγούδησες.", "Your voice is again as you sang it.")
        End If
    End Sub

    Friend Function TuneWindow() As EffectDialog
        Dim file = _song.TakeFile()
        Return New EffectDialog(Effect.ById("tune"), _song, New Selection With {.From = 0, .UpTo = New FileInfo(file).Length \ 4, .Tracks = New List(Of Integer) From {Stems.Recording}}, file, _song.IsTuned())
    End Function

    ' ---------- karaoke ----------

    Private _karaokeOn As Boolean, _singerMute As Boolean, _noMic As Boolean, _scoring As Boolean

    ''' <summary>Opens the lyrics without the singer, at the start of the song, ready to sing. A second press closes it.</summary>
    Private Sub ToggleKaraoke()
        If _engine Is Nothing OrElse _editing Then Return
        If _karaokeOn Then
            ShowTab(0)
            Return
        End If
        StopRecording(True)
        If _editing Then Return
        HideResult()
        _karaokeOn = True
        _noMic = False
        _singerMute = _song.Mix.Mute(0)
        _song.Mix.Mute(0) = True
        _karaResult.Visible = False
        _karaLyrics.Visible = True
        ShowTab(4)
        _mixer.Redraw()
        If _song.Lyrics.Count = 0 AndAlso _lyricsJob Is Nothing Then MakeLyrics()
        ReadyToSing()
    End Sub

    Private Sub LeaveKaraoke()
        If Not _karaokeOn Then Return
        _karaokeOn = False
        If _song IsNot Nothing Then
            _song.Mix.Mute(0) = _singerMute
            SaveSong()
        End If
        _mixer.Redraw()
        UpdateButtons()
    End Sub

    ''' <summary>The lyrics are there: back to the start, waiting for the user.</summary>
    Private Sub ReadyToSing()
        If Not _karaokeOn OrElse _recorder IsNot Nothing Then Return
        _player.Pause()
        SeekTo(0)
        _karaState.Text = If(_lyricsJob IsNot Nothing, _lyricsState.Text, Lang.T("Πάτησε «Ξεκίνα» (ή Space) και τραγούδα. Φόρα ακουστικά, για να ακούει το μικρόφωνο μόνο εσένα.", "Press Start (or Space) and sing. Wear headphones, so that the microphone hears only you."))
        UpdateButtons()
    End Sub

    Private Sub StartSinging()
        If Not _karaokeOn OrElse _recorder IsNot Nothing OrElse _editing OrElse _lyricsJob IsNot Nothing Then Return
        ' singing again starts from the beginning
        If _karaResult.Visible OrElse _engine.Position >= _engine.Frames - 100 Then
            _player.Pause()
            SeekTo(0)
        End If
        _karaResult.Visible = False
        _karaLyrics.Visible = True
        ToggleRecording()
        If _recorder Is Nothing Then _karaState.Text = Lang.T("Χωρίς μικρόφωνο. Με το Play μπορείς να τραγουδήσεις χωρίς ηχογράφηση.", "No microphone. With Play you can sing without recording.")
    End Sub

    Private Async Sub ShowScore()
        Await ShowScoreAsync()
    End Sub

    Private Async Function ShowScoreAsync() As Task
        If _song Is Nothing OrElse _editing OrElse _recorder IsNot Nothing OrElse _scoring OrElse Not _song.Has(Stems.Recording) Then Return
        Dim song = _song, files = String.Join("|", song.Files), report As SingingReport = Nothing, failed = False
        _player.Pause()
        _scoring = True
        _karaState.Text = Lang.T("Ακούω πώς τραγούδησες…", "Listening to how you sang…")
        UpdateButtons()
        Try
            report = Await Task.Run(Function() Singing.Compare(song, CancellationToken.None))
        Catch ex As Exception
            Log.Write("Singing", ex)
            failed = True
        End Try
        _scoring = False
        If IsDisposed OrElse song IsNot _song OrElse Not _karaokeOn OrElse _recorder IsNot Nothing Then Return
        UpdateButtons()
        If String.Join("|", song.Files) <> files Then Return
        SeekTo(0)
        If report Is Nothing Then
            _karaState.Text = If(failed, Lang.T("Η σύγκριση δεν έγινε. ", "The comparison did not work. "), Lang.T("Δεν βρέθηκε καθαρή φωνή στο τραγούδι για σύγκριση. ", "No clear voice was found in the song to compare with. ")) & Lang.T("Η ηχογράφησή σου κρατήθηκε.", "Your recording was kept.")
            Return
        End If
        _karaResult.Open(report)
        _karaLyrics.Visible = False
        _karaResult.Visible = True
        _karaState.Text = Lang.T("Η ηχογράφησή σου είναι και στον μίκτη, σαν δικό της κανάλι. Play για να την ακούσεις.", "Your recording is also in the mixer, as a track of its own. Press Play to hear it.")
        UpdateButtons()
    End Function

    Private Sub UpdateKaraoke()
        If _song Is Nothing Then Return
        Dim take = _song.Has(Stems.Recording), singing_ = _recorder IsNot Nothing, busy = _editing OrElse _scoring OrElse singing_
        _karaStart.Text = If(singing_, Lang.T("Τέλος", "Stop"), If(take, Lang.T("Ξανά", "Sing again"), Lang.T("Ξεκίνα", "Start")))
        _karaStart.IconName = If(singing_, "stop", "recording")
        _karaStart.Kind = If(singing_, Look.Danger, Look.Primary)
        _karaStart.Enabled = singing_ OrElse Not (busy OrElse _lyricsJob IsNot Nothing)
        _karaScore.Visible = take
        _karaScore.Enabled = Not busy
        _karaScore.Checked = _karaResult.Visible AndAlso _karaokeOn
        _karaTune.Visible = take
        _karaTune.Enabled = Not busy
        _karaTune.Checked = take AndAlso _song.IsTuned()
        _karaDelete.Visible = take
        _karaDelete.Enabled = Not busy
        _karaVideo.Enabled = Not busy AndAlso _song.Lyrics.Count > 0
        _karaWords.Visible = _song.Lyrics.Count = 0 OrElse _lyricsJob IsNot Nothing
        _karaWords.Enabled = Not busy
        _karaWords.Text = _makeLyrics.Text
        Dim x = Dip(20)
        _karaVideo.Text = Lang.T("Βίντεο καραόκε…", "Karaoke video…")
        For Each b In {_karaStart, _karaScore, _karaTune, _karaVideo, _karaWords, _karaDelete}
            If b IsNot _karaDelete Then b.Fit()
            If b Is _karaScore OrElse b Is _karaDelete OrElse b Is _karaTune Then If Not take Then Continue For
            If b Is _karaWords AndAlso _song.Lyrics.Count > 0 AndAlso _lyricsJob Is Nothing Then Continue For
            b.Location = New Point(x, Dip(2))
            x = b.Right + Dip(8)
        Next
        Dim over = x - _karaBar.Width
        If over > 0 AndAlso _karaBar.Width > Dip(300) Then
            ' in the smallest window the video button shows only its icon
            Dim less = _karaVideo.Width - Dip(40)
            _karaVideo.Text = ""
            _karaVideo.Width = Dip(40)
            For Each b In {_karaWords, _karaDelete}
                If b.Left > _karaVideo.Left Then b.Left -= less
            Next
        End If
        _karaStart.Invalidate()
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
        If _editing OrElse _recorder IsNot Nothing Then              ' a change or a recording is running: stay here
            BeginInvoke(Sub() _list.SelectedItem = _song)
            Return
        End If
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
        MakePlayer()
        _editor = New SongEditor(song)
        If song.Seconds > 0 Then UpdateEditBar()
        _speed.Value = 1 : _pitch.Value = 0
        _editor.Sound = CurrentSound()
        UpdateUndo()
        _mixer.ChordShift = 0
        _mixer.FullChords = _set.FullChords
        _mixer.Open(song, _engine)
        _playView.Open(song, _engine)
        SetUpPlay()
        _lyrics.Open(song.Lyrics)
        _karaLyrics.Open(song.Lyrics)
        _songPanel.Visible = True
        _empty.Visible = False
        _head.Invalidate()
        UpdateButtons()
        Tick()
        Try
            Await LoadPeaks(song)
        Catch ex As Exception
            Log.Write("Waveforms", ex)      ' the song can have been deleted meanwhile
        End Try
        If song Is _song AndAlso (song.Analysis.ChordVersion < Analyzer.ChordVersion OrElse song.Analysis.PartsVersion < Analyzer.PartsVersion) Then Await FindChordsAsync(False)
    End Sub

    Private Sub CloseSong()
        StopChordSearch()
        StopRecording(False)
        HideResult()
        If _karaokeOn Then ShowTab(0)
        If _saveTimer.Enabled Then _saveTimer.Stop() : SaveSong()
        _player?.Dispose()
        _player = Nothing
        _mixer.Open(Nothing, Nothing)
        _playView.Open(Nothing, Nothing)
        _lyrics.Open(Nothing)
        _engine?.Dispose()
        _engine = Nothing
        _editor = Nothing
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
        m.Items.Add(CleanName(False), Nothing, Sub() CleanVocals(False))
        m.Items.Add(CleanName(True), Nothing, Sub() CleanVocals(True))
        m.Items.Add(New ToolStripSeparator)
        If song Is _song AndAlso song.Has(Stems.Recording) Then m.Items.Add(Lang.T("Διαγραφή της ηχογράφησης", "Delete the recording"), Nothing, Sub() DeleteRecording())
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
        If _editing Then Return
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
            If File.Exists(Path.Combine(song.Folder, "song.json")) AndAlso song.IsComplete() Then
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
                Dim cleaner = If(_set.CleanVocals, ModelSpec.Vocals(_set.CleanBig), Nothing)
                Dim needs As New List(Of String) From {"ffmpeg", "onnxruntime", "directml", spec.AssetId}
                If cleaner IsNot Nothing Then
                    needs.Add(cleaner.AssetId)
                    reason &= " " & Lang.T($"Το {cleaner.Name} ελέγχει τη φωνή, ώστε να μη μένει πιάνο ή κιθάρα μέσα της.", $"{cleaner.Name} checks the vocals, so that less piano or guitar stays in them.")
                End If
                If Not DownloadDialog.Ensure(Me, needs.ToArray(), reason) Then
                    _queue.Clear()
                    Exit While
                End If
                Dim others = _set.SplitOther AndAlso gpu IsNot Nothing AndAlso gpu.VramGb >= 5.5
                If others AndAlso Not DownloadDialog.Ensure(Me, InstrumentAssets(), OtherReason() & " " & Lang.T("Αν πεις όχι, θα μένουν μαζί. Το αλλάζεις στις Ρυθμίσεις.", "If you say no, they stay together. You can change it in Settings.")) Then
                    others = False
                    _set.SplitOther = False
                    _set.Save()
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
                Log.Write($"Separating with {spec.Id}{If(cleaner Is Nothing, "", " and " & cleaner.Name)} on {If(gpu Is Nothing, "CPU", gpu.Name)}")
                Dim clock = Stopwatch.StartNew()
                Try
                    Dim song = Await Task.Run(Function() Job.SeparateAsync(file, spec, cleaner, If(gpu Is Nothing, -1, gpu.Index), Sub(p) report.Report(p), _job.Token, others))
                    Log.Write($"Done in {clock.Elapsed.TotalSeconds:0} s for {song.Seconds:0} s of audio")
                    If song.Warning <> "" Then problems.Add(song.Title & ": " & song.Warning)
                    _songs.Insert(0, song)
                    ' do not interrupt someone who is listening or editing
                    RefreshList(If(_player IsNot Nothing AndAlso (_player.Playing OrElse _tabEdit.Checked OrElse _recorder IsNot Nothing), _song, song))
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
        If _player Is Nothing OrElse _editing Then Return
        If _recorder IsNot Nothing Then
            StopRecording(True)
            Return
        End If
        Try
            If _player.Playing Then
                _player.Pause()
            ElseIf _karaokeOn AndAlso _karaLyrics.Visible AndAlso Not _noMic AndAlso _lyricsJob Is Nothing AndAlso Not _scoring Then
                StartSinging()
                Return
            Else
                If _engine.Position >= _engine.Frames - 100 Then _engine.Position = 0
                If _set.CountIn AndAlso _song.Analysis.Bpm > 0 Then _engine.CountIn(60 / _song.Analysis.Bpm / _engine.Speed)
                _player.Play()
            End If
        Catch ex As Exception
            Log.Write("Sound device", ex)
            MsgDialog.Fail(Me, Lang.T("Δεν βρέθηκε συσκευή ήχου", "No sound device"), Lang.T("Έλεγξε ότι υπάρχουν ηχεία ή ακουστικά και ότι είναι ενεργά στα Windows.", "Check that speakers or headphones are connected and enabled in Windows.") & vbCrLf & vbCrLf & ex.Message)
        End Try
        UpdateButtons()
    End Sub

    Private Sub SeekTo(seconds As Double)
        If _player Is Nothing OrElse _editing OrElse _recorder IsNot Nothing Then Return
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

    Private Sub ToggleClick()
        If _engine Is Nothing Then Return
        _engine.Metronome = Not _engine.Metronome
        UpdateButtons()
    End Sub

    Private Sub SetPitch()
        If _engine Is Nothing Then Return
        _engine.Semitones = _pitch.Value
        If _mixer.ChordShift <> CInt(_pitch.Value) Then
            _mixer.ChordShift = CInt(_pitch.Value)
            SetUpPlay()
            _mixer.Redraw()
            _head.Invalidate()
        End If
        NoteSound()
    End Sub

    Private Sub MixChanged()
        _saveTimer.Stop()
        _saveTimer.Start()
        NoteSound()
        UpdateButtons()
    End Sub

    Private Sub UpdateButtons()
        Dim playing = _player IsNot Nothing AndAlso _player.Playing
        _play.IconName = If(playing, "pause", "play")
        _play.Invalidate()
        _loop.Checked = _engine IsNot Nothing AndAlso _engine.LoopOn
        _click.Checked = _engine IsNot Nothing AndAlso _engine.Metronome
        _click.Enabled = _song IsNot Nothing AndAlso _song.Analysis.Beats.Count > 0
        _karaoke.Checked = _karaokeOn
        Dim has = _song IsNot Nothing AndAlso _song.Lyrics.Count > 0
        _editLyrics.Enabled = has AndAlso _lyricsJob Is Nothing
        _saveLrc.Enabled = has
        _makeLyrics.Text = If(_lyricsJob IsNot Nothing, Lang.T("Ακύρωση", "Cancel"), Lang.T("Δημιουργία στίχων", "Create lyrics"))
        _makeLyrics.IconName = If(_lyricsJob IsNot Nothing, "close", "vocals")
        _makeLyrics.Invalidate()
        UpdateKaraoke()
    End Sub

    Private _lastSpeed As Double = 1

    Private Sub Tick()
        If _song Is Nothing OrElse _player Is Nothing Then Return
        Dim t = Position()
        Dim playing = _player.Playing
        If _mixer.Visible Then
            _mixer.Tick(t, playing)
        ElseIf _playPage.Visible Then
            _playView.Tick(t, _engine.Counting)
        ElseIf _karaPage.Visible Then
            If _karaResult.Visible Then _karaResult.Tick(t) Else _karaLyrics.Tick(t)
        Else
            _lyrics.Tick(t)
        End If
        If _recorder IsNot Nothing Then RecordingTick(t, playing)
        If Math.Abs(_lastSpeed - _speed.Value) > 0.001 Then _lastSpeed = _speed.Value : _head.Invalidate()
        Dim c = _song.Analysis.Chords.FirstOrDefault(Function(x) t >= x.Start AndAlso t < x.Finish)
        Dim name = ""
        If c IsNot Nothing Then
            Dim key = Analyzer.Transpose(_song.Analysis.Key, CInt(_pitch.Value))
            name = Analyzer.Transpose(c.Name, CInt(_pitch.Value))
            If Not _set.FullChords Then name = Analyzer.Simple(name, key)
            name = Analyzer.Spell(name, key)
        End If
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
        If _editing OrElse _recorder IsNot Nothing Then Return
        Dim song = _song
        If song.Lyrics.Count > 0 AndAlso Not MsgDialog.Ask(Me, Lang.T("Να γραφτούν ξανά;", "Write them again?"), Lang.T("Οι τωρινοί στίχοι και οι διορθώσεις σου θα αντικατασταθούν.", "The current lyrics and your corrections are replaced."), Lang.T("Ξανά", "Again"), True) Then Return
        Dim useGpu = Not _forceCpu AndAlso Gpu.Choose(_set.Device) IsNot Nothing
        If Not DownloadDialog.Ensure(Me, Lyrics.Needs(useGpu), Lang.T("Οι στίχοι γράφονται από το Whisper, που ακούει μόνο τη φωνή του τραγουδιού.", "Lyrics are written by Whisper, which listens only to the vocals of the song.")) Then Return
        _lyricsJob = New CancellationTokenSource
        _lyricsState.Text = Lang.T("Ακούω τη φωνή…", "Listening to the vocals…")
        If _karaokeOn Then _karaState.Text = _lyricsState.Text
        UpdateButtons()
        Dim message = ""
        Try
            Dim report As IProgress(Of Integer) = New Progress(Of Integer)(Sub(p)
                                                                                If _lyricsJob Is Nothing Then Return
                                                                                _lyricsState.Text = Lang.T("Γράφω τους στίχους… ", "Writing the lyrics… ") & p & "%"
                                                                                If _karaokeOn Then _karaState.Text = _lyricsState.Text
                                                                            End Sub)
            Dim lines = Await Task.Run(Function() Lyrics.TranscribeAsync(song.StemFiles()(0), _set.LyricsLanguage, useGpu, Sub(p) report.Report(p), _lyricsJob.Token))
            If lines.Count = 0 Then
                message = Lang.T("Δεν βρέθηκαν λόγια.", "No words were found.")
            Else
                If song Is _song Then
                    HideResult()
                    _editor.SetLyrics(lines, Lang.T("Στίχοι", "Lyrics"))
                    _lyrics.Open(lines)
                    _karaLyrics.Open(lines)
                    UpdateUndo()
                Else
                    song.Lyrics = lines
                    song.Save()
                End If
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
        If song Is _song Then ReadyToSing()
        If _karaokeOn AndAlso _song.Lyrics.Count = 0 Then _karaState.Text = message & " " & Lang.T("Μπορείς να τραγουδήσεις και χωρίς στίχους.", "You can sing without lyrics too.")
    End Sub

    Private Sub EditLyrics()
        Dim song = _song
        If song Is Nothing OrElse _editing Then Return
        Using d As New LyricsEditor(Lyrics.ToLrc(song.Lyrics, "", ""))
            If d.ShowDialog(Me) <> DialogResult.OK Then Return
            HideResult()
            _editor.SetLyrics(Lyrics.FromLrc(d.Lrc, song.Seconds, song.Lyrics), Lang.T("Στίχοι", "Lyrics"))
        End Using
        UpdateUndo()
        _lyrics.Open(song.Lyrics)
        _karaLyrics.Open(song.Lyrics)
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

    Private Sub ShowExport(Optional kind As Integer = 0)
        If _song Is Nothing OrElse _editing OrElse _recorder IsNot Nothing Then Return
        If Not DownloadDialog.Ensure(Me, {"ffmpeg"}, Lang.T("Η εξαγωγή χρειάζεται το FFmpeg.", "Exporting needs FFmpeg.")) Then Return
        Using d As New ExportDialog(_song, _engine.State, _speed.Value, _pitch.Value, _set, kind, _karaokeOn AndAlso _song.Has(Stems.Recording))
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
            Case Keys.Control Or Keys.Z : UndoEdit() : Return True
            Case Keys.Control Or Keys.Y, Keys.Control Or Keys.Shift Or Keys.Z : RedoEdit() : Return True
            Case Keys.Control Or Keys.X : If _tabEdit.Checked Then CutPart() : Return True
            Case Keys.Control Or Keys.C : If _tabEdit.Checked Then CopyPart() : Return True
            Case Keys.Control Or Keys.V : If _tabEdit.Checked Then PastePart(False) : Return True
            Case Keys.Control Or Keys.Shift Or Keys.V : If _tabEdit.Checked Then PastePart(True) : Return True
            Case Keys.Control Or Keys.A
                If _tabEdit.Checked AndAlso _engine IsNot Nothing Then _mixer.SetChosen(New Selection With {.From = 0, .UpTo = _engine.Frames, .Tracks = _song.Rows()}) : Return True
            Case Keys.R
                If _tabEdit.Checked Then ToggleRecording() : Return True
            Case Keys.Delete
                If _tabEdit.Checked AndAlso HasPart() Then DeletePart() : Return True
                If _list.Focused AndAlso _song IsNot Nothing Then DeleteSong(_song) : Return True
            Case Keys.D1 To Keys.D9, Keys.Shift Or Keys.D1 To Keys.Shift Or Keys.D9
                Dim row = (keyData And Keys.KeyCode) - Keys.D1
                If _engine IsNot Nothing AndAlso row < _song.Rows().Count Then
                    Dim k = _song.Rows()(row)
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
    Private _closeAfterEdit As Boolean

    Protected Overrides Sub OnFormClosing(e As FormClosingEventArgs)
        MyBase.OnFormClosing(e)
        If e.Cancel Then Return
        If _editing OrElse _recorder IsNot Nothing Then
            ' finish the change or keep the recording first, then close
            _closeAfterEdit = True
            e.Cancel = True
            StopRecording(True)
            Return
        End If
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

    Friend Sub TestSelect(i As Integer, seconds As Double, tab As Integer)
        _list.SelectedIndex = i
        ShowTab(tab)
        SeekTo(seconds)
    End Sub

    Friend ReadOnly Property TestEngine As MixEngine
        Get
            Return _engine
        End Get
    End Property

    Private Declare Auto Function SendMessage Lib "user32" (hWnd As IntPtr, msg As Integer, w As IntPtr, l As IntPtr) As IntPtr

    Private Sub TestMouse(message As Integer, p As Point, down As Boolean)
        SendMessage(_mixer.Handle, message, New IntPtr(If(down, 1, 0)), New IntPtr((p.Y << 16) Or (p.X And &HFFFF)))
    End Sub

    Private Async Function TestKey(keys As Keys) As Task
        Dim m As New Message
        ProcessCmdKey(m, keys)
        Await Task.Delay(50)
        While _editing : Await Task.Delay(50) : End While
        Await Task.Delay(150)
    End Function

    ''' <summary>Copy and paste with mouse messages and shortcut keys, as a user does it. Says what went wrong, or Nothing.</summary>
    ''' <summary>A song from before the new chords: it is updated once, saved, and can be deleted while that runs.</summary>
    Friend Async Function TestOldSong() As Task(Of String)
        Dim names = String.Join(" ", _song.Analysis.Chords.Select(Function(c) c.Name)), beats = _song.Analysis.Beats.Count
        _song.Analysis.ChordVersion = 0
        _song.Analysis.Chords = New List(Of ChordSpan) From {New ChordSpan With {.Start = 0, .Finish = 3, .Name = "Bbm"}}
        Await FindChordsAsync(False)
        If String.Join(" ", _song.Analysis.Chords.Select(Function(c) c.Name)) <> names Then Return "other chords than before"
        If _song.Analysis.Beats.Count <> beats Then Return "the beats changed"
        If Not File.ReadAllText(Path.Combine(_song.Folder, "song.json")).Contains("""ChordVersion"": " & Analyzer.ChordVersion) Then Return "not saved"
        Dim running = FindChordsAsync(False)
        Dim watch = Stopwatch.StartNew()
        StopChordSearch()
        If watch.ElapsedMilliseconds > 3000 Then Return "stopping took " & watch.ElapsedMilliseconds & " ms"
        Await running
        For Each f In _song.StemFiles().Take(1)
            Using New FileStream(f, FileMode.Open, FileAccess.Read, FileShare.Read) : End Using
        Next
        If String.Join(" ", _song.Analysis.Chords.Select(Function(c) c.Name)) <> names Then Return "a stopped search changed the chords"
        Return If(_chordTask Is Nothing, Nothing, "the search did not end")
    End Function

    ''' <summary>The Play page: parts by mouse, count-in, instruments. Says what went wrong, or Nothing.</summary>
    Friend Function TestPlayPage() As String
        ShowTab(3)
        Dim real = _song.Analysis.Parts
        ' the test song is short: three parts by hand
        Dim third = _song.Seconds / 3
        _song.Analysis.Parts = New List(Of SongPart) From {New SongPart With {.Start = 0, .Finish = third, .Kind = "intro"}, New SongPart With {.Start = third, .Finish = 2 * third, .Kind = "verse"}, New SongPart With {.Start = 2 * third, .Finish = _song.Seconds, .Kind = "chorus"}}
        _playView.Refresh()
        Dim click = Sub(p As Point, message As Integer)
                        SendMessage(_playView.Handle, message, New IntPtr(1), New IntPtr((p.Y << 16) Or (p.X And &HFFFF)))
                        SendMessage(_playView.Handle, &H202, IntPtr.Zero, New IntPtr((p.Y << 16) Or (p.X And &HFFFF)))
                    End Sub
        click(_playView.PartPoint(1), &H201)
        If Math.Abs(Position() - third) > 0.05 Then Return "the click did not go to the part"
        click(_playView.PartPoint(2), &H203)          ' double-click
        If Not _engine.LoopOn OrElse Math.Abs(_engine.LoopStart / Pcm.Rate - 2 * third) > 0.05 Then Return "the double-click did not loop the part"
        LoopPart(2)
        If _engine.LoopOn Then Return "the loop did not go off"
        SeekTo(third + 0.5)
        _capo.Value = "auto"
        TestShot?.Invoke()
        ChangeParts(Sub(all) all(1).Kind = "solo")
        If _song.Analysis.Parts(1).Kind <> "solo" OrElse _editor.UndoName <> ChordName() Then Return "the part was not renamed"
        _editor.Undo()
        ChordsChanged()
        If _song.Analysis.Parts(1).Kind <> "verse" Then Return "renaming a part was not undone"
        Dim was = _instrument.Value
        _instrument.Value = "piano" : SetUpPlay()
        If _capo.Enabled Then Return "a piano has no capo"
        TestShot?.Invoke()
        _instrument.Value = was : SetUpPlay()
        _song.Analysis.Parts = real
        SaveSong()
        Return Nothing
    End Function

    Friend Function HasOthers() As Boolean
        Return _song IsNot Nothing AndAlso _song.HasExtras()
    End Function

    ''' <summary>The instruments that were found while separating: shown, taken back, and found again from the menu.</summary>
    Friend Async Function TestOthers(again As Boolean) As Task(Of String)
        ShowTab(0)
        Await Task.Delay(1500)
        Dim n = _song.Rows().Count
        If Not _song.HasExtras() OrElse _mixer.Rows().Count <> n Then Return "no extra tracks"
        TestShot?.Invoke()
        If Not again Then Return Nothing
        Await EditAsync("back", Sub(ct) _editor.Revert("back"), Nothing)
        If _song.HasExtras() OrElse _mixer.Rows().Contains(Stems.Extra) Then Return "the original tracks did not come back"
        Await SplitOtherAsync()
        If Not _song.HasExtras() Then Return "nothing was found from the menu"
        Dim m As New Message
        ProcessCmdKey(m, Keys.Control Or Keys.Z)
        Await Task.Delay(50)
        While _editing : Await Task.Delay(50) : End While
        If _song.HasExtras() Then Return "undo did not take the tracks away"
        ProcessCmdKey(m, Keys.Control Or Keys.Y)
        Await Task.Delay(50)
        While _editing : Await Task.Delay(50) : End While
        Return If(_song.HasExtras() AndAlso _song.ExtraIds(0) <> "", Nothing, "redo did not bring them back")
    End Function

    ''' <summary>Both extra splits from the menu, and back.</summary>
    Friend Async Function TestSplits() As Task(Of String)
        ShowTab(0)
        Dim files = String.Join("|", _song.Files), rows = _song.Rows().Count + 4
        Await SplitTrackAsync(StemKind.Vocals)
        If Not _song.Has(Stems.Backing) Then Return "no backing vocals"
        Await SplitTrackAsync(StemKind.Drums)
        If _song.Rows().Count <> rows OrElse _mixer.Rows().Count <> rows Then Return "expected " & rows & " tracks, got " & _song.Rows().Count
        ' together they are what they were
        Dim l() As Single = Nothing, r() As Single = Nothing, sum(44099) As Single, n = CInt(_song.Seconds / 2) * 44100L
        For Each k In Job.SplitKinds(StemKind.Drums)
            SongEditor.ReadPart(_song.TrackFile(k), n, 44100, l, r)
            For i = 0 To 44099 : sum(i) += l(i) : Next
        Next
        SongEditor.ReadPart(Path.Combine(_song.Folder, files.Split("|"c)(1)), n, 44100, l, r)
        For i = 0 To 44099
            If Math.Abs(sum(i) - l(i)) > 0.001 Then Return "the pieces do not add up to the drums"
        Next
        Await Task.Delay(1500)
        TestShot?.Invoke()
        Dim m As New Message
        For i = 1 To 2
            ProcessCmdKey(m, Keys.Control Or Keys.Z)
            Await Task.Delay(50)
            While _editing : Await Task.Delay(50) : End While
        Next
        Return If(String.Join("|", _song.Files) = files, Nothing, "undo did not bring the whole tracks back")
    End Function

    Friend Function TestSheet() As SheetDialog
        SetUpPlay()
        Return New SheetDialog(_song, Analyzer.Shown(_song.Analysis, CInt(_pitch.Value) - _capoNow, True), SheetInfo())
    End Function

    ''' <summary>The buttons at the top on every tab, for sliders, buttons and lyrics, while the song stays open.</summary>
    Friend Function TestUndoButtons() As String
        ShowTab(0)
        Dim steps = 0, was = _editor.UndoName, engine = _engine
        Dim vol = _song.Mix.Volume(1), mute = _song.Mix.Mute(2), words = _song.Lyrics.Count
        _song.Mix.Volume(1) = 0.4F : MixChanged()
        If Not _undoBtn.Enabled Then Return "the button stayed grey"
        _song.Mix.Mute(2) = Not mute : MixChanged()
        _pitch.Value = 2 : SetPitch()
        _pitch.Value = 3 : SetPitch()                   ' one drag, one step
        _speed.Value = 0.8 : _engine.Speed = 0.8 : NoteSound()
        _editor.SetLyrics(New List(Of LyricLine) From {LyricLine.FromText(1, 2, "one two")}, "Lyrics")
        UpdateUndo()
        TestShot?.Invoke()
        For Each page In {2, 0, 3, 1, 0}
            ShowTab(page)
            If Not _undoBtn.Visible OrElse Not _undoBtn.Enabled Then Return "no button on tab " & page
            _undoBtn.PerformClick()
            steps += 1
            Select Case steps
                Case 1 : If _song.Lyrics.Count <> words Then Return "the lyrics did not come back"
                Case 2 : If _speed.Value <> 1 OrElse _engine.Speed <> 1 Then Return "the speed did not come back"
                Case 3 : If _pitch.Value <> 0 OrElse _engine.Semitones <> 0 Then Return "the pitch did not come back"
            End Select
        Next
        If _song.Mix.Volume(1) <> vol OrElse _song.Mix.Mute(2) <> mute OrElse _editor.UndoName <> was Then Return "the mixer did not come back"
        If _engine IsNot engine Then Return "the song was opened again"
        For i = 1 To 5 : _redoBtn.PerformClick() : Next
        If _redoBtn.Enabled OrElse _song.Mix.Volume(1) <> 0.4F OrElse _pitch.Value <> 3 OrElse _speed.Value <> 0.8 OrElse _song.Lyrics.Count <> 1 Then Return "redo did not do it all again"
        For i = 1 To 5 : _undoBtn.PerformClick() : Next
        Return If(_editor.UndoName = was AndAlso _song.Lyrics.Count = words, Nothing, "the second undo failed")
    End Function

    Friend Function TestChords() As String
        Dim files = String.Join("|", _song.Files), names = String.Join(" ", _song.Analysis.Chords.Select(Function(c) c.Name))
        If _song.Analysis.ChordVersion <> Analyzer.ChordVersion Then Return "the chords are from the old version"
        ' the switch
        Dim was = _mixer.FullChords
        TestMouse(&H201, _mixer.ModePoint(), True) : TestMouse(&H202, _mixer.ModePoint(), False)
        If _mixer.FullChords = was OrElse _set.FullChords = was Then Return "the switch did not change"
        _mixer.Refresh()
        ' a click opens the menu
        Dim opened = False
        Dim seen As EventHandler(Of MixerView.ChordClick) = Sub(s, e) opened = e.Span.Name <> ""
        AddHandler _mixer.ChordWanted, seen
        Dim first = _mixer.ShownChords()(0), at = _mixer.ChordPoint((first.Start + first.Finish) / 2)
        TestMouse(&H201, at, True) : TestMouse(&H202, at, False)
        RemoveHandler _mixer.ChordWanted, seen
        If Not opened Then Return "the click did not reach the chord"
        SendKeys.Flush()
        ' change it, with the pitch as it is, and take it back
        SetChords({(first.Start, first.Finish)}, "F#m7b5/C")
        _mixer.Refresh()
        If Not _mixer.ShownChords().Any(Function(c) c.Start = first.Start AndAlso c.Name.StartsWith("F#m")) Then Return "the change is not shown"
        TestShot?.Invoke()
        _editor.Undo()
        ChordsChanged()
        If String.Join(" ", _song.Analysis.Chords.Select(Function(c) c.Name)) <> names OrElse String.Join("|", _song.Files) <> files Then Return "undo did not bring the chords back"
        TestMouse(&H201, _mixer.ModePoint(), True) : TestMouse(&H202, _mixer.ModePoint(), False)
        If _mixer.FullChords <> was Then Return "the switch did not go back"
        Return Nothing
    End Function

    Friend Async Function TestPaste() As Task(Of String)
        Const drums As Integer = 1, piano As Integer = 4
        Dim files = String.Join("|", _song.Files), length = _song.Seconds
        Dim a = _mixer.PointAt(drums, 2), b = _mixer.PointAt(drums, 4)
        TestMouse(&H201, a, True)
        ' the hand slips a little below the track on the way
        TestMouse(&H200, New Point((a.X + b.X) \ 2, a.Y + 6), True)
        TestMouse(&H200, New Point(b.X, _mixer.PointAt(drums + 1, 4).Y - (_mixer.PointAt(2, 0).Y - _mixer.PointAt(1, 0).Y) \ 2 + 4), True)
        TestMouse(&H202, b, False)
        If Not HasPart() OrElse _mixer.Chosen.Tracks.Count <> 1 Then Return "the selection took " & If(_mixer.Chosen Is Nothing, 0, _mixer.Chosen.Tracks.Count) & " tracks"
        Dim sel = _mixer.Chosen
        Await TestKey(Keys.Control Or Keys.C)
        If Not _pasteBtn.Enabled Then Return "the paste button is off after copying"
        Dim l() As Single = Nothing, r() As Single = Nothing, l2() As Single = Nothing, r2() As Single = Nothing
        SongEditor.ReadPart(_song.TrackFile(drums), sel.From, CInt(sel.Length), l, r)

        ' click on the piano, with a small wobble, and paste
        Dim p = _mixer.PointAt(piano, Math.Min(10, length - 2))
        TestMouse(&H201, p, True)
        TestMouse(&H200, New Point(p.X + 3, p.Y + 2), True)
        TestMouse(&H202, New Point(p.X + 3, p.Y + 2), False)
        Dim at = _mixer.Chosen.From
        If HasPart() OrElse _mixer.Chosen.Tracks(0) <> piano Then Return "the click did not put the cursor on the piano"
        Await TestKey(Keys.Control Or Keys.V)
        SongEditor.ReadPart(_song.TrackFile(piano), at, CInt(sel.Length), l2, r2)
        For i = 500 To l.Length - 500 Step 97
            If Math.Abs(l(i) - l2(i)) > 0.001 Then Return "the piano track does not have the copied sound"
        Next
        If _mixer.Chosen.From <> at OrElse _mixer.Chosen.Length <> sel.Length OrElse _mixer.Chosen.Tracks(0) <> piano Then Return "the pasted part is not selected"
        TestShot?.Invoke()

        ' paste again right after copying: the copy goes behind the original
        _mixer.SetChosen(sel)
        Dim frames = _engine.Frames
        Await TestKey(Keys.Control Or Keys.C)
        Await TestKey(Keys.Control Or Keys.V)
        SongEditor.ReadPart(_song.TrackFile(drums), sel.UpTo, CInt(sel.Length), l2, r2)
        For i = 500 To l.Length - 500 Step 97
            If Math.Abs(l(i) - l2(i)) > 0.001 Then Return "the copy is not behind the original"
        Next
        ' a different selection is replaced
        Dim before = New FileInfo(_song.TrackFile(piano)).Length
        Dim spot = Math.Min(20 * 44100L, before \ 4 - 2 * 44100L)      ' inside the track, which can be shorter than the song
        _mixer.SetChosen(New Selection With {.From = spot, .UpTo = spot + 44100, .Tracks = New List(Of Integer) From {piano}})
        Await TestKey(Keys.Control Or Keys.V)
        If New FileInfo(_song.TrackFile(piano)).Length - before <> (sel.Length - 44100) * 4 Then Return "the selection was not replaced"
        SongEditor.ReadPart(_song.TrackFile(piano), spot, CInt(sel.Length), l2, r2)
        For i = 500 To l.Length - 500 Step 97
            If Math.Abs(l(i) - l2(i)) > 0.001 Then Return "the replaced part does not have the copied sound"
        Next
        For i = 1 To 3 : Await TestKey(Keys.Control Or Keys.Z) : Next
        If String.Join("|", _song.Files) <> files Then Return "undo did not bring everything back"
        Return Nothing
    End Function

    ''' <summary>Edits like a user would and says what went wrong, or Nothing.</summary>
    Friend Async Function TestEdit() As Task(Of String)
        Dim before = _song.Seconds, files = String.Join(",", _song.Files)
        _mixer.SetChosen(New Selection With {.From = 2 * 44100L, .UpTo = 4 * 44100L, .Tracks = _song.Rows()})
        CopyPart()
        Await EditAsync(Lang.T("Διαγραφή", "Delete"), Sub(ct) _editor.Delete(_mixer.Chosen, "d", ct), Nothing)
        If Math.Abs(_song.Seconds - (before - 2)) > 0.02 Then Return "delete: " & _song.Seconds
        If Math.Abs(_engine.Frames / 44100 - _song.Seconds) > 0.02 Then Return "the player still has the old song"
        Await EditAsync("p", Sub(ct) _editor.Paste(2 * 44100L, 2 * 44100L, -1, "p", ct), Nothing)
        If Math.Abs(_song.Seconds - before) > 0.02 Then Return "paste: " & _song.Seconds
        For Each fx In Effect.All()
            Dim one = fx
            Await EditAsync(fx.Name, Sub(ct) _editor.Apply(New Selection With {.From = 44100, .UpTo = 4 * 44100L, .Tracks = New List(Of Integer) From {0, 1, 3}}, one, one.Defaults(), one.Name, Nothing, ct), Nothing)
            If _editor.UndoName <> fx.Name Then Return fx.Name & " did not finish"
        Next
        While _editor.UndoName IsNot Nothing AndAlso String.Join(",", _song.Files) <> files
            _editor.Undo()
        End While
        Await ReopenAsync(0)
        If String.Join(",", _song.Files) <> files Then Return "undo did not bring the original back"
        Dim tone = Enumerable.Range(0, 5 * 44100).Select(Function(i) CSng(0.3 * Math.Sin(i * 0.06) * Math.Sin(i * 0.00012))).ToArray()
        Await EditAsync("r", Sub(ct) _editor.AddRecording(tone, tone, 12 * 44100L, "r", ct), Nothing)
        If Not _song.Has(Stems.Recording) OrElse _mixer.Rows().Count <> _song.Rows().Count Then Return "the recording has no track"
        _mixer.SetChosen(New Selection With {.From = 5 * 44100L, .UpTo = 11 * 44100L, .Tracks = New List(Of Integer) From {1, 2, 3}})
        Return Nothing
    End Function

    ''' <summary>Cleans the vocals through the same command as the user. True when it can be undone afterwards.</summary>
    Friend TestShot As Action

    Friend Async Function TestClean() As Task(Of Boolean)
        Dim before = _editor.UndoName, files = String.Join("|", _song.Files)
        CleanVocals(False)
        While _job IsNot Nothing OrElse _editing : Await Task.Delay(100) : End While
        Await Task.Delay(1000)          ' the temporary file goes last
        Log.Write($"Clean test: undo was '{before}', is '{_editor.UndoName}'")
        Dim shown = _result.Visible AndAlso _engine.State.Gain(0) > 0 AndAlso _engine.State.Gain(4) = 0
        Dim cleaned = _song.Files(0)
        Await CompareAsync(False)
        shown = shown AndAlso _song.Files(0) <> cleaned AndAlso _beforeBtn.Checked
        Await CompareAsync(True)
        shown = shown AndAlso _song.Files(0) = cleaned AndAlso _result.Visible
        TestShot?.Invoke()
        FinishCompare(True)
        shown = shown AndAlso Not _result.Visible AndAlso _engine.State.Gain(4) > 0 AndAlso _song.Files(0) = cleaned
        If Not shown Then Log.Write("Clean test: the comparison did not work")
        Dim ok = shown AndAlso before Is Nothing AndAlso _editor.UndoName IsNot Nothing AndAlso Not File.Exists(Path.Combine(_song.Folder, "second.tmp"))
        Await EditAsync("undo", Sub(ct) _editor.Undo(), Nothing)
        Return ok AndAlso String.Join("|", _song.Files) = files
    End Function

    ''' <summary>Karaoke from the button to the score, with the singer's own voice in place of a microphone.</summary>
    Friend Async Function TestKaraoke() As Task(Of String)
        ShowTab(0)
        SeekTo(5)
        Dim muted = _song.Mix.Mute(0), had = _song.Has(Stems.Recording), undo = _editor.UndoName, files = String.Join("|", _song.Files)
        Dim words = _song.Lyrics
        If words.Count = 0 Then _song.Lyrics = New List(Of LyricLine) From {LyricLine.FromText(1, 4, "one two three"), LyricLine.FromText(4, 8, "four five six")} : _karaLyrics.Open(_song.Lyrics)
        _karaoke.PerformClick()
        If Not _karaPage.Visible OrElse Not _song.Mix.Mute(0) OrElse Position() > 0.05 Then Return "karaoke did not open at the start without the singer"
        If had <> _karaDelete.Visible Then Return "the delete button is wrong"
        TestShot?.Invoke()
        ' the voice of the test song only speaks, so for this test it sings a scale
        Dim scale(CInt(_song.Seconds * 44100) - 1) As Single, phase = 0.0
        For i = 0 To scale.Length - 1
            Dim t = i / 44100
            phase += 440 * Math.Pow(2, ({57, 59, 60, 62, 64, 62, 60, 59}(CInt(Math.Floor(t / 0.5)) Mod 8) - 69) / 12) / 44100
            If t Mod 0.5 < 0.42 Then scale(i) = CSng(0.2 * Math.Sin(phase * 2 * Math.PI) + 0.1 * Math.Sin(phase * 4 * Math.PI))
        Next
        Await EditAsync("sing", Sub(ct) _editor.AddRecording(scale, scale, 0, "sing", ct), Nothing)
        _song.Files(0) = _song.Files(Stems.Recording) : _song.Files(Stems.Recording) = ""
        files = String.Join("|", _song.Files)
        ' what a microphone would give, two semitones higher because the song was, a little late
        Dim l() As Single = Nothing, r() As Single = Nothing
        SongEditor.ReadPart(_song.TrackFile(StemKind.Vocals), 0, CInt(_song.Seconds * 44100), l, r)
        Dim sung = Await Task.Run(Function() SongEditor.Shifted(l, 2))
        _forKaraoke = True : _recordShift = 2
        Await KeepTakeAsync(sung, 5000)
        If Not _song.Has(Stems.Recording) Then Return "no recording track"
        If _song.Mix.Mute(Stems.Recording) Then Return "the recording is muted"
        TestShot?.Invoke()
        Dim result = _karaResult.Visible AndAlso _karaResult.Score >= 90, said = _karaState.Text & " " & _karaResult.Score
        _undoBtn.PerformClick()
        While _editing : Await Task.Delay(30) : End While
        If String.Join("|", _song.Files) <> files Then Return "undo did not take the recording back"
        _redoBtn.PerformClick()
        While _editing : Await Task.Delay(30) : End While
        ' auto-tune: the score stays that of the real voice, a second go starts from the real voice too
        Dim take = _song.Files(Stems.Recording)
        For go = 1 To 2
            Await EditAsync("tune", Sub(ct) _editor.TuneRecording({100, 0}, "tune", ct), Nothing)
            If Not _song.IsTuned() OrElse _song.RawTake <> take OrElse Not _karaTune.Checked Then Return "auto-tune did not work"
        Next
        Await ShowScoreAsync()
        If Not _karaResult.Visible OrElse _karaResult.Score < 90 Then Return "no score after auto-tune: " & _karaResult.Score
        TestShot?.Invoke()
        Using d = TuneWindow()
            Dim v = d.Values()
            If d.Render(v, True).SequenceEqual(d.Render(v)) Then Return "auto-tune changes nothing in the preview"
        End Using
        _undoBtn.PerformClick()
        While _editing : Await Task.Delay(30) : End While
        If Not _song.IsTuned() Then Return "undo lost the earlier auto-tune"
        Await EditAsync("untune", Sub(ct) _editor.UntuneRecording("untune"), Nothing)
        If _song.IsTuned() OrElse _song.Files(Stems.Recording) <> take Then Return "the real voice did not come back"
        ShowTab(0)
        If _song.Mix.Mute(0) <> muted OrElse _karaPage.Visible Then Return "the singer did not come back"
        TestShot?.Invoke()
        DeleteRecording()
        While _editing : Await Task.Delay(30) : End While
        If _song.Has(Stems.Recording) OrElse _mixer.Rows().Contains(Stems.Recording) Then Return "the recording was not deleted"
        While _editor.UndoName <> undo
            _undoBtn.PerformClick()
            Await Task.Delay(30)
            While _editing : Await Task.Delay(30) : End While
        End While
        _song.Lyrics = words
        Return If(result, Nothing, "no score: " & said)
    End Function

    ''' <summary>The result page with invented values, because the voice of the test song only speaks.</summary>
    Friend Sub TestScore()
        Dim words = _song.Lyrics
        If words.Count = 0 Then _song.Lyrics = New List(Of LyricLine) From {LyricLine.FromText(0.5, 3.5, "one two three"), LyricLine.FromText(4, 8, "four five six")}      ' or it would ask to write them
        ToggleKaraoke()
        Dim n = CInt(_song.Seconds / Singing.Step_), rnd As New Random(3)
        Dim singer(n - 1) As Double, mine(n - 1) As Double
        For i = 0 To n - 1
            Dim t = i * Singing.Step_, k = CInt(Math.Floor(t / 0.6))
            singer(i) = If(t Mod 0.6 > 0.5 OrElse t Mod 7 > 5.6, Double.NaN, 57 + {0, 2, 4, 5, 7, 5, 4, 2}(k Mod 8) + 0.15 * Math.Sin(t * 30))
            mine(i) = If(t Mod 0.6 > 0.46 OrElse t Mod 7 > 5.5, Double.NaN, singer(i) - 0.4 + If(k Mod 7 = 3, 1.8, 0) + 0.2 * Math.Sin(t * 9))
        Next
        _karaResult.Open(Singing.Compare(singer, mine, _song.Lyrics))
        _karaLyrics.Visible = False
        _karaResult.Visible = True
        _karaResult.Tick(6)
        UpdateButtons()
        _song.Lyrics = words
    End Sub

    ''' <summary>Looks at the screen: each row of the list has letters in it.</summary>
    Friend Function TestList() As Boolean
        TopMost = True
        Activate()
        _list.Refresh()
        Threading.Thread.Sleep(300)
        Application.DoEvents()
        If _list.Items.Count < 3 Then Return False
        For i = 0 To _list.Items.Count - 1
            Dim r = _list.RectangleToScreen(_list.GetItemRectangle(i))
            Using b As New Bitmap(r.Width, r.Height), g = Graphics.FromImage(b)
                g.CopyFromScreen(r.Location, Point.Empty, b.Size)
                Dim ink = 0
                For x = Dip(18) To b.Width \ 2
                    For y = Dip(8) To Dip(26)
                        If Math.Abs(b.GetPixel(x, y).GetBrightness() - Theme.Ink.GetBrightness()) < 0.12 Then ink += 1
                    Next
                Next
                If ink < 40 Then Return False
            End Using
        Next
        Return True
    End Function

    Friend Sub DemoEdit(part As Selection)
        ShowTab(1)
        SeekTo(part.From / Pcm.Rate)
        _mixer.SetChosen(part)
    End Sub

    Friend Sub DemoKaraoke(seconds As Double)
        ToggleKaraoke()
        SeekTo(seconds)
    End Sub

    Friend Sub DemoScore(report As SingingReport, seconds As Double)
        _karaResult.Open(report)
        _karaLyrics.Visible = False
        _karaResult.Visible = True
        SeekTo(seconds)
        _karaState.Text = Lang.T("Η ηχογράφησή σου είναι και στον μίκτη, σαν δικό της κανάλι. Play για να την ακούσεις.", "Your recording is also in the mixer, as a track of its own. Press Play to hear it.")
        UpdateButtons()
    End Sub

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
