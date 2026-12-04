Option Strict On
Imports System.Management
Imports HtmlAgilityPack
Imports System.Globalization
Imports System.Net
Imports System.IO
Imports System.Collections
Imports System.Text.RegularExpressions
Imports System.Net.Http
Imports System.Threading
Imports System.Xml.Linq

Module nvidia_helper
    Public OSVer As String
    Public nvOS As String
    Public nvLang As String
    Public nvPFID As String
    Public nvPSID As String
    Public Lightmode As Boolean
    Public OnlineInfo As ArrayList = Nothing

    ' One shared client for the whole app. NVIDIA's service may refuse requests without a user agent.
    Private ReadOnly Http As HttpClient = CreateHttpClient()
    Private gpuListCache As List(Of GpuEntry) = Nothing

    Private Function CreateHttpClient() As HttpClient
        Dim client As New HttpClient() With {.Timeout = TimeSpan.FromSeconds(30)}
        client.DefaultRequestHeaders.UserAgent.ParseAdd("Mozilla/5.0 (Windows NT 10.0; Win64; x64) NV-Updater")
        Return client
    End Function

    ' Looks up the newest driver of the channel selected in the options (Game Ready or Studio).
    ' Returns the same list layout as before: 0 = version, 1 = release date, 2 = release notes (html),
    ' 3 = download link, 4 = size in MB. Throws DriverCheckException with a readable message instead of
    ' ending the whole app.
    Public Function GetOnlineDriver() As ArrayList
        Dim channel As DriverChannel = Settings.CurrentChannel()
        Dim dch As Boolean = CBool(Settings.Config.update.dchdriver)

        ResolveProductIds()

        Dim osBuild As Integer = Environment.OSVersion.Version.Build
        Dim found As DriverInfo = Nothing
        Dim attempts As New System.Text.StringBuilder()

        For Each osId As String In DriverService.OsIdCandidates(osBuild, Environment.Is64BitOperatingSystem)
            For Each url As String In DriverService.BuildLookupUrls(nvPSID, nvPFID, osId, channel, dch)
                Log("Driver lookup (" & channel.ToString() & "): " & url)

                Dim json As String
                Try
                    json = Http.GetStringAsync(url).GetAwaiter().GetResult()
                Catch ex As Exception
                    Throw New DriverCheckException("NVIDIA's driver service could not be reached: " & ex.Message, ex)
                End Try

                attempts.AppendLine(url)
                attempts.AppendLine("  -> " & If(json.Length > 600, json.Substring(0, 600) & "...", json))

                found = DriverService.ParseLookupResponse(json, channel)
                If found IsNot Nothing Then
                    nvOS = osId
                    Exit For
                End If
                Log("Driver lookup: nothing found for osID " & osId)
            Next
            If found IsNot Nothing Then Exit For
        Next

        If found Is Nothing Then
            ' keep the raw answers in the error log so a failing lookup can be analysed
            LogHelper.ErrorLog("Driver lookup returned no driver (psid " & nvPSID & ", pfid " & nvPFID & ")" & vbCrLf & attempts.ToString())
            Throw New DriverCheckException(
                "NVIDIA lists no " & If(channel = DriverChannel.Studio, "Studio", "Game Ready") &
                " driver for this graphics card and Windows version (psid " & nvPSID & ", pfid " & nvPFID & "). " &
                "Details were written to the error log.")
        End If

        DriverService.EnsureChannel(found, channel)

        Dim info As New ArrayList
        info.Add(found.Version)
        info.Add(found.ReleaseDate)
        info.Add(found.ReleaseNotesHtml)
        info.Add(found.DownloadUrl)
        info.Add(found.SizeMb.ToString("###,###,##0.00", CultureInfo.InvariantCulture))
        Return info
    End Function

    Public Function GraphicsInfo() As ArrayList
        Dim gInfo As New ArrayList

        Using searcher As New ManagementObjectSearcher("select * from Win32_VideoController where Description like '%nvidia%' or Caption like '%nvidia%'")
            For Each obj As ManagementObject In searcher.Get()
                gInfo.Add(obj("Name"))              '0
                gInfo.Add(obj("Status"))            '1
                gInfo.Add(obj("Caption"))           '2
                gInfo.Add(obj("Description"))       '3
                gInfo.Add(obj("DeviceID"))          '4
                gInfo.Add(obj("AdapterRAM"))        '5
                gInfo.Add(obj("AdapterDACType"))    '6
                gInfo.Add(DriverService.ToNvidiaVersion(Convert.ToString(obj("DriverVersion"))))  '7
                gInfo.Add(obj("VideoProcessor"))    '8
                gInfo.Add(obj("VideoArchitecture")) '9
                gInfo.Add(obj("PNPDeviceID"))       '10
                gInfo.Add(obj("VideoMemoryType"))   '11
                gInfo.Add(obj("PNPDeviceID"))       '12
                Exit For ' first NVIDIA adapter only; all callers read the first entry
            Next
        End Using

        If gInfo.Count = 0 Then
            Throw New DriverCheckException("Your PC does not seem to have an NVIDIA graphics card installed.")
        End If
        Return gInfo
    End Function

    Public Function OSInfos() As ArrayList
        '0 = language id (unused by the new lookup) / 1 = Windows 10 or 11 / 2 = NVIDIA osID
        Dim OSlist As New ArrayList

        OSlist.Add("1")

        Dim build As Integer = Environment.OSVersion.Version.Build
        If Environment.OSVersion.Version.Major < 10 Then
            Throw New DriverCheckException("Your Windows version is not supported (Windows 10 or 11, 64 bit, is required).")
        End If
        If Not Environment.Is64BitOperatingSystem Then
            Throw New DriverCheckException("Current NVIDIA drivers are only available for 64 bit Windows.")
        End If

        OSlist.Add(If(build >= 22000, "11", "10"))
        OSlist.Add(DriverService.OsIdCandidates(build, True)(0))
        Return OSlist
    End Function

    ' psid/pfid of the installed card, looked up once per app start (and only when needed, not at startup).
    Private Sub ResolveProductIds()
        If Not String.IsNullOrEmpty(nvPSID) AndAlso Not String.IsNullOrEmpty(nvPFID) Then Return

        Dim cardName As String = GraphicsInfo()(3).ToString()

        If gpuListCache Is Nothing Then
            Dim xml As String
            Try
                xml = Http.GetStringAsync(DriverService.GpuLookupUrl).GetAwaiter().GetResult()
            Catch ex As Exception
                Throw New DriverCheckException("NVIDIA's graphics card list could not be loaded: " & ex.Message, ex)
            End Try
            gpuListCache = DriverService.ParseGpuList(xml)
        End If

        Dim gpu As GpuEntry = DriverService.FindGpu(gpuListCache, cardName, IsLaptop())
        If gpu Is Nothing Then
            Throw New DriverCheckException("Your graphics card (" & cardName & ") was not found in NVIDIA's driver list.")
        End If

        nvPSID = gpu.Psid
        nvPFID = gpu.Pfid
        Log($"Searched graphiccard name in the api: {cardName}")
        Log($"Detected PsID: {nvPSID}")
        Log($"Detected PfID: {nvPFID}")
    End Sub

    ' Short timeout, any HTTP answer counts as "online". The old check used WebClient without timeout.
    ' .NET (Core) no longer uses the shell by default for Process.Start. Links, folders and installers that need
    ' elevation (setup.exe) only work with UseShellExecute = True, which was the old .NET Framework default.
    Public Function ShellStart(fileName As String, Optional arguments As String = "") As Process
        Return Process.Start(New ProcessStartInfo(fileName, arguments) With {.UseShellExecute = True})
    End Function

    Public Function CheckForInternetConnection() As Boolean
        Try
            Using cts As New CancellationTokenSource(TimeSpan.FromSeconds(8))
                Using request As New HttpRequestMessage(HttpMethod.Head, "https://www.nvidia.com")
                    Using response As HttpResponseMessage = Http.SendAsync(request, cts.Token).GetAwaiter().GetResult()
                        Return True
                    End Using
                End Using
            End Using
        Catch ex As Exception
            Return False
        End Try
    End Function

    Public Function getHotfix() As ArrayList
        'set urls and variables
        Dim BaseUrl As String = "https://nvidia.custhelp.com"
        Dim Link As String = "https://nvidia.custhelp.com/app/answers/list/st/5/kw/hotfix/sort/2%2C2/page/1/search/1"
        Dim Result As New ArrayList

        Try
            'ask CustomerHelp for hotfixes and select the first (newest) to create the URL
            Dim doc As HtmlDocument = New HtmlWeb().Load(Link)
            Dim CustHelpLink As IEnumerable(Of String) = If(doc.DocumentNode.SelectNodes("(//a[contains(@href,'kw/hotfix')])[1]") IsNot Nothing, doc.DocumentNode.SelectNodes("(//a[contains(@href,'kw/hotfix')])[1]").Select(Function(x) x.GetAttributeValue("href", "")), Enumerable.Empty(Of String)())
            Dim HotFixUrlPart = String.Join(Environment.NewLine, CustHelpLink).Trim
            Dim HotfixUrl = $"{BaseUrl}{HotFixUrlPart}".Trim

            ' Ensure HotfixUrl is valid before proceeding
            If String.IsNullOrWhiteSpace(HotFixUrlPart) Then
                LogHelper.ErrorLog($"There was an error at getHotfix: HotFixUrlPart is empty or invalid.")
                Result.Add(False)
                LogHelper.Log($"Hotfix found: False (E1)")
                Return Result
            End If

            'search for the version number
            Dim HotfixDoc As HtmlDocument = New HtmlWeb().Load(HotfixUrl)
            Dim NavTitle As IEnumerable(Of String) = If(HotfixDoc.DocumentNode.Descendants("span").Any(Function(d) d.Attributes.Contains("class") AndAlso d.Attributes("class").Value.Contains("breadcrumbs-knbase")), HotfixDoc.DocumentNode.Descendants("span").Where(Function(d) d.Attributes.Contains("class") AndAlso d.Attributes("class").Value.Contains("breadcrumbs-knbase")).Select(Function(x) x.InnerHtml), Enumerable.Empty(Of String)())
            Dim HotfixVersion = String.Join(Environment.NewLine, NavTitle).Trim
            HotfixVersion = Regex.Replace(HotfixVersion, "[^\r\n0-9.]", "")

            'get release text
            Dim ReleaseNotes As String = Nothing
            For Each li As HtmlNode In If(HotfixDoc.DocumentNode.SelectNodes("//li") IsNot Nothing, HotfixDoc.DocumentNode.SelectNodes("//li"), Enumerable.Empty(Of HtmlNode)())
                If Not li.InnerText.Contains("Hotfix Driver Version") Then
                    ReleaseNotes = $"{ReleaseNotes} - {li.InnerText.Trim}<br>{vbCrLf}"
                End If
            Next

            'get download link
            Dim DLink As IEnumerable(Of String) = Enumerable.Empty(Of String)()
            Dim DownLoadLink As String = String.Empty
            Dim nodes = HotfixDoc.DocumentNode.SelectNodes("(//a[contains(@href,'download.nvidia.com/Windows')])[1]")
            If nodes IsNot Nothing Then
                DLink = nodes.Select(Function(x) x.GetAttributeValue("href", ""))
                DownLoadLink = String.Join(Environment.NewLine, DLink).Trim
            Else
                Result.Add(False)
                LogHelper.Log($"Hotfix found: False (E2)")
                Return Result
            End If

            Console.WriteLine("-----------------------------------------------")
            Console.WriteLine($"Hotfix URL: {HotfixUrl}")
            Console.WriteLine($"Hotfix Version: {HotfixVersion}")
            Console.WriteLine($"Download URL: {DownLoadLink}")
            Console.WriteLine("-----------------------------------------------")

            'add infos to result
            Result.Add(True)            '0
            Result.Add(HotfixVersion)   '1
            Result.Add(HotfixUrl)       '2
            Result.Add(ReleaseNotes)    '3
            Result.Add(DownLoadLink)    '4

        Catch ex As Exception
            LogHelper.ErrorLog($"There was an error at getHotfix: {vbCrLf} {ex.Message} {vbCrLf} {ex.StackTrace}")
            LogHelper.Log($"Hotfix found: False (Exception in ErrorLog)")
            Result.Add(False)    '0
        End Try

        Return Result
    End Function

    Public Function IsLaptop() As Boolean
        Dim query = New SelectQuery("Win32_Battery")
        Dim searcher = New ManagementObjectSearcher(query)

        For Each managementObject In searcher.Get()
            If managementObject("BatteryStatus") IsNot Nothing Then
                LogHelper.Log($"Laptop Check: True")
                Return True
            End If
        Next
        LogHelper.Log($"Laptop Check: False")
        Return False
    End Function

End Module