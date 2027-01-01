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

    /// <summary>Distance of a move in pixels, added up over joined moves. In steps of the mouse while the window holds the pointer.</summary>
    public Vector2 Distance { get; init; }

    /// <summary>Whether a finger or pen has moved the pointer, which the window can't hold then.</summary>
    public bool IsTouch { get; init; }

    /// <summary>
    /// Edges of the screen that stop the pointer in a drag. -1 is the left or upper one, 1 the right or lower one.
    /// 0 elsewhere, also with another display behind the edge.
    /// </summary>
    public Point ScreenEdge { get; init; }

    /// <summary>Notches that the wheel turned, positive to the right and away from the user. Touchpads and fine wheels turn by parts of a notch.</summary>
    public Vector2 Wheel { get; init; }

    /// <summary>Pressed or released mouse button.</summary>
    public MouseButton Button { get; init; }

    /// <summary>Whether a press is the second one of a double click. Set by the <see cref="InputRouter"/>.</summary>
    public bool IsDoubleClick { get; init; }

    /// <summary>Pressed or released key.</summary>
    public Key Key { get; init; }

    /// <summary>Whether <see cref="Key"/> is on the number pad, which sends the same keys as the main keyboard.</summary>
    public bool IsOnNumberPad { get; init; }

    /// <summary>Modifiers that were held with <see cref="Key"/>, <see cref="Button"/> or <see cref="Wheel"/>.</summary>
    public KeyModifiers Modifiers { get; init; }

    /// <summary>Whether the press is of a key that opens the context menu of the focused control.</summary>
    internal bool IsMenuKey => Kind == InputKind.KeyPressed
        && this is { Key: Key.Menu, Modifiers: KeyModifiers.None } or { Key: Key.F10, Modifiers: KeyModifiers.Shift };

    /// <summary>Whether Ctrl or Alt is held, which make a command of most keys.</summary>
    internal bool HasCommandModifier => (Modifiers & (KeyModifiers.Ctrl | KeyModifiers.Alt)) != 0;

    /// <summary>Whether <see cref="Key"/> types a character on every keyboard. The text comes as an input of its own.</summary>
    internal bool IsCharacter => !HasCommandModifier
        && Key is Key.Space or Key.Plus or Key.Minus or (>= Key.D0 and <= Key.D9) or (>= Key.A and <= Key.Z);

    /// <summary>Whether the system repeats the press of a held key.</summary>
    public bool IsRepeat { get; init; }

    /// <summary>Typed or composed text, or the text of the clipboard for a key that pastes. Null for all other inputs.</summary>
    public string? Text { get; init; }

    /// <summary>Control that gets the key of <see cref="Ui.Paste"/>, or null for the one with the focus.</summary>
    internal Control? PasteTarget { get; init; }

    /// <summary>Range of a composed text that the input method converts, or an empty range at the caret.</summary>
    public Range ComposedRange { get; init; }
}
