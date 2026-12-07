Imports System.Collections
Imports System.ComponentModel
Imports System.Environment
Imports System.IO
Module main
    Public Sub Main()

        Dim owned As Boolean
        Dim mut As New System.Threading.Mutex(True, "xvcjsdf67AS124436cx544ew#$3", owned)
        If owned Then
            Application.EnableVisualStyles()
            Application.SetCompatibleTextRenderingDefault(False)

            'an unexpected error in a form is logged and shown, the tray app keeps running
            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException)
            AddHandler Application.ThreadException,
                Sub(sender As Object, e As System.Threading.ThreadExceptionEventArgs)
                    'ToString() contains the type, message, stack trace and all inner exceptions
                    LogHelper.ErrorLog("Unhandled error: " & e.Exception.ToString() & vbCrLf & LogHelper.SystemInfo())
                    MessageBox.Show("An unexpected error occurred. Details were saved to:" & vbCrLf & LogHelper.ErrorLogPath() & vbCrLf & vbCrLf &
                                    e.Exception.GetType().Name & ": " & e.Exception.Message, "NV-Updater", MessageBoxButtons.OK, MessageBoxIcon.Error)
                End Sub

            Try
                Application.Run(New MyContext)
            Catch ex As DriverCheckException
                'e.g. no NVIDIA card or unsupported Windows: tell the user and exit cleanly
                LogHelper.ErrorLog("Startup: " & ex.Message)
                MessageBox.Show(ex.Message & vbCrLf & vbCrLf & "NV Updater will now exit.", "NV-Updater", MessageBoxButtons.OK, MessageBoxIcon.Information)
            Catch ex As Exception
                LogHelper.ErrorLog("Startup error: " & ex.ToString() & vbCrLf & LogHelper.SystemInfo())
                MessageBox.Show("NV Updater could not start:" & vbCrLf & ex.Message, "NV-Updater", MessageBoxButtons.OK, MessageBoxIcon.Error)
            End Try
            mut.ReleaseMutex()
        Else
            MessageBox.Show("A previous instance is already running")
        End If
    End Sub
End Module

