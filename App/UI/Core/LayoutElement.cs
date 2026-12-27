using System.Drawing;

namespace ValveResourceFormat.UI.Core;

/// <summary>Box in the <see cref="Layout"/>. Index 0 is the root, so a child or sibling index of 0 means none.</summary>
internal struct LayoutElement
{
    /// <summary>Control that gets the place of the element, or null for a plain container.</summary>
    public Control? Control { get; init; }

    public Arrangement Arrangement { get; init; }

    public bool IsLabel { get; init; }

    /// <inheritdoc cref="LayoutStyle.SlidesX"/>
    public bool Slides { get; init; }

    /// <inheritdoc cref="LayoutStyle.ScrollsY"/>
    public bool Scrolls { get; init; }

    /// <summary>Whether the padding at the right contains a scrollbar, because the children are too high.</summary>
    public bool HasScrollbar { get; set; }

    /// <inheritdoc cref="LayoutStyle.CollapsesX"/>
    public bool Collapses { get; init; }

    /// <inheritdoc cref="LayoutStyle.HideOrder"/>
    public int HideOrder { get; init; }

    /// <inheritdoc cref="LayoutStyle.MovesToEndX"/>
    public bool MovesToEnd { get; init; }

    /// <summary>Whether the element is left out, by <see cref="HideOrder"/> or as one of several empty labels.</summary>
    public bool IsHidden { get; set; }

    /// <summary>Space between two children in pixels.</summary>
    public int Gap { get; init; }

    public int Parent { get; init; }

    public int FirstChild { get; set; }

    public int LastChild { get; set; }

    public int NextSibling { get; set; }

    /// <summary>Whether the element starts a new line in a <see cref="Arrangement.WrappingRow"/>. Never set for the first child.</summary>
    public bool StartsLine { get; set; }

    /// <summary>Clip rectangle in pixels of the window.</summary>
    public Rectangle Clip { get; set; }

    // Fields, because Layout changes the structs by reference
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

    public readonly bool IsRow => Arrangement is Arrangement.Row or Arrangement.WrappingRow;
}
