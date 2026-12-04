Option Strict On
Option Explicit On

Imports System
Imports System.Collections.Generic
Imports System.Globalization
Imports System.Linq
Imports System.Net
Imports System.Text.Json
Imports System.Text.RegularExpressions
Imports System.Xml.Linq

''' <summary>
''' Driver channel the user wants to follow.
''' </summary>
Public Enum DriverChannel
    GameReady = 0
    Studio = 1
End Enum

''' <summary>
''' Result of an online driver lookup.
''' </summary>
Public Class DriverInfo
    Public Property Name As String = String.Empty
    Public Property Version As String = String.Empty
    Public Property ReleaseDate As String = String.Empty
    Public Property ReleaseNotesHtml As String = String.Empty
    Public Property DownloadUrl As String = String.Empty
    Public Property SizeMb As Double
    Public Property IsStudio As Boolean
End Class

''' <summary>
''' Expected, user-presentable problem during a driver check (no driver found, bad answer, ...).
''' It is caught at the top level and shown as a notification instead of crashing the tray app.
''' </summary>
Public Class DriverCheckException
    Inherits Exception

    Public Sub New(message As String)
        MyBase.New(message)
    End Sub

    Public Sub New(message As String, inner As Exception)
        MyBase.New(message, inner)
    End Sub
End Class

