Imports System.IO
Imports System.Threading

''' <summary>What a mashup needs to change in the vocals.</summary>
Public Class MashupPlan
    ''' <summary>How much faster the vocals must be sung on average.</summary>
    Public Property Speed As Double = 1
    Public Property Semitones As Integer
    ''' <summary>Beats of the vocals' song: seconds in it, and where they go in the music.</summary>
    Public Property From As New List(Of Double)
    Public Property Into As New List(Of Double)
End Class

''' <summary>Puts the vocals of one song over the music of another: same tempo beat by beat, same key, bars on bars.</summary>
Public Module Mashup
    Private Function Relative(key As String) As Integer
        Dim root, bass As Integer, kind As String = Nothing
        If Not Analyzer.Parse(key, root, kind, bass) Then Return -1
        Return If(kind = "m", (root + 3) Mod 12, root)
    End Function

    ''' <summary>Semitones (-5..6) from one key to the other; a minor key fits the major key with the same notes.</summary>
    Public Function KeyShift(vocals As String, music As String) As Integer
        Dim a = Relative(vocals), b = Relative(music)
        If a < 0 OrElse b < 0 Then Return 0
        Dim d = ((b - a) Mod 12 + 12) Mod 12
        Return If(d > 6, d - 12, d)
    End Function

    ''' <summary>First beat of a bar: the parts begin on one.</summary>
    Private Function FirstBar(a As SongAnalysis) As Integer
        If a.Beats.Count < 8 Then Return 0
        Dim score(3) As Double
        For Each p In a.Parts.Skip(1)
            Dim i = a.Beats.FindIndex(Function(b) b > p.Start - 0.1)
            If i >= 0 Then score(i Mod 4) += 3
        Next
        For Each c In a.Chords
            Dim i = a.Beats.FindIndex(Function(b) b > c.Start - 0.1)
            If i >= 0 Then score(i Mod 4) += 1
        Next
        Return Array.IndexOf(score, score.Max())
    End Function

    ''' <param name="bars">Bars by which the vocals come later (or earlier) than in their own song.</param>
    Public Function Plan(vocals As SongAnalysis, music As SongAnalysis, bars As Integer) As MashupPlan
        If vocals.Beats.Count < 8 OrElse music.Beats.Count < 8 Then Throw New InvalidOperationException(Lang.T("Σε ένα από τα δύο δεν βρέθηκε ρυθμός.", "No tempo was found in one of the two songs."))
        Dim a = vocals.Beats.Skip(FirstBar(vocals)).ToList(), b = music.Beats.Skip(FirstBar(music)).ToList()
        ' 70 and 140 BPM are the same tempo counted differently
        Dim ratio = music.Bpm / vocals.Bpm
        If ratio > 1.45 Then
            Dim twice As New List(Of Double)
            For i = 0 To a.Count - 2 : twice.Add(a(i)) : twice.Add((a(i) + a(i + 1)) / 2) : Next
            a = twice
        ElseIf ratio < 0.69 Then
            a = a.Where(Function(x, i) i Mod 2 = 0).ToList()
        End If
        Dim res As New MashupPlan With {.Semitones = KeyShift(vocals.Key, music.Key)}
        For i = 0 To b.Count - 1
            Dim j = i - bars * 4
            If j < 0 OrElse j >= a.Count Then Continue For
            res.From.Add(a(j))
            res.Into.Add(b(i))
        Next
        If res.From.Count < 8 Then Throw New InvalidOperationException(Lang.T("Τα δύο τραγούδια δεν συναντιούνται με αυτή τη μετακίνηση.", "With this shift the two songs do not meet."))
        res.Speed = (res.From.Last() - res.From(0)) / (res.Into.Last() - res.Into(0))
        Return res
    End Function

    Private Function Map(x As List(Of Double), y As List(Of Double), t As Double) As Double
        Dim i = x.BinarySearch(t)
        If i < 0 Then i = Not i
        i = Math.Clamp(i, 1, x.Count - 1)
        Return y(i - 1) + (t - x(i - 1)) * (y(i) - y(i - 1)) / Math.Max(0.001, x(i) - x(i - 1))
    End Function

    ''' <summary>The vocals as they are sung in the other song's time and key.</summary>
    Public Sub Warp(source As String, target As String, p As MashupPlan, seconds As Double, ct As CancellationToken)
        Const block As Integer = 2048
        Dim total = CLng(seconds * Pcm.Rate)
        Using src As New PcmReader(source), dst As New PcmWriter(target)
            Dim at = CLng(Map(p.Into, p.From, 0) * Pcm.Rate)
            Dim shorts(0) As Short
            Const unit As Single = Pcm.Headroom / 32767.0F
            Dim feed As Stretcher.SourceFn =
                Function(buffer, frames)
                    If shorts.Length < frames * 2 Then shorts = New Short(frames * 2 - 1) {}
                    src.Read(at, shorts, frames)
                    For i = 0 To frames * 2 - 1 : buffer(i) = shorts(i) * unit : Next
                    at += frames
                    Return frames
                End Function
            Dim st As New Stretcher(feed) With {.Semitones = p.Semitones, .Speed = p.Speed}
            Dim x(block * 2 - 1) As Single, l(block - 1) As Single, r(block - 1) As Single
            For pos = 0L To total - 1 Step block
                ct.ThrowIfCancellationRequested()
                ' the speed that brings the voice to the right place half a second from now
                Dim here = (at - st.Buffered) / CDbl(Pcm.Rate)
                Dim want = Map(p.Into, p.From, pos / CDbl(Pcm.Rate) + 0.5)
                st.Speed = Math.Clamp((want - here) / 0.5, p.Speed * 0.75, p.Speed * 1.33)
                Dim n = CInt(Math.Min(block, total - pos))
                st.Read(x, n)
                For i = 0 To n - 1 : l(i) = x(i * 2) : r(i) = x(i * 2 + 1) : Next
                dst.Write(l, r, 0, n)
            Next
        End Using
    End Sub

    ''' <summary>A new song in the library: the music of one, sung with the voice of the other.</summary>
    Public Function Create(vocals As Song, music As Song, p As MashupPlan, progress As Action(Of Double), ct As CancellationToken) As Song
        Dim res As New Song With {.Title = vocals.Title & " × " & music.Title, .Artist = String.Join(" / ", {vocals.Artist, music.Artist}.Where(Function(x) x <> "").Distinct()),
            .ModelName = "Mashup", .Added = DateTime.Now, .Seconds = music.Seconds, .Files = Song.Originals()}
        Dim final = SongLibrary.NewFolder(res.Title)
        res.Folder = final & ".new"
        Job.CheckSpace(music.Seconds)
        Directory.CreateDirectory(res.Folder)
        Dim ok = False
        Try
            Dim voices = {CInt(StemKind.Vocals), Stems.Backing}
            Dim others = music.Rows().Where(Function(k) Not voices.Contains(k) AndAlso k <> Stems.Recording).ToList()
            Dim done = 0
            For Each k In others
                ct.ThrowIfCancellationRequested()
                res.Files(k) = Stems.Ids(k) & ".pcm"
                File.Copy(music.TrackFile(k), res.TrackFile(k))
                res.Mix.Volume(k) = music.Mix.Volume(k)
                res.Mix.Pan(k) = music.Mix.Pan(k)
                done += 1
                progress?.Invoke(done / others.Count * 0.3)
            Next
            Dim mine = voices.Where(Function(k) vocals.Has(k)).ToList()
            For i = 0 To mine.Count - 1
                res.Files(mine(i)) = Stems.Ids(mine(i)) & ".pcm"
                Warp(vocals.TrackFile(mine(i)), res.TrackFile(mine(i)), p, music.Seconds, ct)
                progress?.Invoke(0.3 + 0.7 * (i + 1) / mine.Count)
            Next
            res.Analysis = Text.Json.JsonSerializer.Deserialize(Of SongAnalysis)(Text.Json.JsonSerializer.Serialize(music.Analysis))
            For Each l In vocals.Lyrics
                Dim line As New LyricLine
                For Each w In l.Words
                    line.Words.Add(New LyricWord With {.Text = w.Text, .Start = Map(p.From, p.Into, w.Start), .Finish = Map(p.From, p.Into, w.Finish)})
                Next
                If line.Words.Count = 0 OrElse line.Words(0).Start < 0 OrElse line.Words(0).Start > music.Seconds Then Continue For
                line.Start = line.Words.First().Start
                line.Finish = line.Words.Last().Finish
                res.Lyrics.Add(line)
            Next
            res.Save()
            Directory.Move(res.Folder, final)
            res.Folder = final
            ok = True
            Return res
        Finally
            If Not ok AndAlso Directory.Exists(res.Folder) Then Directory.Delete(res.Folder, True)
        End Try
    End Function
End Module
