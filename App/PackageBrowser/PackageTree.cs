using System.Runtime.CompilerServices;
using ValvePak;
using ValveResourceFormat.App.Files;
using ValveResourceFormat.UI.Controls;
using ValveResourceFormat.UI.Drawing;

namespace ValveResourceFormat.App.PackageBrowser;

/// <summary>Folders and files of a package below one row for the package, and the recovered files below another one.</summary>
internal sealed class PackageTree : TreeRows<PackageItem>
{
    private readonly PackageFolder Root;

    /// <summary>Top folder of the recovered files, or null before a scan has ended.</summary>
    private PackageFolder? RecoveredFiles;

    /// <summary>Whether the row for the recovered files is there, also without any files.</summary>
    public bool HasRecoveredFiles => RecoveredFiles != null;

    /// <summary>Selected folder or file.</summary>
    public PackageItem SelectedRow => SelectedItem;

    protected override bool OpensOnlyChild => true;

    /// <param name="root">Top folder of the package, sorted already.</param>
    public PackageTree(PackageFolder root)
    {
        Root = root;
        SetRoot(new PackageItem(root));
    }

    protected override bool HasChildren(PackageItem item) => item.Folder is { SortedItems.Length: > 0 };

    protected override ReadOnlySpan<PackageItem> GetChildren(PackageItem item) => item.Folder!.SortedItems;

    protected override void AppendItemText(PackageItem item, ref DefaultInterpolatedStringHandler text) => item.AppendName(ref text);

    protected override Icon GetItemIcon(PackageItem item) => item.Icon;

    protected override bool HasMenu(PackageItem item) => true;

    /// <summary>Adds the row for the recovered files, sorted by name with the one for the package. Call once.</summary>
    /// <param name="folder">Top folder of the recovered files, sorted already.</param>
    public void AddRecoveredFiles(PackageFolder folder)
    {
        RecoveredFiles = folder;
        AddRoot(new PackageItem(folder), isFirst: string.CompareOrdinal(folder.Name, Root.Name) < 0);
    }

    /// <summary>Finds the folder that contains a file of the package or a recovered one, which can have the same path. Null for a file that is gone.</summary>
    public PackageFolder? FindFolder(PackageEntry file) => RecoveredFiles?.FindFolder(file) ?? Root.FindFolder(file);

    /// <summary>Selects a folder, and opens the folders around. The selection stays when the folder is gone.</summary>
    /// <param name="folder">Folder to select.</param>
    /// <param name="opens">Whether to open the folder too.</param>
    public void Reveal(PackageFolder folder, bool opens) => Reveal([.. GetPath(folder)], opensLast: opens);

    /// <summary>Selects a file, and opens the folders around. The selection stays when the file is gone.</summary>
    /// <returns>Whether the file is there.</returns>
    public bool Reveal(PackageEntry file)
    {
        // The list still shows files that are gone until its rows are sorted again
        if (FindFolder(file) is not { } folder)
        {
            return false;
        }

        Reveal([.. GetPath(folder), new PackageItem(file)]);
        return true;
    }

    /// <summary>Shows the folders and files that the package has now, and scrolls to a folder without selecting it.</summary>
    public void ShowFolder(PackageFolder folder)
    {
        Refresh();
        ScrollTo([.. GetPath(folder)]);
    }

    /// <summary>
    /// Shows the folders and files that the package has now, without scrolling. The selection stays.
    /// When the selected row is gone, the closest folder around gets selected.
    /// </summary>
    /// <param name="replaced">New row for the row of each replaced file.</param>
    /// <param name="opened">Folder to open, or null.</param>
    public void ShowChange(Dictionary<PackageItem, PackageItem> replaced, PackageFolder? opened)
    {
        if (opened != null)
        {
            Open(new PackageItem(opened));
        }

        var selected = SelectedItem;
        Refresh(replaced);

        if (SelectedItem != default)
        {
            return;
        }

        // A file that moved can be in a closed folder now
        if (selected.File is { } file && Reveal(file))
        {
            return;
        }

        var folder = selected.Folder?.FindClosest() ?? Root.FindDeepest(selected.File!.GetDirectoryPath()).Folder;

        if (!Select(new PackageItem(folder)))
        {
            Reveal(folder, opens: false);
        }
    }

    /// <summary>Lists the folders from the top one to a folder.</summary>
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
