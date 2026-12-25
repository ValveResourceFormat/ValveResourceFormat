using System.Drawing;
using System.Globalization;
using System.IO;
using System.Reflection;
using Source2Viewer.Main;
using Source2Viewer.Platform;
using Source2Viewer.Shell;

namespace Source2Viewer;

internal static class Program
{
#nullable disable
    public static string ProductVersion { get; private set; }
    public static string DisplayVersion { get; private set; }
    /// <summary>The numeric part of <see cref="ProductVersion"/>, without the git commit.</summary>
    public static Version Version { get; private set; }
#nullable enable

    [STAThread]
    internal static void Main()
    {
        if (!OperatingSystem.IsWindowsVersionAtLeast(10, 0, 19041))
        {
            throw new PlatformNotSupportedException();
        }

        WindowsPlatform.LimitDllFolders();

        LoadVersion();

        // Set invariant culture so we have consistent localization (e.g. dots do not get encoded as commas)
        CultureInfo.DefaultThreadCurrentCulture = CultureInfo.InvariantCulture;
        CultureInfo.DefaultThreadCurrentUICulture = CultureInfo.InvariantCulture;

        using var platform = new WindowsPlatform();
        var window = platform.CreateMainWindow("Source 2 Viewer", new Size(765, 464), new Size(347, 380));

        var app = new App(platform);
        app.Windows.Add(new AppWindow(app, window));

        var uiThread = new UiThread(app);
        uiThread.Start();
        platform.RunLoop();
        uiThread.Join();
    }

    private static void LoadVersion()
    {
        Assembly? entryAssembly = Assembly.GetEntryAssembly();
        if (entryAssembly is not null)
        {
            var attrs = entryAssembly.GetCustomAttributes(typeof(AssemblyInformationalVersionAttribute), false);
            if (attrs is not null && attrs.Length > 0)
            {
                ProductVersion = ((AssemblyInformationalVersionAttribute)attrs[0]).InformationalVersion;
            }
        }

        if (ProductVersion is null || ProductVersion.Length == 0)
        {
            throw new InvalidDataException("Failed to find version number");
        }

        var versionPlus = ProductVersion.IndexOf('+', StringComparison.Ordinal);
        var numericVersion = versionPlus < 0 ? ProductVersion : ProductVersion[..versionPlus];

        Version = new Version(numericVersion);
        DisplayVersion = FormatDisplayVersion(ProductVersion);
    }

    private static string FormatDisplayVersion(string version)
    {
        var versionPlus = version.IndexOf('+', StringComparison.Ordinal);

        if (versionPlus < 0)
        {
            return version;
        }

        var commit = version.AsSpan(versionPlus + 1);

        if (commit.Length > 9)
        {
            commit = commit[..9];
        }

        return string.Concat(version.AsSpan(0, versionPlus), " ", commit);
    }
}
