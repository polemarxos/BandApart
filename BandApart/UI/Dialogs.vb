Imports System.Drawing
Imports System.IO
Imports System.Threading
Imports System.Threading.Tasks
Imports System.Windows.Forms

''' <summary>Base of all dialogs: title, content column and a button row at the bottom.</summary>
Public Class DialogBase
    Inherits Form

    Protected ReadOnly Body As New Panel
    Protected ReadOnly Foot As New Panel
    Private ReadOnly _buttons As New List(Of Btn)

    Public Sub New(title As String, w As Integer, h As Integer)
        AutoScaleMode = AutoScaleMode.None
        Text = title
        Icon = Theme.AppIcon()
        Font = Theme.F(9.5F)
        BackColor = Theme.Panel
        ForeColor = Theme.Ink
        FormBorderStyle = FormBorderStyle.FixedDialog
        MaximizeBox = False
        MinimizeBox = False
        ShowInTaskbar = False
        StartPosition = FormStartPosition.CenterParent
        KeyPreview = True
        ClientSize = New Size(Dip(w), Dip(h))
        Foot.Dock = DockStyle.Bottom
        Foot.Height = Dip(64)
        Foot.BackColor = Theme.Panel
        Body.Dock = DockStyle.Fill
        Body.BackColor = Theme.Panel
        Controls.Add(Body)
        Controls.Add(Foot)
    End Sub

    Protected Overrides Sub OnHandleCreated(e As EventArgs)
        MyBase.OnHandleCreated(e)
        Theme.TitleBar(Me)
    End Sub

    ''' <summary>Buttons are placed from right to left.</summary>
    Protected Function AddButton(text As String, kind As Look, result As DialogResult) As Btn
        Dim b As New Btn(text, Nothing, kind) With {.DialogResult = result}
        b.Width = Math.Max(b.Width, Dip(96))
        Dim right = Foot.ClientSize.Width - Dip(24)
        For Each o In _buttons : right -= o.Width + Dip(10) : Next
        b.Location = New Point(right - b.Width, Dip(12))
        b.Anchor = AnchorStyles.Right Or AnchorStyles.Top
        _buttons.Add(b)
        Foot.Controls.Add(b)
        If kind = Look.Primary AndAlso AcceptButton Is Nothing Then AcceptButton = b
        If result = DialogResult.Cancel Then CancelButton = b
        Return b
    End Function

    Protected Function AddLabel(text As String, x As Integer, y As Integer, w As Integer, h As Integer, Optional muted As Boolean = False, Optional size As Single = 9.5F, Optional bold As Boolean = False) As Label
        Dim l As New Label With {.Text = text, .AutoSize = False, .UseMnemonic = False, .Font = Theme.F(size, bold), .ForeColor = If(muted, Theme.Dim_, Theme.Ink), .Bounds = New Rectangle(Dip(x), Dip(y), Dip(w), Dip(h))}
        Body.Controls.Add(l)
        Return l
    End Function
End Class

