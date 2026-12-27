namespace ValveResourceFormat.UI.Core;

/// <summary>Kind of an <see cref="InputEvent"/>.</summary>
public enum InputKind
{
    PointerMoved,

    /// <summary>The pointer left the content of the window.</summary>
    PointerLeft,

    ButtonPressed,
    ButtonReleased,

    /// <summary>The wheel turned, or two fingers moved on a touchpad.</summary>
    WheelTurned,

    KeyPressed,
    KeyReleased,

    /// <summary>A key or an input method completed a text.</summary>
    TextTyped,

    /// <summary>An input method changed the incomplete text at the caret. An empty text ends the composition.</summary>
    TextComposed,

    /// <summary>Text of the clipboard, in place of the key that pastes.</summary>
    TextPasted,

    WindowActivated,

    /// <summary>Another window became active. Releases of held keys don't arrive any more.</summary>
    WindowDeactivated,

    /// <summary>A control got the focus without a mouse press, and not back by <see cref="Page.FocusLast"/>. Only controls get this input.</summary>
    FocusGained,

    /// <summary>A control lost the focus, or the window became inactive. Only controls get this input.</summary>
    FocusLost,
}
