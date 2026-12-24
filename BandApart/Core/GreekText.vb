Imports System.Text

''' <summary>
''' Old MP3 files often hold Greek titles in the Windows Greek alphabet, but marked as Western European. "Φταίω" then
''' shows up as "Öôáßù". This turns such texts back and leaves real French, German or Nordic names alone.
''' </summary>
Public Module GreekText
    Private ReadOnly Greek As Encoding = Load()

    Private Function Load() As Encoding
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance)
        Return Encoding.GetEncoding(1253, EncoderFallback.ExceptionFallback, DecoderFallback.ExceptionFallback)
    End Function

    Public Function Fix(text As String) As String
        If String.IsNullOrEmpty(text) OrElse text.Any(Function(c) AscW(c) > 255) OrElse Not LooksWrong(text) Then Return text
        Try
            Dim r = Greek.GetString(Encoding.Latin1.GetBytes(text))
            Return If(r.Any(Function(c) c >= "Ά"c AndAlso c <= "ώ"c), r, text)
        Catch ex As DecoderFallbackException
            Return text           ' a character that the Greek alphabet does not have
        End Try
    End Function

    ''' <summary>In Western names accented letters stand between plain ones. Whole words of them are Greek.</summary>
    Private Function LooksWrong(text As String) As Boolean
        Dim whole = 0, longest = 0, mixed = 0
        For Each word In text.Split({" "c, "-"c, "."c, ","c, "("c, ")"c, "/"c, "&"c, "'"c, "!"c, "?"c, ":"c, "_"c}, StringSplitOptions.RemoveEmptyEntries)
            Dim high = word.Where(Function(c) AscW(c) >= &HA0).Count()
            Dim plain = word.Where(Function(c) (c >= "a"c AndAlso c <= "z"c) OrElse (c >= "A"c AndAlso c <= "Z"c)).Count()
            If high = 0 Then Continue For
            If plain = 0 Then
                whole += 1
                longest = Math.Max(longest, high)
            Else
                mixed += 1
            End If
        Next
        Return whole > mixed AndAlso (longest >= 3 OrElse whole >= 2)
    End Function
End Module
