namespace ValveResourceFormat.UI.Core;

/// <summary>State that decides the colors of a control.</summary>
public enum ControlState
{
    Normal,

    /// <summary>The pointer is over the control.</summary>
    Hovered,

    /// <summary>A mouse button or Space is held on the control.</summary>
    Pressed,

    Disabled,
}
