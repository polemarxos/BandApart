Imports System.Drawing
Imports System.Drawing.Drawing2D
Imports System.Windows.Forms

Public Enum Look
    Normal
    Primary
    Danger
    Ghost
End Enum

''' <summary>Rounded button with an optional icon; can also stay pressed (Checked).</summary>
Public Class Btn
    Inherits Button

    Private _hover As Boolean, _down As Boolean, _checked As Boolean
    Public Property IconName As String
    Public Property Kind As Look = Look.Normal
    Public Property Circle As Boolean
    Public Property ShowArrow As Boolean
    Public Property IconSize As Integer = 18

    Public Property Checked As Boolean
        Get
            Return _checked
        End Get
        Set(value As Boolean)
            If _checked = value Then Return
            _checked = value
            Invalidate()
        End Set
    End Property

    Public Sub New(Optional text As String = "", Optional icon As String = Nothing, Optional kind As Look = Look.Normal)
        SetStyle(ControlStyles.UserPaint Or ControlStyles.AllPaintingInWmPaint Or ControlStyles.OptimizedDoubleBuffer Or ControlStyles.ResizeRedraw, True)
        Me.Text = text
        IconName = icon
        Me.Kind = kind
        Font = Theme.F(9.5F, True)
        Height = Dip(36)
        FlatStyle = FlatStyle.Flat
        FlatAppearance.BorderSize = 0
        Cursor = Cursors.Hand
        UseMnemonic = False
        Fit()
    End Sub

    ''' <summary>Makes the button as wide as its text needs.</summary>
    Public Sub Fit()
        Dim w = If(Text = "", 0, TextWidth(Text, Font))
        If IconName IsNot Nothing Then w += Dip(IconSize) + If(Text = "", 0, Dip(8))
        If ShowArrow Then w += Dip(20)
        Width = w + Dip(If(Text = "", 18, 28))
    End Sub

    Protected Overrides Sub OnMouseEnter(e As EventArgs)
        _hover = True : Invalidate() : MyBase.OnMouseEnter(e)
    End Sub
    Protected Overrides Sub OnMouseLeave(e As EventArgs)
        _hover = False : Invalidate() : MyBase.OnMouseLeave(e)
    End Sub
    Protected Overrides Sub OnMouseDown(e As MouseEventArgs)
        _down = True : Invalidate() : MyBase.OnMouseDown(e)
    End Sub
    Protected Overrides Sub OnMouseUp(e As MouseEventArgs)
        _down = False : Invalidate() : MyBase.OnMouseUp(e)
    End Sub

    Protected Overrides Sub OnPaint(e As PaintEventArgs)
        Dim g = e.Graphics
        g.Clear(If(Parent Is Nothing, Theme.Back, Parent.BackColor))
        Dim fill = Theme.Raised, ink = Theme.Ink
        Select Case Kind
            Case Look.Primary : fill = Theme.Accent : ink = Color.White
            Case Look.Danger : fill = Theme.Danger : ink = Color.White
            Case Look.Ghost : fill = If(Parent Is Nothing, Theme.Back, Parent.BackColor) : ink = Theme.Dim_
        End Select
        If Checked Then fill = Theme.AccentSoft : ink = If(Theme.Dark, Color.FromArgb(190, 175, 255), Theme.Accent)
        If Not Enabled Then
            fill = Theme.Mix(fill, If(Parent Is Nothing, Theme.Back, Parent.BackColor), 0.6)
            ink = Theme.Mix(ink, fill, 0.55)
        ElseIf _down OrElse _hover Then
            If Kind = Look.Primary OrElse Kind = Look.Danger Then
                fill = Theme.Mix(fill, Color.White, If(_down, 0.04, 0.12))
            ElseIf Not Checked Then
                fill = If(_down, Theme.Line, Theme.Hover)
                ink = Theme.Ink
            End If
        End If
        Dim r = New Rectangle(0, 0, Width, Height)
        If Circle Then
            Theme.Fill(g, New Rectangle(0, 0, Width - 1, Height - 1), Height \ 2, fill)
        Else
            Theme.Fill(g, New Rectangle(0, 0, Width - 1, Height - 1), Dip(8), fill)
        End If
        If Focused AndAlso ShowFocusCues Then Theme.Border(g, r, If(Circle, Height \ 2, Dip(8)), Theme.Accent)
        Dim isz = Dip(IconSize)
        Dim tw = If(Text = "", 0, TextWidth(Text, Font))
        Dim total = tw + If(IconName Is Nothing, 0, isz + If(tw > 0, Dip(8), 0)) + If(ShowArrow, Dip(20), 0)
        Dim x = Math.Max(Dip(8), (Width - total) \ 2)
        If Text = "" Then x = (Width - isz) \ 2
        If ShowArrow Then x = Dip(14)
        If IconName IsNot Nothing Then
            ' a triangle looks off-centre when it is centred by its box
            Icons.Draw(g, IconName, New Rectangle(x + If(IconName = "play" AndAlso Circle, Dip(1), 0), (Height - isz) \ 2, isz, isz), ink)
            x += isz + Dip(8)
        End If
        Dim room = Width - x - Dip(6) - If(ShowArrow, Dip(18), 0)
        If tw > 0 Then Theme.Text(g, Text, Font, New Rectangle(x, 0, room, Height - Dip(1)), ink, LeftText)
        If ShowArrow Then Icons.Draw(g, "down", New Rectangle(Width - Dip(24), (Height - Dip(16)) \ 2, Dip(16), Dip(16)), ink)
    End Sub
