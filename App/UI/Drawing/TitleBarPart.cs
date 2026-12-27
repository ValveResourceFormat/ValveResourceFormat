namespace ValveResourceFormat.UI.Drawing;

/// <summary>Part of the title bar, which decides who gets the mouse there.</summary>
public enum TitleBarPart
{
    /// <summary>Content below the title bar.</summary>
    None,

    /// <summary>Control or open menu, which gets the mouse like the content.</summary>
    Control,

    /// <summary>Space without a control, which moves the window.</summary>
    Free,

    Minimize,

    /// <summary>Maximize or restore button.</summary>
    Maximize,

    Close,
}
