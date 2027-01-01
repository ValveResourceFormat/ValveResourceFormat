using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading.Tasks;
using ValveResourceFormat.UI.Base;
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

    /// <summary>First rows that were closed last, which a transition still shows. Lists draw them with the indices from <see cref="Count"/> on.</summary>
    private List<Row> ClosedRows = [];

    /// <summary>Open items, also those inside of a closed one.</summary>
    private readonly HashSet<T> OpenItems = [];

    /// <summary>Items whose children load at the moment.</summary>
    private readonly HashSet<T> LoadingItems = [];

    /// <summary>Whether an item that is the only child opens together with its parent.</summary>
    protected virtual bool OpensOnlyChild => false;

    /// <summary>Whether the top rows can be closed. False for a tree with <see cref="SetRoot"/>, whose top rows have no arrows.</summary>
    internal bool HasTopArrows { get; private protected set; }

    /// <summary>Whether an item has children that are known already.</summary>
    protected abstract bool HasChildren(T item);

    /// <summary>Whether the children of an item are not known yet. The item opens after <see cref="LoadChildrenAsync"/>, also by a left click.</summary>
    protected virtual bool NeedsLoad(T item) => false;

    /// <summary>Loads the children of an item in the background. The next try loads again if <see cref="NeedsLoad(T)"/> is still true afterwards.</summary>
    protected virtual Task LoadChildrenAsync(Job job, T item) => Task.CompletedTask;

    /// <summary>Gets the children in the order of the rows. Called when the item opens.</summary>
    protected abstract ReadOnlySpan<T> GetChildren(T item);

    /// <summary>Appends the text of an item. Must not allocate, because each frame calls this for the visible rows.</summary>
    protected abstract void AppendItemText(T item, ref DefaultInterpolatedStringHandler text);

    /// <summary>Gets the icon before the text of an item, or null for none.</summary>
    protected virtual Icon? GetItemIcon(T item) => null;

    /// <summary>Whether the text of an item is a path, which loses the middle when it is too wide.</summary>
    protected virtual bool IsPath(T item) => false;

    /// <summary>Gets the tooltip of an item, which replaces the one for a cut text. Null for none.</summary>
    protected virtual string? GetItemTooltip(T item) => null;

    /// <summary>Whether an item has a context menu, which the view builds.</summary>
    protected virtual bool HasMenu(T item) => false;

    /// <summary>Item of the selected row, or the default value for none.</summary>
    protected internal T? SelectedItem => Selected < 0 ? default : Rows[Selected].Item;

    internal override int Count => Rows.Count;

    /// <summary>Adds the first top row, selected and open. Call once, in the constructor.</summary>
    protected void SetRoot(T root)
    {
        Rows.Add(new Row(root, Depth: 0));
        SelectRow(0);

        if (HasChildren(root))
        {
            Expand(0);
        }
    }

    /// <summary>Adds another top row to a tree with <see cref="SetRoot"/>, closed. The visible rows stay in place, except in a list at the start, which shows the new row above them.</summary>
    /// <param name="root">Item of the row.</param>
    /// <param name="isFirst">Whether the row comes before all others, and not after them.</param>
    protected void AddRoot(T root, bool isFirst)
    {
        var row = isFirst ? 0 : Rows.Count;
        var placesAtStart = Places.FindAll(static place => place.TopRow == 0);

        MoveIndices(row, removed: 0, inserted: 1);
        Rows.Insert(row, new Row(root, Depth: 0));

        foreach (var place in placesAtStart)
        {
            place.TopRow = 0;
        }
    }

    /// <summary>
    /// Replaces the top rows, and reads the children of all open items again. Call after each change of the items.
    /// The selected item stays selected, and the first visible row stays in place, as long as they are there.
    /// </summary>
    /// <param name="items">Items without a parent, in the order of the rows.</param>
    protected void SetTopItems(ReadOnlySpan<T> items)
    {
        ReplaceRows(items);
        HasTopArrows = true;
    }

    /// <summary>Reads the children of all open items again. Call after each change of the items in a tree with <see cref="SetRoot"/>.</summary>
    /// <param name="replaced">New item for each replaced one without children, which takes over the selection and the place. Null for none.</param>
    protected void Refresh(Dictionary<T, T>? replaced = null)
    {
        T[] topItems = [.. Rows.Where(static row => row.Depth == 0).Select(static row => row.Item)];
        ReplaceRows(topItems, replaced);
    }

    /// <summary>Replaces all rows by the given top rows and the children of the open items.</summary>
    /// <param name="items">Items of the top rows.</param>
    /// <param name="replaced">New item for each replaced one, or null for none.</param>
    private void ReplaceRows(ReadOnlySpan<T> items, Dictionary<T, T>? replaced = null)
    {
        var rows = new List<Row>();
        AddItems(items, depth: 0, rows);

        var indices = new Dictionary<T, int>(rows.Count);

        for (var i = 0; i < rows.Count; i++)
        {
            indices.Add(rows[i].Item, i);
        }

        MoveIndices(FindNewRow);
        Rows = rows;

        // The transition has ended, and the items can be gone
        ClosedRows = [];

        int FindNewRow(int row)
        {
            var item = Rows[row].Item;

            if (replaced != null && replaced.TryGetValue(item, out var newItem))
            {
                item = newItem;
            }

            return indices.GetValueOrDefault(item, -1);
        }
    }

    /// <summary>Selects an item without scrolling to the row. Clears the selection when the item has no row.</summary>
    /// <returns>Whether the item has a row.</returns>
    protected bool Select(T item)
    {
        var row = FindRow(item);
        SelectRow(row);
        return row >= 0;
    }

    /// <summary>Selects an item, opens the closed ones around, and scrolls to the row. Leaves the keyboard focus where it is. The selection stays when the item is gone.</summary>
    /// <param name="path">Items from a top row to the item, each one a child of the one before.</param>
    /// <param name="opensLast">Whether to open the item too.</param>
    protected void Reveal(ReadOnlySpan<T> path, bool opensLast = false)
    {
        var row = OpenAround(path);

        if (row < 0)
        {
            return;
        }

        if (opensLast && IsParent(row) && !IsOpen(row))
        {
            Expand(row);
        }

        SelectRow(row);
        ShowFocusedRow();
    }

    /// <summary>Opens the closed items around an item, and scrolls to the row. Leaves the selection and the focus where they are.</summary>
    /// <param name="path">Items from a top row to the item, each one a child of the one before.</param>
    protected void ScrollTo(ReadOnlySpan<T> path)
    {
        var row = OpenAround(path);

        foreach (var place in Places)
        {
            place.RowToShow = row;
        }
    }

    /// <summary>Opens the closed items around an item.</summary>
    /// <param name="path">Items from a top row to the item, each one a child of the one before.</param>
    /// <returns>Index of the row of the item, or -1 when the item is gone.</returns>
    private int OpenAround(ReadOnlySpan<T> path)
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

        return row;
    }

    /// <summary>Finds the row of an item, or returns -1.</summary>
    /// <param name="item">Item to find.</param>
    /// <param name="first">Index of the row to begin with.</param>
    internal int FindRow(T item, int first = 0) => Rows.FindIndex(first, row => row.Item.Equals(item));

    /// <summary>Opens an item that has no row yet, or is below a closed one. The children show together with its row, or with the next <see cref="Refresh"/>.</summary>
    protected internal void Open(T item)
    {
        if (OpenItems.Add(item) && OpensOnlyChild)
        {
            OpenOnlyChildren(item);
        }
    }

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

    /// <summary>Gets a row, or one of the <see cref="ClosedRows"/>.</summary>
    private Row GetRow(int row) => row < Rows.Count ? Rows[row] : ClosedRows[row - Rows.Count];

    internal override void AppendText(int row, int column, ref DefaultInterpolatedStringHandler text) => AppendItemText(GetItem(row), ref text);

    private protected T GetItem(int row) => GetRow(row).Item;

    internal override Icon? GetIcon(int row) => GetItemIcon(GetItem(row));

    internal override string? GetTooltip(int row) => GetItemTooltip(Rows[row].Item);

    internal bool IsPath(int row) => IsPath(GetItem(row));

    internal override bool HasRowMenu(int row) => HasMenu(Rows[row].Item);

    internal override object? GetMenuTarget(int row)
    {
        var item = Rows[row].Item;
        return new RowMenu<T>(item, [item]);
    }

    /// <summary>Gets the number of parents of a row.</summary>
    internal int GetDepth(int row) => GetRow(row).Depth;

    /// <summary>Whether a row has children, which show while the row is open, or has to load them.</summary>
    internal bool IsParent(int row) => NeedsLoad(row) || HasChildren(GetItem(row));

    /// <summary>Whether the user can open and close a row.</summary>
    internal virtual bool CanFold(int row) => IsParent(row);

    internal bool IsOpen(int row) => OpenItems.Contains(GetItem(row));

    /// <inheritdoc cref="NeedsLoad(T)"/>
    internal bool NeedsLoad(int row) => NeedsLoad(GetItem(row));

    /// <summary>Marks a row as loading, for <see cref="LoadAsync"/>.</summary>
    /// <param name="row">Index of the row.</param>
    /// <param name="item">Item of the row.</param>
    /// <returns>False while an earlier load still runs.</returns>
    internal bool TryBeginLoad(int row, out T item)
    {
        item = Rows[row].Item;
        return LoadingItems.Add(item);
    }

    /// <summary>Loads the children of an item after <see cref="TryBeginLoad"/>.</summary>
    /// <returns>Whether the item has children, and can open. False after an error too.</returns>
    internal async Task<bool> LoadAsync(Job job, T item)
    {
        try
        {
            await LoadChildrenAsync(job, item);
        }
        finally
        {
            LoadingItems.Remove(item);
        }

        return HasChildren(item);
    }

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
    /// <param name="row">Index of the row.</param>
    /// <param name="animatedPlace">Place of the list that shows the change in a transition, or null for none.</param>
    internal void Expand(int row, ListPlace? animatedPlace = null)
    {
        var (item, depth) = Rows[row];
        Open(item);

        var added = new List<Row>();
        AddItems(GetChildren(item), depth + 1, added);
        MoveIndices(row + 1, removed: 0, inserted: added.Count);
        Rows.InsertRange(row + 1, added);
        animatedPlace?.Folding.Open(row + 1 + added.Count, added.Count);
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

    /// <summary>Hides the children of an open row, which gets the selection and the focus that one of them had.</summary>
    /// <param name="row">Index of the row.</param>
    /// <param name="animatedPlace">Place of the list that shows the change in a transition, or null for none.</param>
    /// <returns>Whether the selection has moved to the row.</returns>
    internal bool Collapse(int row, ListPlace? animatedPlace = null)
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
        var hidesFocused = Focused >= start && Focused < end;
        MoveIndices(start, removed: end - start, inserted: 0);

        if (animatedPlace != null)
        {
            // No more rows than these fit into the view
            var closedCount = Math.Min(end - start, animatedPlace.ShownRows.Count);
            ClosedRows = Rows.GetRange(start, closedCount);
            animatedPlace.Folding.Close(start, end - start, closedCount);
        }

        Rows.RemoveRange(start, end - start);

        if (hidesSelected)
        {
            SelectRow(row);
        }
        else if (hidesFocused)
        {
            MoveFocus(row);
        }

        return hidesSelected;
    }
}
