Imports System.Globalization
Imports System.IO

Public Enum ShapeKind
    Glyph
    Line
    Area
    Arc
    Text
End Enum

''' <summary>One thing to draw on a page, in pixels of the page.</summary>
Public Class PageShape
    Public Property Kind As ShapeKind
    ''' <summary>Name of the symbol, or the text.</summary>
    Public Property Name As String = ""
    Public Property P As Double() = Array.Empty(Of Double)()
    ''' <summary>Size of a symbol or letter, thickness of a line.</summary>
    Public Property Size As Double
    ''' <summary>Text: 0 from the left, 1 around the middle, 2 to the right.</summary>
    Public Property Align As Integer
    Public Property Bold As Boolean
    ''' <summary>0 black, 1 grey, 2 coloured (chords).</summary>
    Public Property Ink As Integer
End Class

''' <summary>Lays a score out on pages. It only makes a list of shapes; the window, the printer and the PDF draw them.</summary>
Public Class Engraver
    Private ReadOnly _s As Score, _w As Integer, _h As Integer
    Private ReadOnly _sp As Double, _margin As Double
    Private ReadOnly _pages As New List(Of List(Of PageShape))
    Private Shared ReadOnly Widths As New Dictionary(Of String, Double)
    Private Shared ReadOnly Paths As New Dictionary(Of String, (Op As Char, P As Double())())

    Shared Sub New()
        Using src = GetType(Engraver).Assembly.GetManifestResourceStream("glyphs.txt"), r As New StreamReader(src)
            While Not r.EndOfStream
                Dim line = r.ReadLine()
                If line = "" OrElse line.StartsWith("#"c) Then Continue While
                Dim t = line.Split(" "c)
                Widths(t(0)) = Double.Parse(t(1), CultureInfo.InvariantCulture)
                Dim ops As New List(Of (Op As Char, P As Double())), i = 2
                While i < t.Length
                    Dim n = If(t(i) = "C", 6, If(t(i) = "Z", 0, 2))
                    ops.Add((t(i)(0), Enumerable.Range(i + 1, n).Select(Function(k) Double.Parse(t(k), CultureInfo.InvariantCulture)).ToArray()))
                    i += n + 1
                End While
                Paths(t(0)) = ops.ToArray()
            End While
        End Using
    End Sub

    ''' <summary>Outline of a symbol: M, L, C and Z; one unit is the distance of two lines of the staff.</summary>
    Public Shared Function Outline(name As String) As (Op As Char, P As Double())()
        Return Paths(name)
    End Function

    Public Shared Function Pages(score As Score, width As Integer, height As Integer) As List(Of List(Of PageShape))
        Dim e As New Engraver(score, width, height)
        e.Run()
        Return e._pages
    End Function

    Private Sub New(score As Score, width As Integer, height As Integer)
        _s = score : _w = width : _h = height
        _sp = width / 122                         ' staff of 6.9 mm on A4
        _margin = width * 0.07
    End Sub

    ' ---------- shapes ----------

    Private _out As New List(Of PageShape)

    Private Sub Glyph(name As String, x As Double, y As Double, Optional scale As Double = 1)
        _out.Add(New PageShape With {.Kind = ShapeKind.Glyph, .Name = name, .P = {x, y}, .Size = _sp * scale})
    End Sub
    Private Sub Line(x1 As Double, y1 As Double, x2 As Double, y2 As Double, thick As Double)
        _out.Add(New PageShape With {.Kind = ShapeKind.Line, .P = {x1, y1, x2, y2}, .Size = thick * _sp})
    End Sub
    Private Sub Say(text As String, x As Double, y As Double, size As Double, Optional align As Integer = 0, Optional bold As Boolean = False, Optional ink As Integer = 0)
        _out.Add(New PageShape With {.Kind = ShapeKind.Text, .Name = text, .P = {x, y}, .Size = size * _sp, .Align = align, .Bold = bold, .Ink = ink})
    End Sub

    ''' <summary>About how wide a text gets; enough to keep words apart.</summary>
    Public Shared Function TextWidth(text As String, size As Double) As Double
        Dim w = 0.0
        For Each c In text
            If "iljtfrI.,'’!:; ιί".Contains(c) Then
                w += 0.33
            ElseIf "mwMWωώΩφψ".Contains(c) Then
                w += 0.86
            ElseIf Char.IsUpper(c) OrElse c > ChrW(&H2E80) Then
                w += If(c > ChrW(&H2E80), 1, 0.68)
            Else
                w += 0.55
            End If
        Next
        Return w * size
    End Function

    ' ---------- layout ----------

    Private Class BarPlan
        Public Slots As New List(Of Integer)            ' where something begins; the last one is 16
        Public Gaps As New List(Of Double)
        Public ReadOnly Property Width As Double
            Get
                Return Gaps.Sum()
            End Get
        End Property
    End Class

    Private Const LyricSize As Double = 1.75, ChordSize As Double = 2.0

    ''' <summary>How much room every moment of a bar needs, in units of the staff.</summary>
    Private Function Plan(bar As Integer) As BarPlan
        Dim p As New BarPlan
        Dim cells = _s.Staves.SelectMany(Function(st) st.Bars(bar)).ToList()
        Dim names = _s.Chords.Where(Function(c) c.Slot \ 16 = bar).ToList()
        p.Slots = cells.Select(Function(c) c.Start).Concat(names.Select(Function(c) c.Slot Mod 16)).Concat({0, 16}).Distinct().OrderBy(Function(v) v).ToList()
        Dim word = 0.0, wordAt = -1.0, chord = 0.0, x = 0.0, chordEnd = -9.0, wordEnd = -9.0
        For i = 0 To p.Slots.Count - 2
            Dim slot = p.Slots(i), here = cells.Where(Function(c) c.Start = slot).ToList()
            Dim gap = 2.0 + 1.35 * Math.Log2(p.Slots(i + 1) - slot)
            If here.Any(Function(c) Not c.IsRest AndAlso c.Length Mod 3 = 0) Then gap += 0.5
            ' signs of the next chord need room in front of it
            Dim after = p.Slots(i + 1)
            Dim signs = cells.Where(Function(c) c.Start = after AndAlso Not c.IsRest AndAlso Not _s.IsDrums).SelectMany(Function(c) c.Pitches).Select(Function(q) ScoreMaker.Spell(q, _s.Fifths, _s.Minor)).Count(Function(q) q.Alter <> ScoreMaker.InKey(((q.Place Mod 7) + 7) Mod 7, _s.Fifths))
            gap += Math.Min(signs, 3) * 0.95
            ' words and chord names must not run into each other
            Dim w = here.FirstOrDefault(Function(c) c.Word <> "")
            If w IsNot Nothing Then
                Dim half = TextWidth(w.Word, LyricSize) / 2
                If wordEnd > x + 0.6 - half AndAlso i > 0 Then
                    Dim push = wordEnd - (x + 0.6 - half)
                    p.Gaps(i - 1) += push : x += push
                End If
                wordEnd = x + 0.6 + half + 0.7
            End If
            If names.Any(Function(c) c.Slot Mod 16 = slot) Then
                If chordEnd > x AndAlso i > 0 Then
                    Dim push = chordEnd - x
                    p.Gaps(i - 1) += push : x += push
                End If
                chordEnd = x + TextWidth(names.Last(Function(c) c.Slot Mod 16 = slot).Name, ChordSize) + 0.8
            End If
            p.Gaps.Add(gap)
            x += gap
        Next
        ' the last word and chord end before the next bar begins
        Dim lack = Math.Max(wordEnd, chordEnd) - x
        If lack > 0 Then p.Gaps(p.Gaps.Count - 1) += lack
        Return p
    End Function

    Private Function SignsWidth() As Double
        Return Math.Abs(_s.Fifths) * 0.95 + If(_s.Fifths <> 0, 0.8, 0)
    End Function

    Private Sub Run()
        Dim bars = _s.Staves(0).Bars.Count
        Dim plans = Enumerable.Range(0, bars).Select(Function(i) Plan(i)).ToList()
        Dim full = (_w - 2 * _margin) / _sp
        _pages.Add(New List(Of PageShape))
        _out = _pages(0)
        Dim y = _margin * 0.9
        Say(_s.Title, _w / 2, y, 3.6, 1, True)
        y += 5.2 * _sp
        Say(_s.Instrument, _margin, y, 2.0, 0, True)
        Say(_s.Info, _w - _margin, y, 1.8, 2, False, 1)
        y += 4.2 * _sp
        Dim bar = 0
        While bar < bars
            Dim head = 3.6 + SignsWidth() + If(bar = 0, 2.9, 0) + If(_s.Staves.Count > 1, 0.6, 0)
            Dim room = full - head, n = 0, need = 0.0
            While bar + n < bars AndAlso n < 8
                Dim w = plans(bar + n).Width + 1.7
                If n > 0 AndAlso need + w > room Then Exit While
                need += w
                n += 1
            End While
            Dim stretch = (room - n * 1.7) / Math.Max(1, need - n * 1.7)
            If bar + n >= bars Then stretch = Math.Min(stretch, 1.25)
            ' draw the line at height 0, look how much room it takes, then move it into place
            Dim shapes As New List(Of PageShape)
            _out = shapes
            Dim bottom = System_(bar, n, plans, head, stretch)
            Dim top = Math.Min(0, shapes.Min(Function(s) TopOf(s)))
            If y - top + bottom > _h - _margin AndAlso _pages.Last().Count > 0 Then
                _pages.Add(New List(Of PageShape))
                y = _margin
            End If
            For Each s In shapes
                For i = 1 To s.P.Length - 1 Step 2 : s.P(i) += y - top : Next
            Next
            _pages.Last().AddRange(shapes)
            y += bottom - top + 3.2 * _sp
            bar += n
        End While
        For i = 0 To _pages.Count - 1
            _out = _pages(i)
            If _pages.Count > 1 Then Say((i + 1) & " / " & _pages.Count, _w / 2, _h - _margin * 0.55, 1.5, 1, False, 1)
        Next
    End Sub

    Private Function TopOf(s As PageShape) As Double
        If s.Kind = ShapeKind.Glyph Then Return s.P(1) - If(s.Name.Contains("clef"), 0, 1) * _sp
        If s.Kind = ShapeKind.Text Then Return s.P(1)
        Return Enumerable.Range(0, s.P.Length \ 2).Min(Function(i) s.P(i * 2 + 1))
    End Function
    Private Function BottomOf(s As PageShape) As Double
        If s.Kind = ShapeKind.Glyph Then Return s.P(1) + If(s.Name.Contains("clef"), 0, 1) * _sp
        If s.Kind = ShapeKind.Text Then Return s.P(1) + s.Size * 1.3
        Return Enumerable.Range(0, s.P.Length \ 2).Max(Function(i) s.P(i * 2 + 1))
    End Function

    ''' <summary>Notes that are held over the end of a line: written place -> (x, y, above).</summary>
    Private ReadOnly _open As New Dictionary(Of (Staff As Integer, Pitch As Integer), (X As Double, Y As Double, Up As Boolean))

    ''' <summary>One line of music with its top staff at height 0. Returns where it ends below.</summary>
    Private Function System_(first As Integer, n As Integer, plans As List(Of BarPlan), head As Double, stretch As Double) As Double
        Dim x0 = _margin, right = x0 + (head + Enumerable.Range(first, n).Sum(Function(b) plans(b).Width * stretch + 1.7)) * _sp
        Dim starts As New List(Of Double), x = x0 + head * _sp
        For b = first To first + n - 1
            starts.Add(x)
            x += (plans(b).Width * stretch + 1.7) * _sp
        Next
        Dim y = 0.0, tops As New List(Of Double), highest = 0.0
        For st = 0 To _s.Staves.Count - 1
            Dim before = _out.Count, staff = _s.Staves(st)
            Dim mine As New List(Of PageShape), keep = _out
            _out = mine
            Notes(st, first, n, plans, starts, stretch, right)
            _out = keep
            ' two staves keep a distance that depends on what sticks out between them
            If st > 0 Then
                Dim up = Math.Min(0, mine.Select(Function(s) TopOf(s)).DefaultIfEmpty(0).Min())
                y = Math.Max(y + 4 * _sp + 5 * _sp, _out.Max(Function(s) BottomOf(s)) + 1.2 * _sp - up)
            Else
                highest = Math.Min(-_sp, mine.Select(Function(s) TopOf(s)).DefaultIfEmpty(0).Min())
            End If
            tops.Add(y)
            For Each s In mine
                For i = 1 To s.P.Length - 1 Step 2 : s.P(i) += y : Next
            Next
            _out.AddRange(mine)
            For i = 0 To 4 : Line(x0, y + i * _sp, right, y + i * _sp, 0.12) : Next
            Clef(staff.Clef, x0 + (If(_s.Staves.Count > 1, 0.4, 0) + 0.5) * _sp, y, first = 0)
        Next
        ' bar lines through all staves
        Dim low = tops.Last() + 4 * _sp
        If _s.Staves.Count > 1 Then
            Line(x0, 0, x0, low, 0.16)
            Dim size = low / (4 * _sp)
            _out.Add(New PageShape With {.Kind = ShapeKind.Glyph, .Name = "brace", .P = {x0 - 0.35 * size * _sp - 0.2 * _sp, low}, .Size = low / 4})
        End If
        For b = 0 To n - 1
            Dim xb = If(b + 1 < n, starts(b + 1), right) - If(b + 1 < n, 0.9 * _sp, 0)
            If first + b = _s.Staves(0).Bars.Count - 1 Then
                Line(xb - 0.75 * _sp, 0, xb - 0.75 * _sp, low, 0.16)
                Line(xb - 0.2 * _sp, 0, xb - 0.2 * _sp, low, 0.5)
            Else
                Line(xb, 0, xb, low, 0.16)
            End If
        Next
        ' number of the first bar, chord names above, words below
        If first > 0 Then Say((first + 1).ToString(), x0, -2.6 * _sp, 1.3, 0, False, 1)
        If _s.Chords.Count > 0 Then
            Dim yc = highest - 2.9 * _sp
            For b = 0 To n - 1
                Dim bar = first + b
                For Each c In _s.Chords.Where(Function(q) q.Slot \ 16 = bar)
                    Say(c.Name, starts(b) + PlaceOf(plans(first + b), c.Slot Mod 16, stretch) * _sp, yc, ChordSize, 0, True, 2)
                Next
            Next
        End If
        Dim bottom = _out.Max(Function(s) BottomOf(s))
        If _s.Staves(0).Bars.Any(Function(q) q.Any(Function(c) c.Word <> "")) Then
            Dim yw = Math.Max(low + 1.6 * _sp, bottom + 0.4 * _sp)
            For b = 0 To n - 1
                For Each c In _s.Staves(0).Bars(first + b).Where(Function(q) q.Word <> "")
                    Say(c.Word, starts(b) + (PlaceOf(plans(first + b), c.Start, stretch) + 0.6) * _sp, yw, LyricSize, 1)
                Next
            Next
            bottom = yw + LyricSize * 1.3 * _sp
        End If
        Return bottom
    End Function

    Private Shared Function PlaceOf(p As BarPlan, slot As Integer, stretch As Double) As Double
        Dim x = 0.0
        For i = 0 To p.Slots.Count - 2
            If p.Slots(i) >= slot Then Exit For
            x += p.Gaps(i) * stretch
        Next
        Return x
    End Function

    ''' <summary>The place (C4 = 28) that lies on the middle line.</summary>
    Private Shared Function MiddleOf(clef As String) As Integer
        Return If(clef.StartsWith("f"), 22, 34)
    End Function

    Private Sub Clef(name As String, x As Double, y As Double, withTime As Boolean)
        Dim treble = Not name.StartsWith("f")
        Glyph(name, x, y + If(name = "perc", 2, If(treble, 3, 1)) * _sp)
        x += 3.1 * _sp
        If _s.Fifths <> 0 Then
            Dim places = If(_s.Fifths > 0, {38, 35, 39, 36, 33, 37, 34}, {34, 37, 33, 36, 32, 35, 31})
            For i = 0 To Math.Abs(_s.Fifths) - 1
                Dim place = places(i) - If(treble, 0, 2)          ' the same picture, one line lower
                Glyph(If(_s.Fifths > 0, "sharp", "flat"), x, y + (2 - (place - 34) / 2) * _sp)
                x += 0.95 * _sp
            Next
            x += 0.6 * _sp
        End If
        If withTime Then
            Glyph("t4", x + 0.2 * _sp, y + _sp)
            Glyph("t4", x + 0.2 * _sp, y + 3 * _sp)
        End If
    End Sub

    Private Class Spot
        Public Cell As ScoreCell
        Public X As Double
        Public Places As List(Of Integer)
        Public Up As Boolean
        Public StemX As Double
        Public ReadOnly Property Beamed As Boolean
            Get
                Return Not Cell.IsRest AndAlso Cell.Length <= 3
            End Get
        End Property
    End Class

    Private Sub Notes(st As Integer, first As Integer, n As Integer, plans As List(Of BarPlan), starts As List(Of Double), stretch As Double, right As Double)
        Dim staff = _s.Staves(st), middle = MiddleOf(staff.Clef), octave = If(staff.Clef.EndsWith("8"c), 12, 0)
        Dim yOf = Function(place As Double) (2 - (place - middle) / 2) * _sp
        For b = 0 To n - 1
            Dim plan_ = plans(first + b), signs As New Dictionary(Of Integer, Integer), spots As New List(Of Spot)
            Dim cells = staff.Bars(first + b)
            For Each c In cells
                Dim x = starts(b) + PlaceOf(plan_, c.Start, stretch) * _sp
                If c.IsRest Then
                    If c.Length = 16 Then x = starts(b) + (plan_.Width * stretch / 2 - 0.9) * _sp
                    Glyph(If(c.Length = 16, "r1", If(c.Length = 8, "r2", If(c.Length = 4, "r4", If(c.Length = 2, "r8", "r16")))), x, If(c.Length = 16, 1, 2) * _sp)
                    spots.Add(New Spot With {.Cell = c, .X = x})
                    Continue For
                End If
                Dim s As New Spot With {.Cell = c, .X = x, .Places = New List(Of Integer)}
                Dim marks As New List(Of (Place As Integer, Sign As String))
                For Each p In c.Pitches
                    Dim place As Integer
                    If _s.IsDrums Then
                        place = ScoreMaker.DrumPlace(p).Place
                    Else
                        Dim w = ScoreMaker.Spell(p + octave, _s.Fifths, _s.Minor)
                        place = w.Place
                        Dim valid = 0
                        If Not signs.TryGetValue(place, valid) Then valid = ScoreMaker.InKey(((place Mod 7) + 7) Mod 7, _s.Fifths)
                        If w.Alter <> valid AndAlso Not c.TieIn Then
                            marks.Add((place, If(w.Alter > 0, "sharp", If(w.Alter < 0, "flat", "natural"))))
                            signs(place) = w.Alter
                        End If
                    End If
                    If Not s.Places.Contains(place) Then s.Places.Add(place)
                Next
                s.Places.Sort()
                ' signs next to each other when they would touch
                Dim columns As New List(Of Integer)
                For Each m In marks.OrderByDescending(Function(q) q.Place)
                    Dim col = 0
                    While col < columns.Count AndAlso columns(col) - m.Place < 6 : col += 1 : End While
                    If col = columns.Count Then columns.Add(m.Place) Else columns(col) = m.Place
                    Glyph(m.Sign, x - (1.15 + col * 0.95) * _sp, yOf(m.Place))
                Next
                spots.Add(s)
            Next
            For Each g In Groups(spots)
                Draw(st, g, middle, yOf, octave)
            Next
        Next
        ' what is still held at the end of the line
        For Each k In _open.Keys.Where(Function(q) q.Staff = st).ToList()
            Dim o = _open(k)
            Tie(o.X, right - 0.2 * _sp, o.Y, o.Up)
            _open(k) = (-1, o.Y, o.Up)
        Next
    End Sub

    ''' <summary>Notes under one beam: eighths and shorter within a beat, and four eighths in half a bar.</summary>
    Private Shared Function Groups(spots As List(Of Spot)) As List(Of List(Of Spot))
        Dim res As New List(Of List(Of Spot)), wide(1) As Boolean
        For half = 0 To 1
            Dim h = half
            Dim inside = spots.Where(Function(s) s.Cell.Start \ 8 = h).ToList()
            wide(half) = inside.Count > 0 AndAlso inside.All(Function(s) s.Beamed AndAlso s.Cell.Length = 2 AndAlso s.Cell.Start Mod 2 = 0)
        Next
        Dim last = -1
        For Each s In spots
            Dim beat = If(wide(s.Cell.Start \ 8), 100 + s.Cell.Start \ 8, s.Cell.Start \ 4)
            If s.Beamed AndAlso beat = last AndAlso res.Last().Last().Beamed Then res.Last().Add(s) Else res.Add(New List(Of Spot) From {s})
            last = beat
        Next
        Return res
    End Function

    Private Sub Draw(st As Integer, g As List(Of Spot), middle As Integer, yOf As Func(Of Double, Double), octave As Integer)
        If g(0).Cell.IsRest Then Return
        ' stems go towards the middle of the staff
        Dim far = g.SelectMany(Function(s) {s.Places.First() - middle, s.Places.Last() - middle}).OrderByDescending(Function(v) Math.Abs(v)).First()
        Dim up = far < 0 OrElse _s.IsDrums
        For Each s In g
            s.Up = up
            Dim c = s.Cell, headName = If(c.Length >= 16, "whole", If(c.Length >= 8, "half", "head")), w = Widths(headName)
            s.StemX = If(up, s.X + (w - 0.06) * _sp, s.X + 0.06 * _sp)
            ' two neighbours can't sit on the same side of the stem
            Dim order = If(up, s.Places, s.Places.AsEnumerable().Reverse().ToList()), before = Integer.MinValue, aside = False
            For Each place In order
                aside = before <> Integer.MinValue AndAlso Math.Abs(place - before) = 1 AndAlso Not aside
                before = place
                Dim cross = _s.IsDrums AndAlso place >= 39, x = s.X + If(aside, If(up, w - 0.1, 0.1 - w), 0) * _sp
                Glyph(If(cross, "cross", headName), x, yOf(place))
                Dim line_ = middle + 6
                While line_ <= place : Line(x - 0.4 * _sp, yOf(line_), x + (w + 0.4) * _sp, yOf(line_), 0.16) : line_ += 2 : End While
                line_ = middle - 6
                While line_ >= place : Line(x - 0.4 * _sp, yOf(line_), x + (w + 0.4) * _sp, yOf(line_), 0.16) : line_ -= 2 : End While
                If c.Length Mod 3 = 0 Then Glyph("dot", s.X + (w + If(s.Places.Count > 1, 0.9, 0.45)) * _sp, yOf(If((place - middle) Mod 2 = 0, place + 1, place)))
            Next
            Ties(st, s, middle, yOf, octave, w)
        Next
        If g(0).Cell.Length >= 16 Then Return
        Dim dir_ = If(up, -1, 1)
        ' where a stem would end by itself; far away notes reach the middle line
        Dim ends = g.Select(Function(s)
                                Dim tip = yOf(If(up, s.Places.Last(), s.Places.First())) + dir_ * 3.5 * _sp
                                Return If(up, Math.Min(tip, yOf(middle)), Math.Max(tip, yOf(middle)))
                            End Function).ToArray()
        Dim foot = Function(s As Spot) yOf(If(up, s.Places.First(), s.Places.Last())) + If(_s.IsDrums, 0, dir_ * 0.15 * _sp)
        If g.Count = 1 Then
            Line(g(0).StemX, foot(g(0)), g(0).StemX, ends(0), 0.12)
            If g(0).Cell.Length <= 3 Then Glyph(If(g(0).Cell.Length = 1, "f16", "f8") & If(up, "u", "d"), g(0).StemX - 0.06 * _sp, ends(0))
            Return
        End If
        ' the beam: a gentle slope that leaves every stem long enough
        Dim xa = g.First().StemX, xb = g.Last().StemX
        Dim slope = Math.Clamp(ends.Last() - ends.First(), -_sp, _sp) / (xb - xa)
        Dim offset = Enumerable.Range(0, g.Count).Select(Function(i) ends(i) - slope * (g(i).StemX - xa))
        Dim y0 = If(up, offset.Min(), offset.Max())
        Dim sixteenths = g.Any(Function(s) s.Cell.Length = 1)
        ' two beams need a little more stem; the notes in between keep at least two and a half spaces
        If sixteenths Then y0 += dir_ * 0.3 * _sp
        Dim beam = Function(x As Double) y0 + slope * (x - xa)
        For Each s In g : Line(s.StemX, foot(s), s.StemX, beam(s.StemX), 0.12) : Next
        Dim bar = Sub(x1 As Double, x2 As Double, level As Integer)
                      Dim d = -dir_ * level * 0.75 * _sp, t = -dir_ * 0.5 * _sp
                      _out.Add(New PageShape With {.Kind = ShapeKind.Area, .P = {x1, beam(x1) + d, x2, beam(x2) + d, x2, beam(x2) + d + t, x1, beam(x1) + d + t}})
                  End Sub
        bar(xa - 0.06 * _sp, xb + 0.06 * _sp, 0)
        Dim i2 = 0
        While i2 < g.Count
            If g(i2).Cell.Length <> 1 Then i2 += 1 : Continue While
            Dim j = i2
            While j + 1 < g.Count AndAlso g(j + 1).Cell.Length = 1 : j += 1 : End While
            If j > i2 Then
                bar(g(i2).StemX - 0.06 * _sp, g(j).StemX + 0.06 * _sp, 1)
            ElseIf i2 = 0 Then
                bar(g(0).StemX - 0.06 * _sp, g(0).StemX + 1.1 * _sp, 1)
            Else
                bar(g(i2).StemX - 1.1 * _sp, g(i2).StemX + 0.06 * _sp, 1)
            End If
            i2 = j + 1
        End While
    End Sub

    Private Sub Ties(st As Integer, s As Spot, middle As Integer, yOf As Func(Of Double, Double), octave As Integer, w As Double)
        Dim c = s.Cell
        For i = 0 To c.Pitches.Count - 1
            Dim p = c.Pitches(i), k = (st, p)
            Dim place = If(_s.IsDrums, ScoreMaker.DrumPlace(p).Place, ScoreMaker.Spell(p + octave, _s.Fifths, _s.Minor).Place)
            Dim o As (X As Double, Y As Double, Up As Boolean) = Nothing
            If c.TieIn AndAlso _open.TryGetValue(k, o) Then Tie(If(o.X < 0, s.X - 2.2 * _sp, o.X), s.X - 0.05 * _sp, yOf(place), o.Up)
            _open.Remove(k)
            ' in a chord the upper half bends up, the lower half down
            Dim bow = If(c.Pitches.Count = 1, Not s.Up, i >= c.Pitches.Count / 2)
            If c.TieOut Then _open(k) = (s.X + (w + 0.05) * _sp, yOf(place), bow)
        Next
    End Sub

    Private Sub Tie(x1 As Double, x2 As Double, y As Double, up As Boolean)
        If x2 - x1 < 0.6 * _sp Then Return
        Dim d = If(up, -1, 1), h = Math.Min(1.1, 0.45 + (x2 - x1) / _sp * 0.06) * _sp
        _out.Add(New PageShape With {.Kind = ShapeKind.Arc, .P = {x1, y + d * 0.55 * _sp, x1 + (x2 - x1) * 0.3, y + d * (0.55 * _sp + h), x2 - (x2 - x1) * 0.3, y + d * (0.55 * _sp + h), x2, y + d * 0.55 * _sp}, .Size = 0.2 * _sp * d})
    End Sub
End Class
