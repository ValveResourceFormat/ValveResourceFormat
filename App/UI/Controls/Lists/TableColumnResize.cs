namespace ValveResourceFormat.UI.Controls;

/// <summary>
/// Move of the right edge of a column, which then takes no free width any more.
/// The next column loses what the column gains, and no other edge moves.
/// The last column has no next one, and changes the width of the whole table.
/// </summary>
internal sealed class TableColumnResize
{
    private readonly TableHeader Header;
    private readonly TableHeaderCell Cell;

    /// <summary>Result of <see cref="TableHeader.FindNextToResize"/>.</summary>
    private readonly TableHeaderCell? Next;

    /// <summary>Whether <see cref="Next"/> goes on to take the free width, as the only column.</summary>
    private readonly bool NextGrows;

    /// <summary>Widths before the move.</summary>
    private readonly Dictionary<object, TableColumnWidth> OldWidths;

    /// <summary>Widths of all columns at a distance of 0.</summary>
    private readonly Dictionary<object, TableColumnWidth> KeptWidths;

    /// <summary>Width of <see cref="Cell"/> before the move, in pixels.</summary>
    private readonly int OldWidth;

    /// <summary>Width of <see cref="Next"/> before the move, in pixels.</summary>
    private readonly int OldNextWidth;

    /// <summary>Limit of the distance to the left in pixels, 0 or negative.</summary>
    private readonly int SmallestDistance;

    /// <summary>Limit of the distance to the right in pixels.</summary>
    private readonly int LargestDistance = int.MaxValue;

    public TableColumnResize(TableHeaderCell cell)
    {
        Header = cell.Header;
        Cell = cell;
        Next = Header.FindNextToResize(cell);
        OldWidths = Header.Widths;
        KeptWidths = Header.KeepWidths();
        OldWidth = cell.Place.Width;
        SmallestDistance = cell.SmallestWidth - OldWidth;

        if (Next != null)
        {
            NextGrows = Next.Grows && !Header.HasGrowingBeside(cell, Next);
            OldNextWidth = Next.Place.Width;
            LargestDistance = OldNextWidth - Next.SmallestWidth;
        }
        else if (Header.HasGrowingBeside(cell, next: null))
        {
            // Stop where a growing column would begin to move the edges before
            SmallestDistance = Math.Max(SmallestDistance, -Header.HiddenWidth);
        }
    }

    /// <summary>Moves the edge, as far as the smallest widths allow.</summary>
    /// <param name="distance">Distance from the start in pixels, negative to the left.</param>
    public void MoveTo(int distance)
    {
        var change = Math.Clamp(distance, SmallestDistance, LargestDistance);
        var factor = Header.Scale.Factor;
        var widths = new Dictionary<object, TableColumnWidth>(KeptWidths)
        {
            [Cell.Column] = new((OldWidth + change) / factor, Grows: false),
        };

        if (Next != null)
        {
            var nextWidth = OldNextWidth - change;

            if (NextGrows)
            {
                nextWidth = Math.Min(nextWidth, Next.UsualWidth);
            }

            widths[Next.Column] = new TableColumnWidth(nextWidth / factor, NextGrows);
        }

        Header.Widths = widths;
    }

    /// <summary>Takes back the whole move.</summary>
    public void Undo() => Header.Widths = OldWidths;
}
