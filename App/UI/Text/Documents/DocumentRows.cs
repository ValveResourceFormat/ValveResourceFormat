using System.Threading.Tasks;
using ValveResourceFormat.UI.Base;
using ValveResourceFormat.UI.Syntax;

namespace ValveResourceFormat.UI.Text;

/// <summary>
/// Rows on the screen of a <see cref="TextDocument"/>, with the folded blocks and the lines that wrap.
/// Everything that needs the row of a line or the line of a row asks this class.
/// </summary>
internal sealed class DocumentRows(TextDocument document)
{
    /// <summary>Number of characters up to which all rows are counted at once.</summary>
    private const int CountedAtOnce = 64 * 1024;

    /// <summary>Number of characters whose rows a job counts between two frames.</summary>
    private const int CountedByJob = 16 * 1024 * 1024;

    /// <summary>Folded lines that show as the first one, outside of any other ones.</summary>
    /// <param name="Fold">Lines, of which the first one shows.</param>
    /// <param name="NextRow">Row of the first line behind.</param>
    /// <param name="HiddenRows">Number of rows that this block and all above hide.</param>
    private readonly record struct HiddenLines(TextFold Fold, long NextRow, long HiddenRows);

    /// <summary>Text with the lines. The owner can let go of the text, and has to set the same one before any other call.</summary>
    public TextDocument Document { get; set; } = document;

    /// <summary>Folded blocks by first line, also those inside of another one.</summary>
    private readonly SortedList<int, TextFold> Folded = [];

    /// <summary>Outermost blocks of <see cref="Folded"/>, up to date after <see cref="UpdateHidden"/>.</summary>
    private readonly List<HiddenLines> Hidden = [];

    /// <summary>Value of <see cref="Version"/> at the last change of <see cref="Hidden"/>.</summary>
    private int HiddenVersion;

    /// <summary>Largest number of cells in a row, or null to show each line in one row.</summary>
    private int? Columns;

    /// <summary>Owner of <see cref="Counting"/>, or null to count the rows of a long text only where they show.</summary>
    private JobOwner? Jobs;

    /// <summary>Rows without the folded blocks, or null while a line is a row. Contains the lines that <see cref="Document"/> got since the last use.</summary>
    private WrappedLines? Wrapped
    {
        get
        {
            if (field == null && Document.WidestLine > Columns)
            {
                field = new WrappedLines(Columns.Value);
            }

            if (field != null && field.Update(Document))
            {
                CountRows(field);
            }

            return field;
        }
        set;
    }

    /// <summary>Job that counts the rows for the last width, or null.</summary>
    private Job? Counting;

    /// <summary>Number of changes of <see cref="Folded"/> and <see cref="Wrapped"/>.</summary>
    private int ChangeCount;

    /// <summary>Number that changes when rows have moved.</summary>
    public int Version => ChangeCount + (Wrapped?.Version ?? 0);

    public long RowCount
    {
        get
        {
            UpdateHidden();
            var rows = Wrapped?.RowCount ?? Document.LineCount;
            return Hidden.Count == 0 ? rows : rows - Hidden[^1].HiddenRows;
        }
    }

    /// <summary>Lets lines wrap that are wider than a row, also those that the text gets later. Call after each change of the width.</summary>
    /// <param name="columns">Number of cells in a row, or null to show each line in one row.</param>
    /// <param name="jobs">Owner of the work for a long text, or null.</param>
    public void Wrap(int? columns, JobOwner? jobs)
    {
        Jobs = jobs;

        if (columns == Columns)
        {
            return;
        }

        if (Wrapped != null)
        {
            // Goes on from the last number, so that no version comes twice
            ChangeCount = Version + 1;
            StopCounting();
            Wrapped = null;
        }

        Columns = columns;
    }

    /// <summary>Stops the background work before another text shows.</summary>
    public void StopCounting() => Counting?.Cancel();

    /// <summary>Counts the rows of the first lines at once, and the others in a job.</summary>
    private void CountRows(WrappedLines wrapped)
    {
        // A job of a shorter text would count too few rows
        StopCounting();
        var counts = wrapped.CountRows(Document, firstPart: 0, CountedAtOnce, default);
        wrapped.SetCounts(firstPart: 0, counts);

        if (Jobs != null && !wrapped.CountsAll(counts.Length))
        {
            var document = Document.Copy();
            Counting = Jobs.Start("Wrap lines", job => CountRowsAsync(wrapped, document, counts.Length, job));
        }
    }

    private static async Task CountRowsAsync(WrappedLines wrapped, TextDocument document, int firstPart, Job job)
    {
        while (!wrapped.CountsAll(firstPart))
        {
            var start = firstPart;
            var counts = await job.Run(() => wrapped.CountRows(document, start, CountedByJob, job.Token));
            wrapped.SetCounts(start, counts);
            firstPart += counts.Length;
        }
    }

