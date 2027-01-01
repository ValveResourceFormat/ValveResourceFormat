using System.Drawing;

namespace ValveResourceFormat.UI.Core;

/// <summary>Box in the <see cref="Layout"/>. Index 0 is the root, so a child or sibling index of 0 means none.</summary>
internal struct LayoutElement
{
    /// <summary>Control that gets the place of the element, or null for a plain container.</summary>
    public Control? Control { get; init; }

    /// <summary>Whether the padding at the right contains a scrollbar, because the children are too high.</summary>
    public bool HasScrollbar { get; set; }

    /// <summary>Whether the padding at the bottom contains a scrollbar, because the content is too wide.</summary>
    public bool HasBottomScrollbar { get; set; }

    /// <summary>Whether the element is left out, by <see cref="LayoutStyle.HidesWithoutContent"/>, <see cref="LayoutStyle.HideOrder"/> or <see cref="Control.IsFolded"/>, or as one of several empty labels.</summary>
    public bool IsHidden { get; set; }

    /// <summary>Whether the element is inside of <see cref="Ui.Behind"/>, and has a place without being painted.</summary>
    public bool IsBehind { get; init; }

    /// <summary>Whether the user can see the element, unless it is scrolled or clipped away.</summary>
    public readonly bool IsShown => !IsHidden && !IsBehind;

    /// <summary>Space between two children in pixels.</summary>
    public int Gap { get; init; }

    /// <summary>Space between two lines of a <see cref="Arrangement.WrappingRow"/> in pixels.</summary>
    public int LineGap { get; init; }

    public int Parent { get; init; }

    public int FirstChild { get; set; }

    public int LastChild { get; set; }

    public int NextSibling { get; set; }

    /// <summary>Whether the element starts a new line in a <see cref="Arrangement.WrappingRow"/>. Never set for the first child.</summary>
    public bool StartsLine { get; set; }

    /// <summary>Clip rectangle in pixels of the window.</summary>
    public Rectangle Clip { get; set; }

    // Fields, because Layout reads the style without a copy and changes the axes by reference
    public LayoutStyle Style;
    public LayoutAxis Horizontal;
    public LayoutAxis Vertical;

#if DEBUG
    /// <summary>Call that added a container or space, or null for the root and for a control.</summary>
    public SourceLine? Source { get; set; }
#endif

    /// <summary>Place in pixels of the window.</summary>
    public readonly Rectangle Place => new(Horizontal.Position, Vertical.Position, Horizontal.Size, Vertical.Size);

    /// <summary><see cref="Place"/> without the padding.</summary>
    public readonly Rectangle ContentPlace => new(
        Horizontal.Position + Horizontal.PaddingStart,
        Vertical.Position + Vertical.PaddingStart,
        Horizontal.InnerSize,
        Vertical.InnerSize);

    public readonly bool IsRow => Style.Arrangement is Arrangement.Row or Arrangement.WrappingRow;

    /// <summary>Whether the children follow one another in a direction, and share the space there.</summary>
    public readonly bool IsAlong(bool isHorizontal) => Style.Arrangement != Arrangement.Stack && IsRow == isHorizontal;
}
