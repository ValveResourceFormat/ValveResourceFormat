using System.Drawing;

namespace Source2Viewer.UI.Core;

/// <summary>Input of the user for a window. A window handles all inputs in the order of arrival.</summary>
public readonly record struct InputEvent
{
    public required InputKind Kind { get; init; }

    /// <summary>Pointer position in pixels of the window. Set for a move, and for a press or release of a button.</summary>
    public Point Position { get; init; }

    /// <summary>Pressed or released mouse button.</summary>
    public MouseButton Button { get; init; }

    /// <summary>Pressed or released key.</summary>
    public Key Key { get; init; }

    /// <summary>Modifiers that were held with <see cref="Key"/>.</summary>
    public KeyModifiers Modifiers { get; init; }

    /// <summary>Whether the system repeats the press of a held key.</summary>
    public bool IsRepeat { get; init; }
}
