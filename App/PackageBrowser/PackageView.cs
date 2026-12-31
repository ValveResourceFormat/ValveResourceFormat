using System.Linq;
using System.Threading.Tasks;
using ValvePak;
using ValveResourceFormat.App.Files;
using ValveResourceFormat.App.Main;
using ValveResourceFormat.UI.Base;
using ValveResourceFormat.UI.Controls;
using ValveResourceFormat.UI.Core;

namespace ValveResourceFormat.App.PackageBrowser;

/// <summary>Content of a package, with the folders on the left. On the right are the files of one of them, or of a search.</summary>
internal sealed class PackageView(Tab tab, PackageFolder root) : View(tab)
{
    private readonly PackageTree Tree = new(root);
    private readonly PackageFiles Files = new(tab.Jobs);

    private Job? SearchJob;

    /// <summary>Width of the tree in pixels at 100% scale.</summary>
    private float TreeWidth = tab.App.PackageTreeWidth;

    public SearchBar SearchBar { get; } = new(tab, root);

    public override Task LoadAsync(Job job)
    {
        ShowFolder(root);
        return job.Wait(Files.Sorted);
    }

    public override void Build(Ui ui)
    {
        using (ui.Split())
        {
            var lastWidth = TreeWidth;

            using (ui.Panel("Folders", ref TreeWidth))
            {
                BuildTree(ui);
            }

            if (TreeWidth != lastWidth)
            {
                Tab.App.PackageTreeWidth = TreeWidth;
            }

            using (ui.SplitRest(isSoft: true))
            {
                using (ui.Bar("Search"))
                {
                    if (SearchBar.Build(ui))
                    {
                        Search();
                    }
                }

                BuildFiles(ui);
            }
        }

        if (ui.Shortcut(new(Key.F, Ctrl: true)))
        {
            SearchBar.FocusText();
        }

        var isBackspace = ui.Shortcut(new(Key.Backspace));
        var isAltUp = ui.Shortcut(new(Key.Up, Alt: true));

        if (isBackspace || isAltUp)
        {
            GoUp();
        }
    }

    private void BuildTree(Ui ui)
    {
        ui.NextIsMain();
        var result = ui.Tree("Folders", Tree);
        SearchBar.FollowTree(result.Item);

        if (result is { Action: RowAction.Opened, Item.File: { } file })
        {
            OpenFile(file);
        }

        // The right button only selects the row for its commands
        if (result is { Action: RowAction.Selected, Button: not MouseButton.Right, Item.Folder: { } folder })
        {
            ShowFolder(folder);
        }

        if (result.Menu is { } menu)
        {
            PackageMenu.Build(ui, Tab, menu.Item);
        }
    }

    private void BuildFiles(Ui ui)
    {
        var result = ui.Table("Files", Files);

        if (result.Action == RowAction.Opened)
        {
            if (result.Item.Folder is { } folder)
            {
                EnterFolder(folder);
            }
            else
            {
                OpenFile(result.Item.File!);
            }
        }

        // Keys and several selected rows leave the tree where it is
        if (result is { Action: RowAction.Selected, Button: { } button })
        {
            Follow(Files.SelectedItem, button);
        }

        if (result.Menu is { } menu)
        {
            PackageMenu.Build(ui, Tab, menu.Item);
        }
    }

    /// <summary>Selects a folder in the tree after a click in the list, and a file only for the right button.</summary>
    /// <param name="item">Only selected item, or the default value for none and for several.</param>
    /// <param name="button">Button of the click.</param>
    private void Follow(PackageItem item, MouseButton button)
    {
        if (item.Folder != null)
        {
            Tree.Reveal(item.Folder, opens: false);
        }
        else if (item.File != null && button == MouseButton.Right)
        {
            Tree.Reveal(root.FindFolder(item.File), item);
        }
    }

    /// <summary>Shows a folder on the right side, unless it shows already. Drops a search that still runs.</summary>
    /// <param name="folder">Folder to show.</param>
    /// <param name="focused">Folder inside whose row gets the focus, or null for the first row.</param>
    private void ShowFolder(PackageFolder folder, PackageFolder? focused = null)
    {
        SearchJob?.Cancel();

        if (folder != Files.Folder)
        {
            Files.Show(folder, focused);
        }
    }

    /// <summary>Shows a folder from the list, and opens it in the tree. On the way up, the folder that was left gets the focus.</summary>
    private void EnterFolder(PackageFolder folder)
    {
        // Null while the rows of a folder still show, but the results of a search are being sorted
        var left = Files.Folder;
        var focused = left?.Parent == folder ? left : null;
        ShowFolder(folder, focused);
        Tree.Reveal(folder, opens: true);
    }

    private void GoUp()
    {
        if (Files.Folder?.Parent is { } parent)
        {
            EnterFolder(parent);
        }
    }

    private void Search()
    {
        var request = SearchBar.Request;
        Tab.Jobs.Restart(ref SearchJob, "Search", job => SearchAsync(request, job));
    }

    private async Task SearchAsync(SearchRequest request, Job job)
    {
        var package = Tab.Context!.CurrentPackage!;
        var assetInfo = SearchBar.AssetInfo;

        var files = await job.RunLong(() =>
        {
            var found = request.Find(root, package, assetInfo, job.Token);
            return found.Select(static file => new PackageItem(file)).ToArray();
        });

        Files.ShowResults(files);
    }

    private void OpenFile(PackageEntry file) => Tab.App.Open(new VrfGuiContext(file, Tab.Context!), openedFrom: Tab);
}
