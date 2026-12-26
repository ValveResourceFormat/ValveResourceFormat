using ValveResourceFormat.Utils;

namespace ValveResourceFormat.App.Configuration;

/// <summary>
/// All persisted settings, replaced as a whole and never changed.
/// A value outside of its limits is clamped. For a resolution and <see cref="FieldOfView"/>, 0 or less gives the default.
/// </summary>
internal sealed record AppConfig
{
    /// <summary>Folders, packages and <c>gameinfo.gi</c> files that are searched for files of any game.</summary>
    public IReadOnlyList<string> GameSearchPaths { get; init; } = [];

    /// <summary>The last directory used when opening files.</summary>
    public string OpenDirectory { get; init; } = string.Empty;

    /// <summary>The last directory used when saving files.</summary>
    public string SaveDirectory { get; init; } = string.Empty;

    public IReadOnlyList<string> BookmarkedFiles { get; init; } = [];

    /// <summary>Paths of the recently opened files, most recent last.</summary>
    public IReadOnlyList<string> RecentFiles { get; init; } = [];

    /// <summary>Camera positions by name, each as x, y, z, negated pitch and yaw, with angles in radians.</summary>
    public IReadOnlyDictionary<string, IReadOnlyList<float>> SavedCameras { get; init; } = new Dictionary<string, IReadOnlyList<float>>();

    /// <summary>Number of an <see cref="AppTheme"/>. Any other number counts as <see cref="AppTheme.System"/>.</summary>
    public int Theme { get; init; }

    /// <summary>Maximum texture resolution loaded by the renderer.</summary>
    public int MaxTextureSize { get; init => field = value <= 0 ? 10240 : Math.Min(value, 10240); } = 10240;

    public int ShadowResolution { get; init => field = value <= 0 ? 2048 : Math.Min(value, 4096); } = 2048;

    /// <summary>Camera field of view in degrees, horizontal at 4:3.</summary>
    public float FieldOfView { get; init => field = value <= 0 ? 90 : Math.Clamp(value, 1, 170); } = 90;

    /// <summary>First-person viewmodel field of view in degrees.</summary>
    public float ViewmodelFieldOfView { get; init => field = Math.Clamp(value, 40, 80); } = 64;

    public float MouseSensitivity { get; init => field = Math.Clamp(value, 0, 8); } = 4f;

    /// <summary>Whether the viewport camera accelerates and decelerates when a movement starts and stops.</summary>
    public bool SmoothCameraEnabled { get; init; } = true;

    /// <summary>Whether the UI animates changes, or null to follow the setting of the system.</summary>
    public bool? SmoothTransitions { get; init; }

    /// <summary>Number of MSAA samples used for anti-aliasing.</summary>
    public int AntiAliasingSamples { get; init => field = Math.Clamp(value, 0, 64); } = 8;

    public int WindowTop { get; init; }

    public int WindowLeft { get; init; }

    public int WindowWidth { get; init; }

    public int WindowHeight { get; init; }

    /// <summary>State of the main window, 0 for normal and 2 for maximized.</summary>
    public int WindowState { get; init; }

    /// <summary>Audio volume from 0 to 1.</summary>
    public float Volume { get; init => field = MathUtils.Saturate(value); } = 0.5f;

    /// <summary>Swap interval, the number of screen updates to wait for between two frames.</summary>
    public int Vsync { get; init; } = 1;

    /// <summary>Whether the FPS counter is shown in the viewport, 0 or 1.</summary>
    public int DisplayFps { get; init; } = 1;

    /// <summary>Bitmask for the quick preview. Bit 0 enables the preview, and bit 1 plays previewed sounds.</summary>
    public int QuickFilePreview { get; init; }

    /// <summary>Whether the explorer is opened on start, 0 or 1.</summary>
    public int OpenExplorerOnStart { get; init; } = 1;

    public int TextViewerFontSize { get; init => field = Math.Clamp(value, 8, 24); } = 10;

    /// <summary>Whether the package file list uses grid view (1) or list view (0).</summary>
    public int PackageGridView { get; init; } = 1;

    /// <summary>Index of the thumbnail size in the grid view, from tiny to huge.</summary>
    public int PackageGridSize { get; init => field = Math.Clamp(value, 0, 4); } = 2;

    /// <summary>Settings file version used to apply migrations when upgrading from older versions.</summary>
    public int _VERSION_DO_NOT_MODIFY { get; init; }

    public AppUpdateState Update { get; init; } = new();
}
