using System.Linq;
using System.Threading.Tasks;
using ValveResourceFormat.App.Configuration;
using ValveResourceFormat.App.Files;
using ValveResourceFormat.App.Main;
using ValveResourceFormat.UI.Base;
using ValveResourceFormat.UI.Controls;
using ValveResourceFormat.UI.Core;

namespace ValveResourceFormat.App.Welcome;

/// <summary>Page with the filter and the rows of the <see cref="Explorer"/>, which keeps the state after the tab has closed.</summary>
/// <param name="tab">Tab around the page.</param>
/// <param name="explorer">Explorer to show.</param>
/// <param name="place">Place of the tree, or null for the one of the explorer tab.</param>
internal sealed class ExplorerView(Tab tab, Explorer explorer, ListPlace? place = null) : View(tab)
{
    /// <summary>Title of the tab.</summary>
    public const string Title = "Explorer";

    /// <summary>Text of the menu item that shows a file in the file manager of the system.</summary>
    private static readonly string RevealText = OperatingSystem.IsLinux() ? "Show in File Manager" : "Reveal in File Explorer";

    public static Tab CreateTab(Application app, Explorer explorer) => new(app, Title, AppIcons.Icons["Explorer"], (tab, _) =>
    {
        explorer.StartScan();
        return Task.FromResult<View>(new ExplorerView(tab, explorer));
    });

    public override void Build(Ui ui)
    {
        explorer.UpdateLists();

        if (ui.Shortcut(new(Key.F, Ctrl: true)))
        {
            Tab.Page.FocusMain();
        }

        using (ui.Column(hasSpacing: true))
        {
            var filter = explorer.Filter;
            ui.NextIsMain();

            if (ui.TextField("Filter", ref filter, placeholder: "Filter…"))
            {
                explorer.Filter = filter;
            }
        }

        var result = ui.Tree("Explorer", explorer, isSoft: true, place);

        if (result is { Action: RowAction.Opened, Item.FullPath: { } path })
        {
            Open(path);
        }

        if (result.Menu is { } menu)
        {
            BuildMenu(ui, menu.Item);
        }
    }

    // Separate from Build, which would allocate the captured variable in each call
    private void Open(string path)
    {
#if DEBUG
        if (EmbeddedResources.TryOpen(Tab, path))
        {
            return;
        }
#endif

        Tab.Jobs.Start("Open a file of the explorer", job => Tab.App.OpenOnceAsync(path, job, () => Tab.App.OpenPathAsync(path, Tab, job)));
    }

    private void BuildMenu(Ui ui, ExplorerItem item)
    {
        using (ui.ContextMenu())
        {
            if (item.FullPath is { } path)
            {
                BuildFileMenu(ui, path, isGame: item is ExplorerGame);
            }
            else if (ui.MenuItem("Clear recent files", AppIcons.Icons["HistoryClear"], accessKey: 'C'))
            {
                Settings.ClearRecentFiles();
                Tab.App.SaveSettings();
            }
        }
    }

    private void BuildFileMenu(Ui ui, string path, bool isGame)
    {
        if (ui.MenuItem(RevealText, AppIcons.Icons["OpenInExplorer"], accessKey: 'E'))
        {
            var (pathOnDisk, _) = LinkedFile.Split(path);
            Tab.Jobs.Start(RevealText, job => job.Run(() => Tab.App.Platform.RevealFile(pathOnDisk)));
        }

        if (isGame)
        {
            return;
        }

        if (Settings.Config.BookmarkedFiles.Contains(path))
        {
            if (ui.MenuItem("Remove from Bookmarks", AppIcons.Icons["BookmarksRemove"], accessKey: 'B'))
            {
                Settings.RemoveBookmark(path);
            }
        }
        else if (ui.MenuItem("Add to Bookmarks", AppIcons.Icons["BookmarksAdd"], accessKey: 'B'))
        {
            explorer.AddBookmark(path);
        }

        if (Settings.Config.RecentFiles.Contains(path) && ui.MenuItem("Remove from Recent", AppIcons.Icons["HistoryRemove"], accessKey: 'R'))
        {
            Settings.RemoveRecentFile(path);
        }
    }
}
