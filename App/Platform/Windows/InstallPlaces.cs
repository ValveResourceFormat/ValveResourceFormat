using System.IO;
using System.Runtime.Versioning;
using Microsoft.Win32;

namespace ValveResourceFormat.App.Platform;

/// <summary>Places that an install or uninstall changes.</summary>
[SupportedOSPlatform("windows10.0.19041")]
internal sealed record InstallPlaces
{
    /// <summary>HKEY_CURRENT_USER, or the key that stands for it.</summary>
    public required RegistryKey UserKey { get; init; }

    /// <summary>Folder of the executable and the settings. An uninstall deletes the whole folder.</summary>
    public required string InstallFolder { get; init; }

    /// <summary>Folder of the shortcut.</summary>
    public required string ShortcutFolder { get; init; }

    /// <summary>Folder for the running executable, which an uninstall can move but not delete.</summary>
    public required string TemporaryFolder { get; init; }

    /// <summary>Callback after a change of the file associations.</summary>
    public required Action NotifyShell { get; init; }

    /// <summary>Path of the installed copy.</summary>
    public string InstallPath => Path.Join(InstallFolder, "Source2Viewer.exe");

    /// <summary>Creates the places of the current user.</summary>
    /// <param name="installFolder">Value of <see cref="InstallFolder"/>.</param>
    public static InstallPlaces ForUser(string installFolder) => new()
    {
        UserKey = Registry.CurrentUser,
        InstallFolder = installFolder,
        ShortcutFolder = Environment.GetFolderPath(Environment.SpecialFolder.Programs),
        TemporaryFolder = Path.GetTempPath(),
        NotifyShell = FileAssociations.NotifyShell,
    };

    /// <summary>Whether an executable is the installed copy.</summary>
    public bool IsInstalledCopy(string exePath) => string.Equals(exePath, InstallPath, StringComparison.OrdinalIgnoreCase);
}
