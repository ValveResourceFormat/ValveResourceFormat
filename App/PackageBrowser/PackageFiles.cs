using System.Linq;
using ValvePak;
using ValveResourceFormat.App.Files;
using ValveResourceFormat.UI.Base;
using ValveResourceFormat.UI.Controls;
using ValveResourceFormat.UI.Drawing;

namespace ValveResourceFormat.App.PackageBrowser;

/// <summary>Folders and files that are directly in a folder of a package, below a row that leads to the parent. Or the files that a search has found.</summary>
/// <param name="jobs">Owner of the sorting.</param>
/// <param name="isEditor">Whether the package is edited, and empty space has the context menu of the shown folder.</param>
/// <param name="thumbnails">Images of the files for the grid.</param>
internal sealed class PackageFiles(JobOwner jobs, bool isEditor, Thumbnails thumbnails) : TableRows<PackageItem>(jobs, Columns, sortedBy: Columns[0])
{
    private static readonly TableColumn<PackageItem>[] Columns =
    [
        new("Name", static (item, ref text) => item.AppendName(ref text))
        {
            GroupComparison = CompareKinds,
        },
        new("Size", static (item, ref text) => HumanReadableByteSizeFormatter.Append(item.Size, ref text))
        {
            UsualText = "1023.99 MiB",
            HideOrder = 2,
            Comparison = static (first, second) => first.Size.CompareTo(second.Size),
            GroupComparison = CompareParent,
            StartsDescending = true,
        },
        new("Type", static (item, ref text) => text.AppendLiteral(item.Type))
        {
            UsualText = "vcompmat_c",
            HideOrder = 1,
            GroupComparison = CompareParent,
        },
    ];

    /// <summary>Columns for the results of a search, which are only files.</summary>
    private static readonly TableColumn<PackageItem>[] ResultColumns =
    [
        .. Columns,
        new("Folder", static (item, ref text) => text.AppendLiteral(item.File!.GetDirectoryPath()))
        {
            CutsMiddle = true,
        },
    ];

    private static readonly string[] ColumnTitles = [.. Columns.Select(static column => column.Title)];
    private static readonly string[] ResultColumnTitles = [.. ResultColumns.Select(static column => column.Title)];

    /// <summary>Titles of the columns that can sort the files of <see cref="Visit"/>.</summary>
    public string[] SortTitles => Folder == null ? ResultColumnTitles : ColumnTitles;

    /// <summary>Index in <see cref="SortTitles"/> of the column that the user has chosen last.</summary>
    public int SortIndex => Array.IndexOf(ResultColumns, WantedSortedBy);

    /// <summary>Step whose files show, or will show once the rows are sorted. Null before the first one.</summary>
    public PackageVisit? Visit { get; private set; }

    /// <summary>Folder of <see cref="Visit"/>. Null for the results of a search.</summary>
    public PackageFolder? Folder => Visit?.Folder;

    /// <summary>Filter for the files of a folder. The results of a search have passed it already.</summary>
    public FileFilter Filter { get; private set; } = FileFilter.None;

    public override string? EmptyText => Folder == null || Filter != FileFilter.None ? "No results" : null;

    /// <summary>Sorts by another column.</summary>
    /// <param name="index">Index in <see cref="SortTitles"/>.</param>
    public void SortBy(int index) => Sort(ResultColumns[index]);

    /// <summary>Turns the order around.</summary>
    public void TurnAround() => Sort(WantedSortedBy!);

    /// <summary>Shows a folder at the place of a step. Leaves the list as it is when the folder shows already.</summary>
    /// <param name="visit">Step of the folder.</param>
    /// <param name="folder">Folder to show.</param>
    /// <param name="focused">Folder whose row gets the focus. Null, or a folder without a row, for the row of the place.</param>
    public void Show(PackageVisit visit, PackageFolder folder, PackageFolder? focused)
    {
        var isOther = folder != Folder;
        var place = Enter(visit);

        if (isOther)
        {
            PackageItem focusedItem = focused == null ? default : new(focused);
            Show(GetItems(folder), focusedItem, place, Columns);
        }
    }

    /// <summary>Shows only the files that pass a filter, also in the folders that show later. Folders stay.</summary>
    public void ApplyFilter(FileFilter filter)
    {
        if (filter == Filter)
        {
            return;
        }

        Filter = filter;

        if (Folder != null)
        {
            Set(GetItems(Folder), RowScrolling.ToStart);
        }
    }

    /// <summary>Shows the folders and files that the folder has now, without scrolling. Search results only lose files, and get their new names.</summary>
    /// <param name="replaced">New row for the row of each replaced file.</param>
    /// <param name="removed">Files that the package doesn't have any more, without the replaced ones.</param>
    public void Refresh(Dictionary<PackageItem, PackageItem> replaced, HashSet<PackageEntry> removed)
    {
        // At once, or a new name would show at the old place until the end of a job
        if (Folder != null)
        {
            Set(GetItems(Folder), RowScrolling.None, replaced, isAtOnce: true);
        }
        else
        {
            PackageItem[] left = [.. Items.Where(item => !replaced.ContainsKey(item) && !removed.Contains(item.File!))];
            Set(left, RowScrolling.None, isAtOnce: true);
        }
    }

    private PackageItem[] GetItems(PackageFolder folder)
    {
        var items = folder.SortedItems;

        if (Filter != FileFilter.None)
        {
            items = Array.FindAll(items, item => item.File == null || Filter.IsMatch(item.File));
        }

        return folder.Parent == null ? items : [new(folder.Parent, isParent: true), .. items];
    }

    /// <summary>Shows the files that a search has found, with their folders.</summary>
    /// <param name="visit">Step of the search.</param>
    /// <param name="files">Files to show.</param>
    public void ShowResults(PackageVisit visit, PackageItem[] files) => Show(files, place: Enter(visit), columns: ResultColumns);

    /// <summary>Changes <see cref="Visit"/>, and remembers the place in the step that the user leaves.</summary>
    /// <returns>Place for the new step.</returns>
    private TablePlace<PackageItem> Enter(PackageVisit visit)
    {
        var place = visit.Place;
        Visit?.Place = Place;
        Visit = visit;
        return place;
    }

    protected override Icon GetItemIcon(PackageItem item) => item.Icon;

    protected override Image? GetItemImage(PackageItem item) => item.File == null ? null : thumbnails.Find(item.File);

    protected override bool HasMenu(PackageItem item) => true;

    protected override PackageItem GetEmptySpaceItem() => isEditor && Folder != null ? new(Folder) : default;

    /// <inheritdoc/>
    /// <remarks>Leaves out the row to the parent when other rows are selected, so that Ctrl+A never means the parent folder.</remarks>
    protected override PackageItem[] GetMenuItems()
    {
        var items = GetSelectedItems();
        return items is [{ IsParent: true }, _, ..] ? items[1..] : items;
    }

    /// <summary>Puts the row to the parent first, then folders and then files.</summary>
    private static int CompareKinds(PackageItem first, PackageItem second)
    {
        var parentFirst = CompareParent(first, second);
        return parentFirst != 0 ? parentFirst : (first.File != null).CompareTo(second.File != null);
    }

    /// <summary>Puts the row to the parent first.</summary>
    private static int CompareParent(PackageItem first, PackageItem second) => second.IsParent.CompareTo(first.IsParent);
}
