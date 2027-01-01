namespace ValveResourceFormat.App.Configuration;

/// <summary>Result of <see cref="UpdateInstaller.Install"/> without an error.</summary>
internal enum InstallResult
{
    /// <summary>The new build is at the path of the executable.</summary>
    Installed,

    /// <summary>The user has declined the prompt for administrator rights.</summary>
    Declined,

    /// <summary>The running build is no single file. The download is kept.</summary>
    NotReplaceable,
}