Public Class MsgDialog
    Inherits DialogBase

    Private Sub New(title As String, message As String, icon As String, buttons As String(), kinds As Look())
        MyBase.New("BandApart", 480, 200)
        Dim head = AddLabel(title, 76, 22, 380, 28, False, 12, True)
        Dim need = TextRenderer.MeasureText(message, Theme.F(9.5F), New Size(Dip(380), 9999), TextFormatFlags.WordBreak Or TextFormatFlags.NoPrefix).Height
        Dim titleNeed = TextRenderer.MeasureText(title, head.Font, New Size(Dip(380), 9999), TextFormatFlags.WordBreak Or TextFormatFlags.NoPrefix).Height
        head.Height = titleNeed + Dip(4)
        need = Math.Min(need, Dip(420))
        Dim text As New Label With {.Text = message, .UseMnemonic = False, .ForeColor = Theme.Dim_, .Font = Theme.F(9.5F), .Bounds = New Rectangle(Dip(76), head.Bottom + Dip(6), Dip(384), need + Dip(8))}
        Body.Controls.Add(text)
        ClientSize = New Size(ClientSize.Width, text.Bottom + Dip(16) + Foot.Height)
        AddHandler Body.Paint, Sub(s, e) Icons.Draw(e.Graphics, icon, New Rectangle(Dip(24), Dip(22), Dip(36), Dip(36)), If(icon = "warning", Theme.Danger, Theme.Accent))
        For i = buttons.Length - 1 To 0 Step -1
            AddButton(buttons(i), kinds(i), {DialogResult.OK, DialogResult.Cancel, DialogResult.Retry}(buttons.Length - 1 - i))
        Next
        If CancelButton Is Nothing Then CancelButton = DirectCast(Foot.Controls(0), IButtonControl)
    End Sub

    Public Shared Sub Info(owner As IWin32Window, title As String, message As String)
        Using d As New MsgDialog(title, message, "info", {"OK"}, {Look.Primary}) : d.ShowDialog(owner) : End Using
    End Sub

    Public Shared Sub Fail(owner As IWin32Window, title As String, message As String)
        Using d As New MsgDialog(title, message, "warning", {"OK"}, {Look.Primary}) : d.ShowDialog(owner) : End Using
    End Sub

    Public Shared Function Ask(owner As IWin32Window, title As String, message As String, yes As String, Optional danger As Boolean = False) As Boolean
        Using d As New MsgDialog(title, message, If(danger, "warning", "info"), {Lang.T("Άκυρο", "Cancel"), yes}, {Look.Normal, If(danger, Look.Danger, Look.Primary)})
            Return d.ShowDialog(owner) = DialogResult.OK
        End Using
    End Function

    ''' <summary>OK = the main choice, Retry = the second one, Cancel.</summary>
    Public Shared Function Ask3(owner As IWin32Window, title As String, message As String, second As String, main As String) As DialogResult
        Using d As New MsgDialog(title, message, "warning", {second, Lang.T("Άκυρο", "Cancel"), main}, {Look.Normal, Look.Normal, Look.Primary})
            Return d.ShowDialog(owner)
        End Using
    End Function
End Class

''' <summary>Downloads the missing files and shows how it goes.</summary>
Public Class DownloadDialog
    Inherits DialogBase

    Private ReadOnly _ids As String()
    Private ReadOnly _cts As New CancellationTokenSource
    Private ReadOnly _title As Label, _detail As Label
    Private ReadOnly _missing As List(Of Asset)
    Private _fraction As Double
    Private _running As Boolean
    Public Property Failure As Exception

    Public Sub New(ids As String())
        MyBase.New(Lang.T("Λήψη αρχείων", "Downloading files"), 480, 210)
        _ids = ids
        _missing = Asset.Missing(ids)
        _title = AddLabel(Lang.T("Σύνδεση…", "Connecting…"), 24, 22, 432, 26, False, 11, True)
        _detail = AddLabel("", 24, 50, 432, 22, True)
        AddLabel(Lang.T("Αποθηκεύονται στον φάκελο tools, δίπλα στην εφαρμογή. Γίνεται μία φορά.", "They are saved in the tools folder next to the app. This happens once."), 24, 104, 432, 40, True, 9)
        AddHandler Body.Paint, Sub(s, e)
                                   Dim r = New Rectangle(Dip(24), Dip(82), Dip(432), Dip(8))
                                   Theme.Fill(e.Graphics, r, Dip(4), Theme.Hover)
                                   Theme.Fill(e.Graphics, New Rectangle(r.X, r.Y, CInt(r.Width * _fraction), r.Height), Dip(4), Theme.Accent)
                               End Sub
        Dim b = AddButton(Lang.T("Άκυρο", "Cancel"), Look.Normal, DialogResult.None)
        CancelButton = b
        AddHandler b.Click, Sub()
                                _cts.Cancel()
                                b.Enabled = False
                            End Sub
    End Sub

    Protected Overrides Async Sub OnShown(e As EventArgs)
        MyBase.OnShown(e)
        _running = True
        Dim ok = False
        Try
            Dim report As New Progress(Of DownloadProgress)(AddressOf Update_)
            Await Task.Run(Function() Downloader.EnsureAsync(_ids, Sub(p) DirectCast(report, IProgress(Of DownloadProgress)).Report(p), _cts.Token))
            ok = True
        Catch ex As OperationCanceledException
        Catch ex As Exception
            Log.Write("Download failed", ex)
            Failure = ex
        End Try
        _running = False
        DialogResult = If(ok, DialogResult.OK, DialogResult.Cancel)
        Close()
    End Sub

    Private Sub Update_(p As DownloadProgress)
        Dim i = _missing.FindIndex(Function(a) a.Title = p.Title) + 1
        _title.Text = p.Title & If(_missing.Count > 1, $"  ({i}/{_missing.Count})", "")
        _fraction = If(p.Total > 0, Math.Clamp(p.Done / CDbl(p.Total), 0, 1), 0)
        If p.Checking Then
            _detail.Text = Lang.T("Έλεγχος του αρχείου…", "Checking the file…")
        Else
            Dim left = If(p.BytesPerSecond > 0 AndAlso p.Total > 0, " · " & Fmt.Time((p.Total - p.Done) / p.BytesPerSecond), "")
            _detail.Text = $"{Fmt.Bytes(p.Done)} / {Fmt.Bytes(p.Total)} · {Fmt.Bytes(CLng(p.BytesPerSecond))}/s{left}"
        End If
        Body.Invalidate(New Rectangle(0, Dip(80), Body.Width, Dip(14)))
    End Sub

    Protected Overrides Sub OnFormClosing(e As FormClosingEventArgs)
        If _running Then
            _cts.Cancel()
            e.Cancel = True
        End If
        MyBase.OnFormClosing(e)
    End Sub

    ''' <summary>Asks first, then downloads. True when everything is in place.</summary>
    Public Shared Function Ensure(owner As IWin32Window, ids As String(), reason As String) As Boolean
        Dim missing = Asset.Missing(ids)
        If missing.Count = 0 Then Return True
        Dim total = missing.Sum(Function(a) If(a.Size > 0, a.Size, 20L << 20))
        If Not MsgDialog.Ask(owner, Lang.T("Χρειάζεται μια λήψη", "A download is needed"), reason & vbCrLf & vbCrLf &
                             String.Join(vbCrLf, missing.Select(Function(a) "•  " & a.Title & If(a.Size > 0, "  (" & Fmt.Bytes(a.Size) & ")", ""))) & vbCrLf & vbCrLf &
                             Lang.T("Σύνολο: περίπου ", "Total: about ") & Fmt.Bytes(total), Lang.T("Λήψη", "Download")) Then Return False
        Using d As New DownloadDialog(ids)
            If d.ShowDialog(owner) = DialogResult.OK Then Return True
            If d.Failure IsNot Nothing Then MsgDialog.Fail(owner, Lang.T("Η λήψη δεν ολοκληρώθηκε", "The download did not finish"), d.Failure.Message)
        End Using
        Return False
    End Function
End Class

Public Class SettingsDialog
    Inherits DialogBase

    Private ReadOnly _lang As New Choice, _theme As New Choice, _model As New Choice, _device As New Choice, _clean As New Choice, _other As New Choice
    Private ReadOnly _hint As Label
    Private ReadOnly _set As AppSettings

    Public Sub New(settings As AppSettings, songs As IEnumerable(Of Song))
        MyBase.New(Lang.T("Ρυθμίσεις", "Settings"), 560, 662)
        _set = settings
        Row(20, Lang.T("Μοντέλο διαχωρισμού", "Separation model"), _model)
        _model.Add("auto", Lang.T("Αυτόματα (προτείνεται)", "Automatic (recommended)"))
        _model.Add("sw13", Lang.T("BS-RoFormer SW – κορυφαία ποιότητα", "BS-RoFormer SW – best quality"))
        _model.Add("sw4", Lang.T("BS-RoFormer SW Lite – λιγότερη μνήμη", "BS-RoFormer SW Lite – less memory"))
        _model.Add("demucs", Lang.T("Demucs 6s – γρήγορο, και χωρίς κάρτα", "Demucs 6s – fast, also without a graphics card"))
        _model.Value = settings.Model
        _hint = AddLabel("", 200, 62, 336, 64, True, 9)
        Row(132, Lang.T("Καθαρή φωνή", "Clean vocals"), _clean)
        _clean.Add("off", Lang.T("Μόνο όταν το ζητήσω", "Only when I ask for it"))
        _clean.Add("on", Lang.T("Σε κάθε νέο τραγούδι, μικρό μοντέλο", "Every new song, small model"))
        _clean.Add("big", Lang.T("Σε κάθε νέο τραγούδι, μεγάλο μοντέλο", "Every new song, big model"))
        _clean.Value = If(settings.CleanVocals, If(settings.CleanBig, "big", "on"), "off")
        AddLabel(Lang.T("Βγάζει όργανα που έμειναν στη φωνή, αλλά τη λεπταίνει λίγο. Για ένα τραγούδι: δεξί κλικ στη βιβλιοθήκη.", "Removes instruments left in the vocals, but thins them slightly. For one song: right-click it in the library."), 200, 173, 336, 48, True, 9)
        Row(214, Lang.T("Άλλα όργανα", "Other instruments"), _other)
        _other.Add("auto", Lang.T("Να τα ξεχωρίζει μόνο του", "Split them automatically"))
        _other.Add("off", Lang.T("Μόνο όταν το ζητήσω", "Only when I ask for it"))
        _other.Value = If(settings.SplitOther, "auto", "off")
        AddLabel(Lang.T("Ψάχνει σαξόφωνο, έγχορδα, κλαρίνο, ακορντεόν κ.ά. Αυτόματα μόνο με κάρτα γραφικών.", "Looks for saxophone, strings, clarinet, accordion and more. Automatic only with a graphics card."), 200, 252, 336, 40, True, 9)
        Row(298, Lang.T("Συσκευή", "Device"), _device)
        _device.Add("auto", Lang.T("Αυτόματα", "Automatic"))
        For Each g In Gpu.List()
            _device.Add("gpu:" & g.Name, $"{g.Name} ({g.VramGb:0.#} GB)")
        Next
        _device.Add("cpu", Lang.T("Επεξεργαστής (αργό)", "Processor (slow)"))
        _device.Value = settings.Device
        Row(350, Lang.T("Γλώσσα", "Language"), _lang)
        _lang.Add("el", "Ελληνικά") : _lang.Add("en", "English")
        _lang.Value = If(Lang.Greek, "el", "en")
        Row(402, Lang.T("Εμφάνιση", "Appearance"), _theme)
        _theme.Add("dark", Lang.T("Σκούρα", "Dark")) : _theme.Add("light", Lang.T("Φωτεινή", "Light"))
        _theme.Value = If(settings.Dark, "dark", "light")

        AddLabel(Lang.T("Χώρος στον δίσκο", "Disk space"), 24, 462, 170, 24, False, 9.5F, True)
        Dim lib_ = songs.Sum(Function(x) SongLibrary.SizeOnDisk(x))
        Dim tools = Directory.GetFiles(Paths.Tools, "*", SearchOption.AllDirectories).Sum(Function(f) New FileInfo(f).Length)
        AddLabel(Lang.T($"Βιβλιοθήκη: {Fmt.Bytes(lib_)} σε " & If(songs.Count() = 1, "1 τραγούδι", songs.Count() & " τραγούδια"), $"Library: {Fmt.Bytes(lib_)} in " & If(songs.Count() = 1, "1 song", songs.Count() & " songs")) & vbCrLf &
                 Lang.T($"Μοντέλα και εργαλεία: {Fmt.Bytes(tools)}", $"Models and tools: {Fmt.Bytes(tools)}"), 200, 462, 336, 40, True, 9)
        Dim open As New Btn(Lang.T("Άνοιγμα φακέλου", "Open folder"), "folder") With {.Location = New Point(Dip(200), Dip(508))}
        AddHandler open.Click, Sub() Shell_.OpenFolder(Paths.BaseDir)
        Body.Controls.Add(open)
        Dim logBtn As New Btn(Lang.T("Αρχείο καταγραφής", "Log file"), "info") With {.Location = New Point(open.Right + Dip(8), Dip(508))}
        AddHandler logBtn.Click, Sub() If File.Exists(Log.FilePath) Then Shell_.Open(Log.FilePath)
        Body.Controls.Add(logBtn)
        AddLabel("BandApart " & GetType(SettingsDialog).Assembly.GetName().Version.ToString(3) & Lang.T(" · όλα γίνονται στον υπολογιστή σου", " · everything runs on your computer"), 24, 564, 512, 22, True, 9)

        AddHandler _model.Changed, Sub() ShowHint()
        AddHandler _device.Changed, Sub() ShowHint()
        ShowHint()
        AddButton(Lang.T("Αποθήκευση", "Save"), Look.Primary, DialogResult.OK)
        AddButton(Lang.T("Άκυρο", "Cancel"), Look.Normal, DialogResult.Cancel)
    End Sub

    Private Sub Row(y As Integer, caption As String, c As Choice)
        AddLabel(caption, 24, y + 7, 172, 24, False, 9.5F, True)
        c.Bounds = New Rectangle(Dip(200), Dip(y), Dip(336), Dip(36))
        Body.Controls.Add(c)
    End Sub

    Private Sub ShowHint()
        Dim g = Gpu.Choose(_device.Value)
        Dim t As String
        Dim m = _model.Value
        If m = "auto" Then
            Dim spec = ModelSpec.Best(If(g Is Nothing, 0, g.VramGb))
            t = Lang.T("Για αυτόν τον υπολογιστή: ", "For this computer: ") & spec.Name & If(g Is Nothing, Lang.T(" στον επεξεργαστή.", " on the processor."), Lang.T(" στην ", " on ") & g.Name & ".")
        ElseIf m = "sw13" Then
            t = Lang.T("Θέλει περίπου 8 GB μνήμης γραφικών.", "Needs about 8 GB of graphics memory.")
            If g Is Nothing Then t &= Lang.T(" Στον επεξεργαστή θα πάρει πολλή ώρα και πάνω από 10 GB μνήμης.", " On the processor it takes very long and more than 10 GB of memory.")
        ElseIf m = "sw4" Then
            t = Lang.T("Το ίδιο μοντέλο σε μικρότερα κομμάτια: περίπου 4 GB, λίγο χαμηλότερη ποιότητα.", "The same model in shorter pieces: about 4 GB, slightly lower quality.")
        Else
            t = Lang.T("Ανοιχτό μοντέλο (MIT). Τρέχει παντού, το πιάνο είναι το αδύναμο σημείο του.", "Open model (MIT). Runs everywhere; piano is its weak point.")
        End If
        If m = "sw13" OrElse m = "sw4" Then t &= Lang.T(" Ο δημιουργός του δεν δηλώνει άδεια χρήσης: για προσωπική χρήση.", " Its author states no licence: for personal use.")
        _hint.Text = t
    End Sub

    ''' <summary>True when the window has to be rebuilt (language or theme).</summary>
    Public Function Apply() As Boolean
        Dim rebuild = (_lang.Value = "el") <> Lang.Greek OrElse (_theme.Value = "dark") <> Theme.Dark
        _set.Model = _model.Value
        _set.Device = _device.Value
        _set.CleanVocals = _clean.Value <> "off"
        _set.CleanBig = _clean.Value = "big"
        _set.SplitOther = _other.Value = "auto"
        _set.Language = _lang.Value
        _set.Dark = _theme.Value = "dark"
        _set.Save()
        Return rebuild
    End Function
