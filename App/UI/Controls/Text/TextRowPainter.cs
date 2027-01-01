using System.Drawing;
using System.Globalization;
using ValveResourceFormat.UI.Drawing;
using ValveResourceFormat.UI.Syntax;
using ValveResourceFormat.UI.Text;

namespace ValveResourceFormat.UI.Controls;

/// <summary>Paints the visible rows of a <see cref="TextPanel"/> with their line numbers.</summary>
/// <param name="painter">Painter of the control.</param>
/// <param name="layout">Places of the rows.</param>
/// <param name="selection">Selection and caret.</param>
/// <param name="brackets">Brackets that belong to the caret.</param>
/// <param name="showsCaret">Whether the blinking caret shows in this frame.</param>
internal readonly ref struct TextRowPainter(Painter painter, TextLayout layout, TextSelection selection, MatchingBrackets brackets, bool showsCaret)
{
    private readonly DocumentRows Rows = layout.Rows;
    private readonly TextDocument Document = layout.Rows.Document;
    private readonly Rectangle Numbers = layout.Numbers;
    private readonly Rectangle TextArea = layout.TextArea;
    private readonly Size Cell = layout.Cell;

    /// <summary>Paints all visible rows, and leaves the clip of the painter changed.</summary>
    /// <param name="clip">Visible part of the control in pixels of the window.</param>
    public void Draw(Rectangle clip)
    {
        var viewClip = Rectangle.Intersect(clip, layout.View);
        var textClip = Rectangle.Intersect(clip, TextArea);
        var block = selection.HasSelection ? null : Document.GetFoldAround(selection.Caret.Line);
        var top = TextArea.Top - (int)(layout.ShownTop % Cell.Height);
        var row = (int)Math.Min(layout.ShownTop / Cell.Height, Rows.RowCount - 1);

        while (row < Rows.RowCount && top < TextArea.Bottom)
        {
            var line = Rows.GetLineAt(row);

            painter.ReplaceClip(viewClip);
            DrawNumber(line + 1, top);
            DrawMarks(line, top, block);

            painter.ReplaceClip(textClip);
            DrawLine(line, top);

            row++;
            top += Cell.Height;
        }
    }

    /// <summary>Draws a line number, which ends at the column for the boxes.</summary>
    private void DrawNumber(int number, int top)
    {
        Span<char> digits = stackalloc char[10];
        number.TryFormat(digits, out var length, provider: CultureInfo.InvariantCulture);
        var left = Numbers.Right - layout.FoldColumnWidth - length * Cell.Width;
        painter.CodeText(new Point(left, top), digits[..length], Cell.Width, layout.FontSize, new TextStyle(Theme.Current.LineNumber));
    }

    /// <summary>Draws the box or end of a block beside a line, and the bar beside the block of the caret.</summary>
    private void DrawMarks(int lineIndex, int top, TextFold? block)
    {
        var column = new Rectangle(Numbers.Right - layout.FoldColumnWidth, top, layout.FoldColumnWidth, Cell.Height);

        if (block is { } around && around.Contains(lineIndex))
        {
            FoldMarks.DrawBar(painter, column, isStart: lineIndex == around.Start);
        }

        if (Document.GetFold(lineIndex) is { } fold)
        {
            FoldMarks.DrawBox(painter, column, Rows.IsFolded(fold));
        }
        else if (Document.GetFoldAround(lineIndex) is { } ending && ending.End == lineIndex)
        {
            FoldMarks.DrawEnd(painter, column);
        }
    }

    /// <summary>Draws the visible part of a line, with selection and caret.</summary>
    private void DrawLine(int lineIndex, int top)
    {
        var theme = Theme.Current;
        var line = Document.GetLine(lineIndex);
        var hasCaret = lineIndex == selection.Caret.Line;
        var (selectionStart, selectionEnd) = GetSelectedColumns(lineIndex, line);

        if (!selection.HasSelection && hasCaret)
        {
            painter.Box(TextArea with { Y = top, Height = Cell.Height }, theme.CurrentLine);
        }

        if (selectionStart < selectionEnd)
        {
            // The line break is a cell behind the text
            var hasBreak = selectionEnd > line.Text.Length;
            var endCell = hasBreak ? line.GetCell(line.Text.Length) + 1 : line.GetCell(selectionEnd);
            var left = Math.Max(layout.GetLeft(line.GetCell(selectionStart)), TextArea.Left);
            var right = Math.Min(layout.GetLeft(endCell), TextArea.Right);
            painter.Box(Rectangle.FromLTRB((int)left, top, (int)Math.Max(left, right), top + Cell.Height), theme.SelectionFill);
        }

        DrawBrackets(lineIndex, line, top, brackets.First, Theme.FirstBrackets);
        DrawBrackets(lineIndex, line, top, brackets.Second, Theme.SecondBrackets);

        var isFolded = Rows.GetFolded(lineIndex) != null;
        DrawText(line, top, isFolded, selectionStart, selectionEnd);

        if (isFolded)
        {
            painter.Border(layout.GetFrame(lineIndex, top), theme.FrameLine);
        }

        if (showsCaret && hasCaret)
        {
            var left = layout.GetLeft(line.GetCell(selection.Caret.Column));

            if (left >= TextArea.Left && left < TextArea.Right)
            {
                painter.Box(new Rectangle((int)left, top, painter.LineWidth, Cell.Height), theme.Caret);
            }
        }
    }

    /// <summary>Draws the visible characters of a line.</summary>
    private void DrawText(DocumentLine line, int top, bool isFolded, int selectionStart, int selectionEnd)
    {
        var theme = Theme.Current;

        // Scrolled text also shows in the space at the left
        var firstCell = Math.Max(layout.ShownLeft - layout.TextSpace, 0) / Cell.Width;
        var reader = line.ReadFromCell(firstCell);
        var tokens = line.ReadTokens(reader.EndColumn);
        var selectedStyle = new TextStyle(Theme.SelectedText);
        var foldedStyle = new TextStyle(theme.LineNumber);

        while (reader.MoveNext())
        {
            var left = layout.GetLeft(reader.Cell);

            if (left >= TextArea.Right)
            {
                break;
            }

            if (layout.GetLeft(reader.EndCell) <= TextArea.Left)
            {
                continue;
            }

            var style = isFolded ? foldedStyle : theme.Syntax[tokens.GetKind(reader.Column)];

            if (reader.Column >= selectionStart && reader.Column < selectionEnd)
            {
                style = selectedStyle;
            }

            var width = (int)(reader.EndCell - reader.Cell) * Cell.Width;

            if (style.Background is { } background)
            {
                painter.Box(new Rectangle((int)left, top, width, Cell.Height), background);
            }

            painter.CodeCharacter(new Point((int)left, top), reader.Character, width, layout.FontSize, style);
        }
    }

    /// <summary>Draws the background of a pair of brackets, as far as they are in a line.</summary>
    private void DrawBrackets(int lineIndex, DocumentLine line, int top, (TextPlace Opener, TextPlace Closer)? pair, Color color)
    {
        if (pair is { } places)
        {
            DrawBracket(lineIndex, line, top, places.Opener, color);
            DrawBracket(lineIndex, line, top, places.Closer, color);
        }
    }

    private void DrawBracket(int lineIndex, DocumentLine line, int top, TextPlace place, Color color)
    {
        if (place.Line != lineIndex)
        {
            return;
        }

        var left = layout.GetLeft(line.GetCell(place.Column));

        // Most brackets of a long line are far outside
        if (left > TextArea.Left - Cell.Width && left < TextArea.Right)
        {
            painter.Box(new Rectangle((int)left, top, Cell.Width, Cell.Height), color);
        }
    }

    /// <summary>Gets the selected columns of a line. The end is behind the text when the line break is selected too.</summary>
    private (int Start, int End) GetSelectedColumns(int lineIndex, DocumentLine line)
    {
        var start = selection.Start;
        var end = selection.End;

        if (!selection.HasSelection || lineIndex < start.Line || lineIndex > end.Line)
        {
            return default;
        }

        var startColumn = lineIndex == start.Line ? start.Column : 0;
        var endColumn = lineIndex == end.Line ? end.Column : line.Text.Length + 1;
        return (startColumn, endColumn);
    }
}