    /// <summary>Finds the row that shows a place. In folded lines, this is the row of the line that shows.</summary>
    public long GetRow(TextPlace place)
    {
        var line = GetFolded(place.Line)?.Start ?? place.Line;

        if (line != place.Line)
        {
            place = new TextPlace(line, 0);
        }

        // The block of the line hides nothing above that line
        var above = FindHidden(line - 1);
        var hiddenRows = above < 0 ? 0 : Hidden[above].HiddenRows;

        if (Wrapped == null)
        {
            return line - hiddenRows;
        }

        var (_, row) = Wrapped.Wrapper.FindRow(Document.GetLine(line), place);
        return Wrapped.GetFirstRow(Document, line) + row - hiddenRows;
    }

    /// <summary>Finds the text of a row.</summary>
    public TextRow GetRowAt(long row)
    {
        while (true)
        {
            UpdateHidden();
            var above = Hidden.FindLast(row, static hidden => hidden.NextRow);
            var hiddenRow = above < 0 ? row : row + Hidden[above].HiddenRows;

            if (Wrapped == null)
            {
                return GetWholeLine((int)hiddenRow);
            }

            var version = Wrapped.Version;
            var (line, index) = Wrapped.FindLine(Document, hiddenRow);

            // Finding the line can have counted rows that move the folded blocks
            if (Hidden.Count == 0 || Wrapped.Version == version)
            {
                return Wrapped.Wrapper.GetRow(Document.GetLine(line), line, index);
            }
        }
    }

    /// <summary>Gets the row below another one, or null below the last one.</summary>
    public TextRow? GetNextRow(TextRow row)
    {
        var line = Document.GetLine(row.Line);

        if (row.End < line.Text.Length)
        {
            return Wrapped!.Wrapper.GetNextRow(line, row);
        }

        var next = GetFolded(row.Line) is { } fold ? fold.End + 1 : row.Line + 1;

        if (next == Document.LineCount)
        {
            return null;
        }

        return Wrapped == null ? GetWholeLine(next) : Wrapped.Wrapper.GetRow(Document.GetLine(next), next, 0);
    }

    private TextRow GetWholeLine(int line) => new(line, 0, Document.GetLine(line).Text.Length);

    /// <summary>Gets the closest place in a row to a cell on the screen.</summary>
    /// <param name="row">Index of an existing row.</param>
    /// <param name="cell">Distance from the left end of the row in cells.</param>
    public TextPlace GetPlace(long row, double cell)
    {
        var shown = GetRowAt(row);
        var line = Document.GetLine(shown.Line);
        var column = Math.Max(line.GetColumn(shown.ToLine(cell)), shown.Start);

        if (column >= shown.End && shown.End < line.Text.Length)
        {
            // The end of the row is already in the next one
            column = line.GetPreviousColumn(shown.End);
        }

        return new TextPlace(shown.Line, column);
    }

    /// <summary>Gets the cell of a place, counted from the left end of the row that shows the place.</summary>
    public long GetCell(TextPlace place)
    {
        var line = Document.GetLine(place.Line);
        var cell = line.GetCell(place.Column);
        return Wrapped == null ? cell : Wrapped.Wrapper.FindRow(line, place).Row.ToScreen(cell);
    }

    /// <summary>Finds the outermost folded block that contains a line, the first one included, or null.</summary>
    public TextFold? GetFolded(int line)
    {
        UpdateHidden();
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
            ChangeCount++;
        }
    }

    /// <summary>Opens all folded blocks that contain a line, also as the first one.</summary>
    public void Reveal(int line)
    {
        for (var i = Folded.Count - 1; i >= 0; i--)
        {
            if (Folded.GetValueAtIndex(i).Contains(line))
            {
                Folded.RemoveAt(i);
                ChangeCount++;
            }
        }
    }

    /// <summary>Updates <see cref="Hidden"/> after rows have moved.</summary>
    private void UpdateHidden()
    {
        // Counting the rows of a block can move those below
        while (HiddenVersion != Version)
        {
            HiddenVersion = Version;
            Hidden.Clear();
            var hiddenRows = 0L;
            var lastEnd = -1;

            foreach (var fold in Folded.Values)
            {
                if (fold.Start <= lastEnd)
                {
                    continue;
                }

                var next = GetUnfoldedRow(fold.End + 1);
                hiddenRows += next - GetUnfoldedRow(fold.Start + 1);
                Hidden.Add(new HiddenLines(fold, next - hiddenRows, hiddenRows));
                lastEnd = fold.End;
            }
        }
    }

    /// <summary>Gets the first row of a line while nothing is folded.</summary>
    private long GetUnfoldedRow(int line)
    {
        if (Wrapped == null)
        {
            return line;
        }

        return line == Document.LineCount ? Wrapped.RowCount : Wrapped.GetFirstRow(Document, line);
    }
}