End Class

Public Module Shell_
    Public Sub Open(path As String)
        Try
            Process.Start(New ProcessStartInfo(path) With {.UseShellExecute = True})?.Dispose()
        Catch ex As Exception
            Log.Write("Could not open " & path, ex)
        End Try
    End Sub

    Public Sub OpenFolder(path As String)
        Open(path)
    End Sub
End Module

Public Class ExportDialog
    Inherits DialogBase

    Private ReadOnly _song As Song, _state As MixState, _speed As Double, _semi As Double
    Private ReadOnly _set As AppSettings
    Private ReadOnly _mode(3) As Btn
    Private ReadOnly _rows As List(Of Integer)
    Private ReadOnly _stems() As Btn
    Private ReadOnly _size As New Choice, _voice As New Choice
    Private ReadOnly _formatLabel As Label, _voiceLabel As Label, _sizeLabel As Label
    Private ReadOnly _format As New Choice
    Private ReadOnly _tempo As New Btn("", "check")
    Private ReadOnly _folder As Label, _status As Label, _what As Label
    Private ReadOnly _go As Btn, _cancel As Btn
    Private _cts As CancellationTokenSource
    Private _fraction As Double
    Private _kind As Integer
    Private _closeAfter As Boolean

    Public Sub New(song As Song, state As MixState, speed As Double, semitones As Double, settings As AppSettings, Optional kind As Integer = 0, Optional mine As Boolean = False)
        MyBase.New(Lang.T("Εξαγωγή", "Export"), 660, 478)
        _rows = song.Rows()
        _stems = New Btn(_rows.Count - 1) {}
        _song = song : _state = state.Copy() : _speed = speed : _semi = semitones : _set = settings
        AddLabel(song.Display(), 24, 18, 612, 26, False, 12, True).AutoEllipsis = True
        Dim names = {Lang.T("Χωριστά όργανα", "Separate stems"), Lang.T("Καραόκε", "Karaoke"), Lang.T("Το μιξ μου", "My mix"), Lang.T("Βίντεο καραόκε", "Karaoke video")}
        Dim x = Dip(24)
        For i = 0 To 3
            Dim k = i
            _mode(i) = New Btn(names(i), {"mixer", "vocals", "volume", "video"}(i)) With {.Location = New Point(x, Dip(56))}
            AddHandler _mode(i).Click, Sub() SetKind(k)
            Body.Controls.Add(_mode(i))
            x = _mode(i).Right + Dip(8)
        Next
        _what = AddLabel("", 24, 104, 612, 44, True)
        x = Dip(24)
        Dim y = Dip(108)
        For i = 0 To _stems.Length - 1
            Dim k = i
            _stems(i) = New Btn(song.TrackName(_rows(i)), song.TrackIcon(_rows(i))) With {.Checked = True}
            If x + _stems(i).Width > Dip(636) Then x = Dip(24) : y += Dip(42)
            _stems(i).Location = New Point(x, y)
            x = _stems(i).Right + Dip(8)
            AddHandler _stems(i).Click, Sub()
                                            _stems(k).Checked = Not _stems(k).Checked
                                            _go.Enabled = _kind <> 0 OrElse _stems.Any(Function(b) b.Checked)
                                        End Sub
            Body.Controls.Add(_stems(i))
        Next
        _formatLabel = AddLabel(Lang.T("Μορφή", "Format"), 24, 261, 90, 24, False, 9.5F, True)
        _format.Add("mp3", "MP3 320 kbps") : _format.Add("flac", Lang.T("FLAC (χωρίς απώλειες)", "FLAC (lossless)")) : _format.Add("wav", "WAV")
        _format.Value = settings.ExportFormat
        _format.Bounds = New Rectangle(Dip(120), Dip(254), Dip(220), Dip(36))
        Body.Controls.Add(_format)
        _size.Add("720", Lang.T("1280 × 720 (γρήγορο)", "1280 × 720 (fast)")) : _size.Add("1080", "1920 × 1080")
        _size.Value = "720"
        _size.Bounds = New Rectangle(Dip(120), Dip(162), Dip(240), Dip(36))
        _sizeLabel = AddLabel(Lang.T("Εικόνα", "Picture"), 24, 169, 90, 24, False, 9.5F, True)
        _voiceLabel = AddLabel(Lang.T("Φωνή", "Vocals"), 24, 215, 90, 24, False, 9.5F, True)
        _voice.Add("none", Lang.T("Χωρίς φωνή", "None")) : _voice.Add("quiet", Lang.T("Σιγανή, για οδηγός", "Quiet, as a guide")) : _voice.Add("full", Lang.T("Κανονική", "Normal"))
        If song.Has(Stems.Recording) Then _voice.Add("mine", Lang.T("Η δική μου ηχογράφηση", "My own recording"))
        _voice.Value = If(mine, "mine", "none")
        _voice.Bounds = New Rectangle(Dip(120), Dip(208), Dip(240), Dip(36))
        Body.Controls.Add(_size)
        Body.Controls.Add(_voice)
        Dim changed = Math.Abs(speed - 1) > 0.001 OrElse Math.Abs(semitones) > 0.001
        _tempo.Text = Lang.T("Με την ταχύτητα και τον τόνο που έχω τώρα", "With my current speed and pitch")
        _tempo.IconName = Nothing
        _tempo.Fit()
        _tempo.Location = New Point(Dip(120), Dip(342))
        _tempo.Visible = changed
        _tempo.Checked = changed AndAlso mine          ' the way it was sung
        AddHandler _tempo.Click, Sub() _tempo.Checked = Not _tempo.Checked
        Body.Controls.Add(_tempo)
        AddLabel(Lang.T("Φάκελος", "Folder"), 24, 305, 90, 24, False, 9.5F, True)
        _folder = AddLabel("", 120, 305, 400, 24, True)
        _folder.AutoEllipsis = True
        Dim browse As New Btn(Lang.T("Αλλαγή", "Change"), "folder") With {.Location = New Point(0, Dip(298))}
        browse.Left = Dip(636) - browse.Width
        _folder.Width = browse.Left - Dip(130)
        AddHandler browse.Click, AddressOf PickFolder
        Body.Controls.Add(browse)
        _status = AddLabel("", 24, 382, 612, 20, True, 9)
        _status.AutoEllipsis = True
        AddHandler Body.Paint, Sub(s, e)
                                   If _cts Is Nothing Then Return
                                   Dim r = New Rectangle(Dip(24), Dip(405), Dip(612), Dip(6))
                                   Theme.Fill(e.Graphics, r, Dip(3), Theme.Hover)
                                   Theme.Fill(e.Graphics, New Rectangle(r.X, r.Y, CInt(r.Width * _fraction), r.Height), Dip(3), Theme.Accent)
                               End Sub
        _go = AddButton(Lang.T("Εξαγωγή", "Export"), Look.Primary, DialogResult.None)
        _cancel = AddButton(Lang.T("Κλείσιμο", "Close"), Look.Normal, DialogResult.None)
        AddHandler _go.Click, AddressOf Go
        AddHandler _cancel.Click, Sub() If _cts Is Nothing Then Close() Else _cts.Cancel()
        CancelButton = _cancel
        Dim f = settings.ExportFolder
        If f = "" OrElse Not Directory.Exists(f) Then f = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyMusic), "BandApart")
        _folder.Text = f
        SetKind(kind)
    End Sub

    Private Sub SetKind(k As Integer)
        If _cts IsNot Nothing Then Return
        _kind = k
        For i = 0 To 3 : _mode(i).Checked = (i = k) : Next
        For Each b In _stems : b.Visible = (k = 0) : Next
        _what.Visible = k > 0
        _what.Text = If(k = 3, If(_song.Lyrics.Count = 0, Lang.T("Χρειάζονται πρώτα στίχοι: καρτέλα «Στίχοι» › «Δημιουργία στίχων».", "It needs lyrics first: ""Lyrics"" tab › ""Create lyrics""."),
                        Lang.T("Βίντεο MP4 με τους στίχους να χρωματίζονται την ώρα που τραγουδιούνται. Παίζει και σε τηλεόραση.", "An MP4 video whose lyrics are coloured while they are sung. It also plays on a TV.")),
                        If(k = 1, If(_song.Has(Stems.Backing), Lang.T("Όλα τα όργανα και οι δεύτερες φωνές, χωρίς την κύρια φωνή, σε ένα αρχείο.", "All instruments and the backing vocals, without the lead vocals, in one file."), Lang.T("Όλα τα όργανα χωρίς τη φωνή, σε ένα αρχείο.", "All instruments without the vocals, in one file.")),
                        Lang.T("Ό,τι ακούς τώρα στον μίκτη: εντάσεις, σίγαση, solo και αριστερά/δεξιά.", "What you hear in the mixer now: volumes, mute, solo and left/right.")))
        _sizeLabel.Visible = k = 3
        _formatLabel.Visible = k < 3 : _format.Visible = k < 3
        _size.Visible = k = 3 : _voice.Visible = k = 3 : _voiceLabel.Visible = k = 3
        _go.Enabled = If(k = 0, _stems.Any(Function(b) b.Checked), k <> 3 OrElse _song.Lyrics.Count > 0)
    End Sub

    Private Sub PickFolder(sender As Object, e As EventArgs)
        Using d As New FolderBrowserDialog With {.UseDescriptionForTitle = True, .Description = Lang.T("Πού να αποθηκευτούν τα αρχεία;", "Where should the files be saved?")}
            If Directory.Exists(_folder.Text) Then d.InitialDirectory = _folder.Text
            If d.ShowDialog(Me) = DialogResult.OK Then _folder.Text = d.SelectedPath
        End Using
    End Sub

    Private Async Sub Go(sender As Object, e As EventArgs)
        Dim fmtName = _format.Value
        Dim speed = If(_tempo.Checked, _speed, 1.0), semi = If(_tempo.Checked, _semi, 0.0)
        Dim base = Fmt.SafeName(_song.Display())
        Dim jobs As New List(Of Tuple(Of String, MixState, String))
        Dim folder = _folder.Text
        If _kind = 0 Then
            folder = Path.Combine(folder, base)
            For i = 0 To _stems.Length - 1
                If _stems(i).Checked Then jobs.Add(Tuple.Create(_song.TrackName(_rows(i)), Exporter.OnlyStem(_rows(i)), _song.Title & " – " & _song.TrackName(_rows(i))))
            Next
        ElseIf _kind = 1 Then
            Dim m As New MixState
            m.Mute(0) = True
            m.Mute(Stems.Recording) = True      ' without the user's own recording
            jobs.Add(Tuple.Create(base & " (" & Lang.T("καραόκε", "karaoke") & ")", m, _song.Title & " (" & Lang.T("καραόκε", "karaoke") & ")"))
        ElseIf _kind = 3 Then
            Dim m As New MixState
            m.Volume(0) = If(_voice.Value = "none", 0F, If(_voice.Value = "quiet", 0.2F, If(_voice.Value = "mine", 0F, 1.0F)))
            m.Mute(Stems.Recording) = _voice.Value <> "mine"
            m.Volume(Stems.Recording) = Math.Max(0.2F, _state.Volume(Stems.Recording))
            jobs.Add(Tuple.Create(base & " (" & Lang.T("βίντεο καραόκε", "karaoke video") & ")", m, _song.Title & " (" & Lang.T("καραόκε", "karaoke") & ")"))
            fmtName = "mp4"
        Else
            jobs.Add(Tuple.Create(base & " (mix)", _state, _song.Title & " (mix)"))
        End If
        _cts = New CancellationTokenSource
        _cancel.Text = Lang.T("Άκυρο", "Cancel")
        For Each c As Control In Body.Controls
            If TypeOf c Is Btn Then c.Enabled = False
        Next
        _go.Enabled = False
        Dim last = ""
        Try
            Directory.CreateDirectory(folder)
            For i = 0 To jobs.Count - 1
                Dim n = i
                _status.Text = jobs(i).Item1
                last = FreeName(folder, Fmt.SafeName(jobs(i).Item1), fmtName)
                Dim report As IProgress(Of Double) = New Progress(Of Double)(Sub(v)
                                                                                 If _cts Is Nothing Then Return
                                                                                 _fraction = (n + v) / jobs.Count
                                                                                 Body.Invalidate(New Rectangle(0, Dip(403), Body.Width, Dip(12)))
                                                                             End Sub)
                Dim shown = -1
                Dim tell = Sub(v As Double)
                               Dim p = CInt(v * 100)
                               If p <> shown Then shown = p : report.Report(v)
                           End Sub
                If _kind = 3 Then
                    Await KaraokeVideo.WriteAsync(_song, jobs(i).Item2, speed, semi, If(_size.Value = "1080", 1080, 720), last, jobs(i).Item3, tell, _cts.Token)
                Else
                    Await Exporter.WriteAsync(_song, jobs(i).Item2, speed, semi, fmtName, last, jobs(i).Item3, tell, _cts.Token)
                End If
            Next
            If _kind < 3 Then _set.ExportFormat = fmtName
            _set.ExportFolder = _folder.Text
            _set.Save()
            Done(Lang.T("Έτοιμο: ", "Done: ") & folder)
            If Not _closeAfter Then Shell_.OpenFolder(folder)
        Catch ex As OperationCanceledException
            Done(Lang.T("Ακυρώθηκε", "Cancelled"))
        Catch ex As Exception
            Log.Write("Export", ex)
            Done("")
            MsgDialog.Fail(Me, Lang.T("Η εξαγωγή δεν ολοκληρώθηκε", "The export did not finish"), ex.Message)
        End Try
        If _closeAfter Then Close()
    End Sub

    Public Shared Function FreeName(folder As String, name As String, ext As String) As String
        Dim p = Path.Combine(folder, name & "." & ext)
        Dim i = 2
        While File.Exists(p)
            p = Path.Combine(folder, $"{name} ({i}).{ext}")
            i += 1
        End While
        Return p
    End Function

    Private Sub Done(text As String)
        _cts.Dispose()
        _cts = Nothing
        _status.Text = text
        _cancel.Text = Lang.T("Κλείσιμο", "Close")
        For Each c As Control In Body.Controls
            If TypeOf c Is Btn Then c.Enabled = True
        Next
        _go.Enabled = True
        _fraction = 0
        Body.Invalidate()
    End Sub

    Protected Overrides Sub OnFormClosing(e As FormClosingEventArgs)
        If _cts IsNot Nothing Then
            _closeAfter = True
            _cts.Cancel()
            e.Cancel = True
        End If
        MyBase.OnFormClosing(e)
    End Sub
