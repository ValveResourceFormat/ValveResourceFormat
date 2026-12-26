using System.Drawing;

namespace Source2Viewer.UI.Core;

/// <summary>A box of the <see cref="Layout"/>. The root has the index 0 and is no child, so 0 means none in the indices of children.</summary>
internal struct LayoutElement
{
    /// <summary>The control that gets the place of the element, or null for a container that only arranges its children.</summary>
    public Control? Control { get; init; }

    public Arrangement Arrangement { get; init; }

    public bool IsLabel { get; init; }

    /// <summary>Space between two children in pixels.</summary>
    public int Gap { get; init; }

    public int Parent { get; init; }

    public int FirstChild { get; set; }

    public int LastChild { get; set; }

    public int NextSibling { get; set; }

    /// <summary>Whether the element begins a new line of the <see cref="Arrangement.WrappingRow"/> around it. Never set for the first child.</summary>
    public bool StartsLine { get; set; }

    /// <summary>The part of the window outside of which the element is cut.</summary>
    public Rectangle Clip { get; set; }

    // Fields, because the layout changes them in place
    public LayoutAxis Horizontal;
    public LayoutAxis Vertical;

    public readonly bool IsRow => Arrangement is Arrangement.Row or Arrangement.WrappingRow;
}
