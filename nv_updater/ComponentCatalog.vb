Option Strict On
Option Explicit On

Imports System
Imports System.Collections.Generic
Imports System.Linq

''' <summary>
''' Groups shown on the "Package Options" page.
''' </summary>
Public Enum ComponentCategory
    Core = 0
    Hardware = 1
    Apps = 2
    Telemetry = 3
    Other = 4
End Enum

''' <summary>
''' What this tool suggests for a component.
''' </summary>
Public Enum Recommendation
    Keep = 0        ' keep it unless you know you do not need it
    [Optional] = 1  ' depends on your hardware / habits
    Remove = 2      ' not needed for the driver, safe to leave out
End Enum

''' <summary>
''' Which driver generation ships the component.
''' </summary>
Public Enum PackageEra
    Always = 0
    Legacy = 1      ' GeForce Experience era (until about 2024)
    Current = 2     ' NVIDIA app era (driver 566.x and newer)
End Enum

''' <summary>
''' One removable part of the NVIDIA driver installer package.
''' Key is also the name of the matching property in Settings.UpdateSettings.
''' </summary>
Public Class PackageComponent
    Public Property Key As String = String.Empty
    Public Property Folders As String() = New String() {}
    Public Property Category As ComponentCategory
    Public Property Recommendation As Recommendation
    Public Property Era As PackageEra = PackageEra.Always
    Public Property NotebookOnly As Boolean

    ' This component only works when ALL of these components are kept.
    Public Property Requires As String() = New String() {}
    ' This component only works when AT LEAST ONE of these is kept (e.g. GeForce Experience or NVIDIA app).
    Public Property RequiresAny As String() = New String() {}

    Public Property NameEn As String = String.Empty
    Public Property NameDe As String = String.Empty
    Public Property SummaryEn As String = String.Empty
    Public Property SummaryDe As String = String.Empty
    Public Property NoteEn As String = String.Empty
    Public Property NoteDe As String = String.Empty

    Public Function DisplayName(german As Boolean) As String
        Return If(german, NameDe, NameEn)
    End Function

    Public Function Summary(german As Boolean) As String
        Return If(german, SummaryDe, SummaryEn)
    End Function

    Public Function Note(german As Boolean) As String
        Return If(german, NoteDe, NoteEn)
    End Function
End Class

''' <summary>
''' Result of toggling one component: the new set of removed components plus what was changed automatically
''' because of dependencies.
''' </summary>
Public Class ChoiceResult
    Public Property RemoveSet As HashSet(Of String) = New HashSet(Of String)(StringComparer.OrdinalIgnoreCase)
    ' components that were removed too because they cannot work without the removed one
    Public Property AlsoRemoved As New List(Of String)
    ' components that were kept too because the kept one needs them
    Public Property AlsoKept As New List(Of String)
End Class

''' <summary>
''' Knowledge base for the driver package options. Pure logic, no WinForms/Windows dependencies.
'''
''' Sources used to build the list (compared against current community tools, see docs/SETUP-PAKETOPTIONEN.md):
''' NV Updater (original component list), NVCleanstall, NVSlimmer, nvidia-update (optional-components.cfg) and
''' nvdriver-installer. Dependencies are deliberately conservative: when it is unclear whether a component is needed,
''' it is treated as needed, so the tool never offers a combination that is known to be risky.
''' </summary>
Public Module ComponentCatalog

    Public Const PresetFull As String = "full"
    Public Const PresetRecommended As String = "recommended"
    Public Const PresetLean As String = "lean"

    Private _all As List(Of PackageComponent)

    Public ReadOnly Property All As IReadOnlyList(Of PackageComponent)
        Get
            If _all Is Nothing Then _all = Build()
            Return _all
        End Get
    End Property

    Public Function Find(key As String) As PackageComponent
        Return All.FirstOrDefault(Function(c) String.Equals(c.Key, key, StringComparison.OrdinalIgnoreCase))
    End Function

    ''' <summary>
    ''' Components that need the given one (directly).
    ''' </summary>
    Public Function RequiredBy(key As String) As List(Of PackageComponent)
        Return All.Where(Function(c) c.Requires.Contains(key, StringComparer.OrdinalIgnoreCase) OrElse
                                     c.RequiresAny.Contains(key, StringComparer.OrdinalIgnoreCase)).ToList()
    End Function

    ''' <summary>
    ''' Remove (True) or keep (False) one component and apply the dependency rules:
    ''' removing a component also removes everything that cannot work without it,
    ''' keeping a component also keeps everything it needs.
    ''' </summary>
    Public Function ApplyChoice(current As IEnumerable(Of String), key As String, remove As Boolean) As ChoiceResult
        Dim result As New ChoiceResult()
        For Each k As String In current
            If Find(k) IsNot Nothing Then result.RemoveSet.Add(k)
        Next

        Dim target As PackageComponent = Find(key)
        If target Is Nothing Then Return result

        If remove Then
            result.RemoveSet.Add(target.Key)
            Dim changed As Boolean = True
            While changed
                changed = False
                For Each c As PackageComponent In All
                    If result.RemoveSet.Contains(c.Key) Then Continue For
                    Dim needsRemoved As Boolean = c.Requires.Any(Function(r) result.RemoveSet.Contains(r))
                    Dim anyGone As Boolean = c.RequiresAny.Length > 0 AndAlso c.RequiresAny.All(Function(r) result.RemoveSet.Contains(r))
                    If needsRemoved OrElse anyGone Then
                        result.RemoveSet.Add(c.Key)
                        result.AlsoRemoved.Add(c.Key)
                        changed = True
                    End If
                Next
            End While
        Else
            Dim pending As New Queue(Of PackageComponent)
            result.RemoveSet.Remove(target.Key)
            pending.Enqueue(target)
            While pending.Count > 0
                Dim c As PackageComponent = pending.Dequeue()
                For Each needed As String In c.Requires.Concat(c.RequiresAny)
                    If result.RemoveSet.Contains(needed) Then
                        result.RemoveSet.Remove(needed)
                        result.AlsoKept.Add(needed)
                        Dim n As PackageComponent = Find(needed)
                        If n IsNot Nothing Then pending.Enqueue(n)
                    End If
                Next
            End While
        End If

        Return result
    End Function

    ''' <summary>
    ''' Components of the given set whose requirements are not met (for settings loaded from an older config file).
    ''' </summary>
    Public Function FindProblems(removeSet As IEnumerable(Of String)) As List(Of String)
        Dim removed As New HashSet(Of String)(removeSet, StringComparer.OrdinalIgnoreCase)
        Dim problems As New List(Of String)
        For Each c As PackageComponent In All
            If removed.Contains(c.Key) Then Continue For
            If c.Requires.Any(Function(r) removed.Contains(r)) OrElse
               (c.RequiresAny.Length > 0 AndAlso c.RequiresAny.All(Function(r) removed.Contains(r))) Then
                problems.Add(c.Key)
            End If
        Next
        Return problems
    End Function

    ''' <summary>
    ''' Makes a set consistent: every kept component whose requirements are removed is removed too.
    ''' </summary>
    Public Function Normalize(removeSet As IEnumerable(Of String)) As HashSet(Of String)
        Dim result As New HashSet(Of String)(removeSet.Where(Function(k) Find(k) IsNot Nothing), StringComparer.OrdinalIgnoreCase)
        Dim changed As Boolean = True
        While changed
            changed = False
            For Each c As PackageComponent In All
                If result.Contains(c.Key) Then Continue For
                If c.Requires.Any(Function(r) result.Contains(r)) OrElse
                   (c.RequiresAny.Length > 0 AndAlso c.RequiresAny.All(Function(r) result.Contains(r))) Then
                    result.Add(c.Key)
                    changed = True
                End If
            Next
        End While
        Return result
    End Function

    ''' <summary>
    ''' Ready-made selections. Notebook-only components are only removed on desktop PCs.
    ''' </summary>
    Public Function Preset(name As String, isNotebook As Boolean) As HashSet(Of String)
        Dim result As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase)
        Select Case name
            Case PresetRecommended
                For Each c As PackageComponent In All
                    If c.Recommendation = Recommendation.Remove OrElse (c.NotebookOnly AndAlso Not isNotebook) Then result.Add(c.Key)
                Next
            Case PresetLean
                For Each c As PackageComponent In All
                    If c.Recommendation = Recommendation.Remove OrElse c.Recommendation = Recommendation.Optional Then
                        If Not (c.NotebookOnly AndAlso isNotebook) Then result.Add(c.Key)
                    End If
                Next
        End Select
        Return Normalize(result)
    End Function

    ''' <summary>
    ''' Name of the preset that exactly matches the set, or an empty string for a custom selection.
    ''' </summary>
    Public Function MatchPreset(removeSet As IEnumerable(Of String), isNotebook As Boolean) As String
        Dim wanted As New HashSet(Of String)(removeSet, StringComparer.OrdinalIgnoreCase)
        For Each p As String In New String() {PresetFull, PresetRecommended, PresetLean}
            If wanted.SetEquals(Preset(p, isNotebook)) Then Return p
        Next
        Return String.Empty
    End Function

    ''' <summary>
    ''' All installer folders that have to be deleted for the given selection (the previous hard coded list lives here now).
    ''' </summary>
    Public Function FoldersToRemove(removeSet As IEnumerable(Of String)) As List(Of String)
        Dim folders As New List(Of String)
        Dim wanted As New HashSet(Of String)(removeSet, StringComparer.OrdinalIgnoreCase)
        For Each c As PackageComponent In All
            If wanted.Contains(c.Key) Then folders.AddRange(c.Folders)
        Next
        Return folders
    End Function

    Public Function CategoryName(category As ComponentCategory, german As Boolean) As String
        Select Case category
            Case ComponentCategory.Core
                Return If(german, "Kernfunktionen", "Core functions")
            Case ComponentCategory.Hardware
                Return If(german, "Hardware und Notebooks", "Hardware and notebooks")
            Case ComponentCategory.Apps
                Return If(german, "NVIDIA App und GeForce Experience", "NVIDIA app and GeForce Experience")
            Case ComponentCategory.Telemetry
                Return If(german, "Telemetrie und Updater", "Telemetry and updaters")
            Case Else
                Return If(german, "Sonstiges", "Other")
        End Select
    End Function

    Public Function RecommendationName(rec As Recommendation, german As Boolean) As String
        Select Case rec
            Case Recommendation.Keep
                Return If(german, "Behalten", "Keep")
            Case Recommendation.Optional
                Return If(german, "Optional", "Optional")
            Case Else
                Return If(german, "Entfernen", "Remove")
        End Select
    End Function

    Public Function EraName(era As PackageEra, german As Boolean) As String
        Select Case era
            Case PackageEra.Legacy
                Return If(german, "ältere Treiber", "older drivers")
            Case PackageEra.Current
                Return If(german, "aktuelle Treiber", "current drivers")
            Case Else
                Return String.Empty
        End Select
    End Function

    Private Function Item(key As String, folders As String(), category As ComponentCategory, rec As Recommendation,
                          nameEn As String, nameDe As String,
                          summaryEn As String, summaryDe As String,
                          noteEn As String, noteDe As String,
                          Optional requires As String() = Nothing,
                          Optional requiresAny As String() = Nothing,
                          Optional era As PackageEra = PackageEra.Always,
                          Optional notebookOnly As Boolean = False) As PackageComponent
        Return New PackageComponent With {
            .Key = key, .Folders = folders, .Category = category, .Recommendation = rec,
            .NameEn = nameEn, .NameDe = nameDe, .SummaryEn = summaryEn, .SummaryDe = summaryDe,
            .NoteEn = noteEn, .NoteDe = noteDe,
            .Requires = If(requires, New String() {}), .RequiresAny = If(requiresAny, New String() {}),
            .Era = era, .NotebookOnly = notebookOnly
        }
    End Function

    Private Function Build() As List(Of PackageComponent)
        Dim l As New List(Of PackageComponent)

        ' ---------------- Core functions ----------------
        l.Add(Item("HDAudio", {"HDAudio"}, ComponentCategory.Core, Recommendation.Keep,
            "HD Audio driver", "HD-Audiotreiber",
            "Sound over HDMI / DisplayPort", "Ton über HDMI / DisplayPort",
            "Needed when the speakers of your monitor or TV are connected to the graphics card. Safe to remove if you only use other audio outputs.",
            "Nötig, wenn die Lautsprecher von Monitor oder Fernseher an der Grafikkarte hängen. Kann entfernt werden, wenn du nur andere Audioausgänge nutzt."))

        l.Add(Item("PhysX", {"PhysX"}, ComponentCategory.Core, Recommendation.Keep,
            "PhysX system software", "PhysX-Systemsoftware",
            "Physics runtime used by some games", "Physik-Laufzeit für einige Spiele",
            "A few (mostly older) games need it. It is small, keeping it is harmless.",
            "Einige (meist ältere) Spiele brauchen sie. Sie ist klein, behalten schadet nicht."))

        l.Add(Item("NGXCore", {"NGXCore"}, ComponentCategory.Core, Recommendation.Keep,
            "NGX Core (DLSS runtime)", "NGX Core (DLSS-Laufzeit)",
            "Runtime for DLSS / AI features in apps", "Laufzeit für DLSS / KI-Funktionen in Programmen",
            "Used by programs that bring DLSS or other NVIDIA AI features. Games usually ship their own DLSS files, but NVIDIA does not document the exact use in detail. Keep it on RTX cards if unsure.",
            "Wird von Programmen genutzt, die DLSS oder andere NVIDIA-KI-Funktionen mitbringen. Spiele liefern DLSS meist selbst mit, NVIDIA dokumentiert die genaue Nutzung aber nicht im Detail. Bei RTX-Karten im Zweifel behalten."))

        l.Add(Item("NvContainer", {"NvContainer"}, ComponentCategory.Core, Recommendation.Keep,
            "NVIDIA Container", "NVIDIA Container",
            "Service host for the NVIDIA Control Panel", "Dienst-Host für die NVIDIA-Systemsteuerung",
            "Without it the NVIDIA Control Panel stops working. Also required by the NVIDIA app, GeForce Experience and ShadowPlay.",
            "Ohne ihn funktioniert die NVIDIA-Systemsteuerung nicht. Wird außerdem von NVIDIA App, GeForce Experience und ShadowPlay benötigt."))

        l.Add(Item("MSVCRT", {"MSVCRT"}, ComponentCategory.Core, Recommendation.Optional,
            "Visual C++ runtime", "Visual-C++-Laufzeit",
            "C++ runtime for NVIDIA components", "C++-Laufzeit für NVIDIA-Komponenten",
            "Needed by the NVIDIA app / GeForce Experience parts. Safe to remove if you only install the driver and the Microsoft Visual C++ Redistributable is already on your PC (it is on most systems).",
            "Wird von den Teilen der NVIDIA App / GeForce Experience gebraucht. Kann entfernt werden, wenn nur der Treiber installiert wird und das Microsoft Visual C++ Redistributable schon auf dem PC ist (bei den meisten Systemen der Fall)."))

        l.Add(Item("NVWMI", {"NVWMI"}, ComponentCategory.Core, Recommendation.Optional,
            "NVIDIA WMI provider", "NVIDIA-WMI-Anbieter",
            "GPU data for monitoring and management tools", "GPU-Daten für Überwachungs- und Verwaltungsprogramme",
            "Some monitoring or enterprise tools read GPU data through WMI. Home PCs rarely need it.",
            "Manche Überwachungs- oder Unternehmenstools lesen GPU-Daten über WMI. Heim-PCs brauchen es selten."))

        ' ---------------- Hardware and notebooks ----------------
        l.Add(Item("DisplayOptimus", {"Display.Optimus"}, ComponentCategory.Hardware, Recommendation.Optional,
            "Optimus (hybrid graphics)", "Optimus (Hybrid-Grafik)",
            "Switching between integrated and NVIDIA graphics", "Umschalten zwischen integrierter und NVIDIA-Grafik",
            "Needed on notebooks that have Intel/AMD graphics plus an NVIDIA GPU. Not needed on desktop PCs. Removing it on a hybrid notebook can leave the NVIDIA GPU unused.",
            "Nötig bei Notebooks mit Intel/AMD-Grafik plus NVIDIA-GPU. Auf Desktop-PCs nicht nötig. Auf einem Hybrid-Notebook kann das Entfernen dazu führen, dass die NVIDIA-GPU nicht genutzt wird.",
            notebookOnly:=True))

        l.Add(Item("NVPCF", {"NVPCF"}, ComponentCategory.Hardware, Recommendation.Optional,
            "Platform Controllers and Framework", "Platform Controllers and Framework",
            "Notebook power and thermal management (e.g. Dynamic Boost)", "Energie- und Temperaturverwaltung bei Notebooks (z. B. Dynamic Boost)",
            "Used by some notebooks to share power between CPU and GPU. Not needed on desktop PCs.",
            "Wird von manchen Notebooks genutzt, um Leistung zwischen CPU und GPU zu verteilen. Auf Desktop-PCs nicht nötig.",
            notebookOnly:=True))

        l.Add(Item("PPC", {"PPC"}, ComponentCategory.Hardware, Recommendation.Optional,
            "USB Type-C driver (VirtualLink)", "USB-Typ-C-Treiber (VirtualLink)",
            "USB-C port on the graphics card", "USB-C-Anschluss an der Grafikkarte",
            "Only needed if your graphics card has a USB-C / VirtualLink port (mostly RTX 20 series). Safe to remove otherwise.",
            "Nur nötig, wenn deine Grafikkarte einen USB-C- / VirtualLink-Anschluss hat (meist RTX-20-Serie). Sonst gefahrlos entfernbar."))

        l.Add(Item("ShieldWirelessController", {"ShieldWirelessController"}, ComponentCategory.Hardware, Recommendation.Remove,
            "Shield wireless controller", "Shield-Funk-Controller",
            "Driver for the NVIDIA Shield wireless controller", "Treiber für den kabellosen NVIDIA-Shield-Controller",
            "Only needed if you use that specific controller on the PC.",
            "Nur nötig, wenn du genau diesen Controller am PC nutzt."))

        l.Add(Item("NvvHCI", {"NvvHCI"}, ComponentCategory.Hardware, Recommendation.Remove,
            "Virtual host controller (Shield)", "Virtueller Host-Controller (Shield)",
            "Virtual USB host controller for NVIDIA Shield devices", "Virtueller USB-Host-Controller für NVIDIA-Shield-Geräte",
            "Only relevant for NVIDIA Shield devices.",
            "Nur für NVIDIA-Shield-Geräte relevant."))

        l.Add(Item("NvVAD", {"NvVAD"}, ComponentCategory.Hardware, Recommendation.Remove,
            "Virtual audio device", "Virtuelles Audiogerät",
            "Virtual audio for NVIDIA Shield / GameStream streaming", "Virtuelles Audio für NVIDIA Shield / GameStream-Streaming",
            "Only needed for streaming to NVIDIA Shield products.",
            "Nur nötig, um Ton an NVIDIA-Shield-Produkte zu streamen."))

        ' ---------------- NVIDIA app and GeForce Experience ----------------
        l.Add(Item("NvApp", {"NvApp"}, ComponentCategory.Apps, Recommendation.Optional,
            "NVIDIA app", "NVIDIA App",
            "Companion app (successor of GeForce Experience)", "Begleit-App (Nachfolger von GeForce Experience)",
            "Game settings, overlay and recording. The driver and the Control Panel work without it. Folder names can differ between driver releases; a folder that is not in your package is skipped.",
            "Spieleinstellungen, Overlay und Aufnahme. Treiber und Systemsteuerung funktionieren auch ohne sie. Ordnernamen können sich zwischen Treiberversionen unterscheiden; ein Ordner, der nicht im Paket ist, wird übersprungen.",
            requires:={"NvContainer", "NvAppMessageBus", "NvBackend"}, era:=PackageEra.Current))

        l.Add(Item("NvAppMessageBus", {"NvApp.MessageBus"}, ComponentCategory.Apps, Recommendation.Remove,
            "NVIDIA app MessageBus", "NVIDIA App MessageBus",
            "Message service of the NVIDIA app", "Nachrichtendienst der NVIDIA App",
            "Only needed together with the NVIDIA app. The name is taken from community tools; if your package has no such folder it is skipped.",
            "Nur zusammen mit der NVIDIA App nötig. Der Name stammt aus Community-Tools; gibt es den Ordner im Paket nicht, wird er übersprungen.",
            era:=PackageEra.Current))

        l.Add(Item("GFExperience", {"GFExperience", "GFExperience.NvStreamSrv"}, ComponentCategory.Apps, Recommendation.Remove,
            "GeForce Experience", "GeForce Experience",
            "Predecessor of the NVIDIA app", "Vorgänger der NVIDIA App",
            "Game optimisation, ShadowPlay and update notices. Replaced by the NVIDIA app in current drivers.",
            "Spieleoptimierung, ShadowPlay und Update-Hinweise. In aktuellen Treibern durch die NVIDIA App ersetzt.",
            requires:={"NvBackend", "nodejs", "NvContainer"}, era:=PackageEra.Legacy))

        l.Add(Item("NvBackend", {"NvBackend"}, ComponentCategory.Apps, Recommendation.Remove,
            "NVIDIA Backend", "NVIDIA Backend",
            "Background service of GeForce Experience / NVIDIA app", "Hintergrunddienst von GeForce Experience / NVIDIA App",
            "Not needed for the driver itself.",
            "Für den Treiber selbst nicht nötig.",
            requires:={"nodejs", "MSVCRT"}))

        l.Add(Item("nodejs", {"nodejs"}, ComponentCategory.Apps, Recommendation.Remove,
            "Node.js", "Node.js",
            "JavaScript runtime of the NVIDIA backend", "JavaScript-Laufzeit des NVIDIA Backends",
            "Only used by the NVIDIA backend. Node.js inside GeForce Experience had security problems in the past, another reason to leave it out.",
            "Wird nur vom NVIDIA Backend genutzt. Node.js in GeForce Experience hatte in der Vergangenheit Sicherheitsprobleme, ein weiterer Grund, es wegzulassen."))

        l.Add(Item("ShadowPlay", {"ShadowPlay"}, ComponentCategory.Apps, Recommendation.Optional,
            "ShadowPlay", "ShadowPlay",
            "Instant replay and screen recording", "Instant Replay und Bildschirmaufnahme",
            "Keep it if you record gameplay with NVIDIA tools. It needs the NVIDIA app or GeForce Experience, the backend and the container.",
            "Behalten, wenn du Spielszenen mit NVIDIA-Tools aufnimmst. Benötigt NVIDIA App oder GeForce Experience, das Backend und den Container.",
            requires:={"NvContainer", "NvBackend"}, requiresAny:={"NvApp", "GFExperience"}))

        l.Add(Item("NvCamera", {"NvCamera"}, ComponentCategory.Apps, Recommendation.Remove,
            "Ansel (photo mode)", "Ansel (Fotomodus)",
            "In-game photo mode", "Fotomodus in Spielen",
            "Only a few games support it.",
            "Nur wenige Spiele unterstützen ihn."))

        l.Add(Item("FrameViewSDK", {"FrameViewSDK"}, ComponentCategory.Apps, Recommendation.Remove,
            "FrameView SDK", "FrameView SDK",
            "Frame time measurement for NVIDIA overlay and tools", "Bildzeit-Messung für NVIDIA-Overlay und -Tools",
            "Used by NVIDIA's performance overlay. Not needed for gaming itself.",
            "Wird vom Leistungs-Overlay von NVIDIA genutzt. Fürs Spielen selbst nicht nötig."))

        l.Add(Item("NvAbHub", {"NvAbHub"}, ComponentCategory.Apps, Recommendation.Remove,
            "AbHub", "AbHub",
            "Helper component of GeForce Experience / NVIDIA app", "Hilfskomponente von GeForce Experience / NVIDIA App",
            "NVIDIA does not document its exact purpose. It is not needed for the driver.",
            "NVIDIA dokumentiert den genauen Zweck nicht. Für den Treiber ist sie nicht nötig."))

        ' ---------------- Telemetry and updaters ----------------
        l.Add(Item("telemetry", {"NvTelemetry"}, ComponentCategory.Telemetry, Recommendation.Remove,
            "NVIDIA Telemetry", "NVIDIA-Telemetrie",
            "Collects and sends usage and diagnostic data", "Sammelt und sendet Nutzungs- und Diagnosedaten",
            "Removing it has no effect on how the driver works.",
            "Das Entfernen hat keinen Einfluss auf die Funktion des Treibers."))

        l.Add(Item("NVModuleTracker", {"NvModuleTracker"}, ComponentCategory.Telemetry, Recommendation.Remove,
            "Process and module monitoring", "Prozess- und Modulüberwachung",
            "Monitors loaded modules of NVIDIA components", "Überwacht geladene Module von NVIDIA-Komponenten",
            "NVIDIA does not document it in detail. It is not needed for the driver or for gaming.",
            "NVIDIA dokumentiert es nicht im Detail. Für Treiber und Spiele ist es nicht nötig."))

        l.Add(Item("UpdateCore", {"Update.Core"}, ComponentCategory.Telemetry, Recommendation.Remove,
            "Update.Core", "Update.Core",
            "Driver update notifier", "Benachrichtigung über neue Treiber",
            "NV Updater already takes care of updates.",
            "Um Updates kümmert sich bereits NV Updater."))

        l.Add(Item("DisplayUpdate", {"Display.Update"}, ComponentCategory.Telemetry, Recommendation.Remove,
            "Display.Update", "Display.Update",
            "Automatic driver updater", "Automatische Treiberaktualisierung",
            "NV Updater already takes care of updates.",
            "Um Updates kümmert sich bereits NV Updater."))

        ' ---------------- Other ----------------
        l.Add(Item("DisplayNView", {"Display.NView"}, ComponentCategory.Other, Recommendation.Remove,
            "nView desktop manager", "nView Desktop-Manager",
            "Multi-monitor desktop management (legacy)", "Mehrbildschirm-Verwaltung (veraltet)",
            "Windows handles window placement and multiple monitors itself.",
            "Fensteranordnung und mehrere Bildschirme erledigt Windows selbst."))

        l.Add(Item("NvDLISR", {"NvDLISR"}, ComponentCategory.Other, Recommendation.Keep,
            "NvDLISR", "NvDLISR",
            "Newer component of current driver packages", "Neuere Komponente aktueller Treiberpakete",
            "NVIDIA does not document its purpose. The name is taken from community tools. Keep it unless you know you do not need it.",
            "NVIDIA dokumentiert den Zweck nicht. Der Name stammt aus Community-Tools. Behalten, außer du weißt sicher, dass du es nicht brauchst.",
            era:=PackageEra.Current))

        Return l
    End Function

End Module