End Class

Public Class LyricsEditor
    Inherits DialogBase

    Private ReadOnly _box As New TextBox

    Public Sub New(lrc As String)
        MyBase.New(Lang.T("Επεξεργασία στίχων", "Edit lyrics"), 640, 560)
        AddLabel(Lang.T("Μία γραμμή για κάθε στίχο, με τον χρόνο της μπροστά: [λεπτά:δευτερόλεπτα]", "One line per verse with its time in front: [minutes:seconds]"), 24, 16, 592, 24, True)
        _box.Multiline = True
        _box.ScrollBars = ScrollBars.Vertical
        _box.AcceptsReturn = True
        _box.BorderStyle = BorderStyle.FixedSingle
        _box.BackColor = Theme.Raised
        _box.ForeColor = Theme.Ink
        _box.Font = Theme.F(11)
        _box.Bounds = New Rectangle(Dip(24), Dip(46), Dip(592), Dip(436))
        _box.Text = lrc
        _box.Select(0, 0)
        Body.Controls.Add(_box)
        AddHandler _box.HandleCreated, Sub() Theme.Native(_box)
        AddButton(Lang.T("Αποθήκευση", "Save"), Look.Primary, DialogResult.OK)
        AcceptButton = Nothing      ' Enter belongs to the text
        AddButton(Lang.T("Άκυρο", "Cancel"), Look.Normal, DialogResult.Cancel)
    End Sub

    Public ReadOnly Property Lrc As String
        Get
            Return _box.Text
        End Get
    End Property
