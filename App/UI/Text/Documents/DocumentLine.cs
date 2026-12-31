using System.Text;
using ValveResourceFormat.UI.Syntax;

namespace ValveResourceFormat.UI.Text;

/// <summary>Line of a <see cref="TextDocument"/>. Finding a place takes the same time in a short and a very long line.</summary>
/// <param name="Block">Block that contains the line.</param>
/// <param name="Index">Index of the line in the block.</param>
internal readonly record struct DocumentLine(TextBlock Block, int Index)
{
    /// <summary>Number of characters after which the search for the end of a word stops.</summary>
    private const int LongestWord = 10_000;

    /// <summary>Text without the line break.</summary>
    public ReadOnlySpan<char> Text => Block.GetLine(Index);

    /// <summary>Reads the characters from a cell on. Can start up to one <see cref="LinePart"/> earlier.</summary>
    public LineReader ReadFromCell(long cell) => Block.ReadFromCell(Index, cell);

    /// <summary>Reads the kinds of the characters from a column on.</summary>
    public TokenReader ReadTokens(int column) => Block.ReadTokens(Index, column);

    /// <summary>Gets the first cell of the character at a column, or the cell behind the last character.</summary>
    public long GetCell(int column)
    {
        var reader = Block.ReadFromColumn(Index, column);

        while (reader.EndColumn < column)
        {
            reader.MoveNext();
        }

        // Inside of a character, the start counts
        return reader.EndColumn == column ? reader.EndCell : reader.Cell;
    }

    /// <summary>Gets the column between two characters that is closest to a place.</summary>
    /// <param name="cell">Distance from the start of the line in cells.</param>
    public int GetColumn(double cell)
    {
        var reader = ReadFromCell((long)Math.Max(cell, 0));

        while (reader.MoveNext())
        {
            if (cell < (reader.Cell + reader.EndCell) / 2.0)
            {
                break;
            }
        }

        return reader.Column;
    }

    /// <summary>Gets the end of the character at a column.</summary>
    public int GetNextColumn(int column)
    {
        var reader = new LineReader(Text, column, 0);
        reader.MoveNext();
        return reader.EndColumn;
    }

    /// <summary>Gets the start of the character before a column.</summary>
    public int GetPreviousColumn(int column)
    {
        var reader = Block.ReadFromColumn(Index, column - 1);

        while (reader.EndColumn < column)
        {
            reader.MoveNext();
        }

        return reader.Column;
    }

    /// <summary>Gets the end of the word that touches a column at the left side of the word or inside. Without such a word, returns the column.</summary>
    public int GetWordEnd(int column)
    {
        var rest = Text[column..];
        rest = rest[..Math.Min(rest.Length, LongestWord)];
        var length = 0;

        foreach (var character in rest.EnumerateRunes())
        {
            var isMark = length > 0 && CharacterCells.IsMark(character);

            if (!IsInWord(character) && !isMark)
            {
                break;
            }

            length += character.Utf16SequenceLength;
        }

        return column + length;
    }

    /// <summary>Gets the start of the word that touches a column at the right side of the word or inside. Without such a word, returns the column.</summary>
    public int GetWordStart(int column)
    {
        var text = Text;
        var start = column;
        var position = column;
        var lowest = Math.Max(column - LongestWord, 0);

        while (position > lowest)
        {
            Rune.DecodeLastFromUtf16(text[..position], out var character, out var length);
            position -= length;

            if (IsInWord(character))
            {
                start = position;
            }
            else if (!CharacterCells.IsMark(character))
            {
                break;
            }
        }

        return start;
    }

    private static bool IsInWord(Rune character) => Rune.IsLetterOrDigit(character) || character.Value == '_';

    /// <summary>Gets the end of the spaces and tabs at a column.</summary>
    public int GetSpaceEnd(int column)
    {
        var length = Text[column..].IndexOfAnyExcept(' ', '\t');
        return length < 0 ? Text.Length : column + length;
    }

    /// <summary>Gets the start of the spaces and tabs before a column.</summary>
    public int GetSpaceStart(int column) => Text[..column].LastIndexOfAnyExcept(' ', '\t') + 1;
}
