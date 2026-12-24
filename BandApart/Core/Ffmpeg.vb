Imports System.Globalization
Imports System.IO
Imports System.Text
Imports System.Text.RegularExpressions
Imports System.Threading
Imports System.Threading.Tasks

Public Class MediaInfo
    Public Property Title As String = ""
    Public Property Artist As String = ""
    Public Property Seconds As Double
    Public Property HasAudio As Boolean
End Class

Public Module Ffmpeg
    Public ReadOnly Extensions As String() = {".mp3", ".flac", ".wav", ".m4a", ".aac", ".ogg", ".opus", ".wma", ".aiff", ".aif", ".alac", ".ape", ".mka", ".mp4", ".mkv", ".webm", ".avi", ".mov"}

    Public Property ExePath As String

    Private Function Exe() As String
        Return If(ExePath, Asset.ById("ffmpeg").Target())
    End Function

    Public Function IsMedia(file As String) As Boolean
        Return Extensions.Contains(Path.GetExtension(file).ToLowerInvariant())
    End Function

    Public Function Start(args As IEnumerable(Of String), Optional feedInput As Boolean = False) As Process
        Dim psi As New ProcessStartInfo(Exe()) With {
            .UseShellExecute = False, .CreateNoWindow = True, .RedirectStandardError = True,
            .StandardErrorEncoding = Encoding.UTF8, .RedirectStandardInput = True}
        psi.ArgumentList.Add("-hide_banner")
        If Not feedInput Then psi.ArgumentList.Add("-nostdin")
        For Each a In args : psi.ArgumentList.Add(a) : Next
        Dim p = Process.Start(psi)
        If Not feedInput Then p.StandardInput.Close()
        Return p
    End Function

    ''' <summary>Runs ffmpeg and returns what it printed; cancelling ends the process.</summary>
    Public Async Function RunAsync(args As IEnumerable(Of String), ct As CancellationToken, Optional ignoreExit As Boolean = False) As Task(Of String)
        Using p = Start(args)
            Dim errText = p.StandardError.ReadToEndAsync()
            Try
                Await p.WaitForExitAsync(ct).ConfigureAwait(False)
            Catch ex As OperationCanceledException
                Kill(p)
                Throw
            End Try
            Dim text = Await errText.ConfigureAwait(False)
            If p.ExitCode <> 0 AndAlso Not ignoreExit Then
                Log.Write("ffmpeg failed: " & text)
                Throw New IOException(LastLine(text))
            End If
            Return text
        End Using
    End Function

    Public Sub Kill(p As Process)
        Try
            If Not p.HasExited Then p.Kill(True)
            p.WaitForExit(3000)
        Catch
        End Try
    End Sub

    Public Function LastLine(text As String) As String
        Dim line = text.Split({vbCr, vbLf}, StringSplitOptions.RemoveEmptyEntries).LastOrDefault()
        Return If(line, "ffmpeg")
    End Function

    Public Async Function ProbeAsync(file As String, ct As CancellationToken) As Task(Of MediaInfo)
        Return ParseInfo(Await RunAsync({"-i", file}, ct, True).ConfigureAwait(False))
    End Function

    Public Function ParseInfo(text As String) As MediaInfo
        Dim r As New MediaInfo
        Dim m = Regex.Match(text, "Duration: (\d+):(\d\d):(\d\d(?:\.\d+)?)")
        If m.Success Then r.Seconds = Integer.Parse(m.Groups(1).Value) * 3600 + Integer.Parse(m.Groups(2).Value) * 60 + Double.Parse(m.Groups(3).Value, CultureInfo.InvariantCulture)
        r.HasAudio = Regex.IsMatch(text, "Stream #.*: Audio:")
        r.Title = Tag(text, "title")
        r.Artist = Tag(text, "artist")
        Return r
    End Function

    Private Function Tag(text As String, name As String) As String
        Dim m = Regex.Match(text, "^\s+" & name & "\s*: (.*)$", RegexOptions.Multiline Or RegexOptions.IgnoreCase)
        Return If(m.Success, GreekText.Fix(m.Groups(1).Value.Trim()), "")
    End Function

    ''' <summary>Any audio or video file -> 44.1 kHz stereo float, ready for the network.</summary>
    Public Function DecodeAsync(file As String, target As String, ct As CancellationToken) As Task(Of String)
        Return RunAsync({"-y", "-v", "error", "-i", file, "-map", "0:a:0", "-vn", "-ac", "2", "-ar", "44100", "-f", "f32le", target}, ct)
    End Function

    Public Function CodecArgs(format As String) As String()
        Select Case format
            Case "wav" : Return {"-c:a", "pcm_s16le"}
            Case "flac" : Return {"-c:a", "flac", "-sample_fmt", "s16"}
            Case Else : Return {"-c:a", "libmp3lame", "-b:a", "320k"}
        End Select
    End Function
End Module
