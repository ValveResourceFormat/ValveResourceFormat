using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading.Tasks;
using ValveResourceFormat.UI.Base;
using ValveResourceFormat.UI.Drawing;

namespace ValveResourceFormat.UI.Controls;

/// <summary>
/// Items as the rows of a table, with the columns, and the column and direction that sort them.
/// Sorts in the background, and shows the old rows until then.
/// </summary>
/// <typeparam name="T">Item of a row, equal only to itself. Best a small struct or a class that exists already.</typeparam>
/// <param name="jobs">Owner of the sorting, such as the tab.</param>
/// <param name="columns">Columns from left to right, which <see cref="Show"/> can replace.</param>
/// <param name="sortedBy">Column that sorts upwards at first, or null to show rows in the order in which they come. Sorts again when the chosen column goes away.</param>
/// <param name="isForReading">
/// Whether the table shows values to read and copy. One cell then has the focus, and the first row is selected from the start.
/// The table also has lines between the cells, and a menu that copies rows.
/// </param>
/// <param name="selectsSeveral">Whether several rows can be selected. Otherwise Ctrl and Shift change nothing, except that Ctrl+Space clears the selection, and Enter does nothing.</param>
public class TableRows<T>(JobOwner jobs, TableColumn<T>[] columns, TableColumn<T>? sortedBy = null, bool isForReading = false, bool selectsSeveral = true) : ListRows where T : notnull
{
    /// <param name="Items">Items in the order from the view. Never changed, because a job reads the array.</param>
    /// <param name="Columns">Columns from left to right.</param>
    /// <param name="SortedBy">Column that sorts the rows, or null for none.</param>
    /// <param name="IsDescending">Whether the column sorts downwards.</param>
    private readonly record struct Content(T[] Items, TableColumn<T>[] Columns, TableColumn<T>? SortedBy, bool IsDescending);

    /// <summary>Number of items that <see cref="Set"/> can sort at once. More are sorted in the background.</summary>
    private const int SortedAtOnce = 10_000;

    private readonly TableColumn<T>? FirstSortedBy = sortedBy;

    private Content Shown = new([], columns, sortedBy, IsDescending: false);

    /// <summary>Newest items, columns and order from the view and the user, which show together at the end of <see cref="SortJob"/>.</summary>
    private Content Wanted = new([], columns, sortedBy, IsDescending: false);

    /// <summary>Index in the items of <see cref="Shown"/> for each row.</summary>
    private int[] Order = [];

    /// <summary>Place for other content in <see cref="Wanted"/>, or null while the content stays the same.</summary>
    private TablePlace<T>? NextPlace;

    /// <summary>Item that gets the focus instead of the one in <see cref="NextPlace"/>, or the default value.</summary>
    private T? NextFocused;

    /// <summary>Where to scroll once the items of the last <see cref="Set"/> are sorted.</summary>
    private RowScrolling Scrolling;

    /// <summary>New item for each one that the last <see cref="Set"/> has replaced, until the items are sorted. Null for none.</summary>
    private Dictionary<T, T>? Replaced;

    private Job? SortJob;

    internal TableColumn<T>[] Columns => Shown.Columns;

    /// <summary>Newest items in the order from the view, which can still wait for the sort. Never change the array.</summary>
    protected T[] Items => Wanted.Items;

    /// <summary>Number of the newest items, which can still wait for the sort.</summary>
    public int ItemCount => Wanted.Items.Length;

    /// <summary>Focused item and scroll position of the newest content, to come back to with <see cref="Show"/>.</summary>
    public TablePlace<T> Place => NextPlace ?? new TablePlace<T>(FocusedItem, MainPlace.TopRow, SortedBy, IsDescending);

    /// <summary>Column that sorts the rows, or null while the order is the one from the view.</summary>
    public TableColumn<T>? SortedBy => Shown.SortedBy;

    /// <summary>Whether <see cref="SortedBy"/> sorts downwards.</summary>
    public bool IsDescending => Shown.IsDescending;

