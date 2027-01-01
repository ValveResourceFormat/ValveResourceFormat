namespace ValveResourceFormat.App.Configuration;

/// <summary>Results of the update checks since the start of the app, and the progress of an update.</summary>
internal sealed record UpdateState
{
    /// <summary>Error of the newest request, or null.</summary>
    public Exception? Error { get; init; }

    /// <summary>Text about the failure of the newest request, or null.</summary>
    public string? ErrorText { get; init; }

    /// <summary>Offer of the stable channel, or null before the first answer.</summary>
    public UpdateOffer? StableOffer { get; init; }

    /// <summary>Offer of the dev channel, or null before the first answer.</summary>
    public UpdateOffer? DevOffer { get; init; }

    /// <summary>Address of the notes for the latest stable release, or null.</summary>
    public string? ReleaseNotesUrl { get; init; }

    /// <summary>Text of the button that opens the release notes.</summary>
    public string ReleaseNotesText { get; init; } = "View release notes";

    /// <summary>Whether an update downloads, stops after a cancel, or gets installed.</summary>
    public bool IsInstalling { get; init; }

    /// <summary>Text about the installed build that waits for the restart, such as "21.3 (installed)", or null.</summary>
    public string? InstalledText { get; init; }
}
