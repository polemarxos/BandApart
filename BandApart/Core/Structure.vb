Imports System.Threading.Tasks

''' <summary>A part of the song: intro, verse, chorus, bridge, solo, outro.</summary>
Public Class SongPart
    Public Property Start As Double
    Public Property Finish As Double
    Public Property Kind As String = "verse"

    Public Shared ReadOnly Kinds As String() = {"intro", "verse", "chorus", "bridge", "solo", "outro"}

    Public Shared Function NameOf_(kind As String) As String
        Select Case kind
            Case "intro" : Return Lang.T("Εισαγωγή", "Intro")
            Case "chorus" : Return Lang.T("Ρεφρέν", "Chorus")
            Case "bridge" : Return Lang.T("Γέφυρα", "Bridge")
            Case "solo" : Return Lang.T("Ορχηστρικό", "Instrumental")
            Case "outro" : Return Lang.T("Τέλος", "Outro")
            Case Else : Return Lang.T("Κουπλέ", "Verse")
        End Select
    End Function

    ''' <summary>"Verse 2": numbered when there is more than one of a kind.</summary>
    Public Shared Function Title(parts As List(Of SongPart), i As Integer) As String
        Dim same = parts.Where(Function(p) p.Kind = parts(i).Kind).ToList()
        Return NameOf_(parts(i).Kind) & If(same.Count > 1, " " & (same.IndexOf(parts(i)) + 1), "")
    End Function
End Class

