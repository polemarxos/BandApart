Imports System.IO
Imports System.Text.Json
Imports System.Threading

''' <summary>A selected part of some tracks, in frames.</summary>
Public Class Selection
    Public Property From As Long
    Public Property UpTo As Long
    Public Property Tracks As New List(Of Integer)

    Public ReadOnly Property Length As Long
        Get
            Return UpTo - From
        End Get
    End Property
End Class

''' <summary>What the sliders and the M / S buttons say. Part of the undo history, without touching any file.</summary>
Public Class SoundState
    Public Property Mix As New MixState
    Public Property Speed As Double = 1
    Public Property Pitch As Double

    Public Function Same(o As SoundState) As Boolean
        Return Speed = o.Speed AndAlso Pitch = o.Pitch AndAlso Mix.Volume.SequenceEqual(o.Mix.Volume) AndAlso Mix.Pan.SequenceEqual(o.Mix.Pan) AndAlso
               Mix.Mute.SequenceEqual(o.Mix.Mute) AndAlso Mix.Solo.SequenceEqual(o.Mix.Solo)
    End Function

    ''' <summary>What is different, for the undo button.</summary>
    Public Function Difference(o As SoundState, song As Song) As String
        If Speed <> o.Speed Then Return Lang.T("Ταχύτητα", "Speed")
        If Pitch <> o.Pitch Then Return Lang.T("Τόνος", "Pitch")
        For k = 0 To Stems.Tracks - 1
            Dim name = song.TrackName(k)
            If Mix.Volume(k) <> o.Mix.Volume(k) Then Return Lang.T("Ένταση · ", "Volume · ") & name
            If Mix.Pan(k) <> o.Mix.Pan(k) Then Return Lang.T("Αριστερά/δεξιά · ", "Left/right · ") & name
            If Mix.Mute(k) <> o.Mix.Mute(k) Then Return Lang.T("Σίγαση · ", "Mute · ") & name
            If Mix.Solo(k) <> o.Mix.Solo(k) Then Return "Solo · " & name
        Next
        Return ""
    End Function
End Class

''' <summary>
''' Cuts, pastes and changes the tracks of a song. Every change writes new files and leaves the old ones alone, so undo only
''' has to point back to them. The separated originals are never changed or removed.
''' </summary>
Public NotInheritable Class SongEditor
    Private Class Snapshot
        Public Name As String
        Public Files As List(Of String)
        Public Raw As String = "", Tuned As String = ""
        Public Extras As String() = {"", "", "", ""}
        Public Seconds As Double
        Public Analysis As String
        Public Lyrics As String
        ''' <summary>Set when only sliders or buttons were moved.</summary>
        Public Sound As SoundState
        Public At As Date
    End Class

    Public ReadOnly Song As Song
    Private ReadOnly _undo As New Stack(Of Snapshot)
    Private ReadOnly _redo As New Stack(Of Snapshot)
    ''' <summary>The sliders and buttons as they are now, as far as the history knows.</summary>
    Public Property Sound As New SoundState
    Private Const Joint As Integer = 220          ' 5 ms cross-fade where two parts meet

    Public Sub New(song As Song)
        Me.Song = song
        CleanUp()
    End Sub

    Public ReadOnly Property UndoName As String
        Get
            Return If(_undo.Count = 0, Nothing, _undo.Peek().Name)
        End Get
    End Property

    Public ReadOnly Property RedoName As String
        Get
            Return If(_redo.Count = 0, Nothing, _redo.Peek().Name)
        End Get
    End Property

    Public ReadOnly Property IsChanged As Boolean
        Get
            Return Not Song.Files.SequenceEqual(Song.Originals())
        End Get
    End Property

    ''' <summary>Removes the versions that nothing points to any more. The originals stay.</summary>
    Public Sub CleanUp()
        Dim keep = Song.Files.Concat(Song.Originals()).ToHashSet(StringComparer.OrdinalIgnoreCase)
        If Song.IsTuned() Then keep.Add(Song.RawTake)
        For Each s In _undo.Concat(_redo)
            keep.UnionWith(s.Files)
            If s.Tuned <> "" AndAlso s.Files.Contains(s.Tuned) Then keep.Add(s.Raw)
        Next
        For Each f In Directory.GetFiles(Song.Folder).Where(Function(n) n.EndsWith(".pcm") OrElse n.EndsWith(".pcm.peaks"))
            Dim name = Path.GetFileName(f)
            If name.EndsWith(".peaks") Then name = name.Substring(0, name.Length - 6)
            If keep.Contains(name) Then Continue For
            Try
                File.Delete(f)
            Catch ex As Exception
                Log.Write("Old version stays for now: " & name, ex)
            End Try
        Next
    End Sub

    Private Function Take(name As String) As Snapshot
        Return New Snapshot With {.Name = name, .Files = Song.Files.ToList(), .Raw = Song.RawTake, .Tuned = Song.TunedTake, .Extras = Song.ExtraIds, .Seconds = Song.Seconds, .Analysis = JsonSerializer.Serialize(Song.Analysis), .Lyrics = JsonSerializer.Serialize(Song.Lyrics)}
    End Function

    ''' <summary>The other side of a step, before it is undone or redone.</summary>
    Private Function Other(s As Snapshot) As Snapshot
        Return If(s.Sound Is Nothing, Take(s.Name), New Snapshot With {.Name = s.Name, .Files = Song.Files.ToList(), .Sound = Sound})
    End Function

    ''' <summary>True when the next undo (or redo) changes no audio file, so that the music can go on playing.</summary>
    Public Function KeepsFiles(redo As Boolean) As Boolean
        Dim steps = If(redo, _redo, _undo)
        Return steps.Count > 0 AndAlso (steps.Peek().Sound IsNot Nothing OrElse steps.Peek().Files.SequenceEqual(Song.Files))
    End Function

    Public Function IsSound(redo As Boolean) As Boolean
        Dim steps = If(redo, _redo, _undo)
        Return steps.Count > 0 AndAlso steps.Peek().Sound IsNot Nothing
    End Function

    ''' <summary>A slider or button was moved. Moves of the same one shortly after each other are one step.</summary>
    Public Sub NoteSound(now As SoundState)
        If now.Same(Sound) Then Return
        Dim name = now.Difference(Sound, Song)
        If _undo.Count > 0 AndAlso _redo.Count = 0 AndAlso _undo.Peek().Sound IsNot Nothing AndAlso _undo.Peek().Name = name AndAlso (Date.UtcNow - _undo.Peek().At).TotalSeconds < 1 Then
            _undo.Peek().At = Date.UtcNow
            If _undo.Peek().Sound.Same(now) Then _undo.Pop()          ' back where it began
        Else
            _undo.Push(New Snapshot With {.Name = name, .Files = Song.Files.ToList(), .Sound = Sound, .At = Date.UtcNow})
            _redo.Clear()
        End If
        Sound = now
    End Sub

    Public Sub SetLyrics(lines As List(Of LyricLine), name As String)
        Commit(name, Sub() Song.Lyrics = lines)
    End Sub

    Private Sub Restore(s As Snapshot)
        If s.Sound IsNot Nothing Then
            Sound = s.Sound
            Return
        End If
        Song.Files = s.Files.ToList()
        Song.RawTake = s.Raw : Song.TunedTake = s.Tuned
        Song.ExtraIds = s.Extras
        Song.Seconds = s.Seconds
        Song.Analysis = JsonSerializer.Deserialize(Of SongAnalysis)(s.Analysis)
        Song.Lyrics = JsonSerializer.Deserialize(Of List(Of LyricLine))(s.Lyrics)
        Song.Save()
    End Sub

    Public Sub Undo()
        If _undo.Count = 0 Then Return
        Dim s = _undo.Pop()
        _redo.Push(Other(s))
        Restore(s)
    End Sub

    Public Sub Redo()
        If _redo.Count = 0 Then Return
        Dim s = _redo.Pop()
        _undo.Push(Other(s))
        Restore(s)
    End Sub

    ''' <summary>All tracks as they came out of the separation. Can be undone. Tempo, chords and lyrics are not touched.</summary>
    Public Sub Revert(name As String)
        Commit(name, Sub() Song.Files = Song.Originals())
    End Sub

    ''' <summary>Puts one chord on each of the given parts of the song; an empty name leaves them without a chord.</summary>
    Public Sub SetChords(parts As IEnumerable(Of (From As Double, UpTo As Double)), chord As String, name As String)
        Commit(name,
            Sub()
                Dim all = Song.Analysis.Chords
                For Each p In parts.ToList()
                    Dim rest As New List(Of ChordSpan)
                    For Each c In all
                        If c.Start < p.From - 0.01 Then rest.Add(New ChordSpan With {.Start = c.Start, .Finish = Math.Min(c.Finish, p.From), .Name = c.Name})
                        If c.Finish > p.UpTo + 0.01 Then rest.Add(New ChordSpan With {.Start = Math.Max(c.Start, p.UpTo), .Finish = c.Finish, .Name = c.Name})
                    Next
                    If chord <> "" Then rest.Add(New ChordSpan With {.Start = p.From, .Finish = p.UpTo, .Name = chord})
                    all = rest.OrderBy(Function(c) c.Start).ToList()
                Next
                Song.Analysis.Chords = all
            End Sub)
    End Sub

    Public Sub ReplaceChords(found As SongAnalysis, name As String)
        Commit(name,
            Sub()
                Song.Analysis.Key = found.Key
                Song.Analysis.Chords = found.Chords
                Song.Analysis.ChordVersion = found.ChordVersion
            End Sub)
    End Sub

    ''' <summary>Runs one change; if it fails, the song stays as it was.</summary>
    Private Sub Commit(name As String, change As Action)
        Dim before = Take(name)
        Try
            change()
            Song.Seconds = Song.Rows().Max(Function(k) Length(k)) / CDbl(Pcm.Rate)
            If Song.Seconds < 0.5 Then Throw New InvalidOperationException(Lang.T("Δεν μπορεί να σβηστεί ολόκληρο το τραγούδι.", "The whole song cannot be deleted."))
            Song.Save()
        Catch
            Song.Files = before.Files
            Song.RawTake = before.Raw : Song.TunedTake = before.Tuned
            Song.ExtraIds = before.Extras
            Song.Seconds = before.Seconds
            Song.Analysis = JsonSerializer.Deserialize(Of SongAnalysis)(before.Analysis)
            Song.Lyrics = JsonSerializer.Deserialize(Of List(Of LyricLine))(before.Lyrics)
            CleanUp()
            Throw
        End Try
        _undo.Push(before)
        _redo.Clear()
        CleanUp()
    End Sub

    Private Function NewFile(track As Integer) As String
        Return Path.Combine(Song.Folder, Stems.Ids(track) & "." & Guid.NewGuid().ToString("N").Substring(0, 10) & ".pcm")
    End Function

    Private Function Length(track As Integer) As Long
        Return New FileInfo(Song.TrackFile(track)).Length \ 4
    End Function

    Private Function CoversAll(tracks As IEnumerable(Of Integer)) As Boolean
        Return tracks.Distinct().Count() = Song.Rows().Count
    End Function

    ' ---------- raw audio ----------

    ''' <summary>Copies frames as they are; past the end of the file it writes silence.</summary>
    Private Shared Sub CopyFrames(src As FileStream, dst As Stream, from As Long, count As Long, ct As CancellationToken)
        Dim buf(1048575) As Byte
        src.Position = Math.Min(from * 4, src.Length)
        Dim left = count * 4
        While left > 0
            ct.ThrowIfCancellationRequested()
            Dim want = CInt(Math.Min(left, buf.Length))
            Dim got = src.Read(buf, 0, want)
            If got < want Then Array.Clear(buf, got, want - got)
            dst.Write(buf, 0, want)
            left -= want
        End While
    End Sub

    Private Shared Function OpenRead(file As String) As FileStream
        Return New FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite Or FileShare.Delete, 1 << 16)
    End Function

    ''' <summary>Reads part of a track as separate channels.</summary>
    Public Shared Sub ReadPart(file As String, from As Long, count As Integer, ByRef left() As Single, ByRef right() As Single)
        Dim l(count - 1) As Single, r(count - 1) As Single
        Dim buf(131071) As Short
        Const k As Single = Pcm.Headroom / 32767.0F
        Using rd As New PcmReader(file)
            Dim p = 0
            While p < count
                Dim n = Math.Min(65536, count - p)
                rd.Read(from + p, buf, n)
                For i = 0 To n - 1
                    l(p + i) = buf(i * 2) * k
                    r(p + i) = buf(i * 2 + 1) * k
                Next
                p += n
            End While
        End Using
        left = l
        right = r
    End Sub

    ''' <summary>New version of a track: everything before "from", then the new sound, then everything after "upTo".</summary>
    Private Sub Rebuild(track As Integer, from As Long, upTo As Long, left() As Single, right() As Single, ct As CancellationToken)
        Dim target = NewFile(track)
        Dim total = Length(track)
        Using src = OpenRead(Song.TrackFile(track)), dst As New FileStream(target, FileMode.CreateNew)
            CopyFrames(src, dst, 0, from, ct)
            If left IsNot Nothing Then PcmWriter.WriteTo(dst, left, right, 0, left.Length)
            If upTo < total Then CopyFrames(src, dst, upTo, total - upTo, ct)
            If dst.Length = 0 Then dst.Write(New Byte(3) {}, 0, 4)     ' an empty file can't be opened for playing
        End Using
        Song.Files(track) = Path.GetFileName(target)
    End Sub

    Private Shared Function CrossFade(l1() As Single, l2() As Single) As Single()
        Dim r(l1.Length - 1) As Single
        For i = 0 To r.Length - 1
            Dim g = CSng((i + 1) / (r.Length + 1))
            r(i) = l1(i) * (1 - g) + l2(i) * g
        Next
        Return r
    End Function

    ' ---------- cut, copy, paste ----------

    Public Shared ReadOnly Property ClipFolder As String
        Get
            Return Path.Combine(Paths.BaseDir, "library", ".clipboard")
        End Get
    End Property

    Public Shared Function ClipTracks() As List(Of Integer)
        If Not Directory.Exists(ClipFolder) Then Return New List(Of Integer)
        Return Enumerable.Range(0, Stems.Tracks).Where(Function(k) File.Exists(Path.Combine(ClipFolder, Stems.Ids(k) & ".clip"))).ToList()
    End Function

    Public Sub Copy(sel As Selection, ct As CancellationToken)
        Directory.CreateDirectory(ClipFolder)
        For Each f In Directory.GetFiles(ClipFolder) : File.Delete(f) : Next
        For Each k In sel.Tracks
            Using src = OpenRead(Song.TrackFile(k)), dst As New FileStream(Path.Combine(ClipFolder, Stems.Ids(k) & ".clip"), FileMode.Create)
                CopyFrames(src, dst, sel.From, sel.Length, ct)
            End Using
        Next
    End Sub

    ''' <summary>Takes the part out; what follows moves forward. With all tracks selected, beats, chords and lyrics move too.</summary>
    Public Sub Delete(sel As Selection, name As String, ct As CancellationToken)
        Commit(name,
            Sub()
                For Each k In sel.Tracks
                    Dim total = Length(k)
                    If sel.From >= total Then Continue For
                    Dim z = Math.Min(sel.UpTo, total)
                    Dim n = CInt(Math.Min(Joint, Math.Min(sel.From, total - z)))
                    If n > 0 Then
                        Dim al() As Single = Nothing, ar() As Single = Nothing, bl() As Single = Nothing, br() As Single = Nothing
                        ReadPart(Song.TrackFile(k), sel.From - n, n, al, ar)
                        ReadPart(Song.TrackFile(k), z - n, n, bl, br)
                        Rebuild(k, sel.From - n, z, CrossFade(al, bl), CrossFade(ar, br), ct)
                    Else
                        Rebuild(k, sel.From, z, Nothing, Nothing, ct)
                    End If
                Next
                If CoversAll(sel.Tracks) Then TimeMap.Remove(Song, sel.From / Pcm.Rate, sel.UpTo / Pcm.Rate)
            End Sub)
    End Sub

    ''' <summary>Length of what was copied, in frames.</summary>
    Public Shared Function ClipLength() As Long
        Dim clips = ClipTracks()
        Return If(clips.Count = 0, 0, New FileInfo(Path.Combine(ClipFolder, Stems.Ids(clips(0)) & ".clip")).Length \ 4)
    End Function

    ''' <summary>
    ''' The tracks a paste goes to, one for each copied track. It starts at the clicked track; first = -1, all tracks, or
    ''' too little room below: every copied track goes back to its own.
    ''' </summary>
    Public Shared Function PasteTargets(clips As List(Of Integer), first As Integer, rows As List(Of Integer)) As List(Of Integer)
        Dim row = rows.IndexOf(first)
        If row >= 0 AndAlso clips.Count < Stems.Count AndAlso row + clips.Count <= rows.Count Then Return rows.Skip(row).Take(clips.Count).ToList()
        ' copied from a song with split vocals or drums into one without them: -1 = there is no place for it
        Return clips.Select(Function(k) If(k = Stems.Recording OrElse rows.Contains(k), k, -1)).ToList()
    End Function

    ''' <summary>
    ''' Puts the clipboard at "at". The part up to "upTo" is replaced: upTo = at makes room for it, and what follows moves
    ''' back; upTo = at + ClipLength() moves nothing. Returns the tracks it went to.
    ''' </summary>
    Public Function Paste(at As Long, upTo As Long, first As Integer, name As String, ct As CancellationToken) As List(Of Integer)
        Dim clips = ClipTracks()
        Dim frames = ClipLength()
        If frames = 0 Then Throw New InvalidOperationException(Lang.T("Δεν έχει αντιγραφεί τίποτα.", "Nothing has been copied."))
        Dim targets = PasteTargets(clips, first, Song.Rows())
        Commit(name,
            Sub()
                For i = 0 To clips.Count - 1
                    Dim k = targets(i)
                    If k < 0 Then Continue For
                    If Not Song.Has(k) Then AddRecordingTrack()
                    Dim total = Length(k)
                    Dim target = NewFile(k)
                    Using src = OpenRead(Song.TrackFile(k)), clip = OpenRead(Path.Combine(ClipFolder, Stems.Ids(clips(i)) & ".clip")), dst As New FileStream(target, FileMode.CreateNew)
                        CopyFrames(src, dst, 0, at, ct)
                        CopyFrames(clip, dst, 0, frames, ct)
                        If upTo < total Then CopyFrames(src, dst, upTo, total - upTo, ct)
                    End Using
                    Song.Files(k) = Path.GetFileName(target)
                    Smooth(k, at)
                    Smooth(k, at + frames)
                Next
                If CoversAll(targets) AndAlso upTo <> at + frames Then
                    If upTo > at Then TimeMap.Remove(Song, at / Pcm.Rate, upTo / Pcm.Rate)
                    TimeMap.Insert(Song, at / Pcm.Rate, frames / CDbl(Pcm.Rate))
                End If
            End Sub)
        Return targets.Where(Function(k) k >= 0).ToList()
    End Function

    ''' <summary>Dips the sound for 5 ms around a joint, so that it does not click.</summary>
    Private Sub Smooth(track As Integer, at As Long)
        Dim total = Length(track)
        Dim a = Math.Max(0, at - Joint), z = Math.Min(total, at + Joint)
        If at <= 0 OrElse at >= total Then Return
        Dim l() As Single = Nothing, r() As Single = Nothing
        ReadPart(Song.TrackFile(track), a, CInt(z - a), l, r)
        For i = 0 To l.Length - 1
            Dim g = CSng(Math.Min(1, Math.Abs(a + i - at) / CDbl(Joint)))
            l(i) *= g
            r(i) *= g
        Next
        Using dst As New FileStream(Song.TrackFile(track), FileMode.Open, FileAccess.Write, FileShare.Read)
            dst.Position = a * 4
            PcmWriter.WriteTo(dst, l, r, 0, l.Length)
        End Using
    End Sub

    ' ---------- effects ----------

    ''' <summary>Replaces the selected part with what the effect makes of it. An echo may ring on after the selection.</summary>
    Public Sub Apply(sel As Selection, fx As Effect, values() As Double, name As String, progress As Action(Of Double), ct As CancellationToken)
        If sel.Length > 45L * 60 * Pcm.Rate Then Throw New InvalidOperationException(Lang.T("Διάλεξε ως 45 λεπτά τη φορά.", "Choose up to 45 minutes at a time."))
        Commit(name,
            Sub()
                Dim done = 0
                For Each k In sel.Tracks
                    ct.ThrowIfCancellationRequested()
                    Dim total = Length(k)
                    Dim z = Math.Min(sel.UpTo, total)
                    If z > sel.From Then
                        Dim l() As Single = Nothing, r() As Single = Nothing
                        ReadPart(Song.TrackFile(k), sel.From, CInt(z - sel.From), l, r)
                        Dim n = l.Length
                        Dim dl = l, dr = r
                        fx.Song = Song : fx.From = sel.From : fx.Track = k
                        fx.Run.Invoke(l, r, values, ct)
                        If fx.Blend Then BlendEdges(dl, dr, l, r, n, sel.From > 0, z < total)
                        If l.Length > n Then
                            ' the ringing is added to what comes next
                            Dim tl() As Single = Nothing, tr() As Single = Nothing
                            ReadPart(Song.TrackFile(k), z, l.Length - n, tl, tr)
                            For i = 0 To tl.Length - 1
                                l(n + i) += tl(i)
                                r(n + i) += tr(i)
                            Next
                        End If
                        Dim raw = If(Song.IsTuned(), Song.RawTake, Song.Files(k))
                        Rebuild(k, sel.From, sel.From + l.Length, l, r, ct)
                        If fx.Id = "tune" AndAlso k = Stems.Recording Then Song.RawTake = raw : Song.TunedTake = Song.Files(k)
                    End If
                    done += 1
                    progress?.Invoke(done / sel.Tracks.Count)
                Next
            End Sub)
    End Sub

    ''' <summary>Auto-tune for the whole recording, always made from what was really sung.</summary>
    Public Sub TuneRecording(values() As Double, name As String, ct As CancellationToken)
        Commit(name,
            Sub()
                Dim fx = Effect.ById("tune"), raw = Path.GetFileName(Song.TakeFile())
                Song.Files(Stems.Recording) = raw
                Dim l() As Single = Nothing, r() As Single = Nothing, n = CInt(Length(Stems.Recording))
                ReadPart(Song.TrackFile(Stems.Recording), 0, n, l, r)
                fx.Song = Song : fx.Track = Stems.Recording
                fx.Run.Invoke(l, r, values, ct)
                Rebuild(Stems.Recording, 0, n, l, r, ct)
                Song.RawTake = raw
                Song.TunedTake = Song.Files(Stems.Recording)
            End Sub)
    End Sub

    ''' <summary>Back to the recording as it was sung.</summary>
    Public Sub UntuneRecording(name As String)
        If Song.IsTuned() Then Commit(name, Sub() Song.Files(Stems.Recording) = Song.RawTake)
    End Sub

    Private Shared Sub BlendEdges(dryL() As Single, dryR() As Single, l() As Single, r() As Single, n As Integer, atStart As Boolean, atEnd As Boolean)
        If dryL Is l Then Return
        Dim e = Math.Min(Joint, n \ 2)
        For i = 0 To e - 1
            Dim g = CSng((i + 1) / (e + 1))
            If atStart Then
                l(i) = dryL(i) * (1 - g) + l(i) * g
                r(i) = dryR(i) * (1 - g) + r(i) * g
            End If
            If atEnd Then
                Dim j = n - 1 - i
                l(j) = dryL(j) * (1 - g) + l(j) * g
                r(j) = dryR(j) * (1 - g) + r(j) * g
            End If
        Next
    End Sub

    ''' <summary>Moves a whole track earlier or later against the others.</summary>
    Public Sub Shift(track As Integer, milliseconds As Double, name As String, ct As CancellationToken)
        Dim frames = CLng(Math.Round(milliseconds * Pcm.Rate / 1000))
        If frames = 0 Then Return
        Commit(name,
            Sub()
                Dim total = Length(track)
                If -frames >= total Then Throw New InvalidOperationException(Lang.T("Η μετακίνηση είναι μεγαλύτερη από το κανάλι.", "The shift is longer than the track."))
                Dim target = NewFile(track)
                Using src = OpenRead(Song.TrackFile(track)), dst As New FileStream(target, FileMode.CreateNew)
                    If frames > 0 Then CopyFrames(src, dst, total, frames, ct)       ' silence
                    CopyFrames(src, dst, Math.Max(0, -frames), total - Math.Max(0, -frames), ct)
                End Using
                Song.Files(track) = Path.GetFileName(target)
            End Sub)
    End Sub

    ''' <summary>Gives instruments that leaked into the vocals back to their own tracks.</summary>
    Public Function CleanVocals(second As String, name As String, ct As CancellationToken) As CleanReport
        Dim report As CleanReport = Nothing
        Commit(name,
            Sub()
                Dim targets = Enumerable.Range(0, Stems.Count).Select(Function(k) NewFile(k)).ToArray()
                report = VocalCleaner.Clean(Song.StemFiles().Take(Stems.Count).ToArray(), second, targets, ct)
                For k = 0 To Stems.Count - 1 : Song.Files(k) = Path.GetFileName(targets(k)) : Next
            End Sub)
        Return report
    End Function

    ''' <summary>Puts the files of Job.SplitTrack in the place of the track they came from.</summary>
    Public Sub ApplySplit(kinds As Integer(), made As String(), name As String)
        Commit(name,
            Sub()
                For i = 0 To kinds.Length - 1
                    Dim target = NewFile(kinds(i))
                    File.Move(made(i), target)
                    Song.Files(kinds(i)) = Path.GetFileName(target)
                    If i = 0 Then Continue For
                    ' the new tracks sound like the whole did in the mixer
                    Song.Mix.Volume(kinds(i)) = Song.Mix.Volume(kinds(0))
                    Song.Mix.Pan(kinds(i)) = Song.Mix.Pan(kinds(0))
                    Song.Mix.Mute(kinds(i)) = Song.Mix.Mute(kinds(0))
                    Song.Mix.Solo(kinds(i)) = Song.Mix.Solo(kinds(0))
                Next
            End Sub)
    End Sub

    ''' <summary>Puts in the instruments that were found in "Other".</summary>
    Public Sub TakeIn(found As FoundInstruments, name As String)
        Commit(name, Sub() Song.TakeIn(found))
    End Sub

    Public Sub SetParts(parts As List(Of SongPart), name As String)
        Commit(name, Sub() Song.Analysis.Parts = parts)
    End Sub

    ' ---------- recording ----------

    Private Sub AddRecordingTrack()
        If Song.Has(Stems.Recording) Then Return
        Dim target = NewFile(Stems.Recording)
        File.WriteAllBytes(target, New Byte(3) {})
        Song.Files(Stems.Recording) = Path.GetFileName(target)
    End Sub

    ''' <summary>The same sound higher or lower, just as long.</summary>
    Public Shared Function Shifted(mono() As Single, semitones As Double) As Single()
        If Math.Abs(semitones) < 0.001 Then Return mono
        Dim at = 0
        Dim st As New Stretcher(Function(buffer, frames)
                                    Dim n = Math.Min(frames, mono.Length - at)
                                    For i = 0 To n - 1 : buffer(i * 2) = mono(at + i) : buffer(i * 2 + 1) = mono(at + i) : Next
                                    at += n
                                    Return n
                                End Function) With {.Semitones = semitones}
        Dim res(mono.Length - 1) As Single, x(8191) As Single, done = 0
        While done < res.Length
            Dim n = st.Read(x, Math.Min(4096, res.Length - done))
            If n = 0 Then Exit While
            For i = 0 To n - 1 : res(done + i) = x(i * 2) : Next
            done += n
        End While
        Return res
    End Function

    ''' <summary>Takes a whole track out of the song, such as the user's recording.</summary>
    Public Sub RemoveTrack(track As Integer, name As String)
        Commit(name, Sub() Song.Files(track) = "")
    End Sub

    ''' <summary>
    ''' Puts a recording at its place in the recording track; an earlier take in the same place is replaced, or with fresh the
    ''' whole earlier recording.
    ''' </summary>
    Public Sub AddRecording(left() As Single, right() As Single, at As Long, name As String, ct As CancellationToken, Optional fresh As Boolean = False)
        Dim cut = CInt(Math.Max(0, -at))
        If left.Length - cut < Pcm.Rate \ 10 Then Throw New InvalidOperationException(Lang.T("Η ηχογράφηση είναι πολύ σύντομη.", "The recording is too short."))
        Dim l = left.Skip(cut).ToArray(), r = right.Skip(cut).ToArray()
        Dim e = Math.Min(Joint, l.Length \ 2)
        For i = 0 To e - 1
            Dim g = CSng(i / e)
            l(i) *= g : r(i) *= g
            l(l.Length - 1 - i) *= g : r(r.Length - 1 - i) *= g
        Next
        Commit(name,
            Sub()
                If fresh Then Song.Files(Stems.Recording) = ""
                AddRecordingTrack()
                Dim start = Math.Max(0, at)
                Rebuild(Stems.Recording, start, start + l.Length, l, r, ct)
            End Sub)
    End Sub
End Class

''' <summary>Keeps beats, chords and lyrics in step when time is taken out of or put into the song.</summary>
Public Module TimeMap
    Public Sub Remove(song As Song, a As Double, b As Double)
        Dim gone = b - a
        Dim map = Function(t As Double) If(t <= a, t, If(t >= b, t - gone, a))
        song.Analysis.Beats = song.Analysis.Beats.Where(Function(t) t < a OrElse t >= b).Select(map).ToList()
        For Each c In song.Analysis.Chords : c.Start = map(c.Start) : c.Finish = map(c.Finish) : Next
        song.Analysis.Chords.RemoveAll(Function(c) c.Finish - c.Start < 0.05)
        For Each p In song.Analysis.Parts : p.Start = map(p.Start) : p.Finish = map(p.Finish) : Next
        song.Analysis.Parts.RemoveAll(Function(p) p.Finish - p.Start < 0.5)
        For Each l In song.Lyrics
            l.Words.RemoveAll(Function(w) (w.Start + w.Finish) / 2 >= a AndAlso (w.Start + w.Finish) / 2 < b)
        Next
        song.Lyrics.RemoveAll(Function(l) l.Words.Count = 0)
        MapLyrics(song, map)
    End Sub

    Public Sub Insert(song As Song, at As Double, length As Double)
        Dim map = Function(t As Double) If(t < at, t, t + length)
        song.Analysis.Beats = song.Analysis.Beats.Select(map).ToList()
        For Each c In song.Analysis.Chords
            Dim s = map(c.Start)
            ' a chord that is interrupted ends where the new part begins
            c.Finish = If(c.Start < at AndAlso c.Finish > at, at, map(c.Finish))
            c.Start = s
        Next
        For Each p In song.Analysis.Parts : p.Start = map(p.Start) : p.Finish = map(p.Finish) : Next
        MapLyrics(song, map)
    End Sub

    Private Sub MapLyrics(song As Song, map As Func(Of Double, Double))
        For Each l In song.Lyrics
            For Each w In l.Words : w.Start = map(w.Start) : w.Finish = Math.Max(map(w.Finish), w.Start + 0.02) : Next
            l.Start = l.Words.First().Start
            l.Finish = l.Words.Last().Finish
        Next
    End Sub
End Module
