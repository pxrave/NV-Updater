Option Strict On
Imports System.Environment
Imports System.Globalization
Imports System.IO

Module LogHelper

    Public logMode As Boolean
    Public updateTimer As New System.Windows.Forms.Timer
    ' Set path
    Private ReadOnly logFolder As String = Path.Combine(GetFolderPath(SpecialFolder.ApplicationData), $"{Application.ProductName}\Logs\")

    Public Function Log(entry As String) As Boolean
        If logMode Then
            ' Set log file name
            Directory.CreateDirectory(logFolder)
            Dim logFile = Path.Combine(logFolder, $"{Application.ProductName}log_{Now:ddMMyyyy}.log")

            ' Write log file header + entry
            If Not File.Exists(logFile) Then
                ' Check if 64-bit operating system
                Dim architecture = If(Environment.Is64BitOperatingSystem, "64 Bit", "32 Bit")
                File.Create(logFile).Dispose()

                Using file = New StreamWriter(logFile, True)
                    file.WriteLine($"---- {Application.ProductName} {Application.ProductVersion} Logfile -----------------------------------")
                    file.WriteLine($"Created on {Now}")
                    file.WriteLine($"OS: {My.Computer.Info.OSFullName} {architecture} | Language: {CultureInfo.CurrentCulture}")
                    Try
                        Dim gfx As ArrayList = GraphicsInfo()
                        file.WriteLine($"Graphics-Card: {gfx(3)} | Installed Driver: {gfx(7)}")
                    Catch
                        file.WriteLine("Graphics-Card: not detected")
                    End Try
                    file.WriteLine("-------------------------------------------------------------------")
                    file.WriteLine($"{Now} - {entry}")
                End Using
            Else
                ' Write entry
                Using file = New StreamWriter(logFile, True)
                    file.WriteLine($"{Now} - {entry}")
                End Using
            End If
        End If

        Return True
    End Function

    ' Full path of today's error log (shown in error messages so it is easy to find).
    Public Function ErrorLogPath() As String
        Return Path.Combine(logFolder, $"{Application.ProductName}log_error{Now:ddMMyyyy}.log")
    End Function

    ' One line with the versions that matter when something goes wrong.
    Public Function SystemInfo() As String
        Try
            Return $"NV Updater {Application.ProductVersion} | {System.Runtime.InteropServices.RuntimeInformation.OSDescription} | {System.Runtime.InteropServices.RuntimeInformation.FrameworkDescription}"
        Catch
            Return "NV Updater (system info not available)"
        End Try
    End Function

    Public Function ErrorLog(entry As String) As Boolean
        ' Set log file name
        Dim logFile = Path.Combine(logFolder, $"{Application.ProductName}log_error{Now:ddMMyyyy}.log")

        ' Write entry (the folder may not exist yet when the error happens very early)
        Try
            Directory.CreateDirectory(logFolder)
            Using file = New StreamWriter(logFile, True)
                file.WriteLine($"{Now} - {entry}")
            End Using
        Catch
            ' logging must never be the reason for a crash
        End Try

        Return True
    End Function

End Module