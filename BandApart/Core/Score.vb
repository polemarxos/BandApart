Imports System.Globalization
Imports System.IO
Imports System.Text

''' <summary>One note that was heard: seconds, MIDI number, 0–1.</summary>
Public Class NoteEvent
    Public Property Start As Double
    Public Property Finish As Double
    Public Property Pitch As Integer
    Public Property Strength As Double = 0.7
End Class

''' <summary>A chord, a single note or a rest in a bar. Times are counted in sixteenths.</summary>
Public Class ScoreCell
    Public Property Start As Integer            ' from the beginning of the bar
    Public Property Length As Integer
    Public Property Pitches As New List(Of Integer)
    ''' <summary>The notes go on in the next cell / come from the one before.</summary>
    Public Property TieOut As Boolean
    Public Property TieIn As Boolean
    Public Property Word As String = ""
    Public Property Strength As Double = 0.7
    Public ReadOnly Property IsRest As Boolean
        Get
            Return Pitches.Count = 0
        End Get
    End Property
End Class

Public Class ScoreStaff
    ''' <summary>gclef, gclef8, fclef, fclef8 or perc. The ones with 8 sound an octave lower than written.</summary>
    Public Property Clef As String = "gclef"
    Public Property Bars As New List(Of List(Of ScoreCell))
End Class

Public Class Score
    Public Property Title As String = ""
    Public Property Info As String = ""
    Public Property Instrument As String = ""
    ''' <summary>General MIDI number of the sound.</summary>
    Public Property Sound As Integer
    ''' <summary>−6..6: flats or sharps at the beginning of every line.</summary>
    Public Property Fifths As Integer
    Public Property Minor As Boolean
    Public Property Bpm As Double
    Public Property Staves As New List(Of ScoreStaff)
    ''' <summary>Chord names with their place in sixteenths from the first bar.</summary>
    Public Property Chords As New List(Of (Slot As Integer, Name As String))
    Public ReadOnly Property IsDrums As Boolean
        Get
            Return Staves.Count > 0 AndAlso Staves(0).Clef = "perc"
        End Get
    End Property
End Class

''' <summary>Beats of the song as a ruler: seconds to sixteenths and back.</summary>
Public Class BeatGrid
    Private ReadOnly _beats As List(Of Double)
    ''' <summary>The beat (0–3) that begins the first whole bar.</summary>
    Public ReadOnly Property First As Integer

    Public Sub New(a As SongAnalysis)
        _beats = a.Beats.ToList()
        If _beats.Count < 2 Then
            Dim beat = If(a.Bpm > 0, 60 / a.Bpm, 0.5)
            _beats = Enumerable.Range(0, 2).Select(Function(i) i * beat).ToList()
            Return
        End If
        ' bars begin where the parts of the song and most chords begin
        Dim votes(3) As Double
        For Each p In a.Parts.Skip(1) : votes(Near(p.Start) Mod 4) += 4 : Next
        For Each c In a.Chords : votes(Near(c.Start) Mod 4) += 1 : Next
        First = Array.IndexOf(votes, votes.Max())
    End Sub

    Private Function Near(t As Double) As Integer
        Dim i = _beats.FindIndex(Function(b) b >= t)
        If i < 0 Then Return _beats.Count - 1
        If i > 0 AndAlso t - _beats(i - 1) < _beats(i) - t Then i -= 1
        Return i
    End Function

    ''' <summary>Beats from the first bar; before the first and after the last beat it goes on evenly.</summary>
    Public Function BeatAt(t As Double) As Double
        Dim n = _beats.Count, i = _beats.BinarySearch(t)
        If i < 0 Then i = Not i
        i = Math.Clamp(i, 1, n - 1)
        Return i - 1 + (t - _beats(i - 1)) / Math.Max(0.01, _beats(i) - _beats(i - 1)) - First
    End Function

    Public Function TimeAt(beat As Double) As Double
        Dim n = _beats.Count, x = beat + First, i = Math.Clamp(CInt(Math.Floor(x)), 0, n - 2)
        Return _beats(i) + (x - i) * (_beats(i + 1) - _beats(i))
    End Function
