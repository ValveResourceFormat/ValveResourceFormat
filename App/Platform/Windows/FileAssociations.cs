using System.Runtime.Versioning;
using Microsoft.Win32;
using Windows.Win32;
using Windows.Win32.UI.Shell;

namespace ValveResourceFormat.App.Platform;

/// <summary>Registry keys that open <c>.vpk</c> files and <c>vpk:</c> links in the app. The program that Windows opens <c>.vpk</c> files with by default stays.</summary>
[SupportedOSPlatform("windows10.0.19041")]
internal static class FileAssociations
{
    private const string Extension = ".vpk";
    private const string ProgId = $"VRF.Source2Viewer{Extension}";

    /// <summary>Writes all keys.</summary>
    /// <param name="userKey">Value of <see cref="InstallPlaces.UserKey"/>.</param>
    /// <param name="exePath">Executable that opens the files and links.</param>
    /// <param name="iconPath">Icon of the files.</param>
    public static void Register(RegistryKey userKey, string exePath, string iconPath)
    {
        var command = $"\"{exePath}\" \"%1\"";

        // .vpk file extension
        using var openWithKey = userKey.CreateSubKey(@$"Software\Classes\{Extension}\OpenWithProgids");
        openWithKey.SetValue(ProgId, Array.Empty<byte>(), RegistryValueKind.None);

        using var typeKey = userKey.CreateSubKey(@$"Software\Classes\{ProgId}");
        typeKey.SetValue(null, "Valve Pak File");

        using var typeCommandKey = typeKey.CreateSubKey(@"shell\open\command");
        typeCommandKey.SetValue(null, command);

        using var iconKey = typeKey.CreateSubKey("DefaultIcon");
        iconKey.SetValue(null, iconPath);

        // Protocol
        using var protocolKey = userKey.CreateSubKey(@"Software\Classes\vpk");
        protocolKey.SetValue(null, "URL:Valve Pak protocol");
        protocolKey.SetValue("URL Protocol", string.Empty);

        using var protocolCommandKey = protocolKey.CreateSubKey(@"shell\open\command");
        protocolCommandKey.SetValue(null, command);
    }

    /// <summary>Deletes the keys, but not those that other programs use too.</summary>
    /// <param name="userKey">Value of <see cref="InstallPlaces.UserKey"/>.</param>
    public static void Unregister(RegistryKey userKey)
    {
        userKey.DeleteSubKeyTree(@$"Software\Classes\{ProgId}", throwOnMissingSubKey: false);
        userKey.DeleteSubKeyTree(@"Software\Classes\vpk", throwOnMissingSubKey: false);

        using var openWithKey = userKey.OpenSubKey(@$"Software\Classes\{Extension}\OpenWithProgids", writable: true);
        openWithKey?.DeleteValue(ProgId, throwOnMissingValue: false);
    }

    /// <summary>Makes the shell of Windows show a change at once.</summary>
    public static unsafe void NotifyShell() => PInvoke.SHChangeNotify(SHCNE_ID.SHCNE_ASSOCCHANGED, SHCNF_FLAGS.SHCNF_FLUSH, null, null);
}
