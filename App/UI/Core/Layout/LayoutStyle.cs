namespace ValveResourceFormat.UI.Core;

/// <summary>Layout options of an element, with all sizes at 100% scale. The default is a column with the size of the content.</summary>
internal readonly record struct LayoutStyle
{
    public Arrangement Arrangement { get; init; }

    public Sizing Width { get; init; }

    public Sizing Height { get; init; }

    public Edges Padding { get; init; }

    /// <summary>Space between two children.</summary>
    public int Gap { get; init; }

    /// <summary>Space between two lines of a <see cref="Arrangement.WrappingRow"/>, or null for <see cref="Gap"/>.</summary>
    public int? LineGap { get; init; }

    public Alignment AlignX { get; init; }

    public Alignment AlignY { get; init; }

    /// <summary>Whether children that are too wide are clipped instead of shrunk.</summary>
    public bool ClipsX { get; init; }

    /// <summary>
    /// Whether <see cref="Control.Slide"/> moves the children, which are clipped at the edges when they are too wide.
    /// Unless <see cref="Width"/> grows, the element takes only as much of the free space as the children need.
    /// Only for a control with <see cref="Arrangement.Row"/>.
    /// </summary>
    public bool SlidesX { get; init; }

    /// <summary>
    /// Whether the element shows only while the children of a sibling with <see cref="SlidesX"/> are too wide for the row.
    /// Only in a <see cref="Arrangement.Row"/>.
    /// </summary>
    public bool ShowsWhenSiblingSlides { get; init; }

    /// <summary>Whether children that are too high are clipped instead of shrunk.</summary>
    public bool ClipsY { get; init; }

    /// <summary>
    /// Whether <see cref="Control.ScrollContent"/> moves content that is too high, beside a scrollbar.
    /// Only for a column, a form, or a control without children.
    /// </summary>
    public bool ScrollsY { get; init; }

    /// <summary>Whether an element with <see cref="ScrollsY"/> has the space of the scrollbar also while the content fits.</summary>
    public bool KeepsScrollbarSpace { get; init; }

    /// <summary>
    /// Whether the padding at the bottom gets the space of a scrollbar while the <see cref="Measurement.SmallestWidth"/> doesn't fit.
    /// That width includes the space of a vertical scrollbar, which then never makes the horizontal one appear.
    /// Only for a control without children, which moves and paints the content.
    /// </summary>
    public bool ScrollsX { get; init; }

    /// <summary>
    /// Whether the children don't change the size of the element, in both directions.
    /// Children that can't shrink enough are clipped.
    /// </summary>
    public bool IgnoresContent { get; init; }

    /// <summary>Whether the element gets the smallest width at once when the row is too narrow, instead of shrinking gradually.</summary>
    public bool CollapsesX { get; init; }

    /// <summary>
    /// Turn in which a row hides the element when the children don't fit, from 1 on. 0 keeps the element.
    /// A hidden one still counts for the height of the row.
    /// </summary>
    public int HideOrder { get; init; }

    /// <summary>Smallest inner width of the row that shows the element, or 0 for any. Only with a <see cref="HideOrder"/>.</summary>
    public int HidesBelowWidth { get; init; }

    /// <summary>Whether the children of a <see cref="Arrangement.Row"/> go from right to left. The Tab key still follows the order of the build.</summary>
    public bool IsReversed { get; init; }

    /// <summary>
    /// Whether all children of a <see cref="Arrangement.Row"/> get the same part of the free space. One with more content stays wider.
    /// Each of them has to grow without a limit.
    /// </summary>
    public bool GrowsEvenly { get; init; }

    /// <summary>Whether the last child of a row goes to the right end, when nothing else takes the free space.</summary>
    public bool MovesToEndX { get; init; }

    /// <summary>Whether the last child of a narrow row breaks words only after all others have their smallest width.</summary>
    public bool ShrinksLastChildLast { get; init; }

    /// <summary>Whether the element is hidden while the last child has no visible children, as a group without controls.</summary>
    public bool HidesWithoutContent { get; init; }

    /// <summary>
    /// Whether the element is the label at the start of a row in a <see cref="Arrangement.Form"/>.
    /// All labels get the width of the widest one, and are hidden when all are empty.
    /// </summary>
    public bool IsLabel { get; init; }
}
