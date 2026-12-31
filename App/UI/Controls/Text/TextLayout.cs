using System.Drawing;
using ValveResourceFormat.UI.Syntax;
using ValveResourceFormat.UI.Text;

namespace ValveResourceFormat.UI.Controls;

/// <summary>Places of the rows, line numbers and characters of a <see cref="TextPanel"/> in the window.</summary>
internal sealed class TextLayout
{
    /// <summary>Rows of the text, with the folded blocks.</summary>
    public DocumentRows Rows { get; set; } = null!;

    /// <summary>Font size in pixels per em.</summary>
    public int FontSize { get; set; }

    /// <summary>Size of a character in pixels.</summary>
    public Size Cell { get; set; }

    /// <summary>Place of the line numbers and fold boxes in the last painted build, in pixels of the window.</summary>
    public Rectangle Numbers { get; set; }

    /// <summary>Place of the text in the last painted build, in pixels of the window.</summary>
    public Rectangle TextArea { get; set; }

    /// <summary>Width in pixels of the column for the boxes at the right end of <see cref="Numbers"/>.</summary>
    public int FoldColumnWidth { get; set; }

    /// <summary>Space in pixels between the left edge of <see cref="TextArea"/> and the text.</summary>
    public int TextSpace { get; set; }

    /// <summary>Distance in pixels that the last painted build has scrolled the text down.</summary>
    public long ShownTop { get; set; }

    /// <summary>Distance in pixels that the last painted build has scrolled the text to the right.</summary>
    public long ShownLeft { get; set; }

    /// <summary>Line numbers and text without the scrollbars.</summary>
    public Rectangle View => Rectangle.Union(Numbers, TextArea);

    /// <summary>Left edge of the first column in pixels of the window, before scrolling.</summary>
    private int TextLeft => TextArea.Left + TextSpace;

    /// <summary>Gets the left edge of a cell of the line in pixels of the window. Most cells of a long line are far outside.</summary>
    public long GetLeft(TextRow row, long cell) => TextLeft + row.ToScreen(cell) * Cell.Width - ShownLeft;

    /// <summary>Gets the frame around the text in a row of a folded block.</summary>
    /// <param name="row">Row with the first line of the block.</param>
    /// <param name="top">Upper edge of the row in pixels of the window.</param>
    public Rectangle GetFrame(TextRow row, int top)
    {
        var line = Rows.Document.GetLine(row.Line);
        var start = Math.Max(line.GetSpaceEnd(0), row.Start);
        var left = Math.Max(GetLeft(row, line.GetCell(start)), TextArea.Left - Cell.Width);
        var right = Math.Min(GetLeft(row, line.GetCell(row.End)), TextArea.Right + Cell.Width);
        return Rectangle.FromLTRB((int)left, top, (int)Math.Max(left, right), top + Cell.Height);
    }

    /// <summary>Finds the closest place to a position in the window.</summary>
    public TextPlace GetPlace(Point position)
    {
        var middleOfPixel = ShownLeft + position.X - TextLeft + 0.5;
        return Rows.GetPlace(GetRowIndex(position), middleOfPixel / Cell.Width);
    }

    /// <summary>Finds the block whose box is in the row at a position, or null beside the column.</summary>
    public TextFold? FindMark(Point position)
    {
        var isInColumn = position.X >= Numbers.Right - FoldColumnWidth && position.X < Numbers.Right;
        return isInColumn && FindRow(position) is { Start: 0 } row ? Rows.Document.GetFold(row.Line) : null;
    }

    /// <summary>Finds the folded block whose frame is at a position, or null.</summary>
    public TextFold? FindFrame(Point position)
    {
        if (position.X < TextLeft || FindRow(position) is not { } row || Rows.GetFolded(row.Line) is not { } fold)
        {
            return null;
        }

        return GetFrame(row, top: position.Y).Contains(position) ? fold : null;
    }

    /// <summary>Finds the row at a position, or null below the last row.</summary>
    private TextRow? FindRow(Point position)
    {
        var isBelow = ShownTop + position.Y - TextArea.Top >= Rows.RowCount * Cell.Height;
        return isBelow ? null : Rows.GetRowAt(GetRowIndex(position));
    }

    /// <summary>Finds the closest row to a position in the window.</summary>
    private long GetRowIndex(Point position)
    {
        var distance = Math.Max(ShownTop + position.Y - TextArea.Top, 0);
        return Math.Min(distance / Cell.Height, Rows.RowCount - 1);
    }
}
