namespace ValveResourceFormat.App.Configuration;

/// <summary>Comparison of the running build with those of the last successful update check.</summary>
internal enum UpdateStatus
{
    /// <summary>No newer build is recorded, and no check since the start has confirmed that.</summary>
    Unknown,

    /// <summary>The CI has not made this build, so there is nothing to compare.</summary>
    LocalBuild,

    /// <summary>A check since the start has found no newer build in both channels.</summary>
    UpToDate,

    /// <summary>A newer stable release exists.</summary>
    NewerStable,

    /// <summary>A newer dev build exists.</summary>
    NewerDev,
}
