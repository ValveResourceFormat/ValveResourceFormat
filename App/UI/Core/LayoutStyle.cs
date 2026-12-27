namespace ValveResourceFormat.UI.Core;

/// <summary>Layout options of an element, with all sizes at 100% scale. The default is a column with the size of the content.</summary>
internal readonly record struct LayoutStyle
{
    public Arrangement Arrangement { get; init; }

    public Sizing Width { get; init; }

    public Sizing Height { get; init; }

    public Edges Padding { get; init; }

    /// <summary>Space between two children, and between two lines of a <see cref="Arrangement.WrappingRow"/>.</summary>
    public int Gap { get; init; }

    public Alignment AlignX { get; init; }

    public Alignment AlignY { get; init; }

    /// <summary>Whether children that are too wide are clipped instead of shrunk.</summary>
    public bool ClipsX { get; init; }

    /// <summary>
    /// Whether <see cref="Control.Slide"/> moves the children, which don't change the width of the element.
    /// Only for a control with <see cref="Arrangement.Row"/>.
    /// </summary>
    public bool SlidesX { get; init; }

    /// <summary>Whether children that are too high are clipped instead of shrunk.</summary>
    public bool ClipsY { get; init; }

    /// <summary>
    /// Whether <see cref="Control.ScrollContent"/> moves children that are too high, with space for a scrollbar beside them.
    /// The children are clipped at the padding. Only for a control with <see cref="Arrangement.Column"/> or <see cref="Arrangement.Form"/>.
    /// </summary>
    public bool ScrollsY { get; init; }

    /// <summary>
    /// Whether the children don't change the size of the element, in both directions.
    /// Children that can't shrink enough are clipped.
    /// </summary>
    public bool IgnoresContent { get; init; }

    /// <summary>Whether the element gets the smallest width at once when the row is too narrow, instead of shrinking gradually.</summary>
    public bool CollapsesX { get; init; }

    /// <summary>
    /// Turn in which a <see cref="Arrangement.Row"/> hides the element when the smallest widths of the children don't fit.
    /// 1 is the first turn, and 0 keeps the element. A hidden element leaves no gap, but still counts for the height of the row.
    /// </summary>
    public int HideOrder { get; init; }

    /// <summary>Whether the last child of a row goes to the right end, when nothing else takes the free space.</summary>
    public bool MovesToEndX { get; init; }

    /// <summary>
    /// Whether the element is the label at the start of a row in a <see cref="Arrangement.Form"/>.
    /// All labels get the width of the widest one, and are hidden when all are empty.
    /// </summary>
    public bool IsLabel { get; init; }
}