    /// <summary>Column of the newest order, which can still wait for the sort. Null while the order is the one from the view.</summary>
    public TableColumn<T>? WantedSortedBy => Wanted.SortedBy;

    /// <summary>Whether <see cref="WantedSortedBy"/> sorts downwards.</summary>
    public bool WantedIsDescending => Wanted.IsDescending;

    /// <summary>Task that ends when the newest items show in the newest order.</summary>
    public Task Sorted => SortJob?.Ended ?? Task.CompletedTask;

    internal override bool SelectsSeveral => selectsSeveral;

    internal override bool TogglesRows => true;

    /// <summary>Whether Enter opens the focused row. A table with one selected row already shows the content beside it.</summary>
    internal override bool OpensRows => selectsSeveral && !isForReading;

    internal override bool IsForReading => isForReading;

    /// <summary>Item of the only selected row, or the default value for none and for several.</summary>
    public T? SelectedItem => Selected < 0 ? default : GetItem(Selected);

    /// <summary>Item of the topmost selected row, or the default value for none.</summary>
    public T? FirstSelectedItem => FirstSelected < 0 ? default : GetItem(FirstSelected);

    /// <summary>Item of the topmost row, or the default value without rows.</summary>
    public T? FirstItem => Count == 0 ? default : GetItem(0);

    /// <summary>Item of the row where keys start, or the default value without rows.</summary>
    internal T? FocusedItem => Focused < 0 ? default : GetItem(Focused);

    internal override int Count => Order.Length;

    internal override int ColumnCount => Columns.Length;

    private T GetItem(int row) => Shown.Items[Order[row]];

    /// <summary>Gets the items of all selected rows in the order of the rows. Call only for a command, because a table can have a million rows.</summary>
    public T[] GetSelectedItems()
    {
        var items = new T[SelectedCount];
        var found = 0;

        for (var row = 0; found < items.Length; row++)
        {
            if (IsSelected(row))
            {
                items[found] = GetItem(row);
                found++;
            }
        }

        return items;
    }

    /// <summary>Adds the visible items of the last layout to a list, in the order of the rows. A grid builds once more after they have changed.</summary>
    public void AddShownItems(List<T> items)
    {
        foreach (var shown in MainPlace.ShownRows)
        {
            items.Add(GetItem(shown.Row));
        }
    }

    /// <summary>Gets the icon in the first column, or null for none.</summary>
    protected virtual Icon? GetItemIcon(T item) => null;

    /// <summary>Gets the image that a grid shows in place of the icon, in the same size in pixels. Null for none.</summary>
    protected virtual Image? GetItemImage(T item) => null;

    /// <summary>Whether an item has a context menu, which the view builds.</summary>
    protected virtual bool HasMenu(T item) => false;

    /// <summary>Gets the items for the commands of a context menu that opens now. The row of the menu is selected by then.</summary>
    protected virtual T[] GetMenuItems() => GetSelectedItems();

    /// <summary>Gets the item whose context menu opens on empty space, or the default value for no menu there.</summary>
    protected virtual T? GetEmptySpaceItem() => default;

    internal override Icon? GetIcon(int row) => GetItemIcon(GetItem(row));

    internal override Image? GetImage(int row) => GetItemImage(GetItem(row));

    internal override bool HasRowMenu(int row) => isForReading || HasMenu(GetItem(row));

    internal override object? GetMenuTarget(int row) => new RowMenu<T>(GetItem(row), GetMenuItems());

    internal override object? GetEmptySpaceMenuTarget()
    {
        var item = GetEmptySpaceItem();
        var isNone = EqualityComparer<T?>.Default.Equals(item, default);
        return isNone ? null : new RowMenu<T>(item!, []);
    }

    internal override void AppendText(int row, int column, ref DefaultInterpolatedStringHandler text) => Columns[column].AppendCell(GetItem(row), ref text);

