using ValveResourceFormat.UI.Base;
using ValveResourceFormat.UI.Syntax;

namespace ValveResourceFormat.UI.Text;

/// <summary>
/// Rows on the screen of a <see cref="TextDocument"/>, one for each line that no folded block hides.
/// Everything that needs the row of a line or the line of a row asks this class.
/// </summary>
internal sealed class DocumentRows(TextDocument document)
{
    /// <summary>Folded lines that show as the first one, outside of any other ones.</summary>
    /// <param name="Fold">Lines, of which the first one shows.</param>
    /// <param name="NextRow">Row of the first line behind.</param>
    /// <param name="HiddenRows">Number of rows that this block and all above hide.</param>
    private readonly record struct HiddenLines(TextFold Fold, int NextRow, int HiddenRows);

    /// <summary>Text with the lines. The owner can let go of the text, and has to set the same one before any other call.</summary>
    public TextDocument Document { get; set; } = document;

    /// <summary>Folded blocks by first line, also those inside of another one.</summary>
    private readonly SortedList<int, TextFold> Folded = [];

    /// <summary>Outermost blocks of <see cref="Folded"/>.</summary>
    private readonly List<HiddenLines> Hidden = [];

    /// <summary>Number that changes when rows have moved.</summary>
    public int Version { get; private set; }

    public int RowCount => Hidden.Count == 0 ? Document.LineCount : Document.LineCount - Hidden[^1].HiddenRows;

    /// <summary>Finds the row that shows a line. For a folded line, this is the row of the first line of the block.</summary>
    public int GetRow(int line)
    {
        var shownLine = GetFolded(line)?.Start ?? line;

        // The block of the line hides nothing above that line
        var above = FindHidden(shownLine - 1);
        return above < 0 ? shownLine : shownLine - Hidden[above].HiddenRows;
    }

    /// <summary>Finds the line that a row shows.</summary>
    public int GetLineAt(int row)
    {
        var above = Hidden.FindLast(row, static hidden => hidden.NextRow);
        return above < 0 ? row : row + Hidden[above].HiddenRows;
    }

    /// <summary>Gets the closest place in a row to a cell on the screen.</summary>
    /// <param name="row">Index of an existing row.</param>
    /// <param name="cell">Distance from the left end of the row in cells.</param>
    public TextPlace GetPlace(int row, double cell)
    {
        var line = GetLineAt(row);
        return new TextPlace(line, Document.GetLine(line).GetColumn(cell));
    }

    /// <summary>Finds the outermost folded block that contains a line, the first one included, or null.</summary>
    public TextFold? GetFolded(int line)
    {
        var index = FindHidden(line);
        return index >= 0 && Hidden[index].Fold.Contains(line) ? Hidden[index].Fold : null;
    }

    /// <summary>Finds the last entry of <see cref="Hidden"/> that starts at or above a line, or returns -1.</summary>
    private int FindHidden(int line) => Hidden.FindLast(line, static hidden => hidden.Fold.Start);

    /// <summary>Finds the closest line that is in no folded block.</summary>
    /// <param name="line">Line in a folded block.</param>
    /// <param name="isBelow">Whether to search below the line, or above.</param>
    /// <returns>Null without such a line.</returns>
    public int? FindUnfoldedLine(int line, bool isBelow)
    {
        while (GetFolded(line) is { } fold)
        {
            line = isBelow ? fold.End + 1 : fold.Start - 1;

            if (line < 0 || line == Document.LineCount)
            {
                return null;
            }
        }

        return line;
    }

    /// <summary>Whether a block is folded.</summary>
    public bool IsFolded(TextFold fold) => Folded.ContainsKey(fold.Start);

    /// <summary>Folds or opens a block. Blocks inside stay as they are.</summary>
    public void SetFolded(TextFold fold, bool isFolded)
    {
        var hasChanged = isFolded ? Folded.TryAdd(fold.Start, fold) : Folded.Remove(fold.Start);

        if (hasChanged)
        {
            UpdateHidden();
        }
    }

    /// <summary>Opens all folded blocks that contain a line, also as the first one.</summary>
    public void Reveal(int line)
    {
        var hasChanged = false;

        for (var i = Folded.Count - 1; i >= 0; i--)
        {
            if (Folded.GetValueAtIndex(i).Contains(line))
            {
                Folded.RemoveAt(i);
                hasChanged = true;
            }
        }

        if (hasChanged)
        {
            UpdateHidden();
        }
    }

    /// <summary>Updates <see cref="Hidden"/> after a change of <see cref="Folded"/>.</summary>
    private void UpdateHidden()
    {
        Version++;
        Hidden.Clear();
        var hiddenRows = 0;
        var lastEnd = -1;

        foreach (var fold in Folded.Values)
        {
            if (fold.Start <= lastEnd)
            {
                continue;
            }

            hiddenRows += fold.End - fold.Start;
            Hidden.Add(new HiddenLines(fold, fold.End + 1 - hiddenRows, hiddenRows));
            lastEnd = fold.End;
        }
    }
}
