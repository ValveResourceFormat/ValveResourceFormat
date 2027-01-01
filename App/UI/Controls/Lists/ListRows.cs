using System.Drawing;
using System.Globalization;
using System.Runtime.CompilerServices;
using ValveResourceFormat.UI.Drawing;

namespace ValveResourceFormat.UI.Controls;

/// <summary>Rows of a list, which are read by index, with the selected ones and the focused one. Owned by the view that shows the list. UI thread only.</summary>
public abstract class ListRows
{
    private readonly RowSelection Selection = new();

    /// <summary>Index of the row where the next range begins, or -1 for none.</summary>
    private int RangeStart = -1;

    internal abstract int Count { get; }

    /// <summary>Number of cells in each row.</summary>
    internal virtual int ColumnCount => 1;

    /// <summary>Whether several rows can be selected, with Ctrl, Shift or a rectangle.</summary>
    internal virtual bool SelectsSeveral => false;

    /// <summary>Whether Ctrl+Space selects the focused row, or takes the row out of the selection.</summary>
    internal virtual bool TogglesRows => false;

    /// <summary>Whether no row can be selected, and keys only move the focus.</summary>
    internal virtual bool SelectsNone => false;

    /// <summary>Whether Enter selects and opens the focused row.</summary>
    internal virtual bool OpensRows => true;

    /// <summary>Whether the rows show values to read and copy, with the focus on one cell.</summary>
    internal virtual bool IsForReading => false;

    /// <summary>Index of the cell with the focus in the focused row. Counts only with <see cref="IsForReading"/>.</summary>
    internal int FocusedColumn { get; set; }

    /// <summary>Index of the only selected row, or -1 for none and for several.</summary>
    internal int Selected => Selection.Only;

    /// <summary>Index of the topmost selected row, or -1 for none.</summary>
    internal int FirstSelected => Selection.First;

    /// <summary>Number of selected rows.</summary>
    internal int SelectedCount => Selection.Count;

    /// <summary>Index of the row where keys start, or -1 for none. Can be another one than <see cref="Selected"/>.</summary>
    internal int Focused { get; private set; } = -1;

    /// <summary>Places of all lists that show the rows, with <see cref="MainPlace"/> first.</summary>
    private protected List<ListPlace> Places { get; } = [new ListPlace()];

    /// <summary>Place of a list that the view gives no other one. Only one list at a time can use a place.</summary>
    internal ListPlace MainPlace => Places[0];

    /// <summary>Adds the place of one more list, which shows the same rows and selection but scrolls on its own. Lasts as long as the rows.</summary>
    protected ListPlace AddPlace()
    {
        var place = new ListPlace();
        Places.Add(place);
        return place;
    }

    /// <summary>Whether the user has neither scrolled a list nor used a row. New rows then show at the start.</summary>
    private protected bool IsAtStart(ListPlace place) => place.TopRow == 0 && SelectedCount == 0 && !place.IsTouched;

    /// <summary>Text that shows when there are no rows, or null for none.</summary>
    public virtual string? EmptyText => null;

    /// <summary>Whether a row can be selected. False for a header between the rows.</summary>
    internal virtual bool CanSelect(int row) => true;

    /// <summary>Appends the text of a cell without creating a string.</summary>
    internal abstract void AppendText(int row, int column, ref DefaultInterpolatedStringHandler text);

    /// <summary>Gets the icon before the text of the first cell, or null for none.</summary>
    internal virtual Icon? GetIcon(int row) => null;

    /// <summary>Gets the image that a grid shows in place of the icon, in the same size in pixels. Null for none.</summary>
    internal virtual Image? GetImage(int row) => null;

    /// <summary>Gets the tooltip of a row, which replaces the one for a cut text. Null for none.</summary>
    internal virtual string? GetTooltip(int row) => null;

    /// <summary>Whether a row has a context menu.</summary>
    internal virtual bool HasRowMenu(int row) => false;

    /// <summary>Gets the <see cref="RowMenu{T}"/> for the context menu of a selected row, or null when no row has a menu.</summary>
    internal virtual object? GetMenuTarget(int row) => null;

    /// <summary>Gets the <see cref="RowMenu{T}"/> for the context menu of empty space, or null for none.</summary>
    internal virtual object? GetEmptySpaceMenuTarget() => null;

    internal string GetText(int row, int column = 0)
    {
        var text = new DefaultInterpolatedStringHandler(0, 0, CultureInfo.InvariantCulture);
        AppendText(row, column, ref text);
        return text.ToStringAndClear();
    }

