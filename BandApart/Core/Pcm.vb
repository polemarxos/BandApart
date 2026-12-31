Imports System.IO
Imports System.IO.MemoryMappedFiles

''' <summary>
''' Stems are stored as raw 16-bit stereo at 44.1 kHz and half level: a single stem can peak higher than the finished
''' song, and the spare 6 dB keep it from clipping. Files are read in place, so long songs need little memory.
''' </summary>
Public Module Pcm
    Public Const Rate As Integer = 44100
    Public Const Headroom As Single = 2.0F
    Public Const PeakBlock As Integer = 1024
End Module

Public NotInheritable Class PcmWriter
    Implements IDisposable

    Private ReadOnly _fs As FileStream
    Private _buf() As Short = New Short(8191) {}
    Private _bytes() As Byte = New Byte(16383) {}

    Public Sub New(path As String)
        _fs = New FileStream(path, FileMode.Create, FileAccess.Write, FileShare.Read, 1 << 20)
    End Sub

    ''' <summary>The same format into a file that is already open.</summary>
    Public Shared Sub WriteTo(target As Stream, left() As Single, right() As Single, offset As Integer, frames As Integer)
        Dim bytes(131071) As Byte
        Dim p = 0
        For i = offset To offset + frames - 1
            Dim a = CInt(ToShort(left(i))), b = CInt(ToShort(right(i)))
            bytes(p) = CByte(a And 255) : bytes(p + 1) = CByte((a >> 8) And 255)
            bytes(p + 2) = CByte(b And 255) : bytes(p + 3) = CByte((b >> 8) And 255)
            p += 4
            If p = bytes.Length Then target.Write(bytes, 0, p) : p = 0
        Next
        If p > 0 Then target.Write(bytes, 0, p)
    End Sub

    ''' <summary>Writes frames of separate left/right data.</summary>
    Public Sub Write(left() As Single, right() As Single, offset As Integer, frames As Integer)
        If frames <= 0 Then Return
        If _buf.Length < frames * 2 Then _buf = New Short(frames * 2 - 1) {}
        For i = 0 To frames - 1
            _buf(i * 2) = ToShort(left(offset + i))
            _buf(i * 2 + 1) = ToShort(right(offset + i))
        Next
        If _bytes.Length < frames * 4 Then _bytes = New Byte(frames * 4 - 1) {}
        Buffer.BlockCopy(_buf, 0, _bytes, 0, frames * 4)
        _fs.Write(_bytes, 0, frames * 4)
    End Sub

    Private Shared Function ToShort(v As Single) As Short
        Dim x = v * (32767.0F / Pcm.Headroom)
        If Single.IsNaN(x) Then Return 0
        If x > 32767.0F Then Return Short.MaxValue
        If x < -32768.0F Then Return Short.MinValue
        Return CShort(Math.Round(x))
    End Function

    Public Sub Dispose() Implements IDisposable.Dispose
        _fs.Dispose()
    End Sub
End Class

Public NotInheritable Class PcmReader
    Implements IDisposable

    Private ReadOnly _map As MemoryMappedFile
    Private ReadOnly _view As MemoryMappedViewAccessor
    Public ReadOnly Frames As Long

    Private ReadOnly _more As New List(Of PcmReader)

    ''' <summary>Several files with | between them are read as their sum.</summary>
    Public Sub New(path As String)
        Dim names = path.Split("|"c)
        For i = 1 To names.Length - 1 : _more.Add(New PcmReader(names(i))) : Next
        path = names(0)
        Dim len = New FileInfo(path).Length
        Frames = len \ 4
        If Frames = 0 Then Throw New InvalidDataException("Empty audio file: " & path)
        _map = MemoryMappedFile.CreateFromFile(New FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read), Nothing, 0,
                                               MemoryMappedFileAccess.Read, HandleInheritability.None, False)
        _view = _map.CreateViewAccessor(0, len, MemoryMappedFileAccess.Read)
    End Sub

    ''' <summary>Interleaved samples; anything outside the file is silence.</summary>
    Public Sub Read(frame As Long, buffer() As Short, count As Integer)
        Dim first = CInt(Math.Clamp(-frame, 0L, CLng(count)))
        Dim n = CInt(Math.Clamp(Frames - (frame + first), 0L, CLng(count - first)))
        If first > 0 Then Array.Clear(buffer, 0, first * 2)
        If n > 0 Then _view.ReadArray(Of Short)((frame + first) * 4, buffer, first * 2, n * 2)
        If first + n < count Then Array.Clear(buffer, (first + n) * 2, (count - first - n) * 2)
        If _more.Count = 0 Then Return
        Dim other(count * 2 - 1) As Short
        For Each m In _more
            m.Read(frame, other, count)
            For i = 0 To count * 2 - 1 : buffer(i) = CShort(Math.Clamp(CInt(buffer(i)) + other(i), -32768, 32767)) : Next
        Next
    End Sub

    Public Sub Dispose() Implements IDisposable.Dispose
        For Each m In _more : m.Dispose() : Next
        _view.Dispose()
        _map.Dispose()
    End Sub
End Class

''' <summary>The decoded song (32-bit float stereo file).</summary>
Public NotInheritable Class FloatReader
    Implements IDisposable

    Private ReadOnly _map As MemoryMappedFile
    Private ReadOnly _view As MemoryMappedViewAccessor
    Public ReadOnly Frames As Long

    Public Sub New(path As String)
        Dim len = New FileInfo(path).Length
        Frames = len \ 8
        If Frames = 0 Then Throw New InvalidDataException(Lang.T("Το αρχείο δεν περιέχει ήχο.", "The file has no audio."))
        _map = MemoryMappedFile.CreateFromFile(New FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read), Nothing, 0,
                                               MemoryMappedFileAccess.Read, HandleInheritability.None, False)
        _view = _map.CreateViewAccessor(0, len, MemoryMappedFileAccess.Read)
    End Sub

    ''' <summary>Copies frames to left/right. Outside the song the audio is mirrored (as the models were trained), then silent.</summary>
    Public Sub Read(frame As Long, left() As Single, right() As Single, count As Integer)
        Dim tmp(count * 2 - 1) As Single
        Dim first = CInt(Math.Clamp(-frame, 0L, CLng(count)))
        Dim n = CInt(Math.Clamp(Frames - (frame + first), 0L, CLng(count - first)))
        If n > 0 Then _view.ReadArray(Of Single)((frame + first) * 8, tmp, first * 2, n * 2)
        For i = 0 To count - 1
            If i >= first AndAlso i < first + n Then
                left(i) = tmp(i * 2)
                right(i) = tmp(i * 2 + 1)
            Else
                Dim p = frame + i
                If p < 0 Then p = -p
                If p >= Frames Then p = 2 * Frames - 2 - p
                If p >= 0 AndAlso p < Frames Then
                    left(i) = _view.ReadSingle(p * 8)
                    right(i) = _view.ReadSingle(p * 8 + 4)
                Else
                    left(i) = 0
                    right(i) = 0
                End If
            End If
        Next
    End Sub

    Public Sub Dispose() Implements IDisposable.Dispose
        _view.Dispose()
        _map.Dispose()
    End Sub
End Class
