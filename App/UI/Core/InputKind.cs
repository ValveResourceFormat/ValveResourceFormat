namespace Source2Viewer.UI.Core;

/// <summary>Kind of an <see cref="InputEvent"/>.</summary>
public enum InputKind
{
    PointerMoved,

    /// <summary>The pointer left the content of the window.</summary>
    PointerLeft,

    ButtonPressed,
    ButtonReleased,
    KeyPressed,
    KeyReleased,
    WindowActivated,

    /// <summary>Another window became active. Releases of held keys don't arrive any more.</summary>
    WindowDeactivated,
}
