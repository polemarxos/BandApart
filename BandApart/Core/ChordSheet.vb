Imports System.IO
Imports System.Text

''' <summary>A line of the chord sheet: a heading, or words with chords above them.</summary>
Public Class SheetRow
    Public Property Heading As String = ""
    Public Property Words As New List(Of String)
    ''' <summary>Chords and the word they stand above; Words.Count = after the last word.</summary>
    Public Property Chords As New List(Of (Word As Integer, Name As String))
End Class

''' <summary>Lyrics with the chords above the words, part by part.</summary>
Public Module ChordSheet
    Public Function Build(song As Song, chords As List(Of ChordSpan)) As List(Of SheetRow)
        Dim res As New List(Of SheetRow)
        Dim parts = song.Analysis.Parts, nextPart = 0
        Dim heading = Sub(upTo As Double)
                          ' only the part that is really beginning; parts without anything to write are left out
                          Dim title = ""
                          While nextPart < parts.Count AndAlso parts(nextPart).Start <= upTo
                              title = SongPart.Title(parts, nextPart)
                              nextPart += 1
                          End While
                          If title <> "" Then res.Add(New SheetRow With {.Heading = title})
                      End Sub
        Dim onlyChords = Sub(a As Double, b As Double)
                             ' instrumental: four bars to a line, split where parts begin
                             Dim inside = chords.Where(Function(c) c.Start >= a - 0.05 AndAlso c.Start < b).ToList()
                             Dim row As SheetRow = Nothing
                             For Each c In inside
                                 Dim before = res.Count
                                 heading(c.Start + 0.5)
                                 If row Is Nothing OrElse res.Count > before OrElse row.Chords.Count >= 8 Then
                                     row = New SheetRow
                                     res.Add(row)
                                 End If
                                 row.Chords.Add((0, c.Name))
                             Next
                         End Sub
        Dim lines = song.Lyrics.Where(Function(l) l.Words.Count > 0).ToList()
        If lines.Count = 0 Then
            onlyChords(0, Double.MaxValue)
            Return res
        End If
        If lines(0).Start > 3 Then onlyChords(0, lines(0).Start - 0.5)
        For i = 0 To lines.Count - 1
            Dim l = lines(i)
            Dim follow = If(i + 1 < lines.Count, lines(i + 1).Start, song.Seconds)
            Dim solo = follow - l.Finish > 7
            Dim last = If(solo, l.Finish + 1.5, follow - 0.3)
            heading(l.Start + 1)
            Dim row As New SheetRow With {.Words = l.Words.Select(Function(w) w.Text).ToList()}
            Dim running = chords.LastOrDefault(Function(c) c.Start < l.Start - 0.3 AndAlso c.Finish > l.Start + 0.3)
            If running IsNot Nothing Then row.Chords.Add((0, running.Name))
            For Each c In chords.Where(Function(x) x.Start >= l.Start - 0.3 AndAlso x.Start < last)
                Dim at = c.Start
                Dim word = l.Words.FindIndex(Function(w) w.Finish > at + 0.05)
                row.Chords.Add((If(word < 0, l.Words.Count, word), c.Name))
            Next
            res.Add(row)
            If solo Then onlyChords(last, follow - 0.3)
        Next
        Return res
    End Function

    ''' <summary>As plain text, for any fixed-width font.</summary>
    Public Function ToText(rows As List(Of SheetRow), title As String, info As String) As String
        Dim sb As New StringBuilder
        sb.AppendLine(title).AppendLine(info).AppendLine()
        For Each r In rows
            If r.Heading <> "" Then
                sb.AppendLine().AppendLine("[" & r.Heading & "]")
                Continue For
            End If
            Dim above As New StringBuilder, below As New StringBuilder
            For w = 0 To r.Words.Count
                Dim k = w
                For Each c In r.Chords.Where(Function(x) x.Word = k)
                    ' never two chords on the same spot
                    If above.Length > 0 Then above.Append(" "c)
                    If above.Length < below.Length Then above.Append(" "c, below.Length - above.Length)
                    above.Append(c.Name)
                Next
                If w < r.Words.Count Then below.Append(r.Words(w)).Append(" "c)
            Next
            If above.Length > 0 Then sb.AppendLine(above.ToString().TrimEnd())
            If below.Length > 0 Then sb.AppendLine(below.ToString().TrimEnd())
        Next
        Return sb.ToString()
    End Function

    ''' <summary>A PDF whose A4 pages are JPEG pictures; needs no printer.</summary>
    Public Sub WritePdf(target As String, pages As List(Of Byte()), width As Integer, height As Integer)
        Using fs As New FileStream(target, FileMode.Create)
            Dim offsets As New List(Of Long)
            Dim put = Sub(t As String)
                          Dim b = Encoding.ASCII.GetBytes(t)
                          fs.Write(b, 0, b.Length)
                      End Sub
            put("%PDF-1.4" & vbLf)
            Dim obj = Sub(body As String)
                          offsets.Add(fs.Position)
                          put(offsets.Count & " 0 obj" & vbLf & body & vbLf & "endobj" & vbLf)
                      End Sub
            obj("<< /Type /Catalog /Pages 2 0 R >>")
            obj("<< /Type /Pages /Count " & pages.Count & " /Kids [" & String.Join(" ", pages.Select(Function(p, i) (3 + i * 3) & " 0 R")) & "] >>")
            For i = 0 To pages.Count - 1
                Dim n = 3 + i * 3
                obj($"<< /Type /Page /Parent 2 0 R /MediaBox [0 0 595 842] /Resources << /XObject << /P {n + 2} 0 R >> >> /Contents {n + 1} 0 R >>")
                Const draw As String = "q 595 0 0 842 0 0 cm /P Do Q"
                obj($"<< /Length {draw.Length} >>" & vbLf & "stream" & vbLf & draw & vbLf & "endstream")
                offsets.Add(fs.Position)
                put($"{n + 2} 0 obj" & vbLf & $"<< /Type /XObject /Subtype /Image /Width {width} /Height {height} /ColorSpace /DeviceRGB /BitsPerComponent 8 /Filter /DCTDecode /Length {pages(i).Length} >>" & vbLf & "stream" & vbLf)
                fs.Write(pages(i), 0, pages(i).Length)
                put(vbLf & "endstream" & vbLf & "endobj" & vbLf)
            Next
            Dim xref = fs.Position
            put("xref" & vbLf & "0 " & (offsets.Count + 1) & vbLf & "0000000000 65535 f " & vbLf)
            For Each o In offsets : put(o.ToString("0000000000") & " 00000 n " & vbLf) : Next
            put("trailer" & vbLf & $"<< /Size {offsets.Count + 1} /Root 1 0 R >>" & vbLf & "startxref" & vbLf & xref & vbLf & "%%EOF" & vbLf)
        End Using
    End Sub
End Module
