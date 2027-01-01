using System.Threading;
using ValveResourceFormat.UI.Base;

namespace ValveResourceFormat.UI.Text;

/// <summary>
/// Number of rows of each part of a <see cref="TextDocument"/> whose lines wrap.
/// A part counts as one row for each line until the first use or a job measures the part.
/// </summary>
/// <param name="columns">Largest number of cells in a row.</param>
internal sealed class WrappedLines(int columns)
{
    /// <summary>Number of lines in a part.</summary>
    private const int PartLength = 256;

    /// <summary>Largest number of entries in <see cref="LastParts"/>.</summary>
    private const int MostLastParts = 64;

    /// <summary>First row of each part. The last entry is the number of all rows.</summary>
    private readonly List<long> FirstRows = [0];

    /// <summary>Results of <see cref="GetRowsOfPart"/>, because each frame asks for the same few parts many times.</summary>
    private readonly Dictionary<int, int[]> LastParts = [];

    /// <summary>Number of lines of the document at the last <see cref="Update"/>.</summary>
    private int LineCount;

    private int PartCount => FirstRows.Count - 1;

    public LineWrapper Wrapper { get; } = new(columns);

    public long RowCount => FirstRows[^1];

    /// <summary>Number that changes when rows have moved.</summary>
    public int Version { get; private set; }

    /// <summary>Adds the lines that the document got since the last call.</summary>
    /// <returns>Whether there are new lines.</returns>
    public bool Update(TextDocument document)
    {
        if (LineCount == document.LineCount)
        {
            return false;
        }

        LineCount = document.LineCount;
        Version++;

        var lastPart = PartCount - 1;

        if (lastPart >= 0)
        {
            // The last part can have got more lines
            LastParts.Remove(lastPart);
            FirstRows.RemoveAt(PartCount);
        }

        for (var line = PartCount * PartLength; line < LineCount; line += PartLength)
        {
            FirstRows.Add(RowCount + Math.Min(LineCount - line, PartLength));
        }

        if (lastPart >= 0)
        {
            // Rows on the screen keep their numbers
            GetRowsOfPart(document, lastPart);
        }

        return true;
    }

    /// <summary>Gets the first row of a line.</summary>
    public long GetFirstRow(TextDocument document, int line)
    {
        var part = line / PartLength;
        var rowsOfPart = GetRowsOfPart(document, part);
        return FirstRows[part] + rowsOfPart[line - part * PartLength];
    }

    /// <summary>Finds the line of a row, and the index of the row in that line.</summary>
    public (int Line, int Index) FindLine(TextDocument document, long row)
    {
        var part = FirstRows.FindLast(row);
        ReadOnlySpan<int> rowsOfPart = GetRowsOfPart(document, part);

        var rowOfPart = (int)(row - FirstRows[part]);
        var line = rowsOfPart.FindLast(rowOfPart);
        return (part * PartLength + line, rowOfPart - rowsOfPart[line]);
    }

    /// <summary>Gets the first row of each line of a part, counted from the start of the part. The last entry is the number of rows.</summary>
    private int[] GetRowsOfPart(TextDocument document, int part)
    {
        if (LastParts.TryGetValue(part, out var rows))
        {
            return rows;
        }

        var start = part * PartLength;
        rows = new int[Math.Min(document.LineCount - start, PartLength) + 1];

        for (var i = 1; i < rows.Length; i++)
        {
            rows[i] = rows[i - 1] + Wrapper.CountRows(document.GetLine(start + i - 1));
        }

        if (LastParts.Count == MostLastParts)
        {
            LastParts.Clear();
        }

        LastParts.Add(part, rows);
        SetCounts(part, [rows[^1]]);
        return rows;
    }

    /// <summary>Whether a number of parts is the whole text.</summary>
    public bool CountsAll(int parts) => parts >= PartCount;

    /// <summary>Counts the rows of the next parts. Can be called on any thread, because nothing changes.</summary>
    /// <param name="document">Text that gets no more lines.</param>
    /// <param name="firstPart">Index of the first part to count.</param>
    /// <param name="length">Number of characters after which the method stops.</param>
    /// <param name="cancellationToken">Token that stops the work.</param>
    /// <returns>Number of rows of each part. Empty at the end of the text.</returns>
    public long[] CountRows(TextDocument document, int firstPart, long length, CancellationToken cancellationToken)
    {
        var counts = new List<long>();

        for (var part = firstPart; length > 0 && part * PartLength < document.LineCount; part++)
        {
            cancellationToken.ThrowIfCancellationRequested();

            var end = Math.Min((part + 1) * PartLength, document.LineCount);
            var rows = 0L;

            for (var i = part * PartLength; i < end; i++)
            {
                var line = document.GetLine(i);
                rows += Wrapper.CountRows(line);
                length -= line.Text.Length + 1;
            }

            counts.Add(rows);
        }

        return [.. counts];
    }

    /// <summary>Takes the number of rows of parts, and moves the parts below.</summary>
    /// <param name="firstPart">Index of the first counted part.</param>
    /// <param name="counts">Number of rows of each part.</param>
    public void SetCounts(int firstPart, ReadOnlySpan<long> counts)
    {
        var hasMoved = false;
        var added = 0L;

        for (var i = 0; i < counts.Length; i++)
        {
            var part = firstPart + i;
            var lastEnd = FirstRows[part + 1];
            FirstRows[part + 1] = FirstRows[part] + counts[i];
            added = FirstRows[part + 1] - lastEnd;
            hasMoved |= added != 0;
        }

        if (!hasMoved)
        {
            return;
        }

        Version++;

        for (var i = firstPart + counts.Length + 1; i < FirstRows.Count; i++)
        {
            FirstRows[i] += added;
        }
    }
}