End Class

Public Module ScoreMaker
    ''' <summary>
    ''' Puts notes on staves. finest: 1 = sixteenths, 2 = eighths. The times are rounded to that; every staff has one voice, so a
    ''' note ends at the latest when the next one begins.
    ''' </summary>
    Public Function Build(song As Song, track As Integer, notes As List(Of NoteEvent), finest As Integer, semitones As Integer, withChords As Boolean) As Score
        Dim a = song.Analysis, grid As New BeatGrid(a), key = Analyzer.Transpose(a.Key, semitones)
        Dim s As New Score With {.Title = song.Display(), .Instrument = NameOf_(song, track), .Bpm = a.Bpm, .Sound = SoundOf(track)}
        s.Fifths = FifthsOf(key)
        s.Minor = key.EndsWith("m"c)
        Dim drums = IsDrum(track)
        If drums Then s.Fifths = 0
        Dim shift = If(drums, 0, semitones)
        Dim all = notes.OrderBy(Function(n) n.Start).ToList()
        Dim slotOf = Function(t As Double) CInt(Math.Round(grid.BeatAt(t) * 4 / finest)) * finest
        ' whole bars from just before the first note or word to just after the last
        Dim firstBar = 0, lastBar = 0
        If all.Count > 0 Then
            firstBar = Math.Min(0, FloorDiv(slotOf(all(0).Start), 16))
            lastBar = Math.Max(0, FloorDiv(all.Max(Function(n) Math.Max(slotOf(n.Start), slotOf(n.Finish) - 1)), 16))
        End If
        Dim base = firstBar * 16
        For Each part In Clefs(track, all, shift)
            Dim mine = all.Where(Function(n) n.Pitch + shift >= part.Low AndAlso n.Pitch + shift < part.High).ToList()
            Dim staff As New ScoreStaff With {.Clef = part.Clef}
            For i = firstBar To lastBar : staff.Bars.Add(New List(Of ScoreCell)) : Next
            Fill(staff, mine.Select(Function(n) (From:=slotOf(n.Start) - base, UpTo:=slotOf(n.Finish) - base, Pitch:=n.Pitch + shift, n.Strength)).ToList(), finest)
            s.Staves.Add(staff)
        Next
        If track = StemKind.Vocals Then AddWords(s.Staves(0), song.Lyrics, Function(t) grid.BeatAt(t) * 4 - base)
        If withChords Then
            Dim last = ""
            For Each c In Analyzer.Shown(a, semitones, True)
                Dim at = CInt(Math.Round(grid.BeatAt(c.Start))) * 4 - base
                If at < 0 OrElse at >= s.Staves(0).Bars.Count * 16 OrElse c.Name = "" OrElse c.Name = last Then Continue For
                If s.Chords.Count > 0 AndAlso s.Chords.Last().Slot = at Then s.Chords.RemoveAt(s.Chords.Count - 1)
                s.Chords.Add((at, c.Name))
                last = c.Name
            Next
        End If
        Return s
    End Function

    ''' <summary>The drums are written as one instrument, also when they are split.</summary>
    Public Function NameOf_(song As Song, track As Integer) As String
        Return If(track = StemKind.Drums, Lang.T("Ντραμς", "Drums"), song.TrackName(track))
    End Function

    Public Function IsDrum(track As Integer) As Boolean
        Return track = StemKind.Drums OrElse track = Stems.Snare OrElse track = Stems.Toms OrElse track = Stems.Cymbals
    End Function

    Public Function SoundOf(track As Integer) As Integer
        Select Case track
            Case StemKind.Bass : Return 33
            Case StemKind.Guitar : Return 25
            Case StemKind.Piano : Return 0
            Case StemKind.Other : Return 48
            Case Else : Return 73               ' a flute sings the melody better than the choir sounds
        End Select
    End Function

    ''' <summary>Flats (−) or sharps (+) of a key; Am has those of C.</summary>
    Public Function FifthsOf(key As String) As Integer
        Dim major = Analyzer.MajorOf(key)
        If major < 0 Then Return 0
        Dim f = major * 7 Mod 12
        Return If(f > 6, f - 12, f)
    End Function

    Private Function FloorDiv(a As Integer, b As Integer) As Integer
        Return CInt(Math.Floor(a / b))
    End Function

    Private Function Clefs(track As Integer, notes As List(Of NoteEvent), shift As Integer) As List(Of (Clef As String, Low As Integer, High As Integer))
        Dim one = Function(clef As String) New List(Of (Clef As String, Low As Integer, High As Integer)) From {(clef, -100, 300)}
        If IsDrum(track) Then Return one("perc")
        If track = StemKind.Bass Then Return one("fclef8")
        If track = StemKind.Guitar Then Return one("gclef8")
        Dim sorted = notes.Select(Function(n) n.Pitch + shift).OrderBy(Function(p) p).ToList()
        Dim middle = If(sorted.Count = 0, 67, sorted(sorted.Count \ 2))
        If track = StemKind.Vocals OrElse track = Stems.Backing OrElse track = Stems.Recording Then Return one(If(middle < 58, "gclef8", "gclef"))
        If track <> StemKind.Piano AndAlso (sorted.Count = 0 OrElse sorted(sorted.Count \ 20) >= 55) Then Return one("gclef")
        Return New List(Of (Clef As String, Low As Integer, High As Integer)) From {("gclef", 60, 300), ("fclef", -100, 60)}
    End Function

    Private Sub Fill(staff As ScoreStaff, notes As List(Of (From As Integer, UpTo As Integer, Pitch As Integer, Strength As Double)), finest As Integer)
        Dim total = staff.Bars.Count * 16
        Dim groups = notes.Where(Function(n) n.From < total).GroupBy(Function(n) Math.Max(0, n.From)).OrderBy(Function(g) g.Key).ToList()
        Dim at = 0
        For i = 0 To groups.Count - 1
            Dim from = groups(i).Key, nextOne = If(i + 1 < groups.Count, groups(i + 1).Key, total)
            Rest(staff, at, from)
            Dim ends = groups(i).Select(Function(n) Math.Max(n.UpTo, from + finest)).OrderBy(Function(v) v).ToList()
            Dim length = Math.Min(ends(ends.Count \ 2), nextOne) - from
            ' a tiny gap before the next note is how people play, not a rest
            Dim gap = nextOne - from - length
            If gap > 0 AndAlso (gap < 2 OrElse gap * 2 <= length) AndAlso i + 1 < groups.Count Then length = nextOne - from
            ' where exactly a note is let go does not matter: it ends on an eighth, and not a sixteenth before a beat
            If length < nextOne - from AndAlso length > 1 AndAlso (from + length) Mod 2 = 1 Then length += If((from + length) Mod 4 = 3 OrElse length = 2, 1, -1)
            Dim pitches = groups(i).Select(Function(n) n.Pitch).Distinct().OrderBy(Function(p) p).ToList()
            Dim strong = groups(i).Average(Function(n) n.Strength), pos = from, left = length, first = True
            While left > 0
                Dim inBar = Math.Min(left, 16 - pos Mod 16)
                For Each piece In Pieces(pos Mod 16, inBar, False)
                    left -= piece
                    staff.Bars(pos \ 16).Add(New ScoreCell With {.Start = pos Mod 16, .Length = piece, .Pitches = pitches.ToList(), .TieIn = Not first, .TieOut = left > 0, .Strength = strong})
                    first = False
                    pos += piece
                Next
            End While
            at = pos
        Next
        Rest(staff, at, total)
    End Sub

    Private Sub Rest(staff As ScoreStaff, from As Integer, upTo As Integer)
        While from < upTo
            Dim inBar = Math.Min(upTo - from, 16 - from Mod 16)
            For Each piece In Pieces(from Mod 16, inBar, True)
                staff.Bars(from \ 16).Add(New ScoreCell With {.Start = from Mod 16, .Length = piece})
                from += piece
            Next
        End While
    End Sub

    ''' <summary>Cuts a length into values that can be written, so that the beats stay visible.</summary>
    Public Function Pieces(pos As Integer, length As Integer, isRest As Boolean) As List(Of Integer)
        Dim res As New List(Of Integer)
        While length > 0
            Dim best = 1
            For Each v In {16, 12, 8, 6, 4, 3, 2}
                If v > length Then Continue For
                Dim fits As Boolean
                Select Case v
                    Case 16 : fits = pos = 0
                    Case 12 : fits = Not isRest AndAlso (pos = 0 OrElse pos = 4)
                    Case 8 : fits = pos Mod 8 = 0 OrElse (pos = 4 AndAlso Not isRest)
                    Case 6 : fits = Not isRest AndAlso (pos Mod 8 = 0 OrElse pos Mod 8 = 2)
                    Case 4 : fits = pos Mod 4 = 0 OrElse (pos Mod 8 = 2 AndAlso Not isRest)
                    Case 3 : fits = Not isRest AndAlso pos Mod 4 <= 1
                    Case 2 : fits = pos Mod 2 = 0 OrElse (pos Mod 4 = 1 AndAlso Not isRest)
                End Select
                If fits Then best = v : Exit For
            Next
            res.Add(best)
            pos += best
            length -= best
        End While
        Return res
    End Function

    ''' <summary>Every word goes under the note that begins next to it.</summary>
    Private Sub AddWords(staff As ScoreStaff, lyrics As List(Of LyricLine), slot As Func(Of Double, Double))
        Dim cells = staff.Bars.SelectMany(Function(b, i) b.Where(Function(c) Not c.IsRest AndAlso Not c.TieIn).Select(Function(c) (At:=i * 16 + c.Start, Cell:=c))).ToList()
        If cells.Count = 0 Then Return
        Dim k = 0
        For Each w In lyrics.SelectMany(Function(l) l.Words)
            Dim t = slot(w.Start)
            While k + 1 < cells.Count AndAlso Math.Abs(cells(k + 1).At - t) <= Math.Abs(cells(k).At - t) : k += 1 : End While
            ' two words on one note only when there is no free one next to it
            Dim target = k
            If cells(k).Cell.Word <> "" AndAlso k + 1 < cells.Count AndAlso cells(k + 1).At - t < 3 Then target = k + 1
            If Math.Abs(cells(target).At - t) > 8 Then Continue For
            cells(target).Cell.Word = (cells(target).Cell.Word & " " & w.Text.Trim()).Trim()
            k = target
        Next
    End Sub

    ' ---------- names of the notes ----------

    ''' <summary>
    ''' How a note is written in a key: Place counts lines and spaces (C4 = 28, D4 = 29 …), Alter is −1 for a flat, 1 for a sharp.
    ''' </summary>
    Public Function Spell(pitch As Integer, fifths As Integer, minor As Boolean) As (Place As Integer, Alter As Integer)
        Dim pc = ((pitch Mod 12) + 12) Mod 12
        ' the notes in the order F C G D A E B F# …; twelve neighbours around the key have every note once
        Dim low = Math.Min(If(minor, fifths - 3, fifths - 4), 1)
        For p = low To low + 11
            If ((p * 7) Mod 12 + 12) Mod 12 <> pc Then Continue For
            Dim letter = {3, 0, 4, 1, 5, 2, 6}(((p + 1) Mod 7 + 7) Mod 7), alter = CInt(Math.Floor((p + 1) / 7))
            Dim octave = CInt(Math.Floor((pitch - alter) / 12)) - 1
            Return (octave * 7 + letter, alter)
        Next
        Return (28, 0)
    End Function

    ''' <summary>−1, 0 or 1 for a letter (C = 0 … B = 6) by the signs at the beginning of the line.</summary>
    Public Function InKey(letter As Integer, fifths As Integer) As Integer
        If fifths > 0 Then Return If(Array.IndexOf({3, 0, 4, 1, 5, 2, 6}, letter) < fifths, 1, 0)
        If fifths < 0 Then Return If(Array.IndexOf({6, 2, 5, 1, 4, 0, 3}, letter) < -fifths, -1, 0)
        Return 0
    End Function

    ''' <summary>Line or space of a drum, and whether its head is a cross.</summary>
    Public Function DrumPlace(pitch As Integer) As (Place As Integer, Cross As Boolean)
        Select Case pitch
            Case 36 : Return (31, False)
            Case 38 : Return (35, False)
            Case 45 : Return (36, False)
            Case Else : Return (39, True)
        End Select
    End Function
End Module

''' <summary>Files for other music programs.</summary>
Public Module ScoreFiles
    Private Const Ticks As Integer = 480

    ''' <summary>
    ''' A MIDI file that runs exactly along with the song: the tempo follows its beats. tidy = notes on the grid, otherwise as played.
    ''' </summary>
    Public Sub WriteMidi(target As String, song As Song, parts As List(Of (Track As Integer, Notes As List(Of NoteEvent))), tidy As Boolean, finest As Integer, semitones As Integer)
        Dim grid As New BeatGrid(song.Analysis)
        ' beats from second 0 to the first whole bar; that short bar takes up what is left
        Dim lead = CInt(Math.Max(0, Math.Round(-grid.BeatAt(0))))
        If lead = 0 AndAlso grid.TimeAt(0) > 0.001 Then lead = 1
        Dim last = CInt(Math.Ceiling(Math.Max(1, grid.BeatAt(song.Seconds))))
        Dim time = Function(beat As Integer) If(beat <= -lead, 0.0, grid.TimeAt(beat))
        ' seconds to ticks along the same line, first beat included
        Dim tickOf = Function(t As Double, snap As Boolean) As Integer
                         Dim b = grid.BeatAt(t)
                         If b < -lead + 1 AndAlso lead > 0 Then
                             Dim e = time(-lead + 1)
                             b = -lead + If(e > 0.001, Math.Max(0, t) / e, 0)
                         End If
                         If snap Then b = Math.Round(b * 4 / finest) * finest / 4
                         Return CInt(Math.Max(0, (b + lead) * Ticks))
                     End Function
        Dim tracks As New List(Of Byte())
        Dim events As New List(Of (At As Integer, Order As Integer, Data As Byte()))
        events.Add((0, 0, Text_(3, song.Display())))
        If lead Mod 4 <> 0 Then events.Add((0, 1, New Byte() {&HFF, &H58, 4, CByte(lead Mod 4), 2, 24, 8}))
        events.Add(((lead Mod 4) * Ticks, 1, New Byte() {&HFF, &H58, 4, 4, 2, 24, 8}))
        Dim key = Analyzer.Transpose(song.Analysis.Key, semitones)
        events.Add((0, 1, New Byte() {&HFF, &H59, 2, CByte(ScoreMaker.FifthsOf(key) And &HFF), CByte(If(key.EndsWith("m"c), 1, 0))}))
        For b = -lead To last
            Dim micro = CInt(Math.Clamp((time(b + 1) - time(b)) * 1000000, 1000, 8000000))
            events.Add(((b + lead) * Ticks, 2, New Byte() {&HFF, &H51, 3, CByte(micro >> 16), CByte((micro >> 8) And &HFF), CByte(micro And &HFF)}))
        Next
        tracks.Add(Pack(events))
        Dim channel = 0
        For Each p In parts
            events = New List(Of (At As Integer, Order As Integer, Data As Byte()))
            Dim drums = ScoreMaker.IsDrum(p.Track), ch = If(drums, 9, channel)
            If Not drums Then channel += 1 : If channel = 9 Then channel = 10
            events.Add((0, 0, Text_(3, ScoreMaker.NameOf_(song, p.Track))))
            If Not drums Then events.Add((0, 1, New Byte() {CByte(&HC0 Or ch), CByte(ScoreMaker.SoundOf(p.Track))}))
            Dim free As New Dictionary(Of Integer, Integer)
            For Each n In p.Notes.OrderBy(Function(q) q.Start)
                Dim pitch = Math.Clamp(n.Pitch + If(drums, 0, semitones), 0, 127), on_ = tickOf(n.Start, tidy), off = Math.Max(on_ + If(tidy, Ticks * finest \ 4, 30), tickOf(n.Finish, tidy))
                ' the same key can't be pressed twice at once
                Dim until = 0
                If free.TryGetValue(pitch, until) AndAlso until > on_ Then Continue For
                Dim following = p.Notes.Where(Function(q) q.Pitch = n.Pitch AndAlso q.Start > n.Start + 0.01).Select(Function(q) tickOf(q.Start, tidy)).DefaultIfEmpty(Integer.MaxValue).Min()
                If following > on_ Then off = Math.Min(off, following)
                free(pitch) = off
                events.Add((on_, 3, New Byte() {CByte(&H90 Or ch), CByte(pitch), CByte(Math.Clamp(CInt(30 + n.Strength * 95), 1, 127))}))
                events.Add((off, 2, New Byte() {CByte(&H80 Or ch), CByte(pitch), 0}))
            Next
            If p.Track = StemKind.Vocals Then
                For Each w In song.Lyrics.SelectMany(Function(l) l.Words)
                    events.Add((tickOf(w.Start, tidy), 1, Text_(5, w.Text.Trim() & " ")))
                Next
            End If
            tracks.Add(Pack(events))
        Next
        Using f As New FileStream(target, FileMode.Create)
            Dim put = Sub(b As Byte()) f.Write(b, 0, b.Length)
            put(Encoding.ASCII.GetBytes("MThd")) : put(Big(6)) : put(New Byte() {0, 1, 0, CByte(tracks.Count), CByte(Ticks >> 8), CByte(Ticks And &HFF)})
            For Each part In tracks : put(Encoding.ASCII.GetBytes("MTrk")) : put(Big(part.Length)) : put(part) : Next
        End Using
    End Sub

    Private Function Text_(kind As Integer, text As String) As Byte()
        Dim b = Encoding.UTF8.GetBytes(text)
        Return New Byte() {&HFF, CByte(kind)}.Concat(Variable(b.Length)).Concat(b).ToArray()
    End Function

    Private Function Big(v As Integer) As Byte()
        Return {CByte((v >> 24) And &HFF), CByte((v >> 16) And &HFF), CByte((v >> 8) And &HFF), CByte(v And &HFF)}
    End Function

    Private Function Variable(v As Integer) As Byte()
        Dim res As New List(Of Byte) From {CByte(v And &H7F)}
        v >>= 7
        While v > 0
            res.Insert(0, CByte((v And &H7F) Or &H80))
            v >>= 7
        End While
        Return res.ToArray()
    End Function

    Private Function Pack(events As List(Of (At As Integer, Order As Integer, Data As Byte()))) As Byte()
        Using m As New MemoryStream
            Dim at = 0
            For Each e In events.OrderBy(Function(x) x.At).ThenBy(Function(x) x.Order)
                Dim d = Variable(e.At - at)
                m.Write(d, 0, d.Length)
                m.Write(e.Data, 0, e.Data.Length)
                at = e.At
            Next
            m.Write(New Byte() {0, &HFF, &H2F, 0}, 0, 4)
            Return m.ToArray()
        End Using
    End Function

    ''' <summary>MusicXML: opens in MuseScore and every other program for notes, where it can be corrected.</summary>
    Public Sub WriteMusicXml(target As String, s As Score)
        Dim b As New StringBuilder
        Dim put = Sub(line As String) b.Append(line).Append(vbLf)
        Dim esc = Function(t As String) System.Security.SecurityElement.Escape(t)
        put("<?xml version=""1.0"" encoding=""UTF-8""?>")
        put("<!DOCTYPE score-partwise PUBLIC ""-//Recordare//DTD MusicXML 3.1 Partwise//EN"" ""http://www.musicxml.org/dtds/partwise.dtd"">")
        put("<score-partwise version=""3.1""><work><work-title>" & esc(s.Title) & "</work-title></work>")
        put("<identification><encoding><software>BandApart</software></encoding></identification>")
        put("<part-list><score-part id=""P1""><part-name>" & esc(s.Instrument) & "</part-name>")
        If s.IsDrums Then
            For Each d In {36, 38, 42, 45} : put($"<score-instrument id=""P1-I{d}""><instrument-name>{d}</instrument-name></score-instrument>") : Next
            For Each d In {36, 38, 42, 45} : put($"<midi-instrument id=""P1-I{d}""><midi-channel>10</midi-channel><midi-unpitched>{d + 1}</midi-unpitched></midi-instrument>") : Next
        Else
            put($"<score-instrument id=""P1-I1""><instrument-name>{esc(s.Instrument)}</instrument-name></score-instrument><midi-instrument id=""P1-I1""><midi-channel>1</midi-channel><midi-program>{s.Sound + 1}</midi-program></midi-instrument>")
        End If
        put("</score-part></part-list><part id=""P1"">")
        For bar = 0 To s.Staves(0).Bars.Count - 1
            put($"<measure number=""{bar + 1}"">")
            If bar = 0 Then
                put($"<attributes><divisions>4</divisions><key><fifths>{s.Fifths}</fifths><mode>{If(s.Minor, "minor", "major")}</mode></key><time><beats>4</beats><beat-type>4</beat-type></time>" & If(s.Staves.Count > 1, $"<staves>{s.Staves.Count}</staves>", ""))
                For i = 0 To s.Staves.Count - 1
                    Dim c = s.Staves(i).Clef, number = If(s.Staves.Count > 1, $" number=""{i + 1}""", "")
                    put($"<clef{number}>" & If(c = "perc", "<sign>percussion</sign>", If(c.StartsWith("g"), "<sign>G</sign><line>2</line>", "<sign>F</sign><line>4</line>") & If(c.EndsWith("8"c), "<clef-octave-change>-1</clef-octave-change>", "")) & "</clef>")
                Next
                put("</attributes>")
                If s.Bpm > 0 Then put($"<direction placement=""above""><direction-type><metronome><beat-unit>quarter</beat-unit><per-minute>{CInt(s.Bpm)}</per-minute></metronome></direction-type><sound tempo=""{CInt(s.Bpm)}""/></direction>")
            End If
            Dim here = bar
            Dim names = s.Chords.Where(Function(c) c.Slot \ 16 = here).ToList()
            For i = 0 To s.Staves.Count - 1
                If i > 0 Then put("<backup><duration>16</duration></backup>")
                For Each one In s.Staves(i).Bars(bar)
                    Dim cell = one
                    If i = 0 Then
                        For Each c In names.Where(Function(q) q.Slot Mod 16 >= cell.Start AndAlso q.Slot Mod 16 < cell.Start + cell.Length)
                            put(Harmony(c.Name, c.Slot Mod 16 - cell.Start))
                        Next
                    End If
                    Dim value = $"<voice>{i * 4 + 1}</voice><type>{ {"", "16th", "eighth", "eighth", "quarter", "", "quarter", "", "half", "", "", "", "half", "", "", "", "whole"}(cell.Length)}</type>" & If(cell.Length = 3 OrElse cell.Length = 6 OrElse cell.Length = 12, "<dot/>", "")
                    Dim staffNo = If(s.Staves.Count > 1, $"<staff>{i + 1}</staff>", "")
                    If cell.IsRest Then
                        put($"<note><rest/><duration>{cell.Length}</duration>{value}{staffNo}</note>")
                        Continue For
                    End If
                    For k = 0 To cell.Pitches.Count - 1
                        Dim p = cell.Pitches(k), where = "", head = ""
                        If s.IsDrums Then
                            Dim d = ScoreMaker.DrumPlace(p)
                            where = $"<unpitched><display-step>{"CDEFGAB"(d.Place Mod 7)}</display-step><display-octave>{d.Place \ 7}</display-octave></unpitched>"
                            head = If(d.Cross, "<notehead>x</notehead>", "")
                        Else
                            Dim w = ScoreMaker.Spell(p, s.Fifths, s.Minor)
                            where = $"<pitch><step>{"CDEFGAB"(w.Place Mod 7)}</step>" & If(w.Alter <> 0, $"<alter>{w.Alter}</alter>", "") & $"<octave>{w.Place \ 7}</octave></pitch>"
                        End If
                        Dim tie = If(cell.TieIn, "<tie type=""stop""/>", "") & If(cell.TieOut, "<tie type=""start""/>", "")
                        Dim tied = If(tie = "", "", "<notations>" & tie.Replace("<tie ", "<tied ") & "</notations>")
                        put("<note>" & If(k > 0, "<chord/>", "") & where & $"<duration>{cell.Length}</duration>{tie}" & If(s.IsDrums, $"<instrument id=""P1-I{p}""/>", "") & value & head & staffNo & tied &
                            If(k = 0 AndAlso cell.Word <> "", "<lyric><syllabic>single</syllabic><text>" & esc(cell.Word) & "</text></lyric>", "") & "</note>")
                    Next
                Next
            Next
            put("</measure>")
        Next
        put("</part></score-partwise>")
        File.WriteAllText(target, b.ToString(), New UTF8Encoding(False))
    End Sub

    Private Function Harmony(name As String, offset As Integer) As String
        Dim part = Function(n As String, tag As String) $"<{tag}-step>{n(0)}</{tag}-step>" & If(n.Length > 1 AndAlso n(1) = "#"c, $"<{tag}-alter>1</{tag}-alter>", If(n.Length > 1 AndAlso n(1) = "b"c, $"<{tag}-alter>-1</{tag}-alter>", ""))
        Dim halves = name.Split("/"c), root = halves(0).Substring(0, If(halves(0).Length > 1 AndAlso "#b".Contains(halves(0)(1)), 2, 1)), rest = halves(0).Substring(root.Length)
        Dim kinds As New Dictionary(Of String, String) From {{"", "major"}, {"m", "minor"}, {"7", "dominant"}, {"maj7", "major-seventh"}, {"m7", "minor-seventh"}, {"sus2", "suspended-second"}, {"sus4", "suspended-fourth"},
            {"dim", "diminished"}, {"m7b5", "half-diminished"}, {"aug", "augmented"}, {"5", "power"}, {"6", "major-sixth"}, {"add9", "major"}}
        Dim kind = "major"
        kinds.TryGetValue(rest, kind)
        Return "<harmony><root>" & part(root, "root") & "</root><kind text=""" & rest & """>" & If(kind, "major") & "</kind>" & If(halves.Length > 1, "<bass>" & part(halves(1), "bass") & "</bass>", "") &
            If(rest = "add9", "<degree><degree-value>9</degree-value><degree-alter>0</degree-alter><degree-type>add</degree-type></degree>", "") & If(offset > 0, $"<offset>{offset}</offset>", "") & "</harmony>"
    End Function
End Module
