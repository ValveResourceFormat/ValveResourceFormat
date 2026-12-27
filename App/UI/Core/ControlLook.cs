namespace ValveResourceFormat.UI.Core;

/// <summary>Input state of a control for drawing.</summary>
/// <param name="State">State that decides the colors.</param>
/// <param name="HasFocusRing">Whether the control shows the focus, with a brighter line and an outline.</param>
/// <param name="HasSelection">Whether a text field shows the whole text as selected, in place of the real selection.</param>
public readonly record struct ControlLook(ControlState State, bool HasFocusRing = false, bool HasSelection = false)
{
    internal bool IsHoveredOrPressed => State is ControlState.Hovered or ControlState.Pressed;
}
