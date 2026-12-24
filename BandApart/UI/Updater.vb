Imports System.IO
Imports System.IO.Compression
Imports System.Net.Http
Imports System.Security.Cryptography
Imports System.Text.Json
Imports System.Threading.Tasks

Public Class UpdateInfo
    Public Property Version As Version
    Public Property Notes As String = ""
    Public Property ZipUrl As String = ""
    Public Property SumsUrl As String = ""
End Class

''' <summary>
''' Self-update from GitHub Releases. Always takes the small portable zip by its exact name (never the installer), checks
''' it against SHA256SUMS.txt, then swaps the exe: a running exe can be renamed but not overwritten.
''' </summary>
Public Module Updater
    Private Const Repo As String = "polemarxos/BandApart"
    Private Const ZipName As String = "BandApart-win-x64.zip"

    Public Function Current() As Version
        Return GetType(Updater).Assembly.GetName().Version
    End Function

    Private Function Client() As HttpClient
        Dim c As New HttpClient With {.Timeout = TimeSpan.FromMinutes(10)}
        c.DefaultRequestHeaders.UserAgent.ParseAdd("BandApart/" & Current().ToString(3))
        Return c
    End Function

    ''' <summary>The newer release, or Nothing.</summary>
    Public Async Function CheckAsync() As Task(Of UpdateInfo)
        Using c = Client()
            c.Timeout = TimeSpan.FromSeconds(20)
            Using r = Await c.GetAsync("https://api.github.com/repos/" & Repo & "/releases/latest")
                If r.StatusCode = Net.HttpStatusCode.NotFound Then Return Nothing      ' no release yet
                r.EnsureSuccessStatusCode()
                Using doc = JsonDocument.Parse(Await r.Content.ReadAsStringAsync())
                    Dim root = doc.RootElement
                    Dim info As New UpdateInfo With {.Version = UpdateLogic.ParseVersion(root.GetProperty("tag_name").GetString()), .Notes = If(root.GetProperty("body").GetString(), "")}
                    Dim cut = info.Notes.IndexOf(vbLf & "---")
                    If cut > 0 Then info.Notes = info.Notes.Substring(0, cut)
                    info.Notes = info.Notes.Trim()
                    Dim prefix = "https://github.com/" & Repo & "/releases/download/"
                    For Each a In root.GetProperty("assets").EnumerateArray()
                        Dim name = a.GetProperty("name").GetString(), url = a.GetProperty("browser_download_url").GetString()
                        If Not url.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) Then Continue For
                        If name = ZipName Then info.ZipUrl = url
                        If name = "SHA256SUMS.txt" Then info.SumsUrl = url
                    Next
                    Return If(info.ZipUrl <> "" AndAlso info.SumsUrl <> "" AndAlso UpdateLogic.IsNewer(info.Version, Current()), info, Nothing)
                End Using
            End Using
        End Using
    End Function

    ''' <summary>Downloads the update and puts it in place. The caller restarts the app.</summary>
    Public Async Function InstallAsync(info As UpdateInfo) As Task
        Dim exe = Environment.ProcessPath
        Dim fresh = exe & ".new"
        Using c = Client()
            Dim expected = UpdateLogic.HashFromSums(Await c.GetStringAsync(info.SumsUrl), ZipName)
            Dim data = Await c.GetByteArrayAsync(info.ZipUrl)
            If expected = "" OrElse Convert.ToHexString(SHA256.HashData(data)).ToLowerInvariant() <> expected Then Throw New InvalidDataException(Lang.T("Η ενημέρωση δεν πέρασε τον έλεγχο γνησιότητας.", "The update did not pass the checksum check."))
            Using z As New ZipArchive(New MemoryStream(data))
                Dim e = z.Entries.FirstOrDefault(Function(x) x.Name = "BandApart.exe")
                If e Is Nothing Then Throw New InvalidDataException("BandApart.exe is missing from the update.")
                e.ExtractToFile(fresh, True)
            End Using
        End Using
        File.Move(exe, exe & ".old", True)
        Try
            File.Move(fresh, exe)
        Catch
            File.Move(exe & ".old", exe)
            Throw
        End Try
    End Function

    Public Sub RemoveOld()
        Try
            Dim old = Environment.ProcessPath & ".old"
            If File.Exists(old) Then File.Delete(old)
        Catch
            ' still closing: it is removed at the next start
        End Try
    End Sub
End Module
