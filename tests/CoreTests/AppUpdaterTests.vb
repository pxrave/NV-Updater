Option Strict On
Imports System
Imports System.IO
Imports System.Linq

Module AppUpdaterTests

    Private Function Throws(action As Action) As Boolean
        Try
            action()
        Catch ex As AppUpdateException
            Return True
        End Try
        Return False
    End Function

    Private Const Sample As String =
        "{""tag_name"":""v0.7.1"",""name"":""NV Updater 0.7.1"",""draft"":false,""prerelease"":false," &
        """html_url"":""https://github.com/pxrave/NV-Updater/releases/tag/v0.7.1"",""body"":""- Studio fix\n- new page""," &
        """assets"":[" &
        "{""name"":""source-notes.zip"",""size"":10,""browser_download_url"":""https://github.com/pxrave/NV-Updater/releases/download/v0.7.1/source-notes.zip""}," &
        "{""name"":""NV-Updater-v0.7.1-win-x64.zip"",""size"":912345,""digest"":""sha256:ABCDEF0123456789"",""browser_download_url"":""https://github.com/pxrave/NV-Updater/releases/download/v0.7.1/NV-Updater-v0.7.1-win-x64.zip""}]}"

    Sub Run()
        ' ---- versions ----
        Program.Check("tag v0.7.1 -> 0.7.1.0", AppUpdater.ParseVersion("v0.7.1").ToString() = "0.7.1.0")
        Program.Check("tag 1.2 -> 1.2.0.0", AppUpdater.ParseVersion("1.2").ToString() = "1.2.0.0")
        Program.Check("tag V2.0.3.4 accepted", AppUpdater.ParseVersion("V2.0.3.4").ToString() = "2.0.3.4")
        Program.Check("tag without number -> Nothing", AppUpdater.ParseVersion("latest") Is Nothing AndAlso AppUpdater.ParseVersion("") Is Nothing)
        Program.Check("tag v0.7.1.0 (4 parts) -> 0.7.1.0", AppUpdater.ParseVersion("v0.7.1.0").ToString() = "0.7.1.0")
        Program.Check("free tag release-2.5 -> 2.5.0.0", AppUpdater.ParseVersion("release-2.5").ToString() = "2.5.0.0")
        Program.Check("free tag NV-Updater_1.0.3-beta -> 1.0.3.0", AppUpdater.ParseVersion("NV-Updater_1.0.3-beta").ToString() = "1.0.3.0")
        Program.Check("tag v3 -> 3.0.0.0", AppUpdater.ParseVersion("v3").ToString() = "3.0.0.0")
        Program.Check("date tag build-2025-12-08 has no version", AppUpdater.ParseVersion("build-2025-12-08") Is Nothing)
        Program.Check("tags stable / nightly have no version", AppUpdater.ParseVersion("stable") Is Nothing AndAlso AppUpdater.ParseVersion("nightly") Is Nothing)
        Program.Check("0.7.1 is newer than 0.7.0.0", AppUpdater.IsNewer(New Version(0, 7, 1, 0), New Version(0, 7, 0, 0)))
        Program.Check("0.7.0 is not newer than 0.7.0.0", Not AppUpdater.IsNewer(New Version(0, 7, 0), New Version(0, 7, 0, 0)))
        Program.Check("0.10.0 is newer than 0.9.5 (numeric, not text)", AppUpdater.IsNewer(AppUpdater.ParseVersion("v0.10.0"), AppUpdater.ParseVersion("0.9.5")))
        Program.Check("older release is not an update", Not AppUpdater.IsNewer(AppUpdater.ParseVersion("v0.6.8"), New Version(0, 7, 0, 0)))

        ' ---- release JSON ----
        Dim r As AppRelease = AppUpdater.ParseLatestRelease(Sample)
        Program.Check("release: version and tag", r.Version.ToString() = "0.7.1.0" AndAlso r.Tag = "v0.7.1")
        Program.Check("release: prefers the win-x64 ZIP", r.AssetName = "NV-Updater-v0.7.1-win-x64.zip")
        Program.Check("release: download url", r.DownloadUrl.EndsWith("NV-Updater-v0.7.1-win-x64.zip"))
        Program.Check("release: size, checksum (lower case) and notes", r.Size = 912345 AndAlso r.Sha256 = "abcdef0123456789" AndAlso r.Notes.Contains("new page"))
        Dim noWin As String = Sample.Replace("NV-Updater-v0.7.1-win-x64.zip", "NV-Updater-v0.7.1.zip")
        Program.Check("release: falls back to the first ZIP", AppUpdater.ParseLatestRelease(noWin).AssetName = "source-notes.zip")
        Program.Check("release: prerelease is ignored", AppUpdater.ParseLatestRelease(Sample.Replace("""prerelease"":false", """prerelease"":true")) Is Nothing)
        Program.Check("release: draft is ignored", AppUpdater.ParseLatestRelease(Sample.Replace("""draft"":false", """draft"":true")) Is Nothing)
        Program.Check("release: no checksum is fine", AppUpdater.ParseLatestRelease(Sample.Replace("""digest"":""sha256:ABCDEF0123456789"",", "")).Sha256 = String.Empty)
        Program.Check("release: no ZIP -> error", Throws(Sub() AppUpdater.ParseLatestRelease("{""tag_name"":""v1.0.0"",""assets"":[{""name"":""x.exe""}]}")))
        Program.Check("release: no assets -> error", Throws(Sub() AppUpdater.ParseLatestRelease("{""tag_name"":""v1.0.0""}")))
        Dim stable As AppRelease = AppUpdater.ParseLatestRelease(Sample.Replace("""tag_name"":""v0.7.1""", """tag_name"":""stable"""))
        Program.Check("release: tag without a version is accepted and kept as tag", stable IsNot Nothing AndAlso stable.Version Is Nothing AndAlso stable.Tag = "stable" AndAlso stable.DisplayName = "stable")
        Program.Check("release: display name shows the version", r.DisplayName = "0.7.1")
        Program.Check("release: empty tag -> error", Throws(Sub() AppUpdater.ParseLatestRelease(Sample.Replace("""tag_name"":""v0.7.1""", """tag_name"":"""""))))

        ' ---- is it an update? (tags can be named freely) ----
        Dim v070 As New Version(0, 7, 0, 0)
        Program.Check("update: higher numbered tag", AppUpdater.IsUpdateAvailable("v0.7.1", New Version(0, 7, 1), "", v070))
        Program.Check("update: same tag is never an update", Not AppUpdater.IsUpdateAvailable("v0.7.1.0", New Version(0, 7, 1), "v0.7.1.0", New Version(0, 7, 1)))
        Program.Check("update: same tag, different case", Not AppUpdater.IsUpdateAvailable("Stable", Nothing, "stable", v070))
        Program.Check("update: lower numbered tag is not an update", Not AppUpdater.IsUpdateAvailable("v0.6.8", New Version(0, 6, 8), "v0.7.1", New Version(0, 7, 1)))
        Program.Check("update: numbered tag, build from an unnumbered tag", AppUpdater.IsUpdateAvailable("v0.9.0", New Version(0, 9, 0), "stable", v070))
        Program.Check("update: tag without a version, different from the installed one", AppUpdater.IsUpdateAvailable("nightly-2", Nothing, "nightly-1", v070))
        Program.Check("update: tag without a version, local build", AppUpdater.IsUpdateAvailable("stable", Nothing, "", v070))
        Program.Check("update: the number in the installed tag wins over the assembly version", Not AppUpdater.IsUpdateAvailable("x20251206.9", AppUpdater.ParseVersion("x20251206.9"), "x20251207.1", v070))
        Program.Check("update: empty latest tag is ignored", Not AppUpdater.IsUpdateAvailable("", Nothing, "x", v070))
        Program.Check("release: garbage -> error", Throws(Sub() AppUpdater.ParseLatestRelease("<html>")))
        Program.Check("release: empty -> error", Throws(Sub() AppUpdater.ParseLatestRelease("")))

        ' ---- only our own GitHub releases are accepted ----
        Program.Check("url: own release accepted", AppUpdater.IsTrustedDownloadUrl("https://github.com/pxrave/NV-Updater/releases/download/v1/a.zip"))
        Program.Check("url: http rejected", Not AppUpdater.IsTrustedDownloadUrl("http://github.com/pxrave/NV-Updater/releases/download/v1/a.zip"))
        Program.Check("url: other host rejected", Not AppUpdater.IsTrustedDownloadUrl("https://evil.example/pxrave/NV-Updater/releases/download/v1/a.zip"))
        Program.Check("url: look-alike host rejected", Not AppUpdater.IsTrustedDownloadUrl("https://github.com.evil.example/pxrave/NV-Updater/releases/download/v1/a.zip"))
        Program.Check("url: other repository rejected", Not AppUpdater.IsTrustedDownloadUrl("https://github.com/someone/else/releases/download/v1/a.zip"))
        Program.Check("url: not a download path rejected", Not AppUpdater.IsTrustedDownloadUrl("https://github.com/pxrave/NV-Updater/archive/main.zip"))
        Program.Check("url: garbage rejected", Not AppUpdater.IsTrustedDownloadUrl("not a url"))
        Program.Check("release with a foreign download link is rejected",
                      Throws(Sub() AppUpdater.ParseLatestRelease(Sample.Replace("https://github.com/pxrave/NV-Updater/releases/download/v0.7.1/NV-Updater-v0.7.1-win-x64.zip", "https://evil.example/a.zip"))))

        ' ---- checksum ----
        Dim dir As String = Path.Combine(Path.GetTempPath(), "nvu_upd_test_" & Guid.NewGuid().ToString("N"))
        Directory.CreateDirectory(dir)
        Dim f As String = Path.Combine(dir, "a.bin")
        File.WriteAllBytes(f, System.Text.Encoding.ASCII.GetBytes("hello"))
        Program.Check("sha256 matches (hash of 'hello')", AppUpdater.VerifySha256(f, "2CF24DBA5FB0A30E26E83B2AC5B9E29E1B161E5C1FA7425E73043362938B9824"))
        Program.Check("sha256 mismatch is detected", Not AppUpdater.VerifySha256(f, "00"))
        Program.Check("sha256 unknown -> accepted", AppUpdater.VerifySha256(f, ""))

        ' ---- unpacked archive ----
        Dim ex1 As String = Path.Combine(dir, "ex1")
        Directory.CreateDirectory(Path.Combine(ex1, "NV-Updater"))
        File.WriteAllText(Path.Combine(ex1, "NV-Updater", "nv_updater.dll"), "x")
        Program.Check("single top-level folder is used as root", AppUpdater.FindContentRoot(ex1) = Path.Combine(ex1, "NV-Updater"))
        Program.Check("archive with nv_updater.dll is accepted", AppUpdater.LooksLikeApp(Path.Combine(ex1, "NV-Updater")))
        Dim ex2 As String = Path.Combine(dir, "ex2")
        Directory.CreateDirectory(ex2)
        File.WriteAllText(Path.Combine(ex2, "readme.txt"), "x")
        Program.Check("files at the top level: that folder is the root", AppUpdater.FindContentRoot(ex2) = ex2)
        Program.Check("archive without NV Updater is rejected", Not AppUpdater.LooksLikeApp(ex2))
        Directory.Delete(dir, True)

        ' ---- helper script ----
        Dim args As String = AppUpdater.BuildHelperArguments("C:\Temp\x y\apply-update.ps1", 4242, "C:\Temp\x y\extracted\", "C:\Program Files\NV Updater\", "C:\Program Files\NV Updater\nv_updater.exe", "", "C:\Logs\u.log", "C:\Temp\x y")
        Program.Check("args: paths with spaces are quoted", args.Contains("-File ""C:\Temp\x y\apply-update.ps1""") AndAlso args.Contains("-Target ""C:\Program Files\NV Updater"""))
        Program.Check("args: no trailing backslash before a closing quote", Not args.Contains("\"""))
        Program.Check("args: process id and hidden window", args.Contains("-ProcessId 4242") AndAlso args.Contains("-WindowStyle Hidden"))
        Program.Check("args: empty value stays an empty argument", args.Contains("-ExeArgs """""))
        Dim script As String = AppUpdater.BuildHelperScript()
        Program.Check("script: waits, backs up, copies, restores, restarts",
                      script.Contains("WaitForExit") AndAlso script.Contains("Copy-Item") AndAlso script.Contains("Previous files restored") AndAlso script.Contains("Start-App"))
        Program.Check("script: plain ASCII", script.All(Function(c) Convert.ToInt32(c) < 128))
        Program.Check("script: braces and parentheses are balanced",
                      script.Count(Function(c) c = "{"c) = script.Count(Function(c) c = "}"c) AndAlso script.Count(Function(c) c = "("c) = script.Count(Function(c) c = ")"c))
    End Sub
End Module
