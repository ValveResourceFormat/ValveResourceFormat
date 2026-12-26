namespace ValveResourceFormat.App.Configuration;

/// <summary>Settings and results of the application update checks.</summary>
internal sealed record AppUpdateState
{
    /// <summary>Whether to check for updates on startup.</summary>
    public bool CheckAutomatically { get; init; } = true;

    /// <summary>The channel that updates are offered from.</summary>
    public UpdateChannel Channel { get; init => field = Enum.IsDefined(value) ? value : UpdateChannel.Stable; }

    /// <summary>UTC time at which the next automatic check is due, or empty for now.</summary>
    public string NextCheck { get; init; } = string.Empty;

    /// <summary>Full version of the app that ran last, with the git commit.</summary>
    public string Version { get; init; } = string.Empty;

    /// <summary>The latest dev build number seen by the last successful check, 0 when unknown.</summary>
    public int LatestDevBuild { get; init; }

    /// <summary>The latest stable release version seen by the last successful check, empty when unknown.</summary>
    public string LatestStableVersion { get; init; } = string.Empty;
}
