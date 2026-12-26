namespace Source2Viewer.UI.Core;

/// <summary>How an element is laid out, with all sizes at 100% scale. The default is a column of the size of its content.</summary>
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

    /// <summary>Whether children that are too wide are cut at the edges and keep their width.</summary>
    public bool ClipsX { get; init; }

    /// <summary>Whether children that are too high are cut at the edges and keep their height.</summary>
    public bool ClipsY { get; init; }

    /// <summary>Whether this is the label at the start of a row in a <see cref="Arrangement.Form"/>, which gets as wide as the widest one there.</summary>
    public bool IsLabel { get; init; }
}