''' <summary>
''' Divides a song into parts. In each part the same instruments play and the same chords go round; where that changes, a new
''' part begins. Parts that are alike get the same name, and the loudest one that comes back with singing is the chorus.
''' </summary>
Public Module Structure_
    ''' <summary>Energy of the six stems per frame.</summary>
    Friend Function Loudness(r() As PcmReader, frames As Integer, hop As Integer) As Double()()
        Dim res(frames - 1)() As Double
        Parallel.For(0, frames,
            Sub(f)
                Dim buf(hop * 2 - 1) As Short
                Dim v(Stems.Count - 1) As Double
                For s = 0 To Stems.Count - 1
                    SyncLock r(s)
                        r(s).Read(CLng(f) * hop, buf, hop)
                    End SyncLock
                    Dim sum = 0.0
                    For i = 0 To buf.Length - 1 : sum += CDbl(buf(i)) * buf(i) : Next
                    v(s) = sum / buf.Length
                Next
                res(f) = v
            End Sub)
        Return res
    End Function

    ''' <summary>How much each instrument takes part in each bar, 0..1: against its own usual loudness, so that quiet ones count too.</summary>
    Private Function Presence(energy As Double()()) As Double()()
        Dim usual(Stems.Count - 1) As Double
        For k = 0 To Stems.Count - 1
            Dim s = k, sorted = energy.Select(Function(e) e(s)).OrderBy(Function(v) v).ToArray()
            usual(k) = sorted(CInt((sorted.Length - 1) * 0.85))
        Next
        Dim most = usual.Max()
        Return energy.Select(Function(e) e.Select(
            Function(v, k)
                ' what never gets louder than -26 dB below the others is only a leftover of the separation
                If usual(k) < most * 0.0025 Then Return 0.0
                Return Math.Clamp(1 + 10 * Math.Log10(v / usual(k) + 1.0E-9) / Range, 0, 1.15) * If(k = 0, VoiceWeight, 1.0)
            End Function).ToArray()).ToArray()
    End Function

    Private Function Average(x As Double()(), from As Integer, upTo As Integer) As Double()
        Dim r(x(0).Length - 1) As Double
        from = Math.Max(0, from) : upTo = Math.Min(x.Length, Math.Max(upTo, from + 1))
        For i = from To upTo - 1
            For k = 0 To r.Length - 1 : r(k) += x(i)(k) / (upTo - from) : Next
        Next
        Return r
    End Function

    Private Function Unit(x As Double()) As Double()
        Dim n = Math.Sqrt(x.Sum(Function(v) v * v)) + 0.000000001
        Return x.Select(Function(v) v / n).ToArray()
    End Function

    Private Function Far(a As Double(), b As Double()) As Double
        Dim s = 0.0
        For i = 0 To a.Length - 1 : s += (a(i) - b(i)) * (a(i) - b(i)) : Next
        Return s
    End Function

    ''' <summary>The beat (0..3) on which a bar begins: chords and instruments mostly change there.</summary>
    Public Function BarStart(harmony As Double()(), loud As Double()(), secs As Double, beats As List(Of Double)) As Integer
        If beats Is Nothing OrElse beats.Count < 8 Then Return 0
        Dim h = Enumerable.Range(0, beats.Count - 1).Select(Function(i) Unit(Average(harmony, CInt(beats(i) / secs), CInt(beats(i + 1) / secs)))).ToArray()
        Dim score(3) As Double
        For i = 2 To h.Length - 1 : score(i Mod 4) += Far(h(i), h(i - 1)) : Next
        Return Array.IndexOf(score, score.Max())
    End Function

    Public Function Find(harmony As Double()(), loud As Double()(), secs As Double, beats As List(Of Double)) As List(Of SongPart)
        Dim res As New List(Of SongPart)
        If beats Is Nothing OrElse beats.Count < 48 Then Return res
        Dim first = BarStart(harmony, loud, secs, beats)
        Dim edges = Enumerable.Range(0, (beats.Count - first + 3) \ 4).Select(Function(i) beats(first + i * 4)).ToList()
        Dim n = edges.Count - 1
        If n < 12 Then Return res
        Dim at = Function(i As Integer) CInt(edges(i) / secs)
        Dim chord = Enumerable.Range(0, n).Select(Function(i) Unit(Average(harmony, at(i), at(i + 1)))).ToArray()
        Dim energy = Enumerable.Range(0, n).Select(Function(i) Average(loud, at(i), at(i + 1))).ToArray()
        Dim level = Presence(energy)
        ' what goes round within four bars counts as one colour
        Dim round_ = Enumerable.Range(0, n).Select(Function(i) Unit(Average(chord, i - 1, i + 3))).ToArray()
        Dim f = Enumerable.Range(0, n).Select(Function(i) level(i).Concat(round_(i).Select(Function(v) v * 0.7)).ToArray()).ToArray()

        ' the division with the smallest differences inside the parts; every part costs something, and more when it is not 4, 8, 12 bars
        Dim width = f(0).Length
        Dim s1(n)() As Double, s2(n) As Double
        s1(0) = New Double(width - 1) {}
        For i = 0 To n - 1
            s1(i + 1) = s1(i).Zip(f(i), Function(a, b) a + b).ToArray()
            s2(i + 1) = s2(i) + f(i).Sum(Function(v) v * v)
        Next
        Dim best(n) As Double, from(n) As Integer
        For b = 1 To n
            best(b) = Double.MaxValue
            For a = Math.Max(0, b - 24) To b - 1
                Dim len = b - a
                If best(a) = Double.MaxValue OrElse (len < 4 AndAlso a > 0 AndAlso b < n) Then Continue For
                Dim inside = s2(b) - s2(a)
                For k = 0 To width - 1
                    Dim d = s1(b)(k) - s1(a)(k)
                    inside -= d * d / len
                Next
                Dim cost = best(a) + inside + PartCost + If(len Mod 4 = 0 OrElse a = 0 OrElse b = n, 0, OddCost) + If(len Mod 8 = 0, 0, OddCost / 4)
                If cost < best(b) Then best(b) = cost : from(b) = a
            Next
        Next
        Dim cuts As New List(Of Integer) From {n}
        While cuts(0) > 0 : cuts.Insert(0, from(cuts(0))) : End While

        ' parts that are alike belong together
        Dim groups As New List(Of List(Of Integer))
        Dim count = cuts.Count - 1
        For i = 0 To count - 1
            Dim me_ = i
            Dim near = groups.Select(Function(g, k) Tuple.Create(k, g.Min(Function(j) Unlike(chord, level, cuts(me_), cuts(me_ + 1), cuts(j), cuts(j + 1))))).OrderBy(Function(t) t.Item2).FirstOrDefault()
            If near IsNot Nothing AndAlso near.Item2 < SameLimit Then groups(near.Item1).Add(i) Else groups.Add(New List(Of Integer) From {i})
        Next
        Dim sung = Enumerable.Range(0, count).Select(Function(i) Average(level, cuts(i), cuts(i + 1))(0)).ToArray()
        Dim power = Enumerable.Range(0, count).Select(Function(i) Average(level, cuts(i), cuts(i + 1)).Sum() + 0.05 * 10 * Math.Log10(Average(energy, cuts(i), cuts(i + 1)).Sum() + 1)).ToArray()
        Dim voice = Math.Max(0.35, sung.Max() * 0.5)
        Dim vocal = groups.Where(Function(g) g.Average(Function(i) sung(i)) >= voice).ToList()
        Dim chorus = If(vocal.Count < 2, Nothing, vocal.Where(Function(g) g.Count > 1).OrderByDescending(Function(g) g.Average(Function(i) power(i))).FirstOrDefault())
        ' the loudest group that comes back is the verse when another one is louder but comes once
        For i = 0 To count - 1
            Dim k = i
            Dim g = groups.First(Function(x) x.Contains(k))
            Dim kind = "verse"
            If Not vocal.Contains(g) Then
                kind = If(i = 0, "intro", If(i = count - 1, "outro", "solo"))
            ElseIf g Is chorus Then
                kind = "chorus"
            ElseIf g.Count = 1 AndAlso chorus IsNot Nothing AndAlso i > chorus(0) AndAlso vocal.Count > 2 Then
                kind = "bridge"
            End If
            Dim p As New SongPart With {.Start = If(i = 0, 0, edges(cuts(i))), .Finish = If(i = count - 1, Math.Max(edges(n), harmony.Length * secs), edges(cuts(i + 1))), .Kind = kind}
            ' one long verse is not two; a repeated chorus stays one part
            If res.Count > 0 AndAlso res.Last().Kind = kind AndAlso kind <> "verse" Then res.Last().Finish = p.Finish Else res.Add(p)
        Next
        Return res
    End Function

    Private Const PartCost As Double = 1.1, OddCost As Double = 0.6, SameLimit As Double = 0.4
    Private Const Range As Double = 18             ' dB below its usual loudness an instrument counts as silent
    Private Const VoiceWeight As Double = 1.4, LevW As Double = 1.5

    ''' <summary>How different two parts are: their chords bar by bar, and which instruments play.</summary>
    Private Function Unlike(chord As Double()(), level As Double()(), a0 As Integer, a1 As Integer, b0 As Integer, b1 As Integer) As Double
        Dim n = Math.Min(a1 - a0, b1 - b0)
        Dim best = Double.MaxValue
        For shift = 0 To 3
            If shift >= n Then Exit For
            Dim sum = 0.0
            For i = 0 To n - 1 - shift : sum += Far(chord(a0 + i), chord(b0 + i + shift)) : Next
            best = Math.Min(best, sum / (n - shift) + shift * 0.05)
        Next
        Return best + LevW * Far(Average(level, a0, a1), Average(level, b0, b1))
    End Function
End Module
