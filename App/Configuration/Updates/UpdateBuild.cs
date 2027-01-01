using System.Globalization;

namespace ValveResourceFormat.App.Configuration;

/// <summary>Build of one update channel: a stable release with a tag, or a dev build with a CI build number.</summary>
internal sealed record UpdateBuild
{
    /// <summary>Channel that publishes the build.</summary>
    public UpdateChannel Channel { get; private init; }

    /// <summary>Build as shown to the user, such as "20.0" or "dev build 7125".</summary>
    public required string Text { get; init; }

    /// <summary>Version of a stable build, and 0.0 for a dev build.</summary>
    public Version Release { get; private init; } = new();

    /// <summary>CI build number of a dev build, and 0 for a stable build.</summary>
    public int BuildNumber { get; private init; }

    /// <summary>Tag or branch that the CI attests the build for.</summary>
    public string GitRef => Channel == UpdateChannel.Stable ? $"refs/tags/{Text}" : "refs/heads/master";

    /// <summary>Creates a stable build from a release tag, or returns null when the tag is no version.</summary>
    public static UpdateBuild? FromStable(string? tag)
    {
        if (!Version.TryParse(tag, out var release))
        {
            return null;
        }

        return new UpdateBuild { Channel = UpdateChannel.Stable, Text = tag, Release = release };
    }

    /// <summary>Creates a dev build, or returns null when the build number is not positive.</summary>
    public static UpdateBuild? FromDev(int buildNumber)
    {
        if (buildNumber <= 0)
        {
            return null;
        }

        return new UpdateBuild
        {
            Channel = UpdateChannel.Dev,
            Text = string.Create(CultureInfo.InvariantCulture, $"dev build {buildNumber}"),
            BuildNumber = buildNumber,
        };
    }

    /// <summary>Whether the build is newer than a running version. Builds of tags and of the branch share one sequence of build numbers.</summary>
    public bool IsNewerThan(Version current) => Channel == UpdateChannel.Stable
        ? Release > new Version(current.Major, current.Minor)
        : BuildNumber > current.Build;

    /// <summary>Whether the version of a downloaded file belongs to the build.</summary>
    public bool Matches(Version fileVersion) => Channel == UpdateChannel.Stable
        ? fileVersion.Major == Release.Major && fileVersion.Minor == Release.Minor
        : fileVersion.Build == BuildNumber;

    /// <summary>Finds a recorded build that is newer than a running version, or null. The selected channel goes first.</summary>
    /// <param name="recorded">Settings with the builds of the last successful check.</param>
    /// <param name="current">Running version.</param>
    public static UpdateBuild? FindNewer(AppUpdateState recorded, Version current)
    {
        var stable = FromStable(recorded.LatestStableVersion);
        var dev = FromDev(recorded.LatestDevBuild);

        if (stable != null && !stable.IsNewerThan(current))
        {
            stable = null;
        }

        if (dev != null && !dev.IsNewerThan(current))
        {
            dev = null;
        }

        return recorded.Channel == UpdateChannel.Stable ? stable ?? dev : dev ?? stable;
    }
}
