using System.Text;

namespace ValveResourceFormat.UI.Text;

/// <summary>
/// Divides a line into rows. A row ends behind a space, dash or slash, or inside of a word that is longer than the row.
/// A very long line is divided at fixed cells, so that any row is found without reading the ones before.
/// </summary>
/// <param name="columns">Largest number of cells in a row. A space at the end can take one more.</param>
internal readonly struct LineWrapper(int columns)
{
    /// <summary>Number of characters up to which a line is divided between words.</summary>
    private const int LongestByWord = 1024;

    /// <summary>Counts the rows of a line, which are at least one.</summary>
    public int CountRows(DocumentLine line)
    {
        if (FitsInRow(line.Text))
        {
            return 1;
        }

        if (line.Text.Length > LongestByWord)
        {
            // The last character can reach over the end of the last row
            var lastCell = line.GetCell(line.GetPreviousColumn(line.Text.Length));
            return GetFixedIndex(lastCell, GetIndentation(line.Text)) + 1;
        }

        var row = GetFirstRow(line, lineIndex: 0);
        var count = 1;

        while (row.End < line.Text.Length)
        {
            row = GetNextRow(line, row);
            count++;
        }

        return count;
    }

    /// <summary>Whether a line surely fits into one row, which most lines do. Reads only the tabs before the text by character.</summary>
    private bool FitsInRow(ReadOnlySpan<char> text)
    {
        if ((long)text.Length * CharacterCells.TabWidth <= columns)
        {
            return true;
        }

        var tabs = text.IndexOfAnyExcept('\t');

        if (tabs < 0 || (long)tabs * CharacterCells.TabWidth + text.Length - tabs > columns)
        {
            return false;
        }

        return !text[tabs..].ContainsAnyExceptInRange(' ', '~');
    }

    /// <summary>Gets the row that contains a column. The end of a row belongs to the next one.</summary>
    /// <param name="line">Line to divide.</param>
    /// <param name="place">Place in the line.</param>
    /// <returns>Row, and the index among the rows of the line.</returns>
    public (TextRow Row, int Index) FindRow(DocumentLine line, TextPlace place)
    {
        if (line.Text.Length > LongestByWord)
        {
            var index = GetFixedIndex(line.GetCell(place.Column), GetIndentation(line.Text));

            // The end of the line can be at the end of a full row
            index = Math.Min(index, CountRows(line) - 1);
            return (GetRow(line, place.Line, index), index);
        }

        var row = GetFirstRow(line, place.Line);
        var count = 0;

        while (row.End <= place.Column && row.End < line.Text.Length)
        {
            row = GetNextRow(line, row);
            count++;
        }

        return (row, count);
    }

    /// <summary>Gets a row of a line.</summary>
    /// <param name="line">Line to divide.</param>
    /// <param name="lineIndex">Index of the line in the document.</param>
    /// <param name="index">Index among the rows of the line.</param>
    public TextRow GetRow(DocumentLine line, int lineIndex, int index)
    {
        if (line.Text.Length > LongestByWord)
        {
            return GetFixedRow(line, lineIndex, index);
        }

        var row = GetFirstRow(line, lineIndex);

        for (var i = 0; i < index; i++)
        {
            row = GetNextRow(line, row);
        }

        return row;
    }

    /// <summary>Gets the first row of a line that is divided between words.</summary>
    private TextRow GetFirstRow(DocumentLine line, int lineIndex) => new(lineIndex, 0, FindEnd(line, column: 0, cell: 0, columns));

    /// <summary>Gets the row below another one of the same line, which must not be the last one.</summary>
    public TextRow GetNextRow(DocumentLine line, TextRow row)
    {
        var indentation = GetIndentation(line.Text);

        if (line.Text.Length > LongestByWord)
        {
            return GetFixedRow(line, row.Line, GetFixedIndex(row.FirstCell, indentation) + 1);
        }

        var cell = line.GetCell(row.End);
        return new TextRow(row.Line, row.End, FindEnd(line, row.End, cell, columns - indentation), cell, indentation);
    }

    /// <summary>Finds the end of a row that begins at a column.</summary>
    /// <param name="line">Line to divide.</param>
    /// <param name="column">First column of the row.</param>
    /// <param name="cell">Cell of that column.</param>
    /// <param name="width">Largest number of cells in the row.</param>
    private static int FindEnd(DocumentLine line, int column, long cell, int width)
    {
        var text = line.Text;
        var reader = new LineReader(text, column, cell);

        while (reader.MoveNext())
        {
            var isFull = reader.EndCell - cell > width && reader.Column > column;

            if (!isFull)
            {
                continue;
            }

            // One space between words can take the cell of the caret
            if (reader.Character[0] == ' ' && reader.Column + 1 < text.Length)
            {
                return reader.Column + 1;
            }

            if (char.IsWhiteSpace(reader.Character[0]))
            {
                return reader.Column;
            }

            // A row of only the indentation helps nothing
            var firstText = column + Math.Max(text[column..].IndexOfAnyExcept(' ', '\t'), 0);

            for (var end = reader.Column; end > firstText; end--)
            {
                Rune.DecodeFromUtf16(text[end..], out var next, out _);

                // A mark belongs to the character before
                if (!CharacterCells.IsMark(next) && LineBreaks.IsAllowed(text, end))
                {
                    return end;
                }
            }

            return reader.Column;
        }

        return text.Length;
    }

    /// <summary>Counts the cells of the spaces and tabs before the text. Without them, rows of a deeply indented line would have no space for text.</summary>
    private int GetIndentation(ReadOnlySpan<char> text)
    {
        var cells = 0L;

        for (var i = 0; i < text.Length && text[i] is ' ' or '\t'; i++)
        {
            cells += CharacterCells.GetCount(text.Slice(i, 1), cells);

            if (cells > columns / 2)
            {
                return 0;
            }
        }

        return (int)cells;
    }

    /// <summary>Gets a row of a very long line.</summary>
    private TextRow GetFixedRow(DocumentLine line, int lineIndex, int index)
    {
        var indentation = GetIndentation(line.Text);
        var (start, startCell) = FindCharacter(line, GetFixedCell(index, indentation));
        var (end, _) = FindCharacter(line, GetFixedCell(index + 1, indentation));
        return new TextRow(lineIndex, start, end, startCell, index == 0 ? 0 : indentation);
    }

    /// <summary>Finds the first character that begins at or behind a cell.</summary>
    private static (int Column, long Cell) FindCharacter(DocumentLine line, long cell)
    {
        var reader = line.ReadFromCell(cell);

        while (reader.MoveNext() && reader.Cell < cell)
        {
            // The reader can start earlier
        }

        return (reader.Column, reader.Cell);
    }

    /// <summary>Gets the first cell of a row of a very long line.</summary>
    private long GetFixedCell(int row, int indentation) => row == 0 ? 0 : columns + (row - 1L) * (columns - indentation);

    /// <summary>Gets the index of the row with a cell of a very long line.</summary>
    private int GetFixedIndex(long cell, int indentation) => cell < columns ? 0 : (int)((cell - columns) / (columns - indentation)) + 1;
}
