namespace ValveResourceFormat.App.Configuration;

/// <summary>Flags that control quick file preview behavior. The numbers are stored in the settings file.</summary>
[Flags]
internal enum QuickPreviewFlags
{
    /// <summary>Quick preview is enabled.</summary>
    Enabled = 1 << 0,

    /// <summary>Sounds are automatically played when previewing audio files.</summary>
    AutoPlaySounds = 1 << 1,
}
