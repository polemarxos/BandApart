''' <summary>How a chord is held on the guitar and which keys it has on the piano.</summary>
Public Module Shapes
    ''' <summary>Low E, A, D, G, B, high E as steps above C.</summary>
    Public ReadOnly Strings As Integer() = {4, 9, 2, 7, 11, 4}
    Public Const Muted As Integer = -1

    Public Function Tones(kind As String) As Integer()
        Return Analyzer.TonesOf(kind)
    End Function

    ' the shapes that everybody learns first; x = not played
    Private ReadOnly Open As New Dictionary(Of String, String) From {
        {"C", "x32010"}, {"D", "xx0232"}, {"E", "022100"}, {"F", "133211"}, {"G", "320003"}, {"A", "x02220"},
        {"Am", "x02210"}, {"Dm", "xx0231"}, {"Em", "022000"},
        {"C7", "x32310"}, {"D7", "xx0212"}, {"E7", "020100"}, {"G7", "320001"}, {"A7", "x02020"}, {"B7", "x21202"},
        {"Cmaj7", "x32000"}, {"Dmaj7", "xx0222"}, {"Fmaj7", "xx3210"}, {"Gmaj7", "320002"}, {"Amaj7", "x02120"},
        {"Am7", "x02010"}, {"Dm7", "xx0211"}, {"Em7", "020000"},
        {"Dsus2", "xx0230"}, {"Asus2", "x02200"}, {"Dsus4", "xx0233"}, {"Asus4", "x02230"}, {"Esus4", "022200"}, {"Gsus4", "330013"}, {"Csus4", "x33011"},
        {"Cadd9", "x32030"}, {"Gadd9", "320203"}, {"C6", "x32210"}, {"D6", "xx0202"}, {"G6", "320000"}, {"A6", "x02222"}, {"E6", "022120"},
        {"Bdim", "x2343x"}, {"Ddim", "xx0131"}, {"Bm7b5", "x2323x"}, {"Dm7b5", "xx0111"}, {"Caug", "x32110"}, {"Eaug", "032110"},
        {"E5", "022xxx"}, {"A5", "x022xx"}, {"D5", "xx023x"}}

    ' movable shapes with the root on the low E and on the A string, for the kinds that have a good one
    Private ReadOnly OnE As New Dictionary(Of String, String) From {{"", "022100"}, {"m", "022000"}, {"7", "020100"}, {"m7", "020000"}, {"maj7", "0x110x"}, {"sus4", "022200"}, {"5", "022xxx"}, {"6", "0x212x"}, {"dim", "0120xx"}, {"add9", "0x410x"}}
    Private ReadOnly OnA As New Dictionary(Of String, String) From {{"", "x02220"}, {"m", "x02210"}, {"7", "x02020"}, {"m7", "x02010"}, {"maj7", "x02120"}, {"sus4", "x02230"}, {"sus2", "x02200"}, {"5", "x022xx"}, {"6", "x02222"},
        {"add9", "x02420"}, {"dim", "x0121x"}, {"m7b5", "x0101x"}, {"aug", "x03221"}}

    Private Function Read(shape As String, up As Integer) As Integer()
        Return shape.Select(Function(c) If(c = "x"c, Muted, Asc(c) - Asc("0"c) + up)).ToArray()
    End Function

    ''' <summary>The fret for each string from low to high E; 0 = open, Muted = not played. Nothing for something that is no chord.</summary>
    Public Function Guitar(chord As String) As Integer()
        Dim root, bass As Integer, kind As String = Nothing
        If Not Analyzer.Parse(chord, root, kind, bass) Then Return Nothing
        Dim simple = Analyzer.Compose(root, kind, root), found As String = Nothing
        If Open.TryGetValue(simple, found) Then Return Read(found, 0)
        Dim options As New List(Of Integer())
        If OnE.TryGetValue(kind, found) Then options.Add(Read(found, (root - Strings(0) + 12) Mod 12))
        If OnA.TryGetValue(kind, found) Then options.Add(Read(found, (root - Strings(1) + 12) Mod 12))
        If options.Count = 0 Then Return Nothing
        Return options.OrderBy(Function(o) o.Max()).First()
    End Function

    ''' <summary>The keys of the chord as steps above C, the bass note first; a different bass is played below.</summary>
    Public Function Piano(chord As String) As Integer()
        Dim root, bass As Integer, kind As String = Nothing
        If Not Analyzer.Parse(chord, root, kind, bass) Then Return Array.Empty(Of Integer)()
        Dim keys = Tones(kind).Select(Function(t) root + t).ToList()
        If bass <> root Then keys.Insert(0, If(bass < root, bass, bass - 12))
        If keys(0) < 0 Then keys = keys.Select(Function(k) k + 12).ToList()
        Return keys.ToArray()
    End Function

    Private ReadOnly Easy As New HashSet(Of String) From {"C", "D", "E", "G", "A", "Am", "Dm", "Em"}

    ''' <summary>The capo position (0..7) with which most of the song can be played with open chords.</summary>
    Public Function BestCapo(chords As IEnumerable(Of ChordSpan), key As String) As Integer
        Dim all = chords.GroupBy(Function(c) Analyzer.Simple(c.Name, key)).Select(Function(g) Tuple.Create(g.Key, g.Sum(Function(c) c.Finish - c.Start))).ToList()
        Dim total = all.Sum(Function(x) x.Item2)
        If total <= 0 Then Return 0
        Dim best = 0, least = Double.MaxValue
        For capo = 0 To 7
            Dim up = capo
            Dim cost = all.Sum(Function(x) If(Easy.Contains(Analyzer.Transpose(x.Item1, -up)), 0.0, If(Analyzer.Transpose(x.Item1, -up) = "F", 0.6, 1.0)) * x.Item2) / total + capo * 0.02
            If cost < least - 0.0001 Then least = cost : best = capo
        Next
        Return best
    End Function
End Module