''' <summary>
''' GPU entry of NVIDIA's product lookup (product series id + product family id).
''' </summary>
Public Class GpuEntry
    Public Property Name As String = String.Empty
    Public Property Psid As String = String.Empty
    Public Property Pfid As String = String.Empty
End Class

''' <summary>
''' All logic that does not need Windows APIs: URL building, JSON/XML parsing, GPU matching, version compare.
''' Kept free of WinForms/WMI so it can be unit tested.
''' </summary>
Public Module DriverService

    Public Const AjaxServiceUrl As String = "https://gfwsl.geforce.com/services_toolkit/services/com/nvidia/services/AjaxDriverService.php"
    Public Const GpuLookupUrl As String = "https://www.nvidia.com/Download/API/lookupValueSearch.aspx?TypeID=3"

    ''' <summary>
    ''' Builds the lookup URL. Studio drivers are only published as DCH packages, therefore dch is forced to 1
    ''' for the Studio channel (the old code sent a non-existing dtcid=18 here and the app ended).
    ''' </summary>
    Public Function BuildLookupUrl(psid As String, pfid As String, osId As String, channel As DriverChannel, dch As Boolean) As String
        Dim useDch As Boolean = dch OrElse channel = DriverChannel.Studio
        Dim studioFlag As Integer = If(channel = DriverChannel.Studio, 1, 0)

        Return AjaxServiceUrl &
            "?func=DriverManualLookup" &
            "&psid=" & Uri.EscapeDataString(psid) &
            "&pfid=" & Uri.EscapeDataString(pfid) &
            "&osID=" & Uri.EscapeDataString(osId) &
            "&languageCode=1033" &
            "&beta=0&isWHQL=1&dltype=-1" &
            "&dch=" & If(useDch, "1", "0") &
            "&upCRD=" & studioFlag.ToString(CultureInfo.InvariantCulture) &
            "&qnf=0&sort1=0&numberOfResults=10"
    End Function

    ''' <summary>
    ''' All query variants to try for one osID, most specific first. The Studio lookup is sensitive to the exact
    ''' parameter set, so after the normal query the same parameters NVIDIA's own driver page sends are tried too.
    ''' </summary>
    Public Function BuildLookupUrls(psid As String, pfid As String, osId As String, channel As DriverChannel, dch As Boolean) As List(Of String)
        Dim urls As New List(Of String)
        urls.Add(BuildLookupUrl(psid, pfid, osId, channel, dch))

        Dim studioFlag As Integer = If(channel = DriverChannel.Studio, 1, 0)
        urls.Add(AjaxServiceUrl &
            "?func=DriverManualLookup" &
            "&psid=" & Uri.EscapeDataString(psid) &
            "&pfid=" & Uri.EscapeDataString(pfid) &
            "&osID=" & Uri.EscapeDataString(osId) &
            "&languageCode=1033&isWHQL=0&beta=null&dltype=-1&dch=1" &
            "&upCRD=" & studioFlag.ToString(CultureInfo.InvariantCulture) &
            "&qnf=0&ctk=null")
        Return urls
    End Function

    ''' <summary>
    ''' Parses the JSON answer of AjaxDriverService. Returns Nothing when the answer is valid but contains no driver.
    ''' Throws DriverCheckException when the answer is not what we expect.
    ''' </summary>
    Public Function ParseLookupResponse(json As String) As DriverInfo
        Return ParseLookupResponse(json, Nothing)
    End Function

    Public Function ParseLookupResponse(json As String, channel As DriverChannel?) As DriverInfo
        If String.IsNullOrWhiteSpace(json) Then
            Throw New DriverCheckException("NVIDIA returned an empty answer.")
        End If

        Dim doc As JsonDocument
        Try
            doc = JsonDocument.Parse(json)
        Catch ex As JsonException
            Throw New DriverCheckException("NVIDIA returned an answer that is not valid JSON.", ex)
        End Try

        Using doc
            Dim root As JsonElement = doc.RootElement
            If root.ValueKind <> JsonValueKind.Object Then
                Throw New DriverCheckException("NVIDIA returned an unexpected answer format.")
            End If

            Dim ids As JsonElement
            If Not root.TryGetProperty("IDS", ids) OrElse ids.ValueKind <> JsonValueKind.Array OrElse ids.GetArrayLength() = 0 Then
                Return Nothing
            End If

            Dim first As JsonElement = ids(0)
            If channel.HasValue Then
                ' several results: take the first one of the wanted channel, otherwise the first one
                For Each entry As JsonElement In ids.EnumerateArray()
                    Dim edl As JsonElement
                    If entry.ValueKind = JsonValueKind.Object AndAlso entry.TryGetProperty("downloadInfo", edl) AndAlso edl.ValueKind = JsonValueKind.Object Then
                        Dim isStudioEntry As Boolean = Decode(GetStr(edl, "Name")).IndexOf("studio", StringComparison.OrdinalIgnoreCase) >= 0
                        If isStudioEntry = (channel.Value = DriverChannel.Studio) AndAlso GetStr(edl, "Success").Trim() <> "0" Then
                            first = entry
                            Exit For
                        End If
                    End If
                Next
            End If

            Dim dl As JsonElement
            If first.ValueKind <> JsonValueKind.Object OrElse Not first.TryGetProperty("downloadInfo", dl) OrElse dl.ValueKind <> JsonValueKind.Object Then
                Return Nothing
            End If

            ' downloadInfo.Success = 0 means "no driver for these parameters" (e.g. unknown osID): not an error,
            ' the caller simply tries the next osID.
            If GetStr(dl, "Success").Trim() = "0" Then Return Nothing

            Dim version As String = GetStr(dl, "Version").Trim()
            If version.Length = 0 Then version = GetStr(dl, "DisplayVersion").Trim()
            If version.Length = 0 Then Return Nothing

            Dim info As New DriverInfo With {
                .Name = Decode(GetStr(dl, "Name")),
                .Version = version,
                .ReleaseDate = Decode(GetStr(dl, "ReleaseDateTime")),
                .ReleaseNotesHtml = Decode(GetStr(dl, "ReleaseNotes")),
                .DownloadUrl = NormalizeUrl(Decode(GetStr(dl, "DownloadURL"))),
                .SizeMb = ParseSizeMb(GetStr(dl, "DownloadURLFileSize"))
            }
            info.IsStudio = info.Name.IndexOf("studio", StringComparison.OrdinalIgnoreCase) >= 0

            If String.IsNullOrEmpty(info.DownloadUrl) Then
                Throw New DriverCheckException("NVIDIA's answer lists driver " & info.Version & " but contains no download link.")
            End If
            If Not Uri.IsWellFormedUriString(info.DownloadUrl, UriKind.Absolute) Then
                Throw New DriverCheckException($"NVIDIA returned an invalid download link ({info.DownloadUrl}).")
            End If

            Return info
        End Using
    End Function

    Private Function GetStr(el As JsonElement, name As String) As String
        Dim v As JsonElement
        If el.TryGetProperty(name, v) Then
            Select Case v.ValueKind
                Case JsonValueKind.String
                    Return If(v.GetString(), String.Empty)
                Case JsonValueKind.Number
                    Return v.GetRawText()
            End Select
        End If
        Return String.Empty
    End Function

    ' NVIDIA url-encodes some fields (e.g. release notes: %3Cb%3E...), others are plain.
    Private Function Decode(value As String) As String
        If String.IsNullOrEmpty(value) Then Return String.Empty
        If value.Contains("%") Then
            Try
                Return WebUtility.UrlDecode(value)
            Catch
                Return value
            End Try
        End If
        Return value
    End Function

    Private Function NormalizeUrl(url As String) As String
        If String.IsNullOrWhiteSpace(url) Then Return String.Empty
        url = url.Trim()
        If url.StartsWith("//", StringComparison.Ordinal) Then url = "https:" & url
        If url.StartsWith("http://", StringComparison.OrdinalIgnoreCase) Then url = "https://" & url.Substring(7)
        Return url
    End Function

    ' "874.43 MB" -> 874.43 ; "1.02 GB" -> 1044.48
    Public Function ParseSizeMb(text As String) As Double
        If String.IsNullOrWhiteSpace(text) Then Return 0
        Dim m As Match = Regex.Match(text, "([0-9]+(?:[.,][0-9]+)?)\s*(KB|MB|GB)?", RegexOptions.IgnoreCase)
        If Not m.Success Then Return 0
        Dim num As Double
        If Not Double.TryParse(m.Groups(1).Value.Replace(","c, "."c), NumberStyles.Float, CultureInfo.InvariantCulture, num) Then Return 0
        Select Case m.Groups(2).Value.ToUpperInvariant()
            Case "GB" : Return num * 1024
            Case "KB" : Return num / 1024
            Case Else : Return num
        End Select
    End Function

    ''' <summary>
    ''' Converts the Windows driver version (e.g. 32.0.15.6636) to NVIDIA's public number (566.36).
    ''' </summary>
    Public Function ToNvidiaVersion(windowsDriverVersion As String) As String
        If String.IsNullOrWhiteSpace(windowsDriverVersion) Then Return "0.00"
        Dim digits As String = windowsDriverVersion.Replace(".", String.Empty).Trim()
        If digits.Length < 5 Then Return "0.00"
        digits = digits.Substring(digits.Length - 5, 5)
        Return digits.Substring(0, 3) & "." & digits.Substring(3)
    End Function

    ''' <summary>
    ''' Numeric comparison of driver versions. The old code compared strings, which breaks as soon as the
    ''' number of digits differs.
    ''' </summary>
    Public Function IsNewer(onlineVersion As String, installedVersion As String) As Boolean
        Dim o As Decimal, i As Decimal
        If Not Decimal.TryParse(onlineVersion, NumberStyles.Number, CultureInfo.InvariantCulture, o) Then Return False
        If Not Decimal.TryParse(installedVersion, NumberStyles.Number, CultureInfo.InvariantCulture, i) Then Return True
        Return o > i
    End Function

    ''' <summary>
    ''' Parses NVIDIA's GPU lookup XML (psid = ParentID attribute, pfid = Value element).
    ''' </summary>
    Public Function ParseGpuList(xml As String) As List(Of GpuEntry)
        Dim result As New List(Of GpuEntry)
        Dim doc As XDocument
        Try
            doc = XDocument.Parse(xml)
        Catch ex As Exception
            Throw New DriverCheckException("NVIDIA's GPU list could not be read.", ex)
        End Try

        For Each lv As XElement In doc.Descendants("LookupValue")
            Dim name As String = lv.Element("Name")?.Value
            Dim pfid As String = lv.Element("Value")?.Value
            Dim psid As String = lv.Attribute("ParentID")?.Value
            If Not String.IsNullOrWhiteSpace(name) AndAlso Not String.IsNullOrWhiteSpace(pfid) AndAlso Not String.IsNullOrWhiteSpace(psid) Then
                result.Add(New GpuEntry With {.Name = name.Trim(), .Pfid = pfid.Trim(), .Psid = psid.Trim()})
            End If
        Next
        Return result
    End Function

    ''' <summary>
    ''' "NVIDIA GeForce RTX 4070 SUPER" -> "geforce rtx 4070 super". The old regex for the memory size never
    ''' matched ("\\d" instead of "\d").
    ''' </summary>
    Public Function NormalizeGpuName(name As String) As String
        If name Is Nothing Then Return String.Empty
        Dim n As String = name.ToLowerInvariant()
        n = Regex.Replace(n, "^\s*nvidia\s+", String.Empty)
        n = Regex.Replace(n, "\s+\d+\s*gb\b", String.Empty)
        n = Regex.Replace(n, "\s+max-q( design)?\b", String.Empty)
        n = Regex.Replace(n, "\s+", " ").Trim()
        Return n
    End Function

    ''' <summary>
    ''' Finds psid/pfid for a graphics card. Exact match first, then the closest (shortest) name that contains
    ''' the card name. The old code took the LAST partial match, e.g. "RTX 4070" ended up as "RTX 4070 Ti SUPER".
    ''' Returns Nothing when nothing fits.
    ''' </summary>
    Public Function FindGpu(gpus As IEnumerable(Of GpuEntry), cardName As String, isNotebook As Boolean) As GpuEntry
        Dim wanted As String = NormalizeGpuName(cardName)
        wanted = Regex.Replace(wanted, "\s+(laptop|notebook)( gpu)?\b", String.Empty).Trim()
        If wanted.Length = 0 Then Return Nothing

        For Each pass As Integer In {0, 1}
            ' pass 0: respect notebook/desktop, pass 1: fallback to desktop
            Dim wantLaptop As Boolean = If(pass = 0, isNotebook, False)
            If pass = 1 AndAlso Not isNotebook Then Exit For

            Dim candidates As New List(Of GpuEntry)
            For Each g As GpuEntry In gpus
                Dim n As String = g.Name.ToLowerInvariant()
                Dim gIsLaptop As Boolean = n.Contains("laptop") OrElse n.Contains("notebook")
                If gIsLaptop <> wantLaptop Then Continue For

                Dim gn As String = Regex.Replace(n, "\s+(laptop|notebook)( gpu)?\b", String.Empty).Trim()
                gn = Regex.Replace(gn, "\s+", " ")
                If gn = wanted Then Return g
                If gn.Contains(wanted) Then candidates.Add(g)
            Next

            If candidates.Count > 0 Then
                Return candidates.OrderBy(Function(c) c.Name.Length).First()
            End If
        Next

        Return Nothing
    End Function

    ''' <summary>
    ''' Maps the Windows version to NVIDIA's osID. Returns the ids to try, most specific first.
    ''' </summary>
    Public Function OsIdCandidates(osBuild As Integer, is64Bit As Boolean) As String()
        If Not is64Bit Then Return {"56"}
        If osBuild >= 22000 Then Return {"135", "57"}   ' Windows 11, fall back to Windows 10 64-bit
        Return {"57"}                                     ' Windows 10 64-bit
    End Function

    ''' <summary>
    ''' Applies the user's channel choice to a lookup result. When the user wants Studio, a Game Ready driver
    ''' is never offered as a replacement.
    ''' </summary>
    Public Sub EnsureChannel(info As DriverInfo, channel As DriverChannel)
        If info Is Nothing Then Return
        If channel = DriverChannel.Studio AndAlso Not info.IsStudio Then
            Throw New DriverCheckException(
                "NVIDIA returned no Studio driver for this graphics card (got """ & info.Name & """). " &
                "No Game Ready driver is offered because Studio-only mode is active.")
        End If
    End Sub

End Module
