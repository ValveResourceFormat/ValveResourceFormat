using System.Drawing;

namespace ValveResourceFormat.UI.Core;

/// <summary>Input of the user for a window. A window handles all inputs in the order of arrival.</summary>
public readonly record struct InputEvent
{
    public required InputKind Kind { get; init; }

    /// <summary>Time of the input. Only the difference between two inputs is meaningful.</summary>
    public TimeSpan Time { get; init; }

    /// <summary>Pointer position in pixels of the window. Set for a move, and for a press or release of a button.</summary>
    public Point Position { get; init; }

    /// <summary>Distance of a move in pixels, added up over joined moves.</summary>
    public Vector2 Distance { get; init; }

    /// <summary>Notches that the wheel turned, positive to the right and away from the user. Touchpads and fine wheels turn by parts of a notch.</summary>
    public Vector2 Wheel { get; init; }

    /// <summary>Pressed or released mouse button.</summary>
    public MouseButton Button { get; init; }

    /// <summary>Whether a press is the second one of a double click. Set by the <see cref="InputRouter"/>.</summary>
    public bool IsDoubleClick { get; init; }

    /// <summary>Pressed or released key.</summary>
    public Key Key { get; init; }

    /// <summary>Modifiers that were held with <see cref="Key"/>, <see cref="Button"/> or <see cref="Wheel"/>.</summary>
    public KeyModifiers Modifiers { get; init; }

    /// <summary>Whether the press is of a key that opens the context menu of the focused control.</summary>
    internal bool IsMenuKey => Kind == InputKind.KeyPressed
        && this is { Key: Key.Menu, Modifiers: KeyModifiers.None } or { Key: Key.F10, Modifiers: KeyModifiers.Shift };

    /// <summary>Whether the system repeats the press of a held key.</summary>
    public bool IsRepeat { get; init; }

    /// <summary>Typed, pasted or composed text, or null for all other inputs.</summary>
    public string? Text { get; init; }

    /// <summary>Range of a composed text that the input method converts, or an empty range at the caret.</summary>
    public Range ComposedRange { get; init; }
}
