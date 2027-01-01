using System.IO;
using System.Runtime.Versioning;
using Microsoft.Win32;

namespace ValveResourceFormat.App.Platform;

/// <summary>Entry of the installed copy in the list of installed apps of Windows. winget looks for the same key and version.</summary>
[SupportedOSPlatform("windows10.0.19041")]
internal static class UninstallEntry
{
    private const string KeyPath = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\Source2Viewer";
    private const string VersionName = "DisplayVersion";
    private const string Publisher = "ValveResourceFormat Contributors";

    /// <summary>Reads the version of the installed copy, or returns null when there is none.</summary>
    /// <param name="userKey">Value of <see cref="InstallPlaces.UserKey"/>.</param>
    public static string? ReadVersion(RegistryKey userKey)
    {
        using var key = userKey.OpenSubKey(KeyPath);
        return key?.GetValue(VersionName) as string;
    }

    /// <summary>Writes the entry, or replaces all values of an existing one.</summary>
    /// <param name="userKey">Value of <see cref="InstallPlaces.UserKey"/>.</param>
    /// <param name="exePath">Path of the installed copy.</param>
    /// <param name="name">Name of the app.</param>
    /// <param name="version">Version with three numbers.</param>
    /// <param name="uninstallArgument">Argument that makes the installed copy uninstall itself.</param>
    public static void Write(RegistryKey userKey, string exePath, string name, string version, string uninstallArgument)
    {
        var uninstallCommand = $"\"{exePath}\" {uninstallArgument}";
        var sizeInKilobytes = (int)(new FileInfo(exePath).Length / 1024);

        using var key = userKey.CreateSubKey(KeyPath);
        key.SetValue("DisplayName", name);
        key.SetValue(VersionName, version);
        key.SetValue("Publisher", Publisher);
        key.SetValue("DisplayIcon", exePath);
        key.SetValue("InstallLocation", Path.GetDirectoryName(exePath)!);
        key.SetValue("UninstallString", uninstallCommand);
        key.SetValue("QuietUninstallString", uninstallCommand);
        key.SetValue("NoModify", 1, RegistryValueKind.DWord);
        key.SetValue("NoRepair", 1, RegistryValueKind.DWord);
        key.SetValue("EstimatedSize", sizeInKilobytes, RegistryValueKind.DWord);
    }

    /// <summary>Deletes the entry, if there is one.</summary>
    /// <param name="userKey">Value of <see cref="InstallPlaces.UserKey"/>.</param>
    public static void Delete(RegistryKey userKey) => userKey.DeleteSubKey(KeyPath, throwOnMissingSubKey: false);
}
