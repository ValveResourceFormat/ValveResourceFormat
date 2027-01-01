namespace ValveResourceFormat.UI.Core;

/// <summary>Command of a key that works in every <c>ui.Viewport</c> with the focus, before the <see cref="IViewportInput"/> gets the key.</summary>
public enum ViewportCommand
{
    None,

    /// <summary>F11, and Escape in fullscreen, with any modifiers.</summary>
    ToggleFullscreen,

    /// <summary>Ctrl+C.</summary>
    CopyPicture,
}
