Public Enum StemKind
    Vocals = 0
    Drums = 1
    Bass = 2
    Guitar = 3
    Piano = 4
    Other = 5
End Enum

Public Module Stems
    ''' <summary>What the separation makes.</summary>
    Public Const Count As Integer = 6
    ''' <summary>All kinds of tracks a song can have: also the user's recording and what the extra splits make.</summary>
    Public Const Tracks As Integer = 15
    Public Const Recording As Integer = 6
    Public Const Backing As Integer = 7
    Public Const Snare As Integer = 8
    Public Const Toms As Integer = 9
    Public Const Cymbals As Integer = 10
    ''' <summary>The first of the places for instruments that were found in "Other"; which one it is, the song knows.</summary>
    Public Const Extra As Integer = 11
    Public Const Extras As Integer = 4
    ''' <summary>From top to bottom in the mixer.</summary>
    Public ReadOnly Order As Integer() = {0, 7, 1, 8, 9, 10, 2, 3, 4, 11, 12, 13, 14, 5, 6}
    Public ReadOnly Ids As String() = {"vocals", "drums", "bass", "guitar", "piano", "other", "recording", "backing", "snare", "toms", "cymbals", "extra1", "extra2", "extra3", "extra4"}

    Public Function Name(k As Integer) As String
        Select Case k
            Case 0 : Return Lang.T("Φωνή", "Vocals")
            Case 1 : Return Lang.T("Ντραμς", "Drums")
            Case 2 : Return Lang.T("Μπάσο", "Bass")
            Case 3 : Return Lang.T("Κιθάρα", "Guitar")
            Case 4 : Return Lang.T("Πιάνο", "Piano")
            Case 5 : Return Lang.T("Άλλα όργανα", "Other")
            Case Backing : Return Lang.T("Δεύτερες φωνές", "Backing vocals")
            Case Snare : Return Lang.T("Ταμπούρο", "Snare")
            Case Toms : Return Lang.T("Τομ", "Toms")
            Case Cymbals : Return Lang.T("Πιατίνια", "Cymbals")
            Case >= Extra : Return Lang.T("Όργανο ", "Instrument ") & (k - Extra + 1)
            Case Else : Return Lang.T("Ηχογράφηση", "Recording")
        End Select
    End Function
End Module

''' <summary>How a separation network is fed and what it returns.</summary>
Public Class ModelSpec
    Public Property Id As String
    Public Property Name As String
    Public Property AssetId As String
    Public Property Chunk As Integer          ' samples per run
    Public Property HopLength As Integer      ' distance between runs
    Public Property Fade As Integer
    Public Property LeadIn As Integer         ' how far before the song the first run starts
    Public Property Order As StemKind()       ' output order -> stem
    Public Property NeedVramGb As Double      ' for the automatic choice
    Public Property Spectral As Boolean
    Public Property SpectrumHop As Integer = 512
    ''' <summary>The song is brought to a standard level before the network hears it.</summary>
    Public Property Level As Boolean

    ''' <summary>Has only steps that a graphics card can do; the log says when one of them runs elsewhere after all.</summary>
    Public Property WholeOnGpu As Boolean

    ''' <summary>Splits the vocals: returns everything but the lead voice.</summary>
    Public Shared ReadOnly LeadBacking As New ModelSpec With {.Id = "kara", .Name = "UVR KARA 2", .AssetId = "model-kara", .Chunk = 261120, .HopLength = 245760,
        .Fade = 15360, .LeadIn = 15360, .Order = {StemKind.Vocals}, .WholeOnGpu = True}

    ''' <summary>Splits the drums: kick, snare, toms, cymbals.</summary>
    Public Shared ReadOnly DrumPieces As New ModelSpec With {.Id = "drums", .Name = "MDX23C DrumSep", .AssetId = "model-drums", .Chunk = 130560, .HopLength = 65280,
        .Fade = 65280, .LeadIn = 65280, .Order = {CType(0, StemKind), CType(1, StemKind), CType(2, StemKind), CType(3, StemKind)}, .Spectral = True, .WholeOnGpu = True}

    ''' <summary>Knows only "voice" and "everything else". A second opinion on the vocals, see VocalCleaner.</summary>
    Public Shared ReadOnly VocalsOnly As New ModelSpec With {.Id = "vocals", .Name = "Kim Vocal 2", .AssetId = "model-vocals", .Chunk = 261120, .HopLength = 245760,
        .Fade = 15360, .LeadIn = 15360, .Order = {StemKind.Vocals}}

    ''' <summary>The big second opinion. Its file holds only the weights here; how they are used is in the app, see Separator.MapFor.</summary>
    Public Shared ReadOnly VocalsBig As New ModelSpec With {.Id = "vocals-big", .Name = "Mel-RoFormer", .AssetId = "model-vocals-big", .Chunk = 352800, .HopLength = 176400,
        .Fade = 88200, .LeadIn = 88200, .Order = {StemKind.Vocals}, .Spectral = True, .SpectrumHop = 441, .WholeOnGpu = True}

    Public Shared Function Vocals(big As Boolean) As ModelSpec
        Return If(big, VocalsBig, VocalsOnly)
    End Function

    Public Shared ReadOnly All As ModelSpec() = {
        New ModelSpec With {.Id = "sw13", .Name = "BS-RoFormer SW", .AssetId = "model-sw13", .Chunk = 588800, .HopLength = 294400, .Fade = 58880, .LeadIn = 294400,
            .Order = {StemKind.Bass, StemKind.Drums, StemKind.Other, StemKind.Vocals, StemKind.Guitar, StemKind.Piano}, .NeedVramGb = 7.5, .Spectral = True},
        New ModelSpec With {.Id = "sw4", .Name = "BS-RoFormer SW Lite", .AssetId = "model-sw4", .Chunk = 176400, .HopLength = 132300, .Fade = 44100, .LeadIn = 44100,
            .Order = {StemKind.Bass, StemKind.Drums, StemKind.Other, StemKind.Vocals, StemKind.Guitar, StemKind.Piano}, .NeedVramGb = 3.5, .Spectral = True},
        New ModelSpec With {.Id = "demucs", .Name = "Demucs 6s", .AssetId = "model-demucs", .Chunk = 343980, .HopLength = 257985, .Fade = 85995, .LeadIn = 0,
            .Order = {StemKind.Drums, StemKind.Bass, StemKind.Other, StemKind.Vocals, StemKind.Guitar, StemKind.Piano}, .NeedVramGb = 0, .Spectral = False, .Level = True}}

    Public Shared Function ById(id As String) As ModelSpec
        Return All.FirstOrDefault(Function(m) m.Id = id)
    End Function

    ''' <summary>The best model for this graphics memory (0 = no graphics card).</summary>
    Public Shared Function Best(vramGb As Double) As ModelSpec
        Return All.First(Function(m) vramGb >= m.NeedVramGb)
    End Function

    ''' <summary>The next lighter model, or Nothing.</summary>
    Public Function Lighter() As ModelSpec
        Dim i = Array.IndexOf(All, Me)
        Return If(i >= 0 AndAlso i < All.Length - 1, All(i + 1), Nothing)
    End Function

    Public Function ChunkCount(frames As Long) As Integer
        Return CInt(Math.Max(1, (frames + LeadIn + HopLength - 1) \ HopLength))
    End Function
End Class

''' <summary>The graphics card failed (out of memory, driver reset, bad numbers): a lighter model or the CPU may work.</summary>
Public Class GpuFailedException
    Inherits Exception
    Public Sub New(message As String, inner As Exception)
        MyBase.New(message, inner)
    End Sub
End Class
