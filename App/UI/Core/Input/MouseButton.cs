namespace ValveResourceFormat.UI.Core;

/// <summary>Button of an <see cref="InputEvent"/>.</summary>
public enum MouseButton
{
    Left,
    Middle,
    Right,

    /// <summary>Button at the side that goes back. Presses no control, and the release is <see cref="Key.Back"/> for the page under the pointer.</summary>
    Back,

    /// <summary>Button at the side that goes forward, as <see cref="Key.Forward"/> does.</summary>
    Forward,
}