    /// <summary>Gets the text of a cell without creating a string while it stays the same.</summary>
    /// <param name="row">Index of the row.</param>
    /// <param name="column">Index of the cell.</param>
    /// <param name="last">Result of the last call, which is returned again for an equal text.</param>
    internal string GetText(int row, int column, string last)
    {
        var text = new DefaultInterpolatedStringHandler(0, 0, CultureInfo.InvariantCulture);
        AppendText(row, column, ref text);
        var result = text.Text.SequenceEqual(last) ? last : text.Text.ToString();

        // Returns the rented buffer
        text.Clear();
        return result;
    }

    /// <summary>Reads the selected rows for the clipboard. At least one row must be selected.</summary>
    /// <returns>Callback that joins the texts, which can run on any thread.</returns>
    internal virtual Func<string> ReadCopiedText()
    {
        var text = GetText(Selected);
        return () => text;
    }

    internal bool IsSelected(int row) => Selection.Contains(row);

    /// <summary>Selects and focuses only one row, or none with -1.</summary>
    internal void SelectRow(int row)
    {
        Selection.Select(row);
        Focused = row;
        RangeStart = row;
    }

    /// <summary>Focuses a row, and leaves the selection as it is.</summary>
    internal void MoveFocus(int row) => Focused = row;

    /// <summary>Focuses a row, and adds or removes the row in the selection.</summary>
    internal void ToggleRow(int row)
    {
        Selection.Toggle(row, Count);
        Focused = row;
        RangeStart = row;
    }

    /// <summary>Focuses a row, and selects all rows from the start of the range to this one.</summary>
    /// <param name="row">Index of the row.</param>
    /// <param name="keepsOthers">Whether the other rows stay selected. The next range then begins at the row.</param>
    internal void SelectRangeTo(int row, bool keepsOthers)
    {
        Selection.SelectRange(Math.Min(RangeStart, row), Math.Abs(row - RangeStart) + 1, Count, keepsOthers);
        Focused = row;

        if (keepsOthers)
        {
            RangeStart = row;
        }
    }

    /// <summary>Selects only the rows that a rectangle touches, and focuses the one at the pointer. Without any, the focus stays where it is.</summary>
    /// <param name="block">Touched columns and lines, which can be below the last row.</param>
    /// <param name="rowsPerLine">Number of rows beside each other in a line.</param>
    /// <param name="opensDown">Whether the pointer is at the last line, and not at the first.</param>
    /// <param name="opensRight">Whether the pointer is at the last column, and not at the first.</param>
    internal void SelectTouched(Rectangle block, int rowsPerLine, bool opensDown, bool opensRight)
    {
        // Leaves out a shorter last line that ends before the block
        var endLine = (Count - block.Left + rowsPerLine - 1) / rowsPerLine;
        var lineCount = block.Width == 0 ? 0 : Math.Max(Math.Min(block.Bottom, endLine) - block.Top, 0);

        var first = block.Top * rowsPerLine + block.Left;
        Selection.SelectBlock(first, block.Width, lineCount, rowsPerLine, Count);

        if (lineCount == 0)
        {
            return;
        }

        var lastLine = block.Top + lineCount - 1;
        var lastColumn = block.Right - 1;
        var focusedLine = opensDown ? lastLine : block.Top;
        var focusedColumn = opensRight ? lastColumn : block.Left;
        var startLine = opensDown ? block.Top : lastLine;
        var startColumn = opensRight ? block.Left : lastColumn;

        Focused = Math.Min(focusedLine * rowsPerLine + focusedColumn, Count - 1);
        RangeStart = Math.Min(startLine * rowsPerLine + startColumn, Count - 1);
    }

    /// <summary>Selects only some rows, focuses the topmost one and scrolls there. Without any, the focus stays where it is.</summary>
    /// <param name="flags">Whether to select each row. Nobody else changes the array afterwards.</param>
    private protected void SelectRows(bool[] flags)
    {
        Selection.Select(flags);

        if (Selection.Count > 0)
        {
            Focused = Selection.First;
            ShowFocusedRow();
        }

        RangeStart = Focused;
    }

    /// <summary>Selects all rows, and leaves the focus where it is.</summary>
    internal void SelectAll() => Selection.SelectRange(0, Count, Count, keepsOthers: false);

    /// <summary>Focuses a row, and selects none.</summary>
    private protected void FocusRow(int row)
    {
        Selection.Select(-1);
        Focused = row;
        RangeStart = row;
    }

    /// <summary>Selects no row, and leaves the focus where it is.</summary>
    internal void ClearSelection() => FocusRow(Focused);

