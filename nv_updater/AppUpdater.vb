Option Strict On
Option Explicit On

Imports System
Imports System.Collections.Generic
Imports System.IO
Imports System.Linq
Imports System.Security.Cryptography
Imports System.Text
Imports System.Text.Json
Imports System.Text.RegularExpressions

''' <summary>
''' Problem during the self-update (bad answer from GitHub, wrong archive, failed checksum, ...).
''' The message is meant to be shown to the user.
''' </summary>
Public Class AppUpdateException
    Inherits Exception

    Public Sub New(message As String)
        MyBase.New(message)
    End Sub

    Public Sub New(message As String, inner As Exception)
        MyBase.New(message, inner)
    End Sub
End Class

''' <summary>
''' The newest published release of NV Updater.
''' </summary>
Public Class AppRelease
    Public Property Tag As String = String.Empty
    Public Property Version As Version
    Public Property Name As String = String.Empty
    Public Property Notes As String = String.Empty
    Public Property PageUrl As String = String.Empty
    Public Property AssetName As String = String.Empty
    Public Property DownloadUrl As String = String.Empty
    Public Property Size As Long
    ' lower case hex, empty when GitHub does not provide a checksum for the file
    Public Property Sha256 As String = String.Empty
End Class

''' <summary>
''' Logic of the self-update that needs no Windows APIs, so it can be unit tested:
''' the JSON of GitHub's "latest release" is parsed here, the download link is checked, the file is verified
''' and the helper script that swaps the files after the program has ended is generated.
''' </summary>
Public Module AppUpdater

    ' Repository whose releases are checked (owner/name).
    Public Const Repository As String = "pxrave/NV-Updater"

    Public Function LatestReleaseUrl() As String
        Return "https://api.github.com/repos/" & Repository & "/releases/latest"
    End Function

    Public Function RepositoryUrl() As String
        Return "https://github.com/" & Repository
    End Function

    ''' <summary>
    ''' "v0.7.1", "0.7.1", "V1.2" ... -> Version (missing parts are 0). Nothing when the tag has no version number.
    ''' </summary>
    Public Function ParseVersion(tag As String) As Version
        If String.IsNullOrWhiteSpace(tag) Then Return Nothing
        Dim m As Match = Regex.Match(tag.Trim(), "^[vV]?(\d+)(?:\.(\d+))?(?:\.(\d+))?(?:\.(\d+))?")
        If Not m.Success Then Return Nothing
        Dim parts(3) As Integer
        For i As Integer = 0 To 3
            Dim g As Group = m.Groups(i + 1)
            If g.Success Then
                If Not Integer.TryParse(g.Value, parts(i)) Then Return Nothing
            End If
        Next
        Return New Version(parts(0), parts(1), parts(2), parts(3))
    End Function

    Public Function IsNewer(latest As Version, current As Version) As Boolean
        If latest Is Nothing Then Return False
        If current Is Nothing Then Return True
        Return Normalize(latest).CompareTo(Normalize(current)) > 0
    End Function

    Private Function Normalize(v As Version) As Version
        Return New Version(Math.Max(v.Major, 0), Math.Max(v.Minor, 0), Math.Max(v.Build, 0), Math.Max(v.Revision, 0))
    End Function

    ''' <summary>
    ''' Only downloads from this project's own GitHub releases are accepted (https, github.com, /owner/repo/releases/download/).
    ''' </summary>
    Public Function IsTrustedDownloadUrl(url As String) As Boolean
        Dim u As Uri = Nothing
        If Not Uri.TryCreate(url, UriKind.Absolute, u) Then Return False
        If u.Scheme <> Uri.UriSchemeHttps Then Return False
        If Not u.Host.Equals("github.com", StringComparison.OrdinalIgnoreCase) Then Return False
        Return u.AbsolutePath.StartsWith("/" & Repository & "/releases/download/", StringComparison.OrdinalIgnoreCase)
    End Function

    Private Function GetStr(el As JsonElement, name As String) As String
        Dim v As JsonElement
        If el.TryGetProperty(name, v) AndAlso v.ValueKind = JsonValueKind.String Then Return If(v.GetString(), String.Empty)
        Return String.Empty
    End Function

    Private Function GetBool(el As JsonElement, name As String) As Boolean
        Dim v As JsonElement
        If el.TryGetProperty(name, v) AndAlso v.ValueKind = JsonValueKind.True Then Return True
        Return False
    End Function

    ''' <summary>
    ''' Parses the answer of GET /repos/{owner}/{repo}/releases/latest.
    ''' Returns Nothing for drafts and pre-releases. Throws AppUpdateException when the release cannot be used.
    ''' </summary>
    Public Function ParseLatestRelease(json As String) As AppRelease
        If String.IsNullOrWhiteSpace(json) Then Throw New AppUpdateException("GitHub returned an empty answer.")

        Dim doc As JsonDocument
        Try
            doc = JsonDocument.Parse(json)
        Catch ex As JsonException
            Throw New AppUpdateException("GitHub returned an answer that is not valid JSON.", ex)
        End Try

        Using doc
            Dim root As JsonElement = doc.RootElement
            If root.ValueKind <> JsonValueKind.Object Then Throw New AppUpdateException("GitHub returned an unexpected answer format.")
            If GetBool(root, "draft") OrElse GetBool(root, "prerelease") Then Return Nothing

            Dim tag As String = GetStr(root, "tag_name")
            Dim version As Version = ParseVersion(tag)
            If version Is Nothing Then Throw New AppUpdateException("The latest release has no usable version number (tag """ & tag & """).")

            Dim assets As JsonElement
            If Not root.TryGetProperty("assets", assets) OrElse assets.ValueKind <> JsonValueKind.Array Then
                Throw New AppUpdateException("The latest release has no files attached.")
            End If

            ' prefer the Windows x64 archive, otherwise the first ZIP
            Dim zips As New List(Of JsonElement)
            For Each a As JsonElement In assets.EnumerateArray()
                If a.ValueKind = JsonValueKind.Object AndAlso GetStr(a, "name").EndsWith(".zip", StringComparison.OrdinalIgnoreCase) Then zips.Add(a)
            Next
            If zips.Count = 0 Then Throw New AppUpdateException("The latest release has no ZIP file attached.")
            Dim chosen As JsonElement = zips(0)
            For Each z As JsonElement In zips
                If GetStr(z, "name").IndexOf("win-x64", StringComparison.OrdinalIgnoreCase) >= 0 Then
                    chosen = z
                    Exit For
                End If
            Next

            Dim release As New AppRelease With {
                .Tag = tag,
                .Version = version,
                .Name = GetStr(root, "name"),
                .Notes = GetStr(root, "body"),
                .PageUrl = GetStr(root, "html_url"),
                .AssetName = GetStr(chosen, "name"),
                .DownloadUrl = GetStr(chosen, "browser_download_url")
            }

            Dim size As JsonElement
            If chosen.TryGetProperty("size", size) AndAlso size.ValueKind = JsonValueKind.Number Then
                Dim n As Long
                If Long.TryParse(size.GetRawText(), n) Then release.Size = n
            End If

            ' GitHub publishes "sha256:<hex>" for uploaded files
            Dim digest As String = GetStr(chosen, "digest")
            If digest.StartsWith("sha256:", StringComparison.OrdinalIgnoreCase) Then release.Sha256 = digest.Substring(7).Trim().ToLowerInvariant()

            If Not IsTrustedDownloadUrl(release.DownloadUrl) Then
                Throw New AppUpdateException("The download link of the latest release is not on this project's GitHub releases and was rejected (" & release.DownloadUrl & ").")
            End If
            Return release
        End Using
    End Function

    ''' <summary>
    ''' True when the file matches the expected SHA-256 (or when no checksum is known).
    ''' </summary>
    Public Function VerifySha256(path As String, expectedHex As String) As Boolean
        If String.IsNullOrWhiteSpace(expectedHex) Then Return True
        Using stream As FileStream = File.OpenRead(path)
            Using sha As SHA256 = SHA256.Create()
                Dim hash As Byte() = sha.ComputeHash(stream)
                Dim sb As New StringBuilder()
                For Each b As Byte In hash
                    sb.Append(b.ToString("x2"))
                Next
                Return sb.ToString().Equals(expectedHex.Trim(), StringComparison.OrdinalIgnoreCase)
            End Using
        End Using
    End Function

    ''' <summary>
    ''' Folder that holds the program files after unpacking: the extraction folder itself, or the single folder inside it
    ''' when the archive was packed with a top-level folder.
    ''' </summary>
    Public Function FindContentRoot(extractedDir As String) As String
        Dim files As String() = Directory.GetFiles(extractedDir)
        Dim dirs As String() = Directory.GetDirectories(extractedDir)
        If files.Length = 0 AndAlso dirs.Length = 1 Then Return dirs(0)
        Return extractedDir
    End Function

    ''' <summary>
    ''' Sanity check before anything is overwritten: the archive must contain NV Updater itself.
    ''' </summary>
    Public Function LooksLikeApp(dir As String) As Boolean
        Return File.Exists(Path.Combine(dir, "nv_updater.dll")) OrElse File.Exists(Path.Combine(dir, "nv_updater.exe"))
    End Function

    Private Function Quote(value As String) As String
        ' Windows command line: a trailing backslash would escape the closing quote
        Return """" & value.TrimEnd("\"c) & """"
    End Function

    ''' <summary>
    ''' Command line for the helper script (PowerShell, window hidden).
    ''' </summary>
    Public Function BuildHelperArguments(scriptPath As String, processId As Integer, source As String, target As String,
                                         exe As String, exeArgs As String, logFile As String, cleanup As String) As String
        Return "-NoProfile -ExecutionPolicy Bypass -WindowStyle Hidden -File " & Quote(scriptPath) &
               " -ProcessId " & processId.ToString(Globalization.CultureInfo.InvariantCulture) &
               " -Source " & Quote(source) &
               " -Target " & Quote(target) &
               " -Exe " & Quote(exe) &
               " -ExeArgs " & Quote(exeArgs) &
               " -LogFile " & Quote(logFile) &
               " -Cleanup " & Quote(cleanup)
    End Function

    ''' <summary>
    ''' Script that runs after NV Updater has ended: waits for the process, backs up the files it is about to replace,
    ''' copies the new files over the program folder (with retries while files are still locked), restores the backup if
    ''' that fails and starts the program again. Plain ASCII so it runs on every Windows PowerShell version.
    ''' </summary>
    Public Function BuildHelperScript() As String
        Dim lines As New List(Of String) From {
            "param(",
            "    [Parameter(Mandatory=$true)][int]$ProcessId,",
            "    [Parameter(Mandatory=$true)][string]$Source,",
            "    [Parameter(Mandatory=$true)][string]$Target,",
            "    [Parameter(Mandatory=$true)][string]$Exe,",
            "    [string]$ExeArgs = '',",
            "    [Parameter(Mandatory=$true)][string]$LogFile,",
            "    [string]$Cleanup = ''",
            ")",
            "$ErrorActionPreference = 'Stop'",
            "$Backup = Join-Path $Cleanup 'backup'",
            "function Write-Log([string]$Message) {",
            "    try { Add-Content -Path $LogFile -Value ('{0} {1}' -f (Get-Date -Format 's'), $Message) } catch { }",
            "}",
            "function Start-App {",
            "    if ($ExeArgs -ne '') { Start-Process -FilePath $Exe -ArgumentList $ExeArgs -WorkingDirectory $Target }",
            "    else { Start-Process -FilePath $Exe -WorkingDirectory $Target }",
            "}",
            "$copied = $false",
            "try {",
            "    Write-Log ('Update started, waiting for process ' + $ProcessId)",
            "    $p = Get-Process -Id $ProcessId -ErrorAction SilentlyContinue",
            "    if ($p) { [void]$p.WaitForExit(60000) }",
            "    Start-Sleep -Milliseconds 700",
            "    $files = Get-ChildItem -LiteralPath $Source -Recurse -File",
            "    foreach ($f in $files) {",
            "        $rel = $f.FullName.Substring($Source.Length).TrimStart('\')",
            "        $dst = Join-Path $Target $rel",
            "        if (Test-Path -LiteralPath $dst) {",
            "            $bak = Join-Path $Backup $rel",
            "            New-Item -ItemType Directory -Force -Path (Split-Path -Parent $bak) | Out-Null",
            "            Copy-Item -LiteralPath $dst -Destination $bak -Force",
            "        }",
            "    }",
            "    for ($i = 1; $i -le 15 -and -not $copied; $i++) {",
            "        try {",
            "            Copy-Item -Path (Join-Path $Source '*') -Destination $Target -Recurse -Force",
            "            $copied = $true",
            "        } catch {",
            "            Write-Log ('Copy attempt ' + $i + ' failed: ' + $_.Exception.Message)",
            "            Start-Sleep -Seconds 1",
            "        }",
            "    }",
            "    if (-not $copied) { throw 'The update files could not be copied (files in use or no permission).' }",
            "    Write-Log 'Update installed, starting the program'",
            "    Start-App",
            "} catch {",
            "    Write-Log ('ERROR: ' + $_.Exception.Message)",
            "    if (Test-Path -LiteralPath $Backup) {",
            "        try {",
            "            Copy-Item -Path (Join-Path $Backup '*') -Destination $Target -Recurse -Force",
            "            Write-Log 'Previous files restored'",
            "        } catch { Write-Log ('Restore failed: ' + $_.Exception.Message) }",
            "    }",
            "    try { Start-App } catch { Write-Log ('Could not start the program: ' + $_.Exception.Message) }",
            "} finally {",
            "    if ($Cleanup -ne '') { Remove-Item -LiteralPath $Cleanup -Recurse -Force -ErrorAction SilentlyContinue }",
            "}"
        }
        Return String.Join(Environment.NewLine, lines) & Environment.NewLine
    End Function

End Module
