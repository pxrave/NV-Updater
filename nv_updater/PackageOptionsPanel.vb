Option Strict On
Option Explicit On

Imports System
Imports System.Collections.Generic
Imports System.Drawing
Imports System.Globalization
Imports System.Linq
Imports System.Windows.Forms

''' <summary>
''' "Package Options" page: shows every removable part of the NVIDIA installer package with what it does, what it needs
''' and what needs it. A checked entry is installed, an unchecked entry is removed from the installer package.
''' Dependencies are applied while you click: removing a part also removes what cannot work without it, keeping a part
''' also keeps what it needs. The knowledge base lives in ComponentCatalog (no UI code there, unit tested).
''' </summary>
Public Class PackageOptionsPanel
    Inherits UserControl

    Private ReadOnly german As Boolean
    Private ReadOnly isNotebook As Boolean

    Private ReadOnly mainLayout As New TableLayoutPanel()
    Private ReadOnly topBar As New Panel()
    Private ReadOnly lblPreset As New Label()
    Private ReadOnly cmbPreset As New ComboBox()
    Private ReadOnly lblLegend As New Label()
    Private ReadOnly list As New ListView()
    Private ReadOnly lblStatus As New Label()
    Private ReadOnly detail As New RichTextBox()
    Private fontRegular As Font
    Private fontBold As Font

    Private ReadOnly groups As New Dictionary(Of ComponentCategory, ListViewGroup)
    Private removeSet As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase)
    Private updating As Boolean
    ' False until the ListView has its native handle: WinForms raises ItemChecked for every checked item while the
    ' handle is created (first time the tab is shown). Those events must not change the selection.
    Private ready As Boolean

    Private Const PresetCustomIndex As Integer = 3

    Public Sub New(Optional notebook As Boolean = False)
        isNotebook = notebook
        german = CultureInfo.CurrentUICulture.TwoLetterISOLanguageName.Equals("de", StringComparison.OrdinalIgnoreCase)

        Me.Font = New Font("Segoe UI", 9.0!)
        fontRegular = New Font(Me.Font, FontStyle.Regular)
        fontBold = New Font(Me.Font, FontStyle.Bold)
        Me.BackColor = Color.White
        Me.ForeColor = Color.Black

        BuildLayout()
        FillList()
        AddHandler Me.Resize, AddressOf OnPanelResize
        AddHandler list.SizeChanged, AddressOf OnPanelResize
        AddHandler list.ItemChecked, AddressOf OnItemChecked
        AddHandler list.HandleCreated, AddressOf OnListHandleCreated
        AddHandler list.SelectedIndexChanged, AddressOf OnSelectionChanged
        AddHandler cmbPreset.SelectedIndexChanged, AddressOf OnPresetChanged
        ShowHint()
    End Sub

    Protected Overrides Sub Dispose(disposing As Boolean)
        If disposing Then
            If fontRegular IsNot Nothing Then fontRegular.Dispose()
            If fontBold IsNot Nothing Then fontBold.Dispose()
        End If
        MyBase.Dispose(disposing)
    End Sub

    ' ------------------------------------------------------------------ public API

    ''' <summary>
    ''' Loads the saved selection. A selection from an older config file that breaks a dependency is made consistent.
    ''' </summary>
    Public Sub LoadFrom(cfg As Settings.UpdateSettings)
        Dim raw As HashSet(Of String) = PackageSettings.GetRemoveSet(cfg)
        removeSet = ComponentCatalog.Normalize(raw)
        RefreshList()
        SyncPresetBox()
        If ComponentCatalog.FindProblems(raw).Count > 0 Then
            lblStatus.Text = T("Settings from an older version were adjusted so that no component is left without what it needs.",
                               "Einstellungen einer älteren Version wurden angepasst, damit keine Komponente ohne ihre Voraussetzungen übrig bleibt.")
        End If
    End Sub

    Public Sub SaveTo(cfg As Settings.UpdateSettings)
        PackageSettings.ApplyRemoveSet(cfg, removeSet)
    End Sub

    ' ------------------------------------------------------------------ layout

    Private Function T(en As String, de As String) As String
        Return If(german, de, en)
    End Function

    Private Sub BuildLayout()
        mainLayout.Dock = DockStyle.Fill
        mainLayout.ColumnCount = 2
        mainLayout.RowCount = 3
        mainLayout.Margin = New Padding(0)
        mainLayout.Padding = New Padding(8, 6, 8, 6)
        mainLayout.BackColor = Color.White
        mainLayout.ColumnStyles.Add(New ColumnStyle(SizeType.Percent, 68.0!))
        mainLayout.ColumnStyles.Add(New ColumnStyle(SizeType.Percent, 32.0!))
        mainLayout.RowStyles.Add(New RowStyle(SizeType.Absolute, 34.0!))
        mainLayout.RowStyles.Add(New RowStyle(SizeType.Percent, 100.0!))
        mainLayout.RowStyles.Add(New RowStyle(SizeType.Absolute, 40.0!))

        ' --- top bar: preset + legend
        topBar.Dock = DockStyle.Fill
        topBar.Margin = New Padding(0)

        lblPreset.AutoSize = True
        lblPreset.Location = New Point(0, 8)
        lblPreset.Text = T("Preset:", "Voreinstellung:")

        cmbPreset.DropDownStyle = ComboBoxStyle.DropDownList
        cmbPreset.Location = New Point(100, 4)
        cmbPreset.Size = New Size(260, 24)
        cmbPreset.Items.AddRange(New Object() {
            T("Full package (remove nothing)", "Vollständig (nichts entfernen)"),
            T("Recommended (slim, keeps Control Panel)", "Empfohlen (schlank, Systemsteuerung bleibt)"),
            T("Minimal (only essentials)", "Minimal (nur Wesentliches)"),
            T("Custom", "Benutzerdefiniert")})

        lblLegend.AutoSize = False
        lblLegend.Location = New Point(372, 2)
        lblLegend.Size = New Size(340, 30)
        lblLegend.ForeColor = Color.FromArgb(98, 98, 98)
        lblLegend.Text = T("Checked = installed. Unchecked = removed from the installer.",
                           "Häkchen = wird installiert. Kein Häkchen = wird aus dem Installer entfernt.")

        topBar.Controls.Add(lblPreset)
        topBar.Controls.Add(cmbPreset)
        topBar.Controls.Add(lblLegend)

        ' --- list
        list.Dock = DockStyle.Fill
        list.Margin = New Padding(0)
        list.View = View.Details
        list.CheckBoxes = True
        list.FullRowSelect = True
        list.HideSelection = False
        list.MultiSelect = False
        list.ShowGroups = True
        list.ShowItemToolTips = True
        list.GridLines = False
        list.BorderStyle = BorderStyle.FixedSingle
        list.Columns.Add(T("Component", "Komponente"), 160)
        list.Columns.Add(T("Function", "Funktion"), 240)
        list.Columns.Add(T("Advice", "Empfehlung"), 70)

        ' --- status line
        lblStatus.Dock = DockStyle.Fill
        lblStatus.Margin = New Padding(0, 4, 0, 0)
        lblStatus.AutoSize = False
        lblStatus.TextAlign = ContentAlignment.TopLeft
        lblStatus.ForeColor = Color.FromArgb(0, 98, 163)

        ' --- details
        detail.Dock = DockStyle.Fill
        detail.Margin = New Padding(8, 0, 0, 0)
        detail.ReadOnly = True
        detail.BorderStyle = BorderStyle.FixedSingle
        detail.BackColor = Color.FromArgb(247, 247, 247)
        detail.ScrollBars = RichTextBoxScrollBars.Vertical
        detail.TabStop = False

        mainLayout.Controls.Add(topBar, 0, 0)
        mainLayout.SetColumnSpan(topBar, 2)
        mainLayout.Controls.Add(list, 0, 1)
        mainLayout.Controls.Add(detail, 1, 1)
        mainLayout.Controls.Add(lblStatus, 0, 2)
        mainLayout.SetColumnSpan(lblStatus, 2)
        Me.Controls.Add(mainLayout)
    End Sub

    Private Sub OnPanelResize(sender As Object, e As EventArgs)
        Dim w As Integer = list.ClientSize.Width
        If w < 200 Then Return
        list.Columns(0).Width = CInt(w * 0.36)
        list.Columns(1).Width = CInt(w * 0.40)
        list.Columns(2).Width = Math.Max(60, w - list.Columns(0).Width - list.Columns(1).Width - 24)
        lblLegend.Width = Math.Max(120, topBar.Width - lblLegend.Left)
    End Sub

    ' ------------------------------------------------------------------ list content

    Private Function NamesOf(keys As IEnumerable(Of String)) As String
        Return String.Join(", ", keys.Select(Function(k)
                                                 Dim c As PackageComponent = ComponentCatalog.Find(k)
                                                 Return If(c Is Nothing, k, c.DisplayName(german))
                                             End Function))
    End Function

    Private Function NeedsText(c As PackageComponent) As String
        Dim parts As New List(Of String)
        If c.Requires.Length > 0 Then parts.Add(NamesOf(c.Requires))
        If c.RequiresAny.Length > 0 Then parts.Add(T("one of: ", "eine von: ") & String.Join(" / ", c.RequiresAny.Select(Function(k) NamesOf({k}))))
        Return If(parts.Count = 0, "-", String.Join("; ", parts))
    End Function

    Private Function TitleOf(c As PackageComponent) As String
        Dim tags As New List(Of String)
        If c.Era <> PackageEra.Always Then tags.Add(ComponentCatalog.EraName(c.Era, german))
        If c.NotebookOnly Then tags.Add(T("notebook", "Notebook"))
        Return c.DisplayName(german) & If(tags.Count > 0, " (" & String.Join(", ", tags) & ")", "")
    End Function

    Private Function AdviceColor(rec As Recommendation) As Color
        Select Case rec
            Case Recommendation.Keep
                Return Color.FromArgb(0, 128, 64)
            Case Recommendation.Remove
                Return Color.FromArgb(190, 90, 0)
            Case Else
                Return Color.FromArgb(98, 98, 98)
        End Select
    End Function

    Private Sub FillList()
        updating = True
        list.BeginUpdate()
        list.Items.Clear()
        list.Groups.Clear()
        groups.Clear()

        For Each cat As ComponentCategory In [Enum].GetValues(GetType(ComponentCategory))
            Dim g As New ListViewGroup(ComponentCatalog.CategoryName(cat, german), HorizontalAlignment.Left)
            groups(cat) = g
            list.Groups.Add(g)
        Next

        For Each c As PackageComponent In ComponentCatalog.All
            Dim item As New ListViewItem(TitleOf(c))
            item.UseItemStyleForSubItems = False
            item.SubItems.Add(c.Summary(german))
            item.SubItems.Add(ComponentCatalog.RecommendationName(c.Recommendation, german))
            item.SubItems(2).ForeColor = AdviceColor(c.Recommendation)
            item.ToolTipText = c.Summary(german) & vbCrLf & T("Needs: ", "Benötigt: ") & NeedsText(c)
            item.Tag = c.Key
            item.Group = groups(c.Category)
            list.Items.Add(item)
        Next

        list.EndUpdate()
        updating = False
        RefreshList()
    End Sub

    ' checkboxes and colours from removeSet
    Private Sub RefreshList()
        updating = True
        list.BeginUpdate()
        For Each item As ListViewItem In list.Items
            Dim key As String = CStr(item.Tag)
            Dim removed As Boolean = removeSet.Contains(key)
            item.Checked = Not removed
            Dim textColor As Color = If(removed, Color.Gray, Color.Black)
            item.ForeColor = textColor
            item.SubItems(1).ForeColor = textColor
        Next
        list.EndUpdate()
        updating = False
    End Sub

    Private Sub SyncPresetBox()
        updating = True
        Dim match As String = ComponentCatalog.MatchPreset(removeSet, isNotebook)
        Select Case match
            Case ComponentCatalog.PresetFull
                cmbPreset.SelectedIndex = 0
            Case ComponentCatalog.PresetRecommended
                cmbPreset.SelectedIndex = 1
            Case ComponentCatalog.PresetLean
                cmbPreset.SelectedIndex = 2
            Case Else
                cmbPreset.SelectedIndex = PresetCustomIndex
        End Select
        updating = False
    End Sub

    ' ------------------------------------------------------------------ events

    Private Sub OnListHandleCreated(sender As Object, e As EventArgs)
        ready = False
        ' finish after the native item creation (and its check events) is over
        list.BeginInvoke(New MethodInvoker(AddressOf FinishInit))
    End Sub

    Private Sub FinishInit()
        ready = True
        RefreshList()
        OnPanelResize(Nothing, EventArgs.Empty)
    End Sub

    Private Sub OnItemChecked(sender As Object, e As ItemCheckedEventArgs)
        If updating OrElse Not ready Then Return

        Dim key As String = CStr(e.Item.Tag)
        Dim wantRemove As Boolean = Not e.Item.Checked
        Dim result As ChoiceResult = ComponentCatalog.ApplyChoice(removeSet, key, wantRemove)
        removeSet = result.RemoveSet
        RefreshList()
        SyncPresetBox()

        Dim name As String = NamesOf({key})
        If result.AlsoRemoved.Count > 0 Then
            lblStatus.Text = T("Also removed, because they cannot work without " & name & ": " & NamesOf(result.AlsoRemoved),
                               "Zusätzlich entfernt, weil sie ohne " & name & " nicht funktionieren: " & NamesOf(result.AlsoRemoved))
        ElseIf result.AlsoKept.Count > 0 Then
            lblStatus.Text = T("Also kept, because " & name & " needs them: " & NamesOf(result.AlsoKept),
                               "Zusätzlich behalten, weil " & name & " sie braucht: " & NamesOf(result.AlsoKept))
        Else
            lblStatus.Text = String.Empty
        End If

        If e.Item.Selected Then ShowDetail(key)
    End Sub

    Private Sub OnSelectionChanged(sender As Object, e As EventArgs)
        If list.SelectedItems.Count = 0 Then
            ShowHint()
        Else
            ShowDetail(CStr(list.SelectedItems(0).Tag))
        End If
    End Sub

    Private Sub OnPresetChanged(sender As Object, e As EventArgs)
        If updating OrElse cmbPreset.SelectedIndex = PresetCustomIndex Then Return

        Dim name As String = ComponentCatalog.PresetFull
        If cmbPreset.SelectedIndex = 1 Then name = ComponentCatalog.PresetRecommended
        If cmbPreset.SelectedIndex = 2 Then name = ComponentCatalog.PresetLean

        removeSet = ComponentCatalog.Preset(name, isNotebook)
        RefreshList()
        lblStatus.Text = If(isNotebook,
                            T("Notebook detected: Optimus and NVPCF stay installed.", "Notebook erkannt: Optimus und NVPCF bleiben installiert."),
                            String.Empty)
        If list.SelectedItems.Count > 0 Then ShowDetail(CStr(list.SelectedItems(0).Tag))
    End Sub

    ' ------------------------------------------------------------------ detail pane

    Private Sub ShowHint()
        detail.Clear()
        detail.SelectionColor = Color.FromArgb(98, 98, 98)
        detail.AppendText(T("Select a component to see what it does, what it needs and what depends on it.",
                            "Wähle eine Komponente, um Funktion, Voraussetzungen und abhängige Komponenten zu sehen."))
    End Sub

    Private Sub AppendLine(text As String, Optional bold As Boolean = False, Optional textColor As Nullable(Of Color) = Nothing)
        detail.SelectionStart = detail.TextLength
        detail.SelectionLength = 0
        detail.SelectionFont = If(bold, fontBold, fontRegular)
        detail.SelectionColor = If(textColor.HasValue, textColor.Value, Color.Black)
        detail.AppendText(text & vbLf)
    End Sub

    Private Sub ShowDetail(key As String)
        Dim c As PackageComponent = ComponentCatalog.Find(key)
        If c Is Nothing Then Return

        detail.Clear()
        AppendLine(TitleOf(c), True)
        AppendLine(c.Summary(german))
        AppendLine(c.Note(german))

        AppendLine("", False)
        If c.Requires.Length > 0 OrElse c.RequiresAny.Length > 0 Then
            AppendLine(T("Needs: ", "Benötigt: ") & NeedsText(c))
        Else
            AppendLine(T("Needs: nothing else", "Benötigt: nichts weiter"))
        End If

        Dim users As List(Of PackageComponent) = ComponentCatalog.RequiredBy(key)
        If users.Count > 0 Then
            AppendLine(T("Needed by: ", "Wird benötigt von: ") & NamesOf(users.Select(Function(u) u.Key)))
        Else
            AppendLine(T("Needed by: nothing else", "Wird benötigt von: nichts weiter"))
        End If

        AppendLine("", False)
        AppendLine(T("Advice: ", "Empfehlung: ") & ComponentCatalog.RecommendationName(c.Recommendation, german), True, AdviceColor(c.Recommendation))
        AppendLine(T("Installer folder: ", "Installer-Ordner: ") & String.Join(", ", c.Folders), False, Color.FromArgb(98, 98, 98))
        detail.SelectionStart = 0
        detail.ScrollToCaret()
    End Sub

End Class