End Class

''' <summary>Asks for one line of text.</summary>
Public Class RenameDialog
    Inherits DialogBase

    Private ReadOnly _title As New TextBox, _artist As New TextBox

    Public Sub New(song As Song)
        MyBase.New(Lang.T("Μετονομασία", "Rename"), 440, 210)
        AddLabel(Lang.T("Τίτλος", "Title"), 24, 27, 90, 24, False, 9.5F, True)
        AddLabel(Lang.T("Καλλιτέχνης", "Artist"), 24, 77, 100, 24, False, 9.5F, True)
        Dim y = 22
        For Each b In {_title, _artist}
            b.BorderStyle = BorderStyle.FixedSingle
            b.BackColor = Theme.Raised
            b.ForeColor = Theme.Ink
            b.Font = Theme.F(11)
            b.Bounds = New Rectangle(Dip(126), Dip(y), Dip(290), Dip(30))
            Body.Controls.Add(b)
            y += 50
        Next
        _title.Text = song.Title
        _artist.Text = song.Artist
        Dim ok = AddButton(Lang.T("Αποθήκευση", "Save"), Look.Primary, DialogResult.OK)
        AddButton(Lang.T("Άκυρο", "Cancel"), Look.Normal, DialogResult.Cancel)
        AddHandler _title.TextChanged, Sub() ok.Enabled = _title.Text.Trim() <> ""
    End Sub

    Public Sub Apply(song As Song)
        song.Title = _title.Text.Trim()
        song.Artist = _artist.Text.Trim()
        song.Save()
    End Sub
End Class

''' <summary>Chooses root, kind and bass note of a chord.</summary>
Public Class ChordDialog
    Inherits DialogBase

    Private ReadOnly _root As New Choice, _kind As New Choice, _bass As New Choice, _everywhere As New Choice
    Private ReadOnly _big As Label
    Private ReadOnly _key As String

    ''' <param name="same">How many other places have the same chord.</param>
    Public Sub New(chord As String, key As String, same As Integer)
        MyBase.New(Lang.T("Αλλαγή συγχορδίας", "Change chord"), 460, 356)
        _key = key
        _big = AddLabel("", 24, 16, 412, 48, False, 22, True)
        _big.TextAlign = ContentAlignment.MiddleCenter
        Row(78, Lang.T("Νότα", "Note"), _root)
        Row(126, Lang.T("Είδος", "Kind"), _kind)
        Row(174, Lang.T("Μπάσο", "Bass"), _bass)
        _bass.Add("", Lang.T("Ίδιο με τη νότα", "Same as the note"))
        For i = 0 To 11
            Dim n = Analyzer.Spell(Analyzer.Compose(i, "", i), key)
            _root.Add(i.ToString(), n)
            _bass.Add(i.ToString(), n)
        Next
        For Each k In {("", "Ματζόρε – χαρούμενη", "Major – happy"), ("m", "Μινόρε – λυπημένη", "Minor – sad"),
                       ("7", "7 – μπλουζ, ζητά συνέχεια", "7 – bluesy, wants to move on"), ("maj7", "maj7 – απαλή, ονειρική", "maj7 – soft, dreamy"),
                       ("m7", "m7 – λυπημένη αλλά γλυκιά", "m7 – sad but smooth"), ("sus2", "sus2 – ανοιχτή", "sus2 – open"),
                       ("sus4", "sus4 – ανοιχτή, περιμένει", "sus4 – open, waiting"), ("6", "6 – ζεστή, παλιά", "6 – warm, old-fashioned"),
                       ("add9", "add9 – ματζόρε, πιο πλούσια", "add9 – major, richer"), ("dim", "dim – ένταση", "dim – tense"),
                       ("m7b5", "m7b5 – ένταση, τζαζ", "m7b5 – tense, jazz"), ("aug", "aug – παράξενη", "aug – strange"),
                       ("5", "5 – ροκ κιθάρα (power chord)", "5 – rock guitar (power chord)")}
            _kind.Add(k.Item1, Lang.T(k.Item2, k.Item3))
        Next
        Dim root, bass As Integer, kind As String = Nothing
        If Not Analyzer.Parse(chord, root, kind, bass) Then root = 0 : bass = 0 : kind = ""
        _root.Value = root.ToString()
        _kind.Value = kind
        _bass.Value = If(bass = root, "", bass.ToString())
        If same > 0 Then
            Row(222, Lang.T("Πού", "Where"), _everywhere)
            _everywhere.Add("one", Lang.T("Μόνο εδώ", "Only here"))
            _everywhere.Add("all", Lang.T($"Και στα άλλα {same} σημεία με {chord}", $"Also in the {same} other places with {chord}"))
            _everywhere.Value = "one"
        End If
        For Each c In {_root, _kind, _bass}
            AddHandler c.Changed, Sub() ShowName()
        Next
        ShowName()
        AddButton(Lang.T("Αλλαγή", "Change"), Look.Primary, DialogResult.OK)
        AddButton(Lang.T("Άκυρο", "Cancel"), Look.Normal, DialogResult.Cancel)
    End Sub

    Private Sub Row(y As Integer, caption As String, c As Choice)
        AddLabel(caption, 24, y + 7, 92, 24, False, 9.5F, True)
        c.Bounds = New Rectangle(Dip(120), Dip(y), Dip(316), Dip(36))
        Body.Controls.Add(c)
    End Sub

    Private Sub ShowName()
        _big.Text = Analyzer.Spell(Chord(), _key)
    End Sub

    Public Function Chord() As String
        Dim root = Integer.Parse(_root.Value)
        Return Analyzer.Compose(root, _kind.Value, If(_bass.Value = "", root, Integer.Parse(_bass.Value)))
    End Function

    Public Function Everywhere() As Boolean
        Return _everywhere.Value = "all"
    End Function
End Class
