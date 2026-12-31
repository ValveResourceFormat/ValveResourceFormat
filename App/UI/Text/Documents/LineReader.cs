using System.Globalization;

namespace ValveResourceFormat.UI.Text;

/// <summary>Goes over the characters of a line with their cells. A character includes all marks and emoji parts.</summary>
/// <param name="line">Whole line without the line break.</param>
/// <param name="column">Index of the first character.</param>
/// <param name="cell">Index of the first cell of that character.</param>
internal ref struct LineReader(ReadOnlySpan<char> line, int column, long cell)
{
    /// <summary>Length after which a character with countless marks is split.</summary>
    private const int LongestCharacter = 64;

    private readonly ReadOnlySpan<char> Line = line;

    /// <summary>Index of the current character in the line.</summary>
    public int Column { get; private set; } = column;

    /// <summary>Index behind the current character.</summary>
    public int EndColumn { get; private set; } = column;

    /// <summary>First cell of the current character.</summary>
    public long Cell { get; private set; } = cell;

    /// <summary>Cell behind the current character.</summary>
    public long EndCell { get; private set; } = cell;

    public readonly ReadOnlySpan<char> Character => Line[Column..EndColumn];

    /// <summary>Goes to the next character, or behind the last one.</summary>
    /// <returns>False behind the last character.</returns>
    public bool MoveNext()
    {
        Column = EndColumn;
        Cell = EndCell;

        if (Column == Line.Length)
        {
            return false;
        }

        var rest = Line[Column..];
        var isPlain = char.IsAscii(rest[0]) && (rest.Length == 1 || char.IsAscii(rest[1]));

        EndColumn += isPlain ? 1 : StringInfo.GetNextTextElementLength(rest[..Math.Min(rest.Length, LongestCharacter)]);
        EndCell += CharacterCells.GetCount(Character, Cell);
        return true;
    }
}
