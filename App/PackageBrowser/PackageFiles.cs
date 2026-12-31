using ValveResourceFormat.App.Files;
using ValveResourceFormat.UI.Base;
using ValveResourceFormat.UI.Controls;
using ValveResourceFormat.UI.Drawing;

namespace ValveResourceFormat.App.PackageBrowser;

/// <summary>Folders and files that are directly in a folder of a package, below a row that leads to the parent. Or the files that a search has found.</summary>
/// <param name="jobs">Owner of the sorting.</param>
internal sealed class PackageFiles(JobOwner jobs) : TableRows<PackageItem>(jobs, Columns, sortedBy: Columns[0])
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
            UsualText = "vsndevts_c",
            HideOrder = 1,
            GroupComparison = CompareParent,
        },
    ];

    /// <summary>Folder that shows, or will show once the rows are sorted. Null before the first one, and for the results of a search.</summary>
    public PackageFolder? Folder { get; private set; }

    public override string? EmptyText => Folder == null ? "No results" : null;

    /// <summary>Shows a folder from the start.</summary>
    /// <param name="folder">Folder to show.</param>
    /// <param name="focused">Folder inside whose row gets the focus, or null for the first row.</param>
    public void Show(PackageFolder folder, PackageFolder? focused = null)
    {
        Folder = folder;
        PackageItem[] items = folder.Parent == null ? folder.SortedItems : [new(folder.Parent, isParent: true), .. folder.SortedItems];
        PackageItem focusedItem = focused == null ? default : new(focused);
        Show(items, focusedItem);
    }

    /// <summary>Shows the files that a search has found.</summary>
    public void ShowResults(PackageItem[] files)
    {
        Folder = null;
        Show(files);
    }

    protected override Icon GetItemIcon(PackageItem item) => item.Icon;

    protected override bool HasMenu(PackageItem item) => PackageMenu.HasItems(item);

    /// <summary>Puts the row to the parent first, then folders and then files.</summary>
    private static int CompareKinds(PackageItem first, PackageItem second)
    {
        var parentFirst = CompareParent(first, second);
        return parentFirst != 0 ? parentFirst : (first.File != null).CompareTo(second.File != null);
    }

    /// <summary>Puts the row to the parent first.</summary>
    private static int CompareParent(PackageItem first, PackageItem second) => second.IsParent.CompareTo(first.IsParent);
}
