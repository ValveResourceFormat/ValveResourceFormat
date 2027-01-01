namespace ValveResourceFormat.UI.Core;

/// <summary>Shape of the pointer over the content of a window.</summary>
public enum PointerShape
{
    Arrow,
    Hand,

    /// <summary>Vertical bar over text that can be selected.</summary>
    Text,

    /// <summary>Thin cross, over colors to pick from.</summary>
    Cross,

    /// <summary>Arrows to the left and right, over an edge that can be dragged.</summary>
    ResizeHorizontal,

    /// <summary>Arrows up and down, over an edge that can be dragged.</summary>
    ResizeVertical,

    /// <summary>Sign of the system that something takes time.</summary>
    Wait,
}
