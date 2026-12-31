using System.Runtime.CompilerServices;
using ValveResourceFormat.UI.Drawing;

namespace ValveResourceFormat.UI.Controls;

/// <summary>Rows of a tree. Holds the open items and the rows that are not below a closed one. The derived class describes the items.</summary>
/// <typeparam name="T">Item of a row, equal only to itself. Best a small struct, because each row holds one.</typeparam>
public abstract class TreeRows<T> : ListRows where T : notnull
{
    /// <param name="Item">Item of the row.</param>
    /// <param name="Depth">Number of parents of the row.</param>
    private readonly record struct Row(T Item, int Depth);

    private List<Row> Rows = [];

    /// <summary>Open items, also those inside of a closed one.</summary>
    private readonly HashSet<T> OpenItems = [];

    /// <summary>Whether an item that is the only child opens together with its parent.</summary>
    protected virtual bool OpensOnlyChild => false;

    /// <summary>Whether the top rows can be closed. False for a tree with <see cref="SetRoot"/>, whose only top row has no arrow.</summary>
    internal bool HasTopArrows { get; private set; }

    protected abstract bool HasChildren(T item);

    /// <summary>Gets the children in the order of the rows. Called when the item opens.</summary>
    protected abstract ReadOnlySpan<T> GetChildren(T item);

    /// <summary>Appends the text of an item. Must not allocate, because each frame calls this for the visible rows.</summary>
    protected abstract void AppendItemText(T item, ref DefaultInterpolatedStringHandler text);

    protected abstract Icon GetItemIcon(T item);

    /// <summary>Whether the text of an item is a path, which loses the middle when it is too wide.</summary>
    protected virtual bool IsPath(T item) => false;

    /// <summary>Whether an item has a context menu, which the view builds.</summary>
    protected virtual bool HasMenu(T item) => false;

    /// <summary>Item of the selected row, or the default value for none.</summary>
    protected internal T? SelectedItem => Selected < 0 ? default : Rows[Selected].Item;

    internal override int Count => Rows.Count;

    /// <summary>Adds the top row, selected and open. Call once, in the constructor.</summary>
    protected void SetRoot(T root)
    {
        Rows.Add(new Row(root, Depth: 0));
        SelectRow(0);

        if (HasChildren(root))
        {
            Expand(0);
        }
    }

    /// <summary>
    /// Replaces the top rows, and reads the children of all open items again. Call after each change of the items.
    /// The selected item stays selected, and the first visible row stays in place, as long as they are there.
    /// </summary>
    /// <param name="items">Items without a parent, in the order of the rows.</param>
    protected void SetTopItems(ReadOnlySpan<T> items)
    {
        var rows = new List<Row>();
        AddItems(items, depth: 0, rows);

        var indices = new Dictionary<T, int>(rows.Count);

        for (var i = 0; i < rows.Count; i++)
        {
            indices.Add(rows[i].Item, i);
        }

        MoveIndices(row => indices.GetValueOrDefault(Rows[row].Item, -1));

        HasTopArrows = true;
        Rows = rows;
    }

    /// <summary>Selects an item that has a row, without scrolling to the row.</summary>
    protected void Select(T item) => SelectRow(FindRow(item, first: 0));

    /// <summary>Selects an item, opens the closed ones around, and scrolls to the row. Leaves the keyboard focus where it is.</summary>
    /// <param name="path">Items from a top row to the item, each one a child of the one before.</param>
    /// <param name="opensLast">Whether to open the item too.</param>
    protected void Reveal(ReadOnlySpan<T> path, bool opensLast = false)
    {
        var row = -1;

        foreach (var item in path)
        {
            if (row >= 0 && !IsOpen(row))
            {
                Expand(row);
            }

            row = FindRow(item, row + 1);
        }

        if (opensLast && IsParent(row) && !IsOpen(row))
        {
            Expand(row);
        }

        SelectRow(row);
        ShowFocusedRow();
    }

    /// <summary>Finds the row of an item, or returns -1.</summary>
    /// <param name="item">Item to find.</param>
    /// <param name="first">Index of the row to begin with.</param>
    private int FindRow(T item, int first) => Rows.FindIndex(first, row => row.Item.Equals(item));