    internal override Func<string> ReadCopiedText()
    {
        var items = GetSelectedItems();
        var columns = Array.FindAll(Columns, static column => !column.IsButton);
        return () => JoinTexts(items, columns);
    }

    /// <summary>Joins the texts of items to one line for each, with tabs between the columns.</summary>
    private static string JoinTexts(T[] items, TableColumn<T>[] columns)
    {
        var text = new DefaultInterpolatedStringHandler(0, 0, CultureInfo.InvariantCulture);

        for (var i = 0; i < items.Length; i++)
        {
            if (i > 0)
            {
                text.AppendLiteral(Environment.NewLine);
            }

            for (var column = 0; column < columns.Length; column++)
            {
                if (column > 0)
                {
                    text.AppendLiteral("\t");
                }

                columns[column].AppendCell(items[i], ref text);
            }
        }

        return text.ToStringAndClear();
    }

    /// <summary>Shows other content with nothing selected, from the start or at a place from an earlier time.</summary>
    /// <param name="items">Item of each row, which nobody changes afterwards.</param>
    /// <param name="focused">Item that gets the focus and scrolls into view. The default value, or an item without a row, for the one of the place.</param>
    /// <param name="place">Value of <see cref="Place"/> when the content showed before. The default value for the start and the first row.</param>
    /// <param name="columns">New columns from left to right, or null for the same ones.</param>
    public void Show(T[] items, T? focused = default, TablePlace<T> place = default, TableColumn<T>[]? columns = null)
    {
        NextPlace = place;
        NextFocused = focused;
        var content = Wanted with { Items = items, Columns = columns ?? Wanted.Columns };

        if (content.SortedBy != null && !content.Columns.Contains(content.SortedBy))
        {
            content = content with { SortedBy = FirstSortedBy, IsDescending = false };
        }

        Update(content);
    }

    /// <summary>Replaces the items after a change of the same content. The selected items stay selected.</summary>
    /// <param name="items">Item of each row, which nobody changes afterwards.</param>
    /// <param name="scrolling">Where to scroll.</param>
    /// <param name="replaced">New item for each replaced one, which takes over the selection. Nobody changes the dictionary afterwards. Null for none.</param>
    /// <param name="isAtOnce">Whether to sort up to <see cref="SortedAtOnce"/> items on this thread, when texts have changed that the rows show already.</param>
    public void Set(T[] items, RowScrolling scrolling = RowScrolling.ToFocused, Dictionary<T, T>? replaced = null, bool isAtOnce = false)
    {
        Replaced = replaced;

        // A request for the start lasts until the rows are sorted
        if (Scrolling != RowScrolling.ToStart)
        {
            Scrolling = scrolling;
        }

        var content = Wanted with { Items = items };

        if (!isAtOnce || items.Length > SortedAtOnce)
        {
            Update(content);
            return;
        }

        SortJob?.Cancel();
        SortJob = null;
        Wanted = content;
        var order = SortItems(content);
        Apply(order, FindOldRows(items, order, Shown.Items, Order, replaced));
    }

    /// <summary>Selects and focuses only the row of an item, without scrolling there. Call once the rows are <see cref="Sorted"/>.</summary>
    public void Select(T item) => SelectRow(FindRow(Order, item));

    /// <summary>Selects only the rows of some items, focuses the topmost one and scrolls there. Selects none when no item has a row.</summary>
    /// <param name="items">Items to select. Those without a row are ignored.</param>
    public void Select(IReadOnlyCollection<T> items)
    {
        var selected = new HashSet<T>(items);
        var flags = new bool[Count];

        for (var row = 0; row < flags.Length; row++)
        {
            flags[row] = selected.Contains(GetItem(row));
        }

        SelectRows(flags);
    }

