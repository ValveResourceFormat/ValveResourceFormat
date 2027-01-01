namespace ValveResourceFormat.UI.Controls;

/// <summary>Selected rows of a list, as a flag for each row while several are selected.</summary>
internal sealed class RowSelection
{
    /// <summary>Whether each row is selected. Outdated while <see cref="Count"/> is 0 or 1.</summary>
    private bool[] Flags = [];

    /// <summary>Number of selected rows.</summary>
    public int Count { get; private set; }

    /// <summary>Index of the only selected row, or -1 for none and for several.</summary>
    public int Only { get; private set; } = -1;

    /// <summary>Index of the first selected row, or -1 for none.</summary>
    public int First => Count > 1 ? Array.IndexOf(Flags, true) : Only;

    public bool Contains(int row) => Count > 1 ? Flags[row] : row == Only;

    /// <summary>Selects one row, or none with -1.</summary>
    public void Select(int row)
    {
        Only = row;
        Count = row < 0 ? 0 : 1;
    }

    /// <summary>Selects any number of rows.</summary>
    /// <param name="flags">Whether each row of the list is selected. Nobody else changes the array afterwards.</param>
    public void Select(bool[] flags)
    {
        Flags = flags;
        UpdateCount();
    }

    /// <summary>Selects adjacent rows.</summary>
    /// <param name="first">Index of the first row.</param>
    /// <param name="count">Number of rows, which can be 0.</param>
    /// <param name="rowCount">Number of rows in the list.</param>
    /// <param name="keepsOthers">Whether the rows that are selected already stay selected.</param>
    public void SelectRange(int first, int count, int rowCount, bool keepsOthers)
    {
        UpdateFlags(rowCount, keepsOthers);
        Flags.AsSpan(first, count).Fill(true);
        UpdateCount();
    }

    /// <summary>Selects only the same part of several adjacent lines.</summary>
    /// <param name="first">Index of the first row.</param>
    /// <param name="count">Number of rows in each line. The last line can have less.</param>
    /// <param name="lineCount">Number of lines, which can be 0.</param>
    /// <param name="rowsPerLine">Distance between the first rows of two lines.</param>
    /// <param name="rowCount">Number of rows in the list.</param>
    public void SelectBlock(int first, int count, int lineCount, int rowsPerLine, int rowCount)
    {
        UpdateFlags(rowCount, keepsSelected: false);

        for (var line = 0; line < lineCount; line++)
        {
            var start = first + line * rowsPerLine;
            Flags.AsSpan(start, Math.Min(count, rowCount - start)).Fill(true);
        }

        UpdateCount();
    }

    /// <summary>Adds a row to the selection, or removes the row.</summary>
    /// <param name="row">Index of the row.</param>
    /// <param name="rowCount">Number of rows in the list.</param>
    public void Toggle(int row, int rowCount)
    {
        UpdateFlags(rowCount, keepsSelected: true);
        Flags[row] = !Flags[row];
        UpdateCount();
    }

    /// <summary>Keeps the same items selected after the list was sorted or filled again.</summary>
    /// <param name="oldRows">Index that each row had before, or -1 for a new one.</param>
    public void Rearrange(int[] oldRows)
    {
        if (Count == 0)
        {
            return;
        }

        if (Count == 1)
        {
            Select(Array.IndexOf(oldRows, Only));
            return;
        }

        var flags = new bool[oldRows.Length];

        for (var row = 0; row < flags.Length; row++)
        {
            var oldRow = oldRows[row];
            flags[row] = oldRow >= 0 && Flags[oldRow];
        }

        Select(flags);
    }

    /// <summary>Makes <see cref="Flags"/> valid for a change, also with less than two selected rows.</summary>
    private void UpdateFlags(int rowCount, bool keepsSelected)
    {
        if (keepsSelected && Count > 1)
        {
            return;
        }

        if (Flags.Length == rowCount)
        {
            Array.Clear(Flags);
        }
        else
        {
            Flags = new bool[rowCount];
        }

        if (keepsSelected && Only >= 0)
        {
            Flags[Only] = true;
        }
    }

    private void UpdateCount()
    {
        Count = Flags.AsSpan().Count(true);
        Only = Count == 1 ? Array.IndexOf(Flags, true) : -1;
    }
}