End Class

''' <summary>A button that opens a list of choices.</summary>
Public Class Choice
    Inherits Btn

    Private ReadOnly _keys As New List(Of String)
    Private ReadOnly _names As New List(Of String)
    Private _index As Integer = -1
    Public Event Changed As EventHandler

    Public Sub New()
        ShowArrow = True
        Font = Theme.F(9.5F)
    End Sub

    Public Sub Add(key As String, name As String)
        _keys.Add(key)
        _names.Add(name)
    End Sub

    Public ReadOnly Property Count As Integer
        Get
            Return _keys.Count
        End Get
    End Property
    Public Function KeyAt(i As Integer) As String
        Return _keys(i)
    End Function
    Public Function NameAt(i As Integer) As String
        Return _names(i)
    End Function

    Public Sub Clear()
        _keys.Clear()
        _names.Clear()
        _index = -1
    End Sub

    Public Property Value As String
        Get
            Return If(_index < 0, "", _keys(_index))
        End Get
        Set(v As String)
            _index = _keys.IndexOf(v)
            If _index < 0 Then _index = 0
            Text = _names(_index)
            Invalidate()
        End Set
    End Property

    Protected Overrides Sub OnClick(e As EventArgs)
        MyBase.OnClick(e)
        Dim m As New ContextMenuStrip With {.ShowImageMargin = True}
        For i = 0 To _keys.Count - 1
            Dim k = i
            Dim item As New ToolStripMenuItem(_names(i).Replace("&", "&&")) With {.Checked = (i = _index)}
            AddHandler item.Click, Sub()
                                       If k = _index Then Return
                                       Value = _keys(k)
                                       RaiseEvent Changed(Me, EventArgs.Empty)
                                   End Sub
            m.Items.Add(item)
        Next
        Theme.StyleMenu(m)
        AddHandler m.Closed, Sub() BeginInvoke(Sub() m.Dispose())
        m.Show(Me, 0, Height + 2)
    End Sub
End Class

''' <summary>Slider with a caption and a value. Double-click returns to the default.</summary>
Public Class Slider
    Inherits Control

    Private _value As Double
    Private _drag As Boolean
    Public Property Minimum As Double = 0
    Public Property Maximum As Double = 1
    Public Property DefaultValue As Double = 1
    Public Property StepSize As Double = 0.01
    Public Property Caption As String = ""
    Public Property Format As Func(Of Double, String)
    Public Event Moved As EventHandler

    Public Property Value As Double
        Get
            Return _value
        End Get
        Set(v As Double)
            v = Math.Clamp(Math.Round(v / StepSize) * StepSize, Minimum, Maximum)
            If Math.Abs(v - _value) < 0.0000001 Then Return
            _value = v
            Invalidate()
        End Set
    End Property

    Public Sub New()
        SetStyle(ControlStyles.UserPaint Or ControlStyles.AllPaintingInWmPaint Or ControlStyles.OptimizedDoubleBuffer Or ControlStyles.ResizeRedraw, True)
        SetStyle(ControlStyles.Selectable, False)
        Cursor = Cursors.Hand
        Height = Dip(40)
    End Sub

    Private Function TrackY() As Integer
        Return Height - Dip(11)
    End Function

    Protected Overrides Sub OnPaint(e As PaintEventArgs)
        Dim g = e.Graphics
        g.Clear(If(Parent Is Nothing, Theme.Panel, Parent.BackColor))
        Dim v = If(Format Is Nothing, Value.ToString("0.00"), Format(Value))
        Dim top = New Rectangle(0, 0, Width, Dip(20))
        Theme.Text(g, Caption, Theme.F(8.5F), top, Theme.Dim_, LeftText)
        Theme.Text(g, v, Theme.F(9, True), top, Theme.Ink, RightText)
        Dim y = TrackY(), k = Dip(7)
        Dim x = k + CInt((Width - 2 * k) * (Value - Minimum) / (Maximum - Minimum))
        Dim zero = k + CInt((Width - 2 * k) * (Math.Clamp(If(Minimum < 0, 0, Minimum), Minimum, Maximum) - Minimum) / (Maximum - Minimum))
        Theme.Fill(g, New Rectangle(k, y - Dip(2), Width - 2 * k, Dip(4)), Dip(2), Theme.Hover)
        Theme.Fill(g, New Rectangle(Math.Min(x, zero), y - Dip(2), Math.Abs(x - zero), Dip(4)), Dip(2), Theme.Accent)
        g.SmoothingMode = SmoothingMode.AntiAlias
        Using b As New SolidBrush(If(Theme.Dark, Color.White, Theme.Accent))
            g.FillEllipse(b, x - k + 1, y - k + 1, 2 * k - 2, 2 * k - 2)
        End Using
    End Sub

    Private Sub Follow(x As Integer)
        Dim k = Dip(7)
        Value = Minimum + (Maximum - Minimum) * Math.Clamp((x - k) / CDbl(Math.Max(1, Width - 2 * k)), 0, 1)
        RaiseEvent Moved(Me, EventArgs.Empty)
    End Sub

    Protected Overrides Sub OnMouseDown(e As MouseEventArgs)
        If e.Button = MouseButtons.Left AndAlso e.Clicks = 1 Then _drag = True : Follow(e.X)
        MyBase.OnMouseDown(e)
    End Sub
    Protected Overrides Sub OnMouseMove(e As MouseEventArgs)
        If _drag Then Follow(e.X)
        MyBase.OnMouseMove(e)
    End Sub
    Protected Overrides Sub OnMouseUp(e As MouseEventArgs)
        _drag = False
        MyBase.OnMouseUp(e)
    End Sub
    Protected Overrides Sub OnMouseDoubleClick(e As MouseEventArgs)
        _drag = False
        Value = DefaultValue
        RaiseEvent Moved(Me, EventArgs.Empty)
        MyBase.OnMouseDoubleClick(e)
    End Sub
    Protected Overrides Sub OnMouseWheel(e As MouseEventArgs)
        Value += Math.Sign(e.Delta) * StepSize
        RaiseEvent Moved(Me, EventArgs.Empty)
        MyBase.OnMouseWheel(e)
    End Sub
