using System.Runtime.CompilerServices;
using ValveResourceFormat.App.Files;
using ValveResourceFormat.UI.Controls;
using ValveResourceFormat.UI.Drawing;

namespace ValveResourceFormat.App.PackageBrowser;

/// <summary>Folders and files of a package below one row for the package.</summary>
internal sealed class PackageTree : TreeRows<PackageItem>
{
    protected override bool OpensOnlyChild => true;

    /// <param name="root">Top folder of the package, sorted already.</param>
    public PackageTree(PackageFolder root)
    {
        SetRoot(new PackageItem(root));
    }

    protected override bool HasChildren(PackageItem item) => item.Folder is { SortedItems.Length: > 0 };

    protected override ReadOnlySpan<PackageItem> GetChildren(PackageItem item) => item.Folder!.SortedItems;

    protected override void AppendItemText(PackageItem item, ref DefaultInterpolatedStringHandler text) => item.AppendName(ref text);

    protected override Icon GetItemIcon(PackageItem item) => item.Icon;

    protected override bool HasMenu(PackageItem item) => PackageMenu.HasItems(item);

    /// <summary>Selects a folder, and opens the folders around.</summary>
    /// <param name="folder">Folder to select.</param>
    /// <param name="opens">Whether to open the folder too.</param>
    public void Reveal(PackageFolder folder, bool opens) => Reveal([.. GetPath(folder)], opensLast: opens);

    /// <summary>Selects a file, and opens the folders around.</summary>
    /// <param name="folder">Folder that contains the file.</param>
    /// <param name="file">Row of the file.</param>
    public void Reveal(PackageFolder folder, PackageItem file) => Reveal([.. GetPath(folder), file]);

    /// <summary>Lists the folders from the package to a folder.</summary>
    private static List<PackageItem> GetPath(PackageFolder folder)
    {
        var path = new List<PackageItem>();

        for (var current = folder; current != null; current = current.Parent)
        {
            path.Insert(0, new PackageItem(current));
        }

        return path;
    }
}
