Option Strict On
Option Explicit On

Imports System
Imports System.Collections.Generic
Imports System.Reflection

''' <summary>
''' Connects the component catalog with the saved settings. Every catalog key is the name of a Boolean property in
''' Settings.UpdateSettings; True means "remove this component from the installer package" (same meaning as before).
''' </summary>
Public Module PackageSettings

    Private Function FindProperty(cfg As Settings.UpdateSettings, key As String) As PropertyInfo
        Dim p As PropertyInfo = cfg.GetType().GetProperty(key, BindingFlags.Public Or BindingFlags.Instance Or BindingFlags.IgnoreCase)
        If p IsNot Nothing AndAlso p.PropertyType = GetType(Boolean) AndAlso p.CanRead AndAlso p.CanWrite Then Return p
        Return Nothing
    End Function

    ' Components the user wants to remove.
    Public Function GetRemoveSet(cfg As Settings.UpdateSettings) As HashSet(Of String)
        Dim result As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase)
        If cfg Is Nothing Then Return result
        For Each c As PackageComponent In ComponentCatalog.All
            Dim p As PropertyInfo = FindProperty(cfg, c.Key)
            If p IsNot Nothing AndAlso CBool(p.GetValue(cfg)) Then result.Add(c.Key)
        Next
        Return result
    End Function

    Public Sub ApplyRemoveSet(cfg As Settings.UpdateSettings, removeSet As IEnumerable(Of String))
        If cfg Is Nothing Then Return
        Dim wanted As New HashSet(Of String)(removeSet, StringComparer.OrdinalIgnoreCase)
        For Each c As PackageComponent In ComponentCatalog.All
            Dim p As PropertyInfo = FindProperty(cfg, c.Key)
            If p IsNot Nothing Then p.SetValue(cfg, wanted.Contains(c.Key))
        Next
    End Sub

    ' Installer folders to delete for the saved settings. A selection from an old config file that breaks a
    ' dependency is made consistent first (e.g. ShadowPlay stays only if its backend stays).
    Public Function FoldersToRemove(cfg As Settings.UpdateSettings) As List(Of String)
        Return ComponentCatalog.FoldersToRemove(ComponentCatalog.Normalize(GetRemoveSet(cfg)))
    End Function

End Module
