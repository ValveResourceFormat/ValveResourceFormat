namespace Source2Viewer.UI.Core;

/// <summary>Input state of a control for drawing.</summary>
/// <param name="State">State that decides the colors.</param>
/// <param name="HasFocusRing">Whether the control shows the focus ring.</param>
public readonly record struct ControlLook(ControlState State, bool HasFocusRing = false);
