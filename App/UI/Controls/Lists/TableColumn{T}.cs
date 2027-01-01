using System.Globalization;
using System.Runtime.CompilerServices;

namespace ValveResourceFormat.UI.Controls;

/// <summary>Column of a table, declared once for all tables with the same items.</summary>
/// <param name="title">Text of the header.</param>
/// <param name="appendCell">Callback that appends the text of an item.</param>
public sealed class TableColumn<T>(string title, AppendCell<T> appendCell)
{
    public string Title { get; } = title;

    internal AppendCell<T> AppendCell { get; } = appendCell;

    /// <summary>Text that fits into the column, unless the header is wider. Null for a column that takes a share of the free width.</summary>
    public string? UsualText { get; init; }

    /// <summary>Whether a text that is too wide loses the middle instead of the end, as a path does.</summary>
    public bool CutsMiddle { get; init; }

    /// <summary>
    /// Turn in which the column is hidden when a table is too narrow, from 1 on. 0 for a column that always shows.
    /// Once the user has changed a width, the columns that show then stay, and the table scrolls sideways.
    /// </summary>
    public int HideOrder { get; init; }

    /// <summary>Whether a double click or Enter on a cell reports <see cref="RowAction.Opened"/> in a table for reading. At most one column of a table.</summary>
    public bool IsLink { get; init; }

    /// <summary>Whether the cells are buttons, which report <see cref="RowAction.Pressed"/>. At most one column of a table for reading.</summary>
    public bool IsButton { get; internal init; }

    /// <summary>Order of two items, which a descending sort turns around. Null for the texts by character code. Called on any thread.</summary>
    public Comparison<T>? Comparison { get; init; }

    /// <summary>Order that counts before <see cref="Comparison"/> and stays in both directions, such as folders before files. Null for none.</summary>
    public Comparison<T>? GroupComparison { get; init; }

    /// <summary>Whether the first click on the header shows the largest item at the top.</summary>
    public bool StartsDescending { get; init; }

    /// <summary>Compares two items in the order that the column shows.</summary>
    internal int Compare(T first, T second, bool isDescending)
    {
        var group = GroupComparison?.Invoke(first, second) ?? 0;

        if (group != 0)
        {
            return group;
        }

        return isDescending ? CompareAscending(second, first) : CompareAscending(first, second);
    }

    private int CompareAscending(T first, T second)
    {
        if (Comparison != null)
        {
            return Comparison(first, second);
        }

        var firstText = new DefaultInterpolatedStringHandler(0, 0, CultureInfo.InvariantCulture);
        var secondText = new DefaultInterpolatedStringHandler(0, 0, CultureInfo.InvariantCulture);
        AppendCell(first, ref firstText);
        AppendCell(second, ref secondText);
        var order = firstText.Text.SequenceCompareTo(secondText.Text);

        // Returns the rented buffers
        firstText.Clear();
        secondText.Clear();
        return order;
    }
}
