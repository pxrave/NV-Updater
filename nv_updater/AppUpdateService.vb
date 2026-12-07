Option Strict On
Option Explicit On

Imports System
Imports System.Diagnostics
Imports System.IO
Imports System.IO.Compression
Imports System.Net
Imports System.Net.Http
Imports System.Reflection
Imports System.Text
Imports System.Threading
Imports System.Threading.Tasks

''' <summary>
''' Self-update of NV Updater: asks GitHub for the newest release (JSON), downloads its ZIP, unpacks it and lets a small
''' PowerShell helper copy the files over the program folder after NV Updater has ended and start it again.
''' The parsing and checking logic lives in AppUpdater (unit tested), this module only does the Windows work.
''' </summary>
Public Module AppUpdateService

    Private ReadOnly Http As HttpClient = CreateClient()

    Private Function CreateClient() As HttpClient
        Dim client As New HttpClient() With {.Timeout = TimeSpan.FromMinutes(10)}
        client.DefaultRequestHeaders.UserAgent.ParseAdd("NV-Updater-AutoUpdate")
        client.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json")
        Return client
    End Function

    ''' <summary>
    ''' Version of the running program (AssemblyVersion, set from the release tag by the build).
    ''' </summary>
    Public Function CurrentVersion() As Version
        Return Assembly.GetExecutingAssembly().GetName().Version
    End Function

    ''' <summary>
    ''' Newest published release, or Nothing when the project has no release yet.
    ''' </summary>
    Public Async Function CheckAsync() As Task(Of AppRelease)
        Using response As HttpResponseMessage = Await Http.GetAsync(AppUpdater.LatestReleaseUrl()).ConfigureAwait(False)
            If response.StatusCode = HttpStatusCode.NotFound Then Return Nothing
            If response.StatusCode = HttpStatusCode.Forbidden OrElse CInt(response.StatusCode) = 429 Then
                Throw New AppUpdateException("GitHub refused the request (rate limit). Please try again later.")
            End If
            response.EnsureSuccessStatusCode()
            Dim json As String = Await response.Content.ReadAsStringAsync().ConfigureAwait(False)
            Return AppUpdater.ParseLatestRelease(json)
        End Using
    End Function

    ''' <summary>
    ''' Downloads the ZIP of the release into a new temporary folder and verifies it. Returns the path of the ZIP.
    ''' </summary>
    Public Async Function DownloadAsync(release As AppRelease, progress As IProgress(Of Integer), token As CancellationToken) As Task(Of String)
        Dim staging As String = Path.Combine(Path.GetTempPath(), "nv_updater_update_" & Guid.NewGuid().ToString("N"))
        Directory.CreateDirectory(staging)
        Dim zipPath As String = Path.Combine(staging, "update.zip")

        Try
            Using response As HttpResponseMessage = Await Http.GetAsync(release.DownloadUrl, HttpCompletionOption.ResponseHeadersRead, token).ConfigureAwait(False)
                response.EnsureSuccessStatusCode()
                Dim total As Long = If(response.Content.Headers.ContentLength.HasValue, response.Content.Headers.ContentLength.Value, release.Size)

                Using source As Stream = Await response.Content.ReadAsStreamAsync().ConfigureAwait(False)
                    Using target As New FileStream(zipPath, FileMode.Create, FileAccess.Write, FileShare.None, 81920, True)
                        Dim buffer(81919) As Byte
                        Dim done As Long = 0
                        Dim lastPercent As Integer = -1
                        Do
                            Dim read As Integer = Await source.ReadAsync(buffer, 0, buffer.Length, token).ConfigureAwait(False)
                            If read = 0 Then Exit Do
                            Await target.WriteAsync(buffer, 0, read, token).ConfigureAwait(False)
                            done += read
                            If total > 0 Then
                                Dim percent As Integer = CInt(Math.Min(100L, done * 100L \ total))
                                If percent <> lastPercent Then
                                    lastPercent = percent
                                    If progress IsNot Nothing Then progress.Report(percent)
                                End If
                            End If
                        Loop
                    End Using
                End Using
            End Using

            If Not AppUpdater.VerifySha256(zipPath, release.Sha256) Then
                Throw New AppUpdateException("The downloaded file does not match the checksum published by GitHub. The update was cancelled.")
            End If
            Return zipPath
        Catch
            CleanUp(staging)
            Throw
        End Try
    End Function

    ''' <summary>
    ''' Unpacks the ZIP next to itself and returns the folder that holds the new program files.
    ''' </summary>
    Public Function ExtractUpdate(zipPath As String) As String
        Dim staging As String = Path.GetDirectoryName(zipPath)
        Dim extracted As String = Path.Combine(staging, "extracted")
        ZipFile.ExtractToDirectory(zipPath, extracted)
        Dim root As String = AppUpdater.FindContentRoot(extracted)
        If Not AppUpdater.LooksLikeApp(root) Then
            CleanUp(staging)
            Throw New AppUpdateException("The downloaded archive does not contain NV Updater (nv_updater.dll is missing). Nothing was changed.")
        End If
        Return root
    End Function

    Public Sub CleanUp(folder As String)
        Try
            If Directory.Exists(folder) Then Directory.Delete(folder, True)
        Catch
            ' temp files, not important
        End Try
    End Sub

    Private Function IsWritable(folder As String) As Boolean
        Try
            Dim probe As String = Path.Combine(folder, ".nvu_write_test_" & Guid.NewGuid().ToString("N"))
            File.WriteAllText(probe, "x")
            File.Delete(probe)
            Return True
        Catch
            Return False
        End Try
    End Function

    ''' <summary>
    ''' Starts the helper that replaces the files and restarts the program. The caller has to end the program right after.
    ''' When the program folder is write protected (e.g. Program Files) the helper is started with administrator rights.
    ''' </summary>
    Public Sub StartInstaller(newFilesFolder As String, staging As String)
        Dim target As String = AppContext.BaseDirectory.TrimEnd("\"c)
        Dim processPath As String
        Try
            processPath = Process.GetCurrentProcess().MainModule.FileName
        Catch
            processPath = Path.Combine(target, "nv_updater.exe")
        End Try
        Dim exe As String = processPath
        Dim exeArgs As String = String.Empty
        If Path.GetFileName(processPath).Equals("dotnet.exe", StringComparison.OrdinalIgnoreCase) Then
            ' started with "dotnet nv_updater.dll": start it the same way again
            exeArgs = """" & Path.Combine(target, "nv_updater.dll") & """"
        End If

        Dim scriptPath As String = Path.Combine(staging, "apply-update.ps1")
        File.WriteAllText(scriptPath, AppUpdater.BuildHelperScript(), New UTF8Encoding(True))

        Dim logFolder As String = Path.Combine(Settings.AppConfigFolder, "Logs")
        Directory.CreateDirectory(logFolder)
        Dim logFile As String = Path.Combine(logFolder, "nv_updater_update.log")

        Dim args As String = AppUpdater.BuildHelperArguments(scriptPath, Process.GetCurrentProcess().Id, newFilesFolder, target,
                                                             exe, exeArgs, logFile, staging)
        Dim psi As New ProcessStartInfo("powershell.exe", args) With {.CreateNoWindow = True, .WindowStyle = ProcessWindowStyle.Hidden}
        If IsWritable(target) Then
            psi.UseShellExecute = False
        Else
            psi.UseShellExecute = True
            psi.Verb = "runas"
        End If
        Process.Start(psi)
    End Sub

End Module
