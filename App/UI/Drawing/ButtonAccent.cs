namespace ValveResourceFormat.UI.Drawing;

/// <summary>How much a button stands out from the others.</summary>
public enum ButtonAccent
{
    None,

    /// <summary>Fill in <see cref="Theme.HoverAccent"/>, for a page with many controls.</summary>
    Soft,

    /// <summary>Fill in <see cref="Theme.Accent"/>, for a page of texts.</summary>
    Strong,
}
