namespace ValveResourceFormat.UI.Core;

/// <summary>Kind of an <see cref="InputEvent"/>.</summary>
public enum InputKind
{
    PointerMoved,

    /// <summary>The pointer left the content of the window.</summary>
    PointerLeft,

    ButtonPressed,
    ButtonReleased,

    /// <summary>The time of <see cref="Control.NextRepeat"/> has come while the mouse button is held.</summary>
    ButtonRepeated,

    /// <summary>The wheel turned, or two fingers moved on a touchpad.</summary>
    WheelTurned,

    KeyPressed,
    KeyReleased,

    /// <summary>A key or an input method completed a text.</summary>
    TextTyped,

    /// <summary>An input method changed the incomplete text at the caret. An empty text ends the composition.</summary>
    TextComposed,

    WindowActivated,

    /// <summary>Another window became active. Releases of held keys don't arrive any more.</summary>
    WindowDeactivated,

    /// <summary>
    /// The user begins to move or resize the window, or opens the system menu. Releases of held keys and buttons don't arrive any more.
    /// Only a viewport gets this input.
    /// </summary>
    ReleasesLost,

    /// <summary>The user closes the window, such as with Alt+F4, or the session of the system ends. The window decides whether it closes.</summary>
    CloseRequested,

    /// <summary>A control got the focus without a mouse press, and not back by <see cref="Page.FocusLast"/>. Only controls get this input.</summary>
    FocusGained,

    /// <summary>A control lost the focus or a held mouse button, or the window became inactive. Only controls get this input.</summary>
    FocusLost,

    /// <summary>A command is about to run, and needs the last change of the focused control. The focus stays. Only controls get this input.</summary>
    ChangeRequested,
}