End Class

''' <summary>The songs of the library.</summary>
Public Class SongList
    Inherits ListBox

    Private _hot As Integer = -1
    Public Property Playing As Song

    Public Sub New()
        DrawMode = DrawMode.OwnerDrawFixed
        ItemHeight = Dip(54)
        BorderStyle = BorderStyle.None
        IntegralHeight = False
        DoubleBuffered = True
        Font = Theme.F(9.5F)
    End Sub

    Protected Overrides Sub OnHandleCreated(e As EventArgs)
        MyBase.OnHandleCreated(e)
        Theme.Native(Me)
    End Sub

    Protected Overrides Sub OnDrawItem(e As DrawItemEventArgs)
        If e.Index < 0 OrElse e.Index >= Items.Count OrElse e.Bounds.Width <= 0 OrElse e.Bounds.Height <= 0 Then Return
        ' draw to a buffer first, a list box does not do that by itself
        Using buf = BufferedGraphicsManager.Current.Allocate(e.Graphics, e.Bounds)
            Dim g = buf.Graphics
            Using back As New SolidBrush(BackColor)
                g.FillRectangle(back, e.Bounds)
            End Using
            ' the buffer begins at this row; without this flag Windows writes the text of every row but the first outside it
            Const moved As TextFormatFlags = TextFormatFlags.PreserveGraphicsTranslateTransform
            Dim song = DirectCast(Items(e.Index), Song)
            Dim sel = e.Index = SelectedIndex
            Dim r = New Rectangle(e.Bounds.X + Dip(8), e.Bounds.Y + Dip(2), e.Bounds.Width - Dip(16), e.Bounds.Height - Dip(4))
            If sel Then Theme.Fill(g, r, Dip(8), Theme.AccentSoft) Else If e.Index = _hot Then Theme.Fill(g, r, Dip(8), Theme.Raised)
            Dim time = Fmt.Time(song.Seconds)
            Dim tw = TextWidth(time, Theme.F(8.5F)) + Dip(4)
            Theme.Text(g, song.Title, Theme.F(9.5F, True), New Rectangle(r.X + Dip(10), r.Y + Dip(5), r.Width - Dip(20), Dip(20)), Theme.Ink, LeftText Or moved)
            Dim info = If(song.Artist <> "", song.Artist, song.Added.ToString("d MMM yyyy", Globalization.CultureInfo.GetCultureInfo(If(Lang.Greek, "el-GR", "en-GB"))))
            Theme.Text(g, info, Theme.F(8.5F), New Rectangle(r.X + Dip(10), r.Y + Dip(26), r.Width - Dip(24) - tw, Dip(18)), Theme.Dim_, LeftText Or moved)
            Theme.Text(g, time, Theme.F(8.5F), New Rectangle(r.Right - Dip(10) - tw, r.Y + Dip(26), tw, Dip(18)), Theme.Dim_, RightText Or moved)
            buf.Render(e.Graphics)
        End Using
    End Sub

    Protected Overrides Sub OnMouseMove(e As MouseEventArgs)
        MyBase.OnMouseMove(e)
        SetHot(IndexAt(e.Location))
    End Sub
    Protected Overrides Sub OnMouseLeave(e As EventArgs)
        MyBase.OnMouseLeave(e)
        SetHot(-1)
    End Sub

    Public Function IndexAt(p As Point) As Integer
        Dim i = IndexFromPoint(p)
        If i < 0 OrElse i >= Items.Count OrElse Not GetItemRectangle(i).Contains(p) Then Return -1
        Return i
    End Function

    Private Sub SetHot(i As Integer)
        If i = _hot Then Return
        Dim old = _hot
        _hot = i
        If old >= 0 AndAlso old < Items.Count Then Invalidate(GetItemRectangle(old))
        If i >= 0 Then Invalidate(GetItemRectangle(i))
    End Sub
End Class

''' <summary>Progress of the song that is being separated, and how many wait.</summary>
Public Class JobCard
    Inherits Control

    Public Property Title As String = ""
    Public Property Detail As String = ""
    Public Property Fraction As Double
    Public Property Waiting As Integer
    Private _over As Boolean
    Public Event CancelClicked As EventHandler

    Public Sub New()
        SetStyle(ControlStyles.UserPaint Or ControlStyles.AllPaintingInWmPaint Or ControlStyles.OptimizedDoubleBuffer Or ControlStyles.ResizeRedraw, True)
        SetStyle(ControlStyles.Selectable, False)
        Height = Dip(104)
    End Sub

    Private Function CancelRect() As Rectangle
        Return New Rectangle(Width - Dip(38), Dip(14), Dip(24), Dip(24))
    End Function

    Protected Overrides Sub OnPaint(e As PaintEventArgs)
        Dim g = e.Graphics
        g.Clear(Parent.BackColor)
        Theme.Fill(g, New Rectangle(Dip(8), Dip(4), Width - Dip(16), Height - Dip(12)), Dip(10), Theme.Raised)
        Dim x = Dip(20), w = Width - Dip(40)
        Theme.Text(g, Title, Theme.F(9.5F, True), New Rectangle(x, Dip(14), w - Dip(26), Dip(22)), Theme.Ink, LeftText)
        Theme.Text(g, Detail, Theme.F(8.5F), New Rectangle(x, Dip(37), w, Dip(18)), Theme.Dim_, LeftText)
        Dim r = New Rectangle(x, Dip(62), w, Dip(6))
        Theme.Fill(g, r, Dip(3), Theme.Hover)
        Theme.Fill(g, New Rectangle(r.X, r.Y, CInt(r.Width * Math.Clamp(Fraction, 0, 1)), r.Height), Dip(3), Theme.Accent)
        Theme.Text(g, CInt(Math.Floor(Fraction * 100)) & "%", Theme.F(8.5F, True), New Rectangle(x, Dip(73), Dip(60), Dip(18)), Theme.Ink, LeftText)
        If Waiting > 0 Then Theme.Text(g, Lang.T($"{Waiting} σε αναμονή", $"{Waiting} waiting"), Theme.F(8.5F), New Rectangle(x, Dip(73), w, Dip(18)), Theme.Dim_, RightText)
        Icons.Draw(g, "close", Rectangle.Inflate(CancelRect(), -Dip(4), -Dip(4)), If(_over, Theme.Danger, Theme.Dim_))
    End Sub

    Protected Overrides Sub OnMouseMove(e As MouseEventArgs)
        Dim o = CancelRect().Contains(e.Location)
        If o <> _over Then _over = o : Cursor = If(o, Cursors.Hand, Cursors.Default) : Invalidate()
        MyBase.OnMouseMove(e)
    End Sub
    Protected Overrides Sub OnMouseLeave(e As EventArgs)
        _over = False : Invalidate()
        MyBase.OnMouseLeave(e)
    End Sub
    Protected Overrides Sub OnMouseClick(e As MouseEventArgs)
        If CancelRect().Contains(e.Location) Then RaiseEvent CancelClicked(Me, EventArgs.Empty)
        MyBase.OnMouseClick(e)
    End Sub