Public Class MyContext
    Inherits ApplicationContext
    Public WithEvents TrayIcon As New NotifyIcon
    Private WithEvents CMS As New ContextMenuStrip
    Private WithEvents About As New ToolStripMenuItem("About", My.Resources.about16)
    Private WithEvents Help As New ToolStripMenuItem("Help", My.Resources.help16)
    Private WithEvents Sep As New ToolStripSeparator
    Private WithEvents Options As New ToolStripMenuItem("Options", My.Resources.settings16)
    Private WithEvents LocalFile As New ToolStripMenuItem("Install a local driver", My.Resources.file16)
    Private WithEvents UpdateApp As New ToolStripMenuItem("Check for NV Updater update", My.Resources.updates16)
    Private WithEvents ExitMenu As New ToolStripMenuItem("Exit", My.Resources.end16)
    Private WithEvents CheckDriver As New System.ComponentModel.BackgroundWorker
    Private DriverBackgroundCheck As BackgroundWorker
    Private UpdateBackgroundCheck As BackgroundWorker
    Public Driver As New ArrayList
    Private uTest As Boolean
    Private appUpdateCheckRunning As Boolean
    Private appUpdateStartTimer As System.Windows.Forms.Timer

    'updatestatus
    Public updState As Boolean = False

    Public Sub New()

        'config-file operations at first start
        If Not Directory.Exists(Settings.AppConfigFolder) Then
            Directory.CreateDirectory(Settings.AppConfigFolder)
            Directory.CreateDirectory(Settings.AppConfigFolder + "\Logs")
            Directory.CreateDirectory(Settings.AppConfigFolder + "\Download")
        End If

        'convert ini to json if not exists // initial create json config
        If Not File.Exists(Settings.AppConfigJson) And File.Exists(AppConfig) Then
            Settings.ConvertIniJson()
            File.Delete(AppConfig)
        ElseIf Not File.Exists(Settings.AppConfigJson) Then
            Settings.Config = Settings.Read()
            Settings.Config.info.installed = Now.ToString()
            Settings.Config.application.autorun = False
            Settings.Config.application.autoupdate = True
            Settings.Config.application.logmode = False
            Settings.Config.application.updatetimer = 21600000
            Settings.Config.application.run = False
            Settings.Config.application.runPath = String.Empty
            Settings.Config.application.runOptions = String.Empty
            Settings.Config.update.ignore = False
            Settings.Config.update.Version = Nothing
            Settings.Config.update.silent = False
            Settings.Config.update.clean = False
            Settings.Config.update.telemetry = False
            Settings.Config.update.rgbfix = False
            Settings.Config.update.dchdriver = True
            Settings.Config.update.rgbtoggle = "Full"
            Settings.Config.update.ShieldWirelessController = False
            Settings.Config.update.DisplayOptimus = False
            Settings.Config.update.ShadowPlay = False
            Settings.Config.update.NvContainer = False
            Settings.Config.update.NvvHCI = False
            Settings.Config.update.PhysX = False
            Settings.Config.update.GFExperience = True
            Settings.Config.update.NvCamera = False
            Settings.Config.update.HDAudio = False
            Settings.Config.update.PPC = False
            Settings.Config.update.DisplayNView = False
            Settings.Config.update.DisplayUpdate = False
            Settings.Config.update.MSVCRT = False
            Settings.Config.update.NGXCore = False
            Settings.Config.update.nodejs = False
            Settings.Config.update.NvAbHub = False
            Settings.Config.update.NvBackend = False
            Settings.Config.update.NvVAD = False
            Settings.Config.update.NvvHCI = False
            Settings.Config.update.NVWMI = False
            Settings.Config.update.UpdateCore = False
            Settings.Config.update.hotfix = False
            Settings.Config.update.studio = False
            Settings.Config.update.FrameViewSDK = False
            Settings.Save(Settings.Config)
            Directory.CreateDirectory(Settings.AppConfigFolder + "\Logs")
            Directory.CreateDirectory(Settings.AppConfigFolder + "\Download")
        End If

        'Read json settings and save for new fields
        Settings.Config = Settings.Read()
        Settings.Save(Settings.Config)

        'set logfile mode
        logMode = Boolean.Parse(Settings.Config.application.logmode)
        Log("Application started...")

        'NVIDIA card present? (throws DriverCheckException -> message + clean exit in Main)
        GraphicsInfo()

        'Set Variables for OS
        Dim OS As ArrayList = OSInfos()
        nvLang = OS(0)
        OSVer = OS(1)
        nvOS = OS(2)

        'Check Win10/11 light/darkmode (the key can be missing, default = light)
        If OSVer = "10" Or OSVer = "11" Then
            Try
                Using regKey As Microsoft.Win32.RegistryKey = Microsoft.Win32.Registry.CurrentUser.OpenSubKey("SOFTWARE\Microsoft\Windows\CurrentVersion\Themes\Personalize", False)
                    Lightmode = If(regKey Is Nothing, True, Convert.ToInt32(regKey.GetValue("SystemUsesLightTheme", 1)) <> 0)
                End Using
            Catch
                Lightmode = True
            End Try
            If Lightmode = True Then
                Log("Windows 10/11 is using light design mode")
            Else
                Log("Windows 10/11 is using dark design mode")
            End If
        End If

        ' create context menu
        If Lightmode = True Then
            TrayIcon.Icon = My.Resources.app
        Else
            TrayIcon.Icon = My.Resources.app_darkmode
        End If
        TrayIcon.Text = "NV Updater (by Sys-worX.net)"
        TrayIcon.Visible = True
        CMS.Items.Add(About)
        CMS.Items.Add(Help)
        CMS.Items.Add(Sep)
        CMS.Items.Add(LocalFile)
        CMS.Items.Add(Options)
        CMS.Items.Add(UpdateApp)
        CMS.Items.Add(ExitMenu)
        TrayIcon.ContextMenuStrip = CMS

        'Update Timer 
        AddHandler updateTimer.Tick, AddressOf updateTimerTick
        updateTimer.Interval = Integer.Parse(Settings.Config.application.updatetimer)
        updateTimer.Start()

        'start nvidia check
        DriverBackgroundCheck = New BackgroundWorker With {
            .WorkerReportsProgress = True,
            .WorkerSupportsCancellation = True
        }
        AddHandler DriverBackgroundCheck.DoWork, AddressOf DriverBackgroundCheck_DoWork
        AddHandler DriverBackgroundCheck.RunWorkerCompleted, AddressOf DriverBackgroundCheck_RunWorkerCompleted

        If Not DriverBackgroundCheck.IsBusy Then
            DriverBackgroundCheck.RunWorkerAsync("Auto")
        End If

        'check for a new NV Updater version a few seconds after the start (if enabled in the options)
        If Settings.Config.application.autoupdate Then
            appUpdateStartTimer = New System.Windows.Forms.Timer With {.Interval = 8000}
            AddHandler appUpdateStartTimer.Tick, AddressOf AppUpdateStartTimerTick
            appUpdateStartTimer.Start()
        End If

    End Sub

    Private Sub AppUpdateStartTimerTick(sender As Object, e As EventArgs)
        appUpdateStartTimer.Stop()
        CheckAppUpdate(False)
    End Sub

    Private Sub UpdateApp_Click(ByVal sender As Object, ByVal e As System.EventArgs) Handles UpdateApp.Click
        CheckAppUpdate(True)
    End Sub

    'asks GitHub for the newest release; manual = from the tray menu (always gives feedback)
    Private Async Sub CheckAppUpdate(manual As Boolean)
        If appUpdateCheckRunning Then Return
        appUpdateCheckRunning = True
        Try
            Dim release As AppRelease = Await AppUpdateService.CheckAsync()
            Dim current As Version = AppUpdateService.CurrentVersion()
            Dim installedText As String = If(String.IsNullOrEmpty(BuildInfo.ReleaseTag), current.ToString(3), BuildInfo.ReleaseTag)

            If release Is Nothing OrElse Not AppUpdater.IsUpdateAvailable(release.Tag, release.Version, BuildInfo.ReleaseTag, current) Then
                Log("App update check: no newer version (installed " & installedText & ")")
                If manual Then ShowNotification(Me, New NotificationEventArgs("NV Updater", "You are using the latest version (" & installedText & ").", 4000))
                Return
            End If

            If Not manual AndAlso release.Tag = Settings.Config.application.skipversion Then
                Log("App update check: release " & release.Tag & " was skipped by the user")
                Return
            End If

            Log("App update check: new release " & release.Tag & " found")
            Using dialog As New AppUpdateForm(release, installedText)
                dialog.ShowDialog()
            End Using
        Catch ex As Exception
            Log("App update check failed: " & ex.Message)
            LogHelper.ErrorLog("App update check failed: " & ex.ToString())
            If manual Then ShowNotification(Me, New NotificationEventArgs("NV Updater", "The update check failed: " & ex.Message, 6000))
        Finally
            appUpdateCheckRunning = False
        End Try
    End Sub

    Private Sub updateTimerTick(sender As Object, e As EventArgs)
        If Not DriverBackgroundCheck.IsBusy Then
            DriverBackgroundCheck.RunWorkerAsync("Auto")
        End If
    End Sub

    Private Sub CMS_Opening(ByVal sender As Object, ByVal e As System.ComponentModel.CancelEventArgs) Handles CMS.Opening
        ' From this event you can control which menu items appear (visibility or disabled) or 
        ' even cancel the event and prevent the context menu from appearing at all
    End Sub

    Private Sub ExitMenu_Click(ByVal sender As Object, ByVal e As System.EventArgs) Handles ExitMenu.Click
        Application.Exit()
    End Sub

    Private Sub LocalFileMenu_Click(ByVal sender As Object, ByVal e As System.EventArgs) Handles LocalFile.Click
        'Opens the local file
        Dim openFile As New OpenFileDialog()
        openFile.Filter = "exe files (*.exe)|*.exe"
        openFile.FilterIndex = 2
        openFile.RestoreDirectory = True

        'do some easy checks and copy the file to temp to prevent long file path errors with 7zip
        If openFile.ShowDialog() = DialogResult.OK Then
            Dim DriverLocation As String = openFile.FileName.ToString
            Dim DriverVersionInfo As FileVersionInfo = FileVersionInfo.GetVersionInfo(DriverLocation)
            Dim dFolder As String = GetFolderPath(SpecialFolder.ApplicationData) + "\" + Application.ProductName.ToString + "\Download\"
            Dim FileLocation As String = $"{Environ("temp")}\driver.exe"

            If DriverVersionInfo.ProductName.ToString = "NVIDIA Package Launcher" And DriverVersionInfo.CompanyName.ToString = "NVIDIA Corporation" Then

                If File.Exists(DriverLocation) = True Then
                    If File.Exists(FileLocation) = True Then
                        File.Delete(FileLocation)
                    End If
                    File.Copy(DriverLocation, FileLocation)
                    frm_download.localInstall = True
                    frm_download.localFilePath = FileLocation
                    frm_download.Show()
                End If

            Else
                MessageBox.Show("This seems not to be a NVIDIA Driver Package!", "Error", MessageBoxButtons.OK, MessageBoxIcon.Error)
            End If
        Else

        End If
    End Sub

    Private Sub OptionsMenu_Click(ByVal sender As Object, ByVal e As System.EventArgs) Handles Options.Click
        frm_options.Show()
    End Sub

    Private Sub AboutMenu_Click(ByVal sender As Object, ByVal e As System.EventArgs) Handles About.Click
        frm_about.Show()
    End Sub

    Private Sub HelpMenu_Click(ByVal sender As Object, ByVal e As System.EventArgs) Handles Help.Click
        Dim url As String = AppUpdater.RepositoryUrl()
        ShellStart(url)
    End Sub

    Private Sub MyContext_ThreadExit(ByVal sender As Object, ByVal e As System.EventArgs) Handles Me.ThreadExit
        TrayIcon.Visible = False
    End Sub

    Private Sub TrayIconClick(ByVal sender As Object, ByVal e As System.EventArgs) Handles TrayIcon.DoubleClick
        'manual update check
        If Not DriverBackgroundCheck.IsBusy Then
            DriverBackgroundCheck.RunWorkerAsync("Manual")
            ShowNotification(Me, New NotificationEventArgs("Update Check", "Running a manual update check, please wait...", 3000))
        Else
            ShowNotification(Me, New NotificationEventArgs("Update Check", "A update check task is already in progress, please wait...", 3000))
        End If
    End Sub

    Private Sub ShowNotification(sender As Object, e As NotificationEventArgs)
        TrayIcon.BalloonTipTitle = e.Title
        TrayIcon.BalloonTipText = e.Text
        TrayIcon.ShowBalloonTip(e.Duration)
    End Sub

    Public Function CheckForDriver(ByVal mode As String) As ArrayList
        Driver.Clear()
        Driver.Add(mode)

        Try
            If OnlineInfo IsNot Nothing Then OnlineInfo.Clear()

            'Log the Driver settings
            Dim channel As DriverChannel = Settings.CurrentChannel()
            Dim DrvHotfix As Boolean = Boolean.Parse(Settings.Config.update.hotfix)
            'hotfixes only exist for the Game Ready branch, never offer one in Studio-only mode
            If channel = DriverChannel.Studio Then DrvHotfix = False

            If Not CheckForInternetConnection() Then
                Driver.Add("NoInternet")
                Return Driver
            End If

            Log("NVIDIA Update-Check started...")
            Log($"Driver Mode Hotfix = {DrvHotfix}")
            Log($"Driver Mode Studio = {(channel = DriverChannel.Studio)}")

            OnlineInfo = GetOnlineDriver()
            Dim installed As String = GraphicsInfo()(7).ToString()
            Dim onlineVersion As String = OnlineInfo(0).ToString()
            Dim onlineSize As String = OnlineInfo(4).ToString()

            Log("Installed Driver: " + installed)
            Log("Online Driver: " + onlineVersion + " (" + onlineSize + " MB)")
            Log("Release-Date: " + OnlineInfo(1).ToString())
            Log("NVIDIA Downloadlink: " + OnlineInfo(3).ToString())

            If DriverService.IsNewer(onlineVersion, installed) Then
                'check if version is ignored by user
                If Settings.Config.update.ignore = True And Settings.Config.update.Version = onlineVersion Then
                    Log("NVIDIA Update-Check: Update found but user choose to ignore")
                    Driver.Add("NoDriver")
                    Driver.Add(installed)                                               '2: Installed Driver
                    Driver.Add(onlineVersion + " (" + onlineSize + "MB) [ignored]")    '3: Online Version + Size
                    Driver.Add(OnlineInfo(2))                                           '4: Release Notes
                    Driver.Add(onlineVersion)                                           '5: Online Version
                Else
                    updateTimer.Stop()
                    Log("NVIDIA Update-Check: Update found")

                    Driver.Add("Normal")                                                '1: New Version available
                    Driver.Add(installed)                                               '2: Installed Driver
                    Driver.Add(onlineVersion + " (" + onlineSize + "MB)")              '3: Online Version + Size
                    Driver.Add(OnlineInfo(2))                                           '4: Release Notes
                    Driver.Add(onlineVersion)                                           '5: Online Version
                End If
                Return Driver
            End If

            'no newer regular driver: check for a hotfix if enabled
            Dim HotfixFound As Boolean = False
            If DrvHotfix Then
                Try
                    Dim Hotfix As ArrayList = getHotfix()
                    If CBool(Hotfix(0)) = True AndAlso DriverService.IsNewer(Hotfix(1).ToString(), installed) Then
                        If Settings.Config.update.ignore = True And Settings.Config.update.Version = Hotfix(1).ToString() Then
                            Log("NVIDIA Hotfix-Check: Hotfix found but user choose to ignore")
                        Else
                            'get downloadsize of the file
                            Dim DownloadSize As Double
                            Dim r As Net.WebRequest = Net.WebRequest.Create(Hotfix(4).ToString())
                            r.Method = Net.WebRequestMethods.Http.Head
                            Using rsp = r.GetResponse()
                                DownloadSize = (rsp.ContentLength / 1024) / 1024
                            End Using
                            Dim FileSize As String = Format(DownloadSize, "###,###,##0.00")

                            updateTimer.Stop()
                            HotfixFound = True

                            Driver.Add("Hotfix")                                            '1: New Version available
                            Driver.Add(installed)                                           '2: Installed Driver
                            Driver.Add(Hotfix(1).ToString() + " [HOTFIX] (" + FileSize + "MB)") '3: Online Version + Size
                            Driver.Add(Hotfix(3))                                           '4: Release Notes
                            Driver.Add(Hotfix(1))                                           '5: Online Version
                            Driver.Add(Hotfix(4))                                           '6: HotFixURL

                            Log("NVIDIA Update-Check: Hotfix found")
                            Log("Online Driver: " + Hotfix(1).ToString() + " [HOTFIX] (" + FileSize + "MB)")
                            Log("NVIDIA Downloadlink: " + Hotfix(4).ToString())
                        End If
                    End If
                Catch ex As Exception
                    'a broken hotfix page must not break the normal driver check
                    LogHelper.ErrorLog("There was an Error at Hotfix-Check" & vbCrLf & ex.Message & vbCrLf & ex.StackTrace)
                    Log("Hotfix check failed: " + ex.Message)
                End Try
            Else
                Log("Hotfix Check is disabled")
            End If

            If HotfixFound = False Then
                Driver.Add("NoDriver")                                                  '1: no new version
                Driver.Add(installed)                                                   '2: Installed Driver
                Driver.Add(onlineVersion + " (" + onlineSize + "MB)")                  '3: Online Version + Size
                Driver.Add(OnlineInfo(2))                                               '4: Release Notes
                Driver.Add(onlineVersion)                                               '5: Online Version
            End If

        Catch ex As Exception
            'Never let a failed check take the tray app down: report it and keep running.
            Log("NVIDIA Update-Check failed: " + ex.Message)
            If TypeOf ex IsNot DriverCheckException Then
                LogHelper.ErrorLog("There was an Error at CheckForDriver" & vbCrLf & ex.Message & vbCrLf & ex.StackTrace)
            Else
                LogHelper.ErrorLog("Driver check: " + ex.Message)
            End If
            Dim keepMode As Object = Driver(0)
            Driver.Clear()
            Driver.Add(keepMode)
            Driver.Add("Error")
            Driver.Add(ex.Message)
        End Try

        Return Driver
    End Function


    Private Sub DriverBackgroundCheck_DoWork(ByVal sender As Object, ByVal e As DoWorkEventArgs)
        CheckForDriver(e.Argument)
    End Sub

    Private Sub DriverBackgroundCheck_RunWorkerCompleted(ByVal sender As Object, ByVal e As RunWorkerCompletedEventArgs)
        'an exception inside the worker must not crash the tray app
        If e.Error IsNot Nothing Then
            LogHelper.ErrorLog("Update check worker failed: " & e.Error.Message & vbCrLf & e.Error.StackTrace)
            ShowNotification(Me, New NotificationEventArgs("Update Check", "The update check failed: " & e.Error.Message, 6000))
            Driver.Clear()
            Return
        End If
        If Driver.Count < 2 Then
            Driver.Clear()
            Return
        End If

        'Log the update mode
        Log($"NVIDIA Update-Check Mode: {Driver(0)} / {Driver(1)}")

        'readable error (no driver for this channel, NVIDIA not reachable, ...)
        If Driver(1) = "Error" Then
            ShowNotification(Me, New NotificationEventArgs("Update Check failed", Driver(2).ToString(), 8000))
            Driver.Clear()
            Return
        End If

        'if no update write to log
        If Driver(1) = "NoDriver" Then
            log("NVIDIA Update-Check: no Update found")
        End If

        'if no internet write to log
        If Driver(1) = "NoInternet" Then
            log("NVIDIA Update-Check: No Internet-Connection found, Nvidia Update check aborted...")
            ShowNotification(Me, New NotificationEventArgs("Update Check", "No Internet-Connection was found, update check aborted...", 3000))
        End If

        If Driver(0) = "Auto" And Driver(1) = "Hotfix" Then
            updateTimer.Stop()

            'This is needed to show notifications through the main sub
            frm_download.Enabled = True
            AddHandler frm_download.ShowNotification, AddressOf ShowNotification

            'set some labels and show the form
            frm_update.llbl_Install.Enabled = True
            frm_update.lbl_instVersion.Text = "Driver Version: " + Driver(2)
            frm_update.lbl_avVersion.Text = "Available Version: " + Driver(3)
            frm_update.ReleaseNotes = Driver(4)
            frm_update.Version = Driver(5)
            frm_download.HotfixUrl = Driver(6)
            frm_update.Show()

        End If

        If Driver(0) = "Auto" And Driver(1) = "Normal" Then
            updateTimer.Stop()

            'This is needed to show notifications through the main sub
            frm_download.Enabled = True
            AddHandler frm_download.ShowNotification, AddressOf ShowNotification

            'set some labels and show the form
            frm_update.llbl_Install.Enabled = True
            frm_update.lbl_instVersion.Text = "Driver Version: " + Driver(2)
            frm_update.lbl_avVersion.Text = "Available Version: " + Driver(3)
            frm_update.ReleaseNotes = Driver(4)
            frm_update.Version = Driver(5)
            frm_update.Show()

        End If

        If Driver(0) = "Manual" And Driver(1) = "Normal" Then
            updateTimer.Stop()

            'This is needed to show notifications through the main sub
            frm_download.Enabled = True
            AddHandler frm_download.ShowNotification, AddressOf ShowNotification

            'set some labels and show the form
            frm_update.llbl_Install.Enabled = True
            frm_update.lbl_instVersion.Text = "Driver Version: " + Driver(2)
            frm_update.lbl_avVersion.Text = "Available Version: " + Driver(3)
            frm_update.ReleaseNotes = Driver(4)
            frm_update.Version = Driver(5)

            frm_update.llbl_Install.Enabled = True
            frm_update.Show()

        End If

        If Driver(0) = "Manual" And Driver(1) = "Hotfix" Then
            updateTimer.Stop()

            'This is needed to show notifications through the main sub
            frm_download.Enabled = True
            AddHandler frm_download.ShowNotification, AddressOf ShowNotification

            'set some labels and show the form
            frm_update.llbl_Install.Enabled = True
            frm_update.lbl_instVersion.Text = "Driver Version: " + Driver(2)
            frm_update.lbl_avVersion.Text = "Available Version: " + Driver(3)
            frm_update.ReleaseNotes = Driver(4)
            frm_update.Version = Driver(5)
            frm_download.HotfixUrl = Driver(6)

            frm_update.llbl_Install.Enabled = True
            frm_update.Show()

        End If

        If Driver(0) = "Manual" And Driver(1) = "NoDriver" Then
            updateTimer.Stop()

            'This is needed to show notifications through the main sub
            frm_download.Enabled = True
            AddHandler frm_download.ShowNotification, AddressOf ShowNotification

            'set some labels and show the form
            frm_update.llbl_Install.Enabled = True
            frm_update.lbl_title.Text = "No new NVIDIA Driver available "
            frm_update.lbl_instVersion.Text = "Driver Version: " + Driver(2)
            frm_update.lbl_avVersion.Text = "Available Version: " + Driver(3)
            frm_update.ReleaseNotes = Driver(4)
            frm_update.Version = Driver(5)

            frm_update.llbl_Install.Enabled = False
            frm_update.Show()

        End If

        'Clear the lists
        Driver.Clear()

    End Sub

End Class