    /// <summary>Opens an item that the next <see cref="SetTopItems"/> shows.</summary>
    protected void Open(T item) => OpenItems.Add(item);

    /// <summary>Remembers the first visible item of each list for <see cref="RestorePlaces"/>.</summary>
    protected void SavePlaces()
    {
        foreach (var place in Places)
        {
            var first = (int)place.TopRow;
            place.Saved = IsAtStart(place) ? null : (Rows[first].Item, place.TopRow - first);
        }
    }

    /// <summary>Scrolls each list to the place of the last <see cref="SavePlaces"/>, or to the start when the item is gone.</summary>
    protected void RestorePlaces()
    {
        ScrollToStart();

        foreach (var place in Places)
        {
            if (place.Saved is not { } saved)
            {
                continue;
            }

            var row = FindRow((T)saved.Item, first: 0);

            if (row >= 0)
            {
                place.TopRow = row + saved.HiddenPart;
                place.IsTouched = true;
            }
        }
    }

    internal override void AppendText(int row, int column, ref DefaultInterpolatedStringHandler text) => AppendItemText(Rows[row].Item, ref text);

    internal override Icon GetIcon(int row) => GetItemIcon(Rows[row].Item);

    internal bool IsPath(int row) => IsPath(Rows[row].Item);

    internal override object? GetMenuTarget(int row)
    {
        var item = Rows[row].Item;
        return HasMenu(item) ? item : null;
    }

    /// <summary>Gets the number of parents of a row.</summary>
    internal int GetDepth(int row) => Rows[row].Depth;

    /// <summary>Whether a row has children, which show while the row is open.</summary>
    internal bool IsParent(int row) => HasChildren(Rows[row].Item);

    internal bool IsOpen(int row) => OpenItems.Contains(Rows[row].Item);

    /// <summary>Finds the parent of a row, or -1 for a top row.</summary>
    internal int FindParent(int row)
    {
        var depth = Rows[row].Depth;
        var parent = row - 1;

        while (parent >= 0 && Rows[parent].Depth >= depth)
        {
            parent--;
        }

        return parent;
    }

    /// <summary>Shows the children of a closed row, and those of the open items inside.</summary>
    /// <returns>Number of new rows.</returns>
    internal int Expand(int row)
    {
        var (item, depth) = Rows[row];
        OpenItems.Add(item);

        if (OpensOnlyChild)
        {
            OpenOnlyChildren(item);
        }

        var added = new List<Row>();
        AddItems(GetChildren(item), depth + 1, added);
        MoveIndices(row + 1, removed: 0, inserted: added.Count);
        Rows.InsertRange(row + 1, added);
        return added.Count;
    }

    /// <summary>Opens the only child of an item, then the only child of that one. Stops at several children or an open item.</summary>
    private void OpenOnlyChildren(T item)
    {
        while (GetChildren(item) is [var child] && HasChildren(child) && OpenItems.Add(child))
        {
            item = child;
        }
    }

    /// <summary>Adds rows for items, and for the children of the open ones.</summary>
    private void AddItems(ReadOnlySpan<T> items, int depth, List<Row> added)
    {
        foreach (var item in items)
        {
            added.Add(new Row(item, depth));

            if (HasChildren(item) && OpenItems.Contains(item))
            {
                AddItems(GetChildren(item), depth + 1, added);
            }
        }
    }

    /// <summary>Hides the children of an open row. When one of them is selected, the row gets selected.</summary>
    internal void Collapse(int row)
    {
        var (item, depth) = Rows[row];
        var start = row + 1;
        var end = start;

        while (end < Rows.Count && Rows[end].Depth > depth)
        {
            end++;
        }

        OpenItems.Remove(item);

        foreach (var place in Places)
        {
            if (place.TopRow >= start && place.TopRow < end)
            {
                // The first visible row goes, so show the closed one in its place
                place.TopRow = row;
            }
        }

        var hidesSelected = Selected >= start && Selected < end;
        MoveIndices(start, removed: end - start, inserted: 0);
        Rows.RemoveRange(start, end - start);

        if (hidesSelected)
        {
            SelectRow(row);
        }
    }
}
