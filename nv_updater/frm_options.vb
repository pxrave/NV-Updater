Imports System.IO
Imports System.Security.Policy
Imports System.Security.Principal
Imports System.Windows.Forms.VisualStyles
Imports MetroSuite

Public Class frm_options : Inherits MetroSuite.MetroForm

    ' new "Package Options" page (built in code, see PackageOptionsPanel.vb)
    Private pkgOptions As PackageOptionsPanel

    Private Sub Frm_options_Load(sender As Object, e As EventArgs) Handles MyBase.Load

        'Metro Form Control Box
        Dim area As New MetroSuite.MetroControlBoxArea(MetroSuite.MetroControlBoxArea.ControlBoxAreaType.Close, MetroSuite.Design.Style.Light, "close")
        MetroFormControl.Areas.Add(area)

        'Light/DarkMode
        If Lightmode = True Then
            Me.Icon = My.Resources.app
        Else
            Me.Icon = My.Resources.app_darkmode
        End If

        'Set Tooltips
        ToolTipHelp.AutoPopDelay = 30000

        'reload config
        Settings.Config = Settings.Read()

        'check admin mode
        Dim identity = WindowsIdentity.GetCurrent()
        Dim principal = New WindowsPrincipal(identity)
        Dim isElevated As Boolean = principal.IsInRole(WindowsBuiltInRole.Administrator)
        If isElevated Then
            lbl_admin.Enabled = False
            lbl_admin.Visible = False
            cb_rgb.Enabled = True
            cob_rgb.Enabled = True
        Else
            lbl_admin.Enabled = True
            cb_rgb.Enabled = False
            cob_rgb.Enabled = False
        End If

        'read settings
        Dim autorun As Boolean = Settings.Config.application.autorun
        Dim autoupdate As Boolean = Settings.Config.application.autoupdate
        Dim logmode As Boolean = Settings.Config.application.logmode
        Dim updatetimer As String = Settings.Config.application.updatetimer
        Dim run As Boolean = Settings.Config.application.run
        Dim runPath As String = Settings.Config.application.runPath
        Dim runOptions As String = Settings.Config.application.runOptions

        Dim ignore As Boolean = Settings.Config.update.ignore
        Dim version As String = Settings.Config.update.Version
        Dim silent As Boolean = Settings.Config.update.silent
        Dim clean As Boolean = Settings.Config.update.clean
        Dim rgbfix As Boolean = Settings.Config.update.rgbfix
        Dim rgbtoggle As String = Settings.Config.update.rgbtoggle
        Dim hotfix As Boolean = Settings.Config.update.hotfix
        Dim studio As Boolean = Settings.Config.update.studio

        'package options page
        Dim notebook As Boolean = False
        Try
            notebook = IsLaptop()
        Catch
        End Try
        Try
            pkgOptions = New PackageOptionsPanel(notebook)
            pkgOptions.Dock = DockStyle.Fill
            MetroPanelCategory5.Controls.Add(pkgOptions)
            pkgOptions.LoadFrom(Settings.Config.update)
        Catch ex As Exception
            'show the reason on the page instead of a broken page; the saved package settings stay untouched
            LogHelper.ErrorLog("Package options page could not be created: " & ex.ToString() & vbCrLf & LogHelper.SystemInfo())
            pkgOptions = Nothing
            MetroPanelCategory5.Controls.Clear()
            Dim errorLabel As New Label()
            errorLabel.Dock = DockStyle.Fill
            errorLabel.ForeColor = Color.Firebrick
            errorLabel.Padding = New Padding(12)
            errorLabel.Text = "The package options page could not be loaded: " & ex.Message & vbCrLf & vbCrLf & "Details: " & LogHelper.ErrorLogPath()
            MetroPanelCategory5.Controls.Add(errorLabel)
        End Try

        'set cb to settings 
        cb_autorun.Checked = autorun
        cb_autoupdate.Checked = autoupdate
        cb_logmode.Checked = logmode
        cb_ignore.Checked = ignore
        cb_run.Checked = run
        tb_version.Text = version
        cb_silent.Checked = silent
        cb_clean.Checked = clean
        cb_rgb.Checked = rgbfix
        cb_hotfix.Checked = hotfix
        cob_driverType.SelectedIndex = If(studio, 1, 0)

        'ignore version behavior
        If cb_ignore.Checked = False Then
            cb_ignore.Enabled = False
        Else
            cb_ignore.Enabled = True
        End If

        'run app behavior
        tb_runPath.Text = Settings.Config.application.runPath
        tb_runOptions.Text = Settings.Config.application.runOptions
        If cb_run.Checked = False Then
            tb_runPath.Enabled = False
            tb_runOptions.Enabled = False
            btn_chooseApp.Enabled = False
            btn_runTest.Enabled = False
        Else
            tb_runPath.Enabled = True
            tb_runOptions.Enabled = True
            btn_chooseApp.Enabled = True
            btn_runTest.Enabled = True
        End If

        'set combobox
        If updatetimer = "3600000" Then
            cob_intervall.SelectedIndex = 0
        End If

        If updatetimer = "7200000" Then
            cob_intervall.SelectedIndex = 1
        End If

        If updatetimer = "21600000" Then
            cob_intervall.SelectedIndex = 2
        End If

        If updatetimer = "36000000" Then
            cob_intervall.SelectedIndex = 3
        End If

        If updatetimer = "86400000" Then
            cob_intervall.SelectedIndex = 4
        End If

        If rgbtoggle = "Full" Then
            cob_rgb.SelectedIndex = 0
        End If

        If rgbtoggle = "Half" Then
            cob_rgb.SelectedIndex = 1
        End If

    End Sub

    Private Sub Btn_ok_Click(sender As Object, e As EventArgs) Handles btn_ok.Click
        'auto update
        Settings.Config.application.autoupdate = cb_autoupdate.CheckState

        'autorun + regedit
        Dim applicationName As String = Application.ProductName
        Dim applicationPath As String = Application.ExecutablePath
        If cb_autorun.CheckState = 1 Then
            Settings.Config.application.autorun = cb_autorun.CheckState
            Dim regKey As Microsoft.Win32.RegistryKey
            regKey = Microsoft.Win32.Registry.CurrentUser.OpenSubKey("SOFTWARE\Microsoft\Windows\CurrentVersion\Run", True)
            regKey.SetValue(applicationName, """" & applicationPath & """")
            regKey.Close()
        Else
            Settings.Config.application.autorun = cb_autorun.CheckState
            Dim regKey As Microsoft.Win32.RegistryKey
            regKey = Microsoft.Win32.Registry.CurrentUser.OpenSubKey("SOFTWARE\Microsoft\Windows\CurrentVersion\Run", True)
            regKey.DeleteValue(applicationName, False)
            regKey.Close()
        End If

        'app run options
        Dim enteredPath As String = tb_runPath.Text
        If cb_run.CheckState = 1 Then
            If Directory.Exists(enteredPath) OrElse File.Exists(enteredPath) Then

            Else
                MessageBox.Show("The selected file path for the application that should run after the update is invalid. The file does not exist!", "NV Updater", MessageBoxButtons.OK, MessageBoxIcon.Error)
                Return
            End If
        End If

        Settings.Config.application.run = cb_run.CheckState
        Settings.Config.application.runPath = tb_runPath.Text
        Settings.Config.application.runOptions = tb_runOptions.Text

        'logmode
        Settings.Config.application.logmode = cb_logmode.CheckState

        'run app
        Settings.Config.application.run = cb_run.CheckState

        'ignore
        If cb_ignore.CheckState = 0 Then
            Settings.Config.update.ignore = cb_ignore.CheckState
            Settings.Config.update.Version = Nothing
            tb_version.Text = Nothing
        End If

        'silent
        Settings.Config.update.silent = cb_silent.CheckState

        'clean
        Settings.Config.update.clean = cb_clean.CheckState

        'rgbfix
        Settings.Config.update.rgbfix = cb_rgb.CheckState

        'hotfix
        Settings.Config.update.hotfix = cb_hotfix.CheckState

        'Studio driver
        Settings.Config.update.studio = (cob_driverType.SelectedIndex = 1)

        'package options (components removed from the installer)
        If pkgOptions IsNot Nothing Then pkgOptions.SaveTo(Settings.Config.update)

        'timer checkbox handling
        If cob_intervall.Text = "1 hour" Then
            Settings.Config.application.updatetimer = "3600000"
        End If
        If cob_intervall.Text = "2 hours" Then
            Settings.Config.application.updatetimer = "7200000"
        End If
        If cob_intervall.Text = "6 hours" Then
            Settings.Config.application.updatetimer = "21600000"
        End If
        If cob_intervall.Text = "10 hours" Then
            Settings.Config.application.updatetimer = "36000000"
        End If
        If cob_intervall.Text = "1 day" Then
            Settings.Config.application.updatetimer = "86400000"
        End If

        'rgb checkbox handling
        If cob_rgb.Text = "Full RGB Range" Then
            Settings.Config.update.rgbtoggle = "Full"
        End If
        If cob_rgb.Text = "Limited RGB Range" Then
            Settings.Config.update.rgbtoggle = "Half"
        End If

        'save settings
        Settings.Save(Settings.Config)

        Me.Close()
    End Sub

    Private Sub cb_run_change(sender As Object, e As EventArgs) Handles cb_run.CheckedChanged
        If cb_run.CheckState = 1 Then
            tb_runPath.Enabled = True
            tb_runOptions.Enabled = True
            btn_chooseApp.Enabled = True
            btn_runTest.Enabled = True
        Else
            tb_runPath.Enabled = False
            tb_runOptions.Enabled = False
            btn_chooseApp.Enabled = False
            btn_runTest.Enabled = False
        End If

    End Sub

    Private Sub cob_driverType_SelectedIndexChanged(sender As Object, e As EventArgs) Handles cob_driverType.SelectedIndexChanged
        ' hotfixes only exist for Game Ready drivers
        If cob_driverType.SelectedIndex = 1 Then
            cb_hotfix.Checked = False
            cb_hotfix.Enabled = False
        Else
            cb_hotfix.Enabled = True
        End If
    End Sub

    Private Sub MetroControlBox1_AreaClicked(sender As Object, e As MetroControlBox.MetroControlBoxEventArgs) Handles MetroFormControl.AreaClicked
        Me.Close()
    End Sub

    Private Sub MetroButton1_Click(sender As Object, e As EventArgs)
        Me.Style = Design.Style.Dark
    End Sub

    Private Sub btn_chooseApp_Click(sender As Object, e As EventArgs) Handles btn_chooseApp.Click
        Dim runFile As New OpenFileDialog With {
            .Filter = "Applications (*.exe)|*.exe|All Files (*.*)|*.*",
            .FilterIndex = 2,
            .RestoreDirectory = True
        }

        If runFile.ShowDialog() = DialogResult.OK Then
            tb_runPath.Text = runFile.FileName
        Else
            Return
        End If
    End Sub
    Private Sub CustomApp()
        Try
            ShellStart(tb_runPath.Text, tb_runOptions.Text)
        Catch ex As Exception
            Log("The custom app could not be started for the following reason: " + ex.Message + " The operation is canceled!")
            MsgBox("The custom app could not be started for the following reason: " + ex.Message + " The operation is canceled!", MsgBoxStyle.Critical)
        End Try
    End Sub

    Private Sub btn_runTest_Click(sender As Object, e As EventArgs) Handles btn_runTest.Click
        Dim run As Boolean = Settings.Config.application.run
        If run = True Then
            Dim unused = Task.Run(AddressOf CustomApp)
        End If
    End Sub
End Class
