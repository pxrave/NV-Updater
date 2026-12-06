Option Strict On
Imports System
Imports System.Collections.Generic
Imports System.Linq

Module CatalogTests
    Sub Run()
        Dim all As IReadOnlyList(Of PackageComponent) = ComponentCatalog.All
        Dim keys As New HashSet(Of String)(all.Select(Function(c) c.Key), StringComparer.OrdinalIgnoreCase)

        ' ---- catalog consistency ----
        Program.Check("catalog has 27 components", all.Count = 27)
        Program.Check("keys are unique", keys.Count = all.Count)
        Program.Check("every dependency points to an existing component",
                      all.All(Function(c) c.Requires.Concat(c.RequiresAny).All(Function(r) keys.Contains(r))))
        Program.Check("no component requires itself", all.All(Function(c) Not c.Requires.Concat(c.RequiresAny).Contains(c.Key)))
        Program.Check("texts exist in English and German",
                      all.All(Function(c) c.NameEn.Length > 0 AndAlso c.NameDe.Length > 0 AndAlso c.SummaryEn.Length > 0 AndAlso
                                          c.SummaryDe.Length > 0 AndAlso c.NoteEn.Length > 0 AndAlso c.NoteDe.Length > 0))
        Program.Check("every component has an installer folder", all.All(Function(c) c.Folders.Length > 0 AndAlso c.Folders.All(Function(f) f.Length > 0)))
        Program.Check("every key has a Boolean setting",
                      all.All(Function(c) GetType(Settings.UpdateSettings).GetProperty(c.Key) IsNot Nothing AndAlso
                                          GetType(Settings.UpdateSettings).GetProperty(c.Key).PropertyType = GetType(Boolean)))

        ' dependency graph without cycles: removing any component must terminate and never remove it twice
        Dim cycleFree As Boolean = True
        For Each c As PackageComponent In all
            Dim r As ChoiceResult = ComponentCatalog.ApplyChoice(New String() {}, c.Key, True)
            If r.AlsoRemoved.Count <> r.AlsoRemoved.Distinct().Count() Then cycleFree = False
        Next
        Program.Check("no dependency cycles", cycleFree)

        ' ---- the folders the old hard coded list deleted must still be deleted ----
        Dim legacy As New Dictionary(Of String, String()) From {
            {"GFExperience", {"GFExperience", "GFExperience.NvStreamSrv"}}, {"telemetry", {"NvTelemetry"}},
            {"ShieldWirelessController", {"ShieldWirelessController"}}, {"DisplayOptimus", {"Display.Optimus"}},
            {"ShadowPlay", {"ShadowPlay"}}, {"NvContainer", {"NvContainer"}}, {"NvvHCI", {"NvvHCI"}}, {"PhysX", {"PhysX"}},
            {"NvCamera", {"NvCamera"}}, {"HDAudio", {"HDAudio"}}, {"PPC", {"PPC"}}, {"DisplayNView", {"Display.NView"}},
            {"DisplayUpdate", {"Display.Update"}}, {"MSVCRT", {"MSVCRT"}}, {"NGXCore", {"NGXCore"}}, {"nodejs", {"nodejs"}},
            {"NvAbHub", {"NvAbHub"}}, {"NvBackend", {"NvBackend"}}, {"NvVAD", {"NvVAD"}}, {"NVWMI", {"NVWMI"}},
            {"UpdateCore", {"Update.Core"}}, {"FrameViewSDK", {"FrameViewSDK"}}, {"NVModuleTracker", {"NvModuleTracker"}},
            {"NVPCF", {"NVPCF"}}}
        Dim mappingOk As Boolean = True
        For Each kv As KeyValuePair(Of String, String()) In legacy
            Dim c As PackageComponent = ComponentCatalog.Find(kv.Key)
            If c Is Nothing OrElse Not c.Folders.SequenceEqual(kv.Value) Then mappingOk = False
        Next
        Program.Check("all 24 original folders are still mapped", mappingOk AndAlso legacy.Count = 24)

        ' ---- dependency logic ----
        Dim rm As ChoiceResult = ComponentCatalog.ApplyChoice(New String() {}, "NvContainer", True)
        Program.Check("removing NvContainer also removes NVIDIA app, GeForce Experience and ShadowPlay",
                      rm.RemoveSet.Contains("NvApp") AndAlso rm.RemoveSet.Contains("GFExperience") AndAlso rm.RemoveSet.Contains("ShadowPlay"))
        Program.Check("removing NvContainer keeps unrelated components", Not rm.RemoveSet.Contains("HDAudio") AndAlso Not rm.RemoveSet.Contains("PhysX"))

        Dim lean As HashSet(Of String) = ComponentCatalog.Preset(ComponentCatalog.PresetLean, False)
        Dim keep As ChoiceResult = ComponentCatalog.ApplyChoice(lean, "ShadowPlay", False)
        Program.Check("keeping ShadowPlay keeps container, backend, node.js and the apps it needs",
                      Not keep.RemoveSet.Contains("NvContainer") AndAlso Not keep.RemoveSet.Contains("NvBackend") AndAlso
                      Not keep.RemoveSet.Contains("nodejs") AndAlso Not keep.RemoveSet.Contains("MSVCRT") AndAlso
                      Not keep.RemoveSet.Contains("NvApp") AndAlso Not keep.RemoveSet.Contains("GFExperience"))
        Program.Check("keeping the NVIDIA app also keeps its message bus", Not ComponentCatalog.ApplyChoice(lean, "NvApp", False).RemoveSet.Contains("NvAppMessageBus"))
        Program.Check("ShadowPlay needs only ONE of NVIDIA app / GeForce Experience",
                      ComponentCatalog.ApplyChoice(New String() {"GFExperience"}, "NvApp", True).RemoveSet.Contains("ShadowPlay") = True)
        Program.Check("ShadowPlay stays while one of its apps stays",
                      Not ComponentCatalog.ApplyChoice(New String() {}, "GFExperience", True).RemoveSet.Contains("ShadowPlay"))
        Program.Check("RequiredBy lists the dependents of NvBackend",
                      ComponentCatalog.RequiredBy("NvBackend").Select(Function(c) c.Key).Contains("ShadowPlay"))
        Program.Check("unknown key changes nothing", ComponentCatalog.ApplyChoice(New String() {"PPC"}, "doesNotExist", True).RemoveSet.SetEquals({"PPC"}))

        ' ---- presets ----
        For Each laptop As Boolean In New Boolean() {False, True}
            For Each name As String In New String() {ComponentCatalog.PresetFull, ComponentCatalog.PresetRecommended, ComponentCatalog.PresetLean}
                Dim p As HashSet(Of String) = ComponentCatalog.Preset(name, laptop)
                Program.Check($"preset {name} (notebook={laptop}) has no broken dependency", ComponentCatalog.FindProblems(p).Count = 0)
                Program.Check($"preset {name} (notebook={laptop}) is recognised again", ComponentCatalog.MatchPreset(p, laptop) = name)
            Next
        Next
        Dim rec As HashSet(Of String) = ComponentCatalog.Preset(ComponentCatalog.PresetRecommended, False)
        Program.Check("recommended removes telemetry", rec.Contains("telemetry") AndAlso rec.Contains("NvModuleTracker"))
        Program.Check("recommended keeps audio, PhysX, NGX and the container for the Control Panel",
                      Not rec.Contains("HDAudio") AndAlso Not rec.Contains("PhysX") AndAlso Not rec.Contains("NGXCore") AndAlso Not rec.Contains("NvContainer"))
        Program.Check("desktop: notebook-only parts are removed", rec.Contains("DisplayOptimus") AndAlso rec.Contains("NVPCF"))
        Dim recNb As HashSet(Of String) = ComponentCatalog.Preset(ComponentCatalog.PresetRecommended, True)
        Program.Check("notebook: Optimus and NVPCF stay", Not recNb.Contains("DisplayOptimus") AndAlso Not recNb.Contains("NVPCF"))
        Program.Check("full removes nothing", ComponentCatalog.Preset(ComponentCatalog.PresetFull, False).Count = 0)
        Program.Check("custom selection is not a preset", ComponentCatalog.MatchPreset(New String() {"PPC"}, False) = String.Empty)

        ' ---- repairing selections from old config files ----
        Dim broken As String() = {"NvBackend"}    ' GeForce Experience etc. would be kept without a backend
        Program.Check("old config with a broken dependency is detected", ComponentCatalog.FindProblems(broken).Count > 0)
        Program.Check("...and repaired", ComponentCatalog.FindProblems(ComponentCatalog.Normalize(broken)).Count = 0 AndAlso
                                          ComponentCatalog.Normalize(broken).Contains("GFExperience"))

        ' ---- settings mapping ----
        Dim cfg As New Settings.UpdateSettings()
        PackageSettings.ApplyRemoveSet(cfg, New String() {"telemetry", "GFExperience", "NvApp", "NvDLISR"})
        Program.Check("settings: flags are written", cfg.telemetry AndAlso cfg.GFExperience AndAlso cfg.NvApp AndAlso cfg.NvDLISR AndAlso Not cfg.PhysX)
        Program.Check("settings: set is read back", PackageSettings.GetRemoveSet(cfg).SetEquals({"telemetry", "GFExperience", "NvApp", "NvDLISR"}))
        Program.Check("settings: a cleared flag is cleared again", Not (Function() As Boolean
                                                                            PackageSettings.ApplyRemoveSet(cfg, New String() {})
                                                                            Return cfg.telemetry
                                                                        End Function)())
        Dim legacyCfg As New Settings.UpdateSettings() With {.PhysX = True, .ShadowPlay = True, .NvBackend = True}
        Dim folders As List(Of String) = PackageSettings.FoldersToRemove(legacyCfg)
        Program.Check("folders: legacy flags give the same folders", folders.Contains("PhysX") AndAlso folders.Contains("NvBackend"))
        Program.Check("folders: dependents of a removed backend are removed too", folders.Contains("ShadowPlay") AndAlso folders.Contains("GFExperience") AndAlso folders.Contains("NvApp"))
    End Sub
End Module
