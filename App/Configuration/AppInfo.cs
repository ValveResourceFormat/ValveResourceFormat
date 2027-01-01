using System.Reflection;

namespace ValveResourceFormat.App.Configuration;

/// <summary>Name and version of the app, and the texts that show the version.</summary>
internal static class AppInfo
{
    public const string Name = "Source 2 Viewer";

    /// <summary>Whether this build was produced by the CI for a tagged stable release.</summary>
    // Not const, so the compiler does not flag code as unreachable in release builds
    public static bool IsReleaseBuild =>
#if CI_RELEASE_BUILD // For CI builds, it is set in Directory.Build.props
        true;
#else
        false;
#endif

    /// <summary>The update channel that produced this build.</summary>
    public static UpdateChannel BuildChannel => IsReleaseBuild ? UpdateChannel.Stable : UpdateChannel.Dev;

    /// <summary>Whole version, with "+" and the hash of the git commit at the end.</summary>
    public static string ProductVersion { get; } = typeof(AppInfo).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()!.InformationalVersion;

    /// <summary>Version without the commit. The third number is the build number of the CI, and 0 in a local build.</summary>
    public static Version Version { get; } = new(ProductVersion.Split('+')[0]);

    /// <summary>Whole version for reports, with a space before the hash.</summary>
    public static string ReportVersion { get; } = ProductVersion.Replace('+', ' ');

    /// <summary>Version for dialogs and pages, with a space and a short hash.</summary>
    public static string DisplayVersion { get; } = FormatDisplayVersion();

    /// <summary>Version for the bottom panel, which also marks debug builds.</summary>
    public static string PanelVersion { get; } = FormatPanelVersion();

    private static string FormatDisplayVersion()
    {
        var versionPlus = ProductVersion.IndexOf('+', StringComparison.Ordinal);

        if (versionPlus < 0)
        {
            return ProductVersion;
        }

        var commit = ProductVersion.AsSpan(versionPlus + 1);

        if (commit.Length > 9)
        {
            commit = commit[..9];
        }

        return string.Concat(ProductVersion.AsSpan(0, versionPlus), " ", commit);
    }

    private static string FormatPanelVersion()
    {
        var version = ProductVersion;
        var versionPlus = version.IndexOf('+', StringComparison.Ordinal);
        string versionDisplay;

        if (versionPlus > 1)
        {
            // If version ends with ".0", display part of the commit hash, otherwise the zero is replaced with CI build number
            if (version[versionPlus - 2] == '.' && version[versionPlus - 1] == '0')
            {
                versionPlus = Math.Min(versionPlus + 8, version.Length);
            }

            versionDisplay = string.Concat("v", version.AsSpan(0, versionPlus));
        }
        else
        {
            versionDisplay = string.Concat("v", version);

            if (!IsReleaseBuild)
            {
                versionDisplay += "-dev";
            }
        }

#if DEBUG
        versionDisplay += " (DEBUG)";
#endif

        return versionDisplay;
    }
}
