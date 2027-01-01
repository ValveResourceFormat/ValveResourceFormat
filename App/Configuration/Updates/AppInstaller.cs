using System.IO;
using System.Runtime.Versioning;
using ValveResourceFormat.App.Platform;

namespace ValveResourceFormat.App.Configuration;

/// <summary>
/// Installs and uninstalls the app for the current user.
/// An install is a copy in the settings folder, a Start menu shortcut, the file associations and an uninstall entry.
/// </summary>
/// <param name="places">Places to change.</param>
/// <param name="exePath">Path of the running executable.</param>
[SupportedOSPlatform("windows10.0.19041")]
internal sealed class AppInstaller(InstallPlaces places, string exePath)
{
    /// <summary>Starts the viewer as a silent installer.</summary>
    public const string InstallArgument = "--install";

    /// <summary>Starts the viewer as an uninstaller.</summary>
    public const string UninstallArgument = "--uninstall";

    private readonly string ShortcutPath = Path.Join(places.ShortcutFolder, $"{AppInfo.Name}.lnk");

    private static InstallPlaces UserPlaces => InstallPlaces.ForUser(Settings.SettingsFolder);

    /// <summary>Whether the running executable is the installed copy of the user.</summary>
    public static bool IsInstalledCopyOfUser => UserPlaces.IsInstalledCopy(Environment.ProcessPath!);

    /// <summary>Creates the installer for the places of the current user. Nothing else may create one for them.</summary>
    /// <param name="change">Description of the change for <see cref="Settings.SkipOutsideChange"/>.</param>
    /// <returns>Installer, or null when the change has to be skipped.</returns>
    public static AppInstaller? TryCreateForUser(string change)
    {
        if (Settings.SkipOutsideChange(change))
        {
            return null;
        }

        return new AppInstaller(UserPlaces, Environment.ProcessPath!);
    }

    /// <summary>Calls <see cref="Install"/> for the current user.</summary>
    /// <inheritdoc cref="Install"/>
    public static string? InstallForUser()
        => TryCreateForUser($"install {Environment.ProcessPath} with its shortcut and file associations")?.Install();

    /// <summary>Calls <see cref="Uninstall"/> for the current user.</summary>
    /// <inheritdoc cref="Uninstall"/>
    public static bool UninstallForUser(bool isAppRunning)
    {
        if (TryCreateForUser("uninstall the app") is not { } installer)
        {
            return true;
        }

        // A working directory in the install folder would keep that in use
        Directory.SetCurrentDirectory(Path.GetTempPath());

        return installer.Uninstall(isAppRunning);
    }

    /// <summary>Writes the uninstall entry again from the installed copy, so that it has the version after an update.</summary>
    public static void RefreshUninstallEntry() => TryCreateForUser("write the uninstall entry")?.WriteUninstallEntry();

    /// <summary>Reads the installed version that the running executable would replace.</summary>
    /// <returns>Version, or null when none is installed and for a build that can't be copied.</returns>
    public static string? ReadReplacedVersion()
    {
        if (!ExecutableSwap.IsSingleFileBundle(Environment.ProcessPath!))
        {
            return null;
        }

        return UninstallEntry.ReadVersion(UserPlaces.UserKey);
    }

    /// <summary>Installs a copy of the running executable. The installed copy and a build that can't be copied are only registered. An error undoes nothing. Blocks the thread for seconds.</summary>
    /// <returns>Path of the new copy, or null when the running executable was only registered.</returns>
    internal string? Install()
    {
        if (places.IsInstalledCopy(exePath))
        {
            Register(exePath);
            WriteUninstallEntry();
            return null;
        }

        if (!ExecutableSwap.IsSingleFileBundle(exePath))
        {
            Register(exePath);
            return null;
        }

        Directory.CreateDirectory(places.InstallFolder);
        ExecutableSwap.Swap(places.InstallPath, exePath, expectedHash: null);

        ShellShortcut.Create(ShortcutPath, places.InstallPath, AppInfo.Name);
        Register(places.InstallPath);
        WriteUninstallEntry();

        return places.InstallPath;
    }

    /// <summary>
    /// Removes what <see cref="Install"/> has added. The installed copy also deletes its folder with the settings.
    /// Any other executable only removes the file associations. Blocks the thread for seconds.
    /// </summary>
    /// <param name="isAppRunning">Whether another app runs, which keeps the installed copy from uninstalling.</param>
    /// <returns>False when nothing was removed because of the other app.</returns>
    internal bool Uninstall(bool isAppRunning)
    {
        if (!places.IsInstalledCopy(exePath))
        {
            Unregister();
            return true;
        }

        if (isAppRunning)
        {
            return false;
        }

        if (!Path.IsPathFullyQualified(places.InstallFolder))
        {
            throw new InvalidOperationException($"Refusing to delete {places.InstallFolder}.");
        }

        // .NET reads assemblies from the path of the executable, which is gone when an error shows
        BundledAssemblies.LoadAll();

        File.Delete(ShortcutPath);
        Unregister();
        UninstallEntry.Delete(places.UserKey);

        // Windows can't delete the running executable, but rename it out of the folder
        File.Move(places.InstallPath, Path.Join(places.TemporaryFolder, Path.GetRandomFileName()));
        Directory.Delete(places.InstallFolder, recursive: true);

        return true;
    }

    private void Register(string registeredPath)
    {
        var iconPath = Path.Join(places.InstallFolder, "vpk.ico");

        if (!File.Exists(iconPath))
        {
            Directory.CreateDirectory(places.InstallFolder);

            using var icon = typeof(AppInstaller).Assembly.GetManifestResourceStream("ValveResourceFormat.App.Icons.vpk.ico")!;
            using var file = File.Create(iconPath);
            icon.CopyTo(file);
        }

        FileAssociations.Register(places.UserKey, registeredPath, iconPath);
        places.NotifyShell();
    }

    private void Unregister()
    {
        FileAssociations.Unregister(places.UserKey);
        places.NotifyShell();
    }

    private void WriteUninstallEntry() => UninstallEntry.Write(places.UserKey, places.InstallPath, AppInfo.Name, AppInfo.Version.ToString(), UninstallArgument);
}
