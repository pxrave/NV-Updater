Option Strict On
Imports System
Imports System.Collections.Generic

' Minimal self-contained test runner (no test framework, no NuGet needed).
Module Program
    Dim failed As Integer = 0

    Public Sub Check(name As String, ok As Boolean)
        Console.WriteLine((If(ok, "PASS  ", "FAIL  ")) & name)
        If Not ok Then failed += 1
    End Sub

    Function Throws(action As Action) As Boolean
        Try
            action()
        Catch ex As DriverCheckException
            Return True
        End Try
        Return False
    End Function

    Function Main() As Integer
        ' ---- URL building: the original crash scenario (Studio without DCH) ----
        Dim u1 As String = DriverService.BuildLookupUrl("131", "1011", "135", DriverChannel.Studio)
        Check("DCH is always on (dch=1)", u1.Contains("&dch=1") AndAlso u1.Contains("&upCRD=1"))
        Dim u2 As String = DriverService.BuildLookupUrl("131", "1011", "57", DriverChannel.GameReady)
        Check("GameReady uses upCRD=0", u2.Contains("&upCRD=0") AndAlso u2.Contains("&dch=1"))
        Check("no dtcid=18 anymore", Not u1.Contains("dtcid"))

        ' ---- query variants (Studio lookup falls back to NVIDIA's own parameter set) ----
        Dim variants As List(Of String) = DriverService.BuildLookupUrls("127", "1015", "135", DriverChannel.Studio)
        Check("two query variants", variants.Count = 2)
        Check("variant 2 matches NVIDIA's page parameters", variants(1).Contains("&isWHQL=0&beta=null&dltype=-1&dch=1&upCRD=1&qnf=0&ctk=null"))
        Check("variant 1 asks for 10 results", variants(0).Contains("numberOfResults=10"))

        ' ---- JSON parsing ----
        Dim okJson As String = "{""Success"":""1"",""IDS"":[{""downloadInfo"":{""Name"":""NVIDIA Studio Driver"",""Version"":""566.36"",""ReleaseDateTime"":""Tue Nov 26, 2024"",""DownloadURL"":""http://us.download.nvidia.com/Windows/566.36/566.36-desktop-win10-win11-64bit-international-nsd-dch-whql.exe"",""DownloadURLFileSize"":""874.43 MB"",""ReleaseNotes"":""%3Cb%3EFixed%3C%2Fb%3E""}}]}"
        Dim d As DriverInfo = DriverService.ParseLookupResponse(okJson)
        Check("parse version", d.Version = "566.36")
        Check("parse https upgrade", d.DownloadUrl.StartsWith("https://us.download.nvidia.com/"))
        Check("parse size", Math.Abs(d.SizeMb - 874.43) < 0.001)
        Check("detect studio by name", d.IsStudio)
        Check("release notes decoded", d.ReleaseNotesHtml = "<b>Fixed</b>")
        Check("empty IDS -> Nothing", DriverService.ParseLookupResponse("{""Success"":""1"",""IDS"":[]}") Is Nothing)
        Check("garbage -> DriverCheckException", Throws(Sub() DriverService.ParseLookupResponse("<html>blocked</html>")))
        Check("missing url -> DriverCheckException", Throws(Sub() DriverService.ParseLookupResponse("{""IDS"":[{""downloadInfo"":{""Version"":""1.0""}}]}")))
        ' "no driver for these parameters" must be a normal empty result so the next osID can be tried
        Check("Success=0 -> Nothing (not an error)", DriverService.ParseLookupResponse("{""Success"":""1"",""IDS"":[{""downloadInfo"":{""Success"":""0""}}]}") Is Nothing)
        Check("no version -> Nothing (not an error)", DriverService.ParseLookupResponse("{""IDS"":[{""downloadInfo"":{""Name"":""x""}}]}") Is Nothing)
        Check("no downloadInfo -> Nothing", DriverService.ParseLookupResponse("{""IDS"":[{}]}") Is Nothing)
        Check("DisplayVersion fallback", DriverService.ParseLookupResponse("{""IDS"":[{""downloadInfo"":{""Success"":""1"",""DisplayVersion"":""576.02"",""DownloadURL"":""https://us.download.nvidia.com/a.exe""}}]}").Version = "576.02")
        Check("numeric Success=1 accepted", DriverService.ParseLookupResponse("{""IDS"":[{""downloadInfo"":{""Success"":1,""Version"":""576.02"",""DownloadURL"":""https://us.download.nvidia.com/a.exe""}}]}").Version = "576.02")
        Check("protocol-relative url", DriverService.ParseLookupResponse(okJson.Replace("http://us.", "//us.")).DownloadUrl.StartsWith("https://us."))

        ' several results: pick the entry of the wanted channel
        Dim mixed As String = "{""IDS"":[" &
            "{""downloadInfo"":{""Success"":""1"",""Name"":""GeForce Game Ready Driver"",""Version"":""580.10"",""DownloadURL"":""https://us.download.nvidia.com/gr.exe""}}," &
            "{""downloadInfo"":{""Success"":""1"",""Name"":""NVIDIA Studio Driver"",""Version"":""576.80"",""DownloadURL"":""https://us.download.nvidia.com/sd.exe""}}]}"
        Check("channel Studio picks the Studio entry", DriverService.ParseLookupResponse(mixed, DriverChannel.Studio).Version = "576.80")
        Check("channel GameReady picks the Game Ready entry", DriverService.ParseLookupResponse(mixed, DriverChannel.GameReady).Version = "580.10")
        Check("no channel -> first entry", DriverService.ParseLookupResponse(mixed).Version = "580.10")

        ' ---- Studio-only guard ----
        Dim gr As DriverInfo = DriverService.ParseLookupResponse(okJson.Replace("NVIDIA Studio Driver", "GeForce Game Ready Driver"))
        Check("Studio mode rejects Game Ready answer", Throws(Sub() DriverService.EnsureChannel(gr, DriverChannel.Studio)))
        Check("Studio mode accepts Studio answer", Not Throws(Sub() DriverService.EnsureChannel(d, DriverChannel.Studio)))
        Check("GameReady mode accepts anything", Not Throws(Sub() DriverService.EnsureChannel(gr, DriverChannel.GameReady)))

        ' ---- versions ----
        Check("Windows->NVIDIA version", DriverService.ToNvidiaVersion("32.0.15.6636") = "566.36")
        Check("numeric compare 566.36 > 99.99", DriverService.IsNewer("566.36", "99.99"))
        Check("equal is not newer", Not DriverService.IsNewer("566.36", "566.36"))
        Check("older is not newer", Not DriverService.IsNewer("561.17", "566.36"))

        ' ---- GPU matching ----
        Dim xml As String = "<LookupValueSearch><TypeID>3</TypeID><LookupValues>" &
            "<LookupValue ParentID=""131""><Name>GeForce RTX 4070 Ti SUPER</Name><Value>1010</Value></LookupValue>" &
            "<LookupValue ParentID=""131""><Name>GeForce RTX 4070 SUPER</Name><Value>1011</Value></LookupValue>" &
            "<LookupValue ParentID=""131""><Name>GeForce RTX 4070</Name><Value>1009</Value></LookupValue>" &
            "<LookupValue ParentID=""131""><Name>GeForce RTX 4070 Ti</Name><Value>1008</Value></LookupValue>" &
            "<LookupValue ParentID=""132""><Name>GeForce RTX 4070 Laptop GPU</Name><Value>1020</Value></LookupValue>" &
            "<LookupValue ParentID=""120""><Name>GeForce RTX 3050 6GB</Name><Value>999</Value></LookupValue>" &
            "</LookupValues></LookupValueSearch>"
        Dim gpus As List(Of GpuEntry) = DriverService.ParseGpuList(xml)
        Check("gpu list parsed", gpus.Count = 6)
        Check("exact: RTX 4070 (not Ti SUPER)", DriverService.FindGpu(gpus, "NVIDIA GeForce RTX 4070", False).Pfid = "1009")
        Check("exact: RTX 4070 SUPER", DriverService.FindGpu(gpus, "NVIDIA GeForce RTX 4070 SUPER", False).Pfid = "1011")
        Check("notebook picks laptop entry", DriverService.FindGpu(gpus, "NVIDIA GeForce RTX 4070 Laptop GPU", True).Pfid = "1020")
        Check("memory suffix stripped", DriverService.FindGpu(gpus, "NVIDIA GeForce RTX 3050 6GB", False).Pfid = "999")
        Check("unknown card -> Nothing", DriverService.FindGpu(gpus, "NVIDIA GeForce RTX 9999", False) Is Nothing)

        ' ---- OS ids ----
        Check("Win11 tries 135 then 57", String.Join(",", DriverService.OsIdCandidates(22631, True)) = "135,57")
        Check("Win10 -> 57", String.Join(",", DriverService.OsIdCandidates(19045, True)) = "57")

        SettingsTests.Run()
        CatalogTests.Run()
        AppUpdaterTests.Run()

        Console.WriteLine()
        Console.WriteLine(If(failed = 0, "ALL TESTS PASSED", failed & " TEST(S) FAILED"))
        Return failed
    End Function
End Module