    /// <summary>Scrolls each list to the start, where new rows show until the user scrolls or uses a row.</summary>
    protected void ScrollToStart()
    {
        foreach (var place in Places)
        {
            place.ScrollToStart();
        }
    }

    /// <summary>Scrolls each list to the focused row with the next build.</summary>
    private protected void ShowFocusedRow()
    {
        foreach (var place in Places)
        {
            place.MustShowFocused = true;
        }
    }

    /// <summary>Forgets the pressed and visible rows of each list. Call after all rows were replaced.</summary>
    private protected void ForgetShownRows()
    {
        foreach (var place in Places)
        {
            place.ForgetShownRows();
        }
    }

    /// <summary>Finds the closest row to select, first in the direction of the step and then in the other one.</summary>
    /// <param name="row">Index of the row to begin with, which is the result when no row can be selected.</param>
    /// <param name="step">1 or -1.</param>
    internal int SkipHeaders(int row, int step)
    {
        for (var next = row; next >= 0 && next < Count; next += step)
        {
            if (CanSelect(next))
            {
                return next;
            }
        }

        for (var next = row; next >= 0 && next < Count; next -= step)
        {
            if (CanSelect(next))
            {
                return next;
            }
        }

        return row;
    }

    /// <summary>Finds the next row to select whose first cell starts with a prefix, whatever the case. Starts over after the last row.</summary>
    /// <param name="prefix">Start of the text.</param>
    /// <param name="first">Index of the row to begin with.</param>
    /// <returns>Index of the row, or -1 for none.</returns>
    internal int Find(ReadOnlySpan<char> prefix, int first)
    {
        for (var i = 0; i < Count; i++)
        {
            var row = (first + i) % Count;
            var text = new DefaultInterpolatedStringHandler(0, 0, CultureInfo.InvariantCulture);
            AppendText(row, column: 0, ref text);
            var isMatch = text.Text.StartsWith(prefix, StringComparison.OrdinalIgnoreCase);
            text.Clear();

            if (isMatch && CanSelect(row))
            {
                return row;
            }
        }

        return -1;
    }

    /// <summary>Keeps the remembered indices on their rows when rows are removed or inserted. Call before the change.</summary>
    /// <param name="start">Index of the first removed or inserted row.</param>
    /// <param name="removed">Number of removed rows.</param>
    /// <param name="inserted">Number of inserted rows.</param>
    private protected void MoveIndices(int start, int removed, int inserted)
    {
        MoveIndices(Move);

        int Move(int row)
        {
            if (row < start)
            {
                return row;
            }

            return row < start + removed ? -1 : row - removed + inserted;
        }
    }

    /// <summary>Keeps the remembered indices on their rows, and the first visible row of each list in place. Call before the change.</summary>
    /// <param name="move">Function that returns the new index of a row, or -1 for a removed one.</param>
    private protected void MoveIndices(Func<int, int> move)
    {
        MoveTopRows(move);

        foreach (var place in Places)
        {
            place.MoveIndices(move);
        }

        var selected = Selected < 0 ? -1 : move(Selected);
        Focused = Focused < 0 ? -1 : move(Focused);
        Selection.Select(selected);
    }

    /// <summary>Keeps the first visible row of each list in place, except at the start. Call before the change.</summary>
    /// <param name="move">Function that returns the new index of a row, or -1 for a removed one.</param>
    private protected void MoveTopRows(Func<int, int> move)
    {
        foreach (var place in Places)
        {
            if (!IsAtStart(place))
            {
                place.MoveTopRow(move, Count);
            }
        }
    }

    /// <summary>
    /// Keeps the selected, focused and pressed rows after all rows were sorted or replaced.
    /// The first selected row gets the focus when the focused one is gone.
    /// </summary>
    /// <param name="oldRows">Index that each row had before, or -1 for a new one.</param>
    private protected void Rearrange(int[] oldRows)
    {
        Selection.Rearrange(oldRows);
        Focused = FindOldRow(oldRows, Focused);
        RangeStart = FindOldRow(oldRows, RangeStart);

        if (Focused < 0)
        {
            Focused = Selection.First;
        }

        if (RangeStart < 0)
        {
            RangeStart = Focused;
        }

        foreach (var place in Places)
        {
            place.PressedRow = FindOldRow(oldRows, place.PressedRow);
            place.KeptRow = null;
            place.ShownRows.Clear();
        }
    }

    private static int FindOldRow(int[] oldRows, int row) => row < 0 ? -1 : Array.IndexOf(oldRows, row);
}
