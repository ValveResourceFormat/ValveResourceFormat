using System.Drawing;
using ValveResourceFormat.UI.Drawing;

namespace ValveResourceFormat.UI.Controls;

/// <summary>Marks of the blocks that can fold, in a column beside the line numbers of a text.</summary>
internal static class FoldMarks
{
    /// <summary>Width and height of a box in pixels at 100% scale.</summary>
    private const int BoxSize = 9;

    /// <summary>Space between the sign and the edge of a box in pixels at 100% scale.</summary>
    private const int BoxPadding = 2;

    /// <summary>Draws the box of a line that begins a block. A folded block has a plus, an open one a minus.</summary>
    /// <param name="painter">Painter of the control.</param>
    /// <param name="column">Part of the column beside the row.</param>
    /// <param name="isFolded">Whether the block is folded.</param>
    public static void DrawBox(Painter painter, Rectangle column, bool isFolded)
    {
        var theme = Theme.Current;

        // The sign is in the middle only when an odd number of its lines fits
        var width = painter.LineWidth;
        var wanted = Math.Min(painter.Scale.ToPixels(BoxSize), column.Height);
        var size = Math.Max(wanted - (wanted - width) % 2, width);
        var box = new Rectangle(column.X + (column.Width - size) / 2, column.Y + (column.Height - size) / 2, size, size);

        painter.Box(box, theme.AppSoft);
        painter.Border(box, theme.LineNumber);

        var sign = Rectangle.Inflate(box, -painter.Scale.ToPixels(BoxPadding), -painter.Scale.ToPixels(BoxPadding));
        var middle = (size - width) / 2;
        painter.Box(new Rectangle(sign.X, box.Y + middle, sign.Width, width), theme.Contrast);

        if (isFolded)
        {
            painter.Box(new Rectangle(box.X + middle, sign.Y, width, sign.Height), theme.Contrast);
        }
    }

    /// <summary>Draws the mark of a line that ends a block.</summary>
    /// <inheritdoc cref="DrawBox" path="/param"/>
    public static void DrawEnd(Painter painter, Rectangle column)
    {
        var left = column.X + (column.Width - painter.LineWidth) / 2;
        var line = Rectangle.FromLTRB(left, column.Bottom - painter.LineWidth, column.Right, column.Bottom);
        painter.Box(line, Theme.Current.LineNumber);
    }

    /// <summary>Draws a row of the bar beside a block.</summary>
    /// <param name="painter">Painter of the control.</param>
    /// <param name="column">Part of the column beside the row.</param>
    /// <param name="isStart">Whether the block begins in the row, where the bar begins in the middle.</param>
    public static void DrawBar(Painter painter, Rectangle column, bool isStart)
    {
        var width = painter.Scale.ToPixels(Theme.SmallSpacing);
        var left = column.X + (column.Width - width) / 2;
        var top = isStart ? column.Y + column.Height / 2 : column.Y;
        painter.Box(Rectangle.FromLTRB(left, top, left + width, column.Bottom), Theme.Current.FrameLine);
    }
}