    /// <summary>
    /// Sorts by a column in its usual direction, or turns the order around when the column sorts already.
    /// Rows that are equal in the column keep the order of the items, in both directions.
    /// </summary>
    public void Sort(TableColumn<T> column)
    {
        if (!Wanted.Columns.Contains(column))
        {
            // The header still shows a column that goes away with the rows
            return;
        }

        var isDescending = column == Wanted.SortedBy ? !Wanted.IsDescending : column.StartsDescending;
        Update(Wanted with { SortedBy = column, IsDescending = isDescending });
    }

    private void Update(Content content)
    {
        Wanted = content;
        jobs.Restart(ref SortJob, "Sort rows", SortAsync);
    }

    private async Task SortAsync(Job job)
    {
        var content = Wanted;
        var shownItems = Shown.Items;
        var shownOrder = Order;
        var replaced = Replaced;

        var order = await job.Run(() => SortItems(content));
        int[] oldRows = [];

        if (NextPlace == null)
        {
            oldRows = await job.Run(() => FindOldRows(content.Items, order, shownItems, shownOrder, replaced));
        }

        Apply(order, oldRows);
    }

    /// <summary>Throws for equal items, of which <see cref="FindOldRows"/> could not tell the rows apart. Debug builds only.</summary>
    [Conditional("DEBUG")]
    private static void ThrowIfRepeated(T[] items)
    {
        var found = new HashSet<T>(items.Length);

        foreach (var item in items)
        {
            if (!found.Add(item))
            {
                throw new ArgumentException($"The table has equal items: {item}");
            }
        }
    }

    /// <summary>Finds the row that showed the item of each row before.</summary>
    /// <param name="items">New items.</param>
    /// <param name="order">Index in <paramref name="items"/> for each new row.</param>
    /// <param name="oldItems">Items before.</param>
    /// <param name="oldOrder">Index in <paramref name="oldItems"/> for each row before.</param>
    /// <param name="replaced">New item for each replaced one, or null for none.</param>
    /// <returns>Index of the old row for each new one, or -1 for a new item.</returns>
    private static int[] FindOldRows(T[] items, int[] order, T[] oldItems, int[] oldOrder, Dictionary<T, T>? replaced)
    {
        var oldRows = new int[order.Length];

        if (items == oldItems)
        {
            var rowOfItem = new int[items.Length];

            for (var row = 0; row < oldOrder.Length; row++)
            {
                rowOfItem[oldOrder[row]] = row;
            }

            for (var row = 0; row < order.Length; row++)
            {
                oldRows[row] = rowOfItem[order[row]];
            }

            return oldRows;
        }

        var rowOfOldItem = new Dictionary<T, int>(oldOrder.Length);

        for (var row = 0; row < oldOrder.Length; row++)
        {
            var item = oldItems[oldOrder[row]];

            if (replaced != null && replaced.TryGetValue(item, out var newItem))
            {
                item = newItem;
            }

            rowOfOldItem[item] = row;
        }

        for (var row = 0; row < order.Length; row++)
        {
            oldRows[row] = rowOfOldItem.GetValueOrDefault(items[order[row]], -1);
        }

        return oldRows;
    }

    /// <summary>Finds the new row for each old one.</summary>
    /// <param name="oldRows">Result of <see cref="FindOldRows"/>.</param>
    /// <param name="count">Number of old rows.</param>
    /// <returns>
    /// Index of the new row, or of the next one that is left for a removed row. The last row when none follows.
    /// The same index when no old row is left, as far as there are rows.
    /// </returns>
    private static int[] FindNewRows(int[] oldRows, int count)
    {
        if (!Array.Exists(oldRows, static row => row >= 0))
        {
            return [.. Enumerable.Range(0, count).Select(row => Math.Min(row, oldRows.Length - 1))];
        }

        var newRows = new int[count];
        Array.Fill(newRows, -1);

        for (var row = 0; row < oldRows.Length; row++)
        {
            if (oldRows[row] >= 0)
            {
                newRows[oldRows[row]] = row;
            }
        }

        var next = oldRows.Length - 1;

        for (var row = count - 1; row >= 0; row--)
        {
            if (newRows[row] < 0)
            {
                newRows[row] = next;
            }

            next = newRows[row];
        }

        return newRows;
    }

