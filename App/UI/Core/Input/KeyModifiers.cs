namespace ValveResourceFormat.UI.Core;

/// <summary>Modifier keys of an <see cref="InputEvent"/>.</summary>
[Flags]
public enum KeyModifiers
{
    None = 0,
    Shift = 1,
    Ctrl = 2,
    Alt = 4,
}
