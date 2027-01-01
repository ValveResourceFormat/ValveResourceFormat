namespace ValveResourceFormat.UI.Core;

/// <summary>Key of an <see cref="InputEvent"/>.</summary>
public enum Key
{
    /// <summary>Any key that is not in the list.</summary>
    Other,

    Tab,
    Enter,
    Escape,
    Space,
    Backspace,
    Insert,
    Delete,

    Left,
    Right,
    Up,
    Down,
    Home,
    End,
    PageUp,
    PageDown,

    /// <summary>Key that opens the context menu.</summary>
    Menu,

    /// <summary>Key of a keyboard with keys for a browser, which goes back. Shortcuts also get <see cref="MouseButton.Back"/> as this key.</summary>
    Back,

    /// <summary>Key of a keyboard with keys for a browser, which goes forward. Shortcuts also get <see cref="MouseButton.Forward"/> as this key.</summary>
    Forward,

    Shift,
    Ctrl,
    Alt,

    /// <summary>Key with the plus sign, which has the equals sign on some keyboards.</summary>
    Plus,

    Minus,

    D0,
    D1,
    D2,
    D3,
    D4,
    D5,
    D6,
    D7,
    D8,
    D9,

    A,
    B,
    C,
    D,
    E,
    F,
    G,
    H,
    I,
    J,
    K,
    L,
    M,
    N,
    O,
    P,
    Q,
    R,
    S,
    T,
    U,
    V,
    W,
    X,
    Y,
    Z,

    F1,
    F2,
    F3,
    F4,
    F5,
    F6,
    F7,
    F8,
    F9,
    F10,
    F11,
    F12,
}
