using System.Drawing;

namespace ValveResourceFormat.UI.Core;

/// <summary>State of a row at the time of <see cref="ControlEntry.GetRows"/>, for automation and screen readers.</summary>
/// <param name="Index">Index in the list, from 0 on.</param>
/// <param name="Text">Whole text of the row, or of the first cell in a table.</param>
public sealed record RowEntry(int Index, string Text)
{
    /// <summary>Whole texts of the other cells in a table, from left to right. Empty in a list or tree.</summary>
    public IReadOnlyList<string> Cells { get; init; } = [];

    public bool IsSelected { get; init; }

    /// <summary>Whether the keys start from the row while the list has the focus.</summary>
    public bool IsFocused { get; init; }

    /// <summary>Number of parents of the row, or 0 in a list.</summary>
    public int Depth { get; init; }

    /// <summary>Whether the rows below show in a tree, or null for a row without any.</summary>
    public bool? IsExpanded { get; init; }

    /// <summary>Visible part in pixels of the window at the end of any scrolling, or null out of view.</summary>
    public Rectangle? Bounds { get; init; }
}
