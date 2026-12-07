' The release workflow overwrites this file with the tag the build was made from (any tag name is fine).
' Local builds keep the empty value. The auto-updater uses it to recognise which release is installed.
Public Module BuildInfo
    Public Const ReleaseTag As String = ""
End Module