    /// <summary>Gets the index of the item for each row.</summary>
    private static int[] SortItems(Content content)
    {
        ThrowIfRepeated(content.Items);
        int[] order = [.. Enumerable.Range(0, content.Items.Length)];

        if (content.SortedBy != null)
        {
            Array.Sort(order, Compare);
        }

        return order;

        int Compare(int first, int second)
        {
            var result = content.SortedBy.Compare(content.Items[first], content.Items[second], content.IsDescending);

            // Array.Sort doesn't keep the order of equal items
            return result == 0 ? first - second : result;
        }
    }

    /// <summary>Shows <see cref="Wanted"/>. Another order alone leaves the lists where they are scrolled to.</summary>
    /// <param name="order">New value of <see cref="Order"/>.</param>
    /// <param name="oldRows">Result of <see cref="FindOldRows"/>, which nothing reads for other content.</param>
    private void Apply(int[] order, int[] oldRows)
    {
        var hasNewItems = Wanted.Items != Shown.Items;

        if (NextPlace is { } place)
        {
            ForgetShownRows();
            ScrollToStart();
            FocusedColumn = 0;
            GoToPlace(place, order);
        }
        else
        {
            var newRows = FindNewRows(oldRows, Order.Length);
            var nextFocused = Focused < 0 ? -1 : newRows[Focused];

            if (hasNewItems && Scrolling == RowScrolling.None)
            {
                MoveTopRows(row => newRows[row]);
            }

            Rearrange(oldRows);

            if (Focused < 0 && !isForReading)
            {
                // Keys go on at the place of the removed row
                FocusRow(nextFocused);
            }

            switch (Scrolling)
            {
                case RowScrolling.ToStart:
                    ScrollToStart();

                    if (SelectedCount == 0)
                    {
                        FocusRow(-1);
                    }

                    break;

                case RowScrolling.ToFocused when SelectedCount > 0:
                    ShowFocusedRow();
                    break;
            }
        }

        if (Focused < 0 && order.Length > 0)
        {
            FocusRow(0);

            if (isForReading)
            {
                SelectRow(0);
            }
        }

        Shown = Wanted;
        Order = order;
        NextPlace = null;
        NextFocused = default;
        Scrolling = RowScrolling.None;
        Replaced = null;
        OnRowsChanged(hasNewItems);
    }

    /// <summary>Called when other rows or another order show, after a change by the view or a click on a header.</summary>
    /// <param name="hasNewItems">Whether the items come from the view, and not only another order.</param>
    protected virtual void OnRowsChanged(bool hasNewItems)
    {
    }

    /// <summary>Focuses <see cref="NextFocused"/>, or else the item of a place, and scrolls there.</summary>
    /// <param name="place">Place from an earlier time.</param>
    /// <param name="order">New value of <see cref="Order"/>.</param>
    private void GoToPlace(TablePlace<T> place, int[] order)
    {
        var isSameOrder = place.SortedBy == Wanted.SortedBy && place.IsDescending == Wanted.IsDescending;
        FocusRow(FindRow(order, NextFocused));
        var hasNextFocused = Focused >= 0;

        if (!hasNextFocused)
        {
            FocusRow(FindRow(order, place.Focused));
        }

        if (isSameOrder)
        {
            MainPlace.TopRow = place.TopRow;
        }

        // In the same order, the focused row of the place can be scrolled out of view
        if (hasNextFocused || !isSameOrder)
        {
            ShowFocusedRow();
        }
    }

    /// <summary>Finds the new row of an item in <see cref="Wanted"/>, or returns -1, also for the default value.</summary>
    private int FindRow(int[] order, T? item)
    {
        var isNone = EqualityComparer<T?>.Default.Equals(item, default);
        var index = isNone ? -1 : Array.IndexOf(Wanted.Items, item);
        return Array.IndexOf(order, index);
    }
}
