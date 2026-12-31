using ValveResourceFormat.UI.Core;
using ValveResourceFormat.UI.Text;

namespace ValveResourceFormat.UI.Controls;

/// <summary>Keeps the first visible row of a text in its place while folds and wrapping move the rows.</summary>
/// <param name="rows">Rows of a new text, which shows from the start.</param>
/// <param name="scrollbar">Vertical scrollbar of the text.</param>
internal sealed class FirstVisibleRow(DocumentRows rows, Scrollbar scrollbar)
{
    /// <summary>Start of the row in the text.</summary>
    private TextPlace Start;

    /// <summary>Part of the row that is scrolled out, from 0 to 1.</summary>
    private double HiddenPart;

    /// <summary>Offset of the scrollbar for <see cref="Start"/> and <see cref="HiddenPart"/>, in rows.</summary>
    private double Offset;

    /// <summary>Value of <see cref="DocumentRows.Version"/> for <see cref="Offset"/>.</summary>
    private int Version;

    /// <summary>Scrolls to the row again after rows have moved.</summary>
    public void Follow()
    {
        if (rows.Version == Version)
        {
            return;
        }

        var offset = rows.GetRow(Start) + HiddenPart;
        scrollbar.Follow(offset - Offset);
        Offset = offset;
        Version = rows.Version;
    }

    /// <summary>Takes the row at the offset of the scrollbar. Without scrolling the last one stays, so that resizing back and forth ends at the same row.</summary>
    public void Update()
    {
        if (scrollbar.Offset == Offset)
        {
            return;
        }

        Offset = scrollbar.Offset;
        var index = Math.Min((long)Offset, rows.RowCount - 1);
        var row = rows.GetRowAt(index);
        Start = new TextPlace(row.Line, row.Start);
        HiddenPart = Offset - index;
        Version = rows.Version;
    }
}
