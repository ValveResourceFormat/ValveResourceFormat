using ValveResourceFormat.UI.Core;

namespace ValveResourceFormat.App.Viewers;

/// <summary>Shortcuts of the app on keys that also move through a picture.</summary>
internal static class AppShortcuts
{
    /// <summary>Whether Ctrl with a key belongs to the app, also while the shortcut has nothing to do. None does in fullscreen.</summary>
    /// <param name="key">Key that is pressed with Ctrl.</param>
    /// <param name="isFullscreen">Whether the picture fills the display.</param>
    public static bool UsesCtrlWith(Key key, bool isFullscreen)
        => !isFullscreen && key is Key.W or Key.S or Key.Q or Key.E or Key.F or Key.D1 or Key.D2 or Key.D3 or Key.D4;
}
