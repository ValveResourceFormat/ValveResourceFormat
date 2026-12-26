namespace ValveResourceFormat.App.Configuration;

/// <summary>The channel that application updates are offered from. The numbers are stored in the settings file.</summary>
internal enum UpdateChannel
{
    /// <summary>Tagged stable releases.</summary>
    Stable = 0,

    /// <summary>Automated builds of the master branch.</summary>
    Dev = 1,
}
