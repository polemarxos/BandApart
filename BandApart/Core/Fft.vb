''' <summary>In-place radix-2 complex FFT with precomputed tables. One instance can be shared between threads.</summary>
Public NotInheritable Class Fft
    Public ReadOnly Size As Integer
    Private ReadOnly _cos() As Single
    Private ReadOnly _sin() As Single
    Private ReadOnly _rev() As Integer

    Public Sub New(size As Integer)
        If size < 2 OrElse (size And (size - 1)) <> 0 Then Throw New ArgumentException("size must be a power of two")
        Me.Size = size
        _cos = New Single(size \ 2 - 1) {}
        _sin = New Single(size \ 2 - 1) {}
        For i = 0 To size \ 2 - 1
            _cos(i) = CSng(Math.Cos(2 * Math.PI * i / size))
            _sin(i) = CSng(-Math.Sin(2 * Math.PI * i / size))
        Next
        _rev = New Integer(size - 1) {}
        Dim bits = Numerics.BitOperations.Log2(CUInt(size))
        For i = 0 To size - 1
            Dim r = 0
            For b = 0 To bits - 1
                If (i And (1 << b)) <> 0 Then r = r Or (1 << (bits - 1 - b))
            Next
            _rev(i) = r
        Next
    End Sub

    Public Sub Forward(re() As Single, im() As Single)
        Transform(re, im)
    End Sub

    ''' <summary>Inverse transform including the 1/N factor.</summary>
    Public Sub Inverse(re() As Single, im() As Single)
        ' swapping real and imaginary parts turns the forward transform into the inverse one
        Transform(im, re)
        Dim k = 1.0F / Size
        For i = 0 To Size - 1
            re(i) *= k
            im(i) *= k
        Next
    End Sub

    Private Sub Transform(re() As Single, im() As Single)
        Dim n = Size
        For i = 0 To n - 1
            Dim j = _rev(i)
            If j > i Then
                Dim t = re(i) : re(i) = re(j) : re(j) = t
                t = im(i) : im(i) = im(j) : im(j) = t
            End If
        Next
        Dim half = 1
        While half < n
            Dim stride = n \ (half * 2)
            For first = 0 To n - 1 Step half * 2
                Dim k = 0
                For a = first To first + half - 1
                    Dim b = a + half
                    Dim c = _cos(k), s = _sin(k)
                    Dim xr = re(b) * c - im(b) * s
                    Dim xi = re(b) * s + im(b) * c
                    re(b) = re(a) - xr
                    im(b) = im(a) - xi
                    re(a) += xr
                    im(a) += xi
                    k += stride
                Next
            Next
            half *= 2
        End While
    End Sub

    Public Shared Function Hann(n As Integer) As Single()
        Dim w(n - 1) As Single
        For i = 0 To n - 1
            w(i) = CSng(0.5 - 0.5 * Math.Cos(2 * Math.PI * i / n))
        Next
        Return w
    End Function
End Class

''' <summary>Transform of odd x M points (15 x 512 = 7680, 5 x 1024 = 5120): some short transforms, joined by one sum. The vocals models need these sizes.</summary>
Public NotInheritable Class LongFft
    Public ReadOnly Size As Integer
    Private ReadOnly Odd As Integer
    Private ReadOnly M As Integer
    Private ReadOnly _short As Fft
    Private ReadOnly _cos() As Single
    Private ReadOnly _sin() As Single

    Public Sub New(odd As Integer, m As Integer)
        Me.Odd = odd
        Me.M = m
        Size = odd * m
        _short = New Fft(m)
        _cos = New Single(Size - 1) {}
        _sin = New Single(Size - 1) {}
        For i = 0 To Size - 1
            _cos(i) = CSng(Math.Cos(2 * Math.PI * i / Size))
            _sin(i) = CSng(-Math.Sin(2 * Math.PI * i / Size))
        Next
    End Sub

    Public Sub Forward(re() As Single, im() As Single)
        Dim a(Odd - 1)() As Single, b(Odd - 1)() As Single
        For r = 0 To Odd - 1
            Dim x(M - 1) As Single, y(M - 1) As Single
            For i = 0 To M - 1
                x(i) = re(i * Odd + r)
                y(i) = im(i * Odd + r)
            Next
            _short.Forward(x, y)
            a(r) = x
            b(r) = y
        Next
        For k = 0 To Size - 1
            Dim j = k And (M - 1)
            Dim sr = a(0)(j), si = b(0)(j)
            Dim t = 0
            For r = 1 To Odd - 1
                t += k
                If t >= Size Then t -= Size
                Dim c = _cos(t), s = _sin(t)
                sr += a(r)(j) * c - b(r)(j) * s
                si += a(r)(j) * s + b(r)(j) * c
            Next
            re(k) = sr
            im(k) = si
        Next
    End Sub

    ''' <summary>Inverse transform including the 1/N factor.</summary>
    Public Sub Inverse(re() As Single, im() As Single)
        Forward(im, re)
        Dim g = 1.0F / Size
        For i = 0 To Size - 1
            re(i) *= g
            im(i) *= g
        Next
    End Sub
End Class
