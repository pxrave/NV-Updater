Option Strict On
Option Explicit On

Imports System
Imports System.Drawing
Imports System.Globalization
Imports System.IO
Imports System.Threading
Imports System.Windows.Forms

''' <summary>
''' Dialog that offers a new NV Updater version, shows the release notes and runs the update:
''' download (with progress) -> unpack -> close the program -> helper replaces the files and restarts it.
''' Built in code (no designer file).
''' </summary>
Public Class AppUpdateForm
    Inherits Form

    Private ReadOnly german As Boolean = CultureInfo.CurrentUICulture.TwoLetterISOLanguageName.Equals("de", StringComparison.OrdinalIgnoreCase)
    Private ReadOnly release As AppRelease
    Private ReadOnly lblTitle As New Label()
    Private ReadOnly lblInfo As New Label()
    Private ReadOnly txtNotes As New TextBox()
    Private ReadOnly progress As New ProgressBar()
    Private ReadOnly lblStatus As New Label()
    Private ReadOnly btnUpdate As New Button()
    Private ReadOnly btnSkip As New Button()
    Private ReadOnly btnLater As New Button()
    Private cts As CancellationTokenSource
    Private busy As Boolean

    Private Function T(en As String, de As String) As String
        Return If(german, de, en)
    End Function

    Public Sub New(newRelease As AppRelease, currentVersion As Version)
        release = newRelease

        Me.Text = T("NV Updater - update available", "NV Updater - Update verfügbar")
        Me.FormBorderStyle = FormBorderStyle.FixedDialog
        Me.StartPosition = FormStartPosition.CenterScreen
        Me.MaximizeBox = False
        Me.MinimizeBox = False
        Me.ShowInTaskbar = True
        Me.ClientSize = New Size(540, 400)
        Me.Font = New Font("Segoe UI", 9.0!)
        Try
            Me.Icon = My.Resources.app
        Catch
        End Try

        lblTitle.Font = New Font(Me.Font.FontFamily, 12.0!, FontStyle.Bold)
        lblTitle.Location = New Point(16, 14)
        lblTitle.Size = New Size(508, 26)
        lblTitle.Text = T("A new version of NV Updater is available", "Eine neue Version von NV Updater ist verfügbar")

        lblInfo.Location = New Point(16, 44)
        lblInfo.Size = New Size(508, 22)
        lblInfo.Text = T("Installed: ", "Installiert: ") & currentVersion.ToString(3) & "     " & T("New: ", "Neu: ") & release.Version.ToString(3)

        Dim lblNotes As New Label()
        lblNotes.Location = New Point(16, 76)
        lblNotes.Size = New Size(508, 18)
        lblNotes.Text = T("What is new:", "Das ist neu:")

        txtNotes.Location = New Point(16, 96)
        txtNotes.Size = New Size(508, 190)
        txtNotes.Multiline = True
        txtNotes.ReadOnly = True
        txtNotes.ScrollBars = ScrollBars.Vertical
        txtNotes.BackColor = Color.White
        txtNotes.Text = If(String.IsNullOrWhiteSpace(release.Notes), T("No release notes.", "Keine Versionshinweise."), release.Notes.Replace(vbLf, vbCrLf).Replace(vbCr & vbCrLf, vbCrLf))

        progress.Location = New Point(16, 298)
        progress.Size = New Size(508, 18)
        progress.Minimum = 0
        progress.Maximum = 100
        progress.Visible = False

        lblStatus.Location = New Point(16, 320)
        lblStatus.Size = New Size(508, 20)
        lblStatus.Text = T("NV Updater closes, installs the update and starts again.", "NV Updater beendet sich, installiert das Update und startet neu.")
        lblStatus.ForeColor = Color.FromArgb(98, 98, 98)

        btnUpdate.Location = New Point(16, 352)
        btnUpdate.Size = New Size(150, 32)
        btnUpdate.Text = T("Update now", "Jetzt aktualisieren")
        AddHandler btnUpdate.Click, AddressOf OnUpdateClick

        btnSkip.Location = New Point(290, 352)
        btnSkip.Size = New Size(130, 32)
        btnSkip.Text = T("Skip this version", "Version überspringen")
        AddHandler btnSkip.Click, AddressOf OnSkipClick

        btnLater.Location = New Point(430, 352)
        btnLater.Size = New Size(94, 32)
        btnLater.Text = T("Later", "Später")
        AddHandler btnLater.Click, AddressOf OnLaterClick

        Me.Controls.AddRange(New Control() {lblTitle, lblInfo, lblNotes, txtNotes, progress, lblStatus, btnUpdate, btnSkip, btnLater})
        Me.AcceptButton = btnUpdate
        Me.ActiveControl = btnUpdate
        txtNotes.Select(0, 0)
        AddHandler Me.FormClosing, AddressOf OnClosingHandler
    End Sub

    Private Sub OnClosingHandler(sender As Object, e As FormClosingEventArgs)
        ' closing while the download runs cancels it
        If busy AndAlso cts IsNot Nothing Then cts.Cancel()
    End Sub

    Private Sub OnLaterClick(sender As Object, e As EventArgs)
        If busy AndAlso cts IsNot Nothing Then cts.Cancel() Else Me.Close()
    End Sub

    Private Sub OnSkipClick(sender As Object, e As EventArgs)
        Settings.Config.application.skipversion = release.Version.ToString()
        Try
            Settings.Save(Settings.Config)
        Catch ex As Exception
            LogHelper.ErrorLog("Could not save the skipped version: " & ex.ToString())
        End Try
        Me.Close()
    End Sub

    Private Sub SetBusy(value As Boolean)
        busy = value
        btnUpdate.Enabled = Not value
        btnSkip.Enabled = Not value
        btnLater.Text = If(value, T("Cancel", "Abbrechen"), T("Later", "Später"))
        progress.Visible = value
    End Sub

    Private Async Sub OnUpdateClick(sender As Object, e As EventArgs)
        If busy Then Return
        cts = New CancellationTokenSource()
        SetBusy(True)
        progress.Value = 0
        lblStatus.ForeColor = Color.FromArgb(98, 98, 98)

        Dim zipPath As String = Nothing
        Try
            lblStatus.Text = T("Downloading ", "Lade herunter: ") & release.AssetName & " ..."
            Dim reporter As New Progress(Of Integer)(Sub(percent As Integer)
                                                         progress.Value = Math.Max(0, Math.Min(100, percent))
                                                         lblStatus.Text = T("Downloading ", "Lade herunter: ") & release.AssetName & "  " & percent.ToString() & " %"
                                                     End Sub)
            zipPath = Await AppUpdateService.DownloadAsync(release, reporter, cts.Token)

            lblStatus.Text = T("Unpacking ...", "Entpacke ...")
            progress.Style = ProgressBarStyle.Marquee
            Dim zip As String = zipPath
            Dim newFiles As String = Await System.Threading.Tasks.Task.Run(Function() AppUpdateService.ExtractUpdate(zip))

            lblStatus.Text = T("Installing and restarting ...", "Installiere und starte neu ...")
            AppUpdateService.StartInstaller(newFiles, Path.GetDirectoryName(zipPath))
            busy = False
            ' the helper waits for this process to end, then replaces the files and starts the program again
            Application.Exit()
            ' safety net: end the process for sure if something keeps the message loop alive
            Dim endProcess As System.Threading.Tasks.Task = System.Threading.Tasks.Task.Delay(8000).ContinueWith(Sub(t As System.Threading.Tasks.Task) Environment.Exit(0))
        Catch ex As OperationCanceledException
            If zipPath IsNot Nothing Then AppUpdateService.CleanUp(Path.GetDirectoryName(zipPath))
            Me.Close()
        Catch ex As Exception
            LogHelper.ErrorLog("App update failed: " & ex.ToString() & vbCrLf & LogHelper.SystemInfo())
            If zipPath IsNot Nothing Then AppUpdateService.CleanUp(Path.GetDirectoryName(zipPath))
            progress.Style = ProgressBarStyle.Blocks
            SetBusy(False)
            lblStatus.ForeColor = Color.Firebrick
            lblStatus.Text = T("The update failed: ", "Das Update ist fehlgeschlagen: ") & ex.Message
        End Try
    End Sub

    Protected Overrides Sub Dispose(disposing As Boolean)
        If disposing AndAlso cts IsNot Nothing Then cts.Dispose()
        MyBase.Dispose(disposing)
    End Sub

End Class
