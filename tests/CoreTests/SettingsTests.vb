Option Strict On
Imports System
Imports System.IO

' Stand-ins for the Windows-only ini helper so Settings.vb compiles without WinForms.
Module IniStub
    Public AppConfig As String = String.Empty
    Public Function iniRead(section As String, key As String, def As String, file As String) As String
        Return def
    End Function
End Module

Module SettingsTests
    Sub Run()
        Dim dir As String = Path.Combine(Path.GetTempPath(), "nvu_test_" & Guid.NewGuid().ToString("N"))
        Directory.CreateDirectory(dir)
        Settings.AppConfigJson = Path.Combine(dir, "nvu_config.json")

        ' legacy file as written by the old Newtonsoft based version (public FIELDS run/runPath/runOptions included)
        File.WriteAllText(Settings.AppConfigJson,
            "{""application"":{""run"":true,""runPath"":""C:\\x.exe"",""runOptions"":""-a"",""autorun"":false,""logmode"":true,""autoupdate"":true,""updatetimer"":21600000}," &
            """info"":{""installed"":""01.01.2025""}," &
            """update"":{""studio"":true,""dchdriver"":false,""hotfix"":false,""rgbtoggle"":""Full"",""Version"":null,""GFExperience"":true}}")
        Dim s As Settings = Settings.Read()
        Program.Check("legacy json: studio flag", s.update.studio)
        Program.Check("legacy json: dch flag", Not s.update.dchdriver)
        Program.Check("legacy json: fields run/runPath", s.application.run AndAlso s.application.runPath = "C:\x.exe")
        Program.Check("legacy json: timer", s.application.updatetimer = 21600000)

        Settings.Config = s
        Program.Check("channel = Studio from config", Settings.CurrentChannel() = DriverChannel.Studio)

        ' round trip
        s.update.studio = False
        Settings.Save(s)
        Settings.Config = Settings.Read()
        Program.Check("round trip keeps values", Not Settings.Config.update.studio AndAlso Settings.Config.application.runOptions = "-a")
        Program.Check("channel = GameReady", Settings.CurrentChannel() = DriverChannel.GameReady)

        ' damaged file must not crash
        File.WriteAllText(Settings.AppConfigJson, "{ this is not json")
        Dim bad As Settings = Settings.Read()
        Program.Check("damaged json -> defaults", bad IsNot Nothing AndAlso bad.update IsNot Nothing AndAlso bad.application IsNot Nothing)
        Program.Check("damaged json kept as .bad", File.Exists(Settings.AppConfigJson & ".bad"))

        ' missing sections
        File.WriteAllText(Settings.AppConfigJson, "{""application"":{""autorun"":true}}")
        Dim sparse As Settings = Settings.Read()
        Program.Check("missing sections are created", sparse.update IsNot Nothing AndAlso sparse.info IsNot Nothing)

        Directory.Delete(dir, True)
    End Sub
End Module