End Class

''' <summary>What the window shows before a song is chosen.</summary>
Public Class EmptyView
    Inherits Control

    Private ReadOnly _logo As Bitmap = Theme.Logo(Dip(112))
    Public Property Dropping As Boolean

    Public Sub New()
        SetStyle(ControlStyles.UserPaint Or ControlStyles.AllPaintingInWmPaint Or ControlStyles.OptimizedDoubleBuffer Or ControlStyles.ResizeRedraw, True)
        Cursor = Cursors.Hand
    End Sub

    Protected Overrides Sub OnPaint(e As PaintEventArgs)
        Dim g = e.Graphics
        g.Clear(Theme.Back)
        Dim r = Rectangle.Inflate(ClientRectangle, -Dip(24), -Dip(24))
        If r.Width < 50 OrElse r.Height < 50 Then Return
        g.SmoothingMode = SmoothingMode.AntiAlias
        If Dropping Then Theme.Fill(g, r, Dip(16), Theme.AccentSoft)
        Using p = Theme.Round(r, Dip(16)), pen As New Pen(If(Dropping, Theme.Accent, Theme.Line), Dip(2)) With {.DashStyle = DashStyle.Dash}
            g.DrawPath(pen, p)
        End Using
        Dim cy = r.Y + r.Height \ 2 - Dip(110)
        g.DrawImage(_logo, r.X + (r.Width - _logo.Width) \ 2, cy)
        Theme.Text(g, Lang.T("Σύρε εδώ ένα τραγούδι", "Drop a song here"), Theme.F(18, True), New Rectangle(r.X, cy + Dip(128), r.Width, Dip(40)), Theme.Ink, CenterText)
        Theme.Text(g, Lang.T("ή κάνε κλικ για να διαλέξεις αρχεία", "or click to choose files"), Theme.F(11), New Rectangle(r.X, cy + Dip(168), r.Width, Dip(28)), Theme.Dim_, CenterText)
        Theme.Text(g, "MP3 · FLAC · WAV · M4A · OGG · MP4 · MKV", Theme.F(9), New Rectangle(r.X, cy + Dip(200), r.Width, Dip(24)), Theme.Dim_, CenterText)
    End Sub
End Class
