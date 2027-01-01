using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading.Channels;
using System.Threading.Tasks;
using ValveResourceFormat.App.Configuration;
using ValveResourceFormat.App.Files;
using ValveResourceFormat.App.Main;
using ValveResourceFormat.UI.Base;
using ValveResourceFormat.UI.Controls;
using ValveResourceFormat.UI.Drawing;

namespace ValveResourceFormat.App.Welcome;

/// <summary>Bookmarks, recent files and installed games as the rows of a tree with a filter. Lives as long as the main window. UI thread only.</summary>
internal sealed class Explorer : TreeRows<ExplorerItem>
{
    private readonly Application App;

    private readonly ExplorerFileList Bookmarks = new("Bookmarks", AppIcons.Icons["Bookmarks"]);

    private readonly ExplorerFileList RecentFiles = new("Recent files", AppIcons.Icons["History"]);

    /// <summary>All games found so far, ordered by app id.</summary>
    private readonly List<ExplorerGame> Games = [];

#if DEBUG
    private readonly ExplorerFolder EmbeddedFiles = EmbeddedResources.CreateFolder();
#endif

    /// <summary>Place of the tree on the welcome page, which scrolls apart from the one in the tab of the explorer.</summary>
    public ListPlace WelcomePlace { get; }

    /// <summary>Last row, which shows that the scan runs or has failed.</summary>
    private readonly ExplorerItem ScanItem = new("Scanning game folders…", AppIcons.Icons["History"]);

    /// <summary>Whether <see cref="ScanItem"/> is a row, from the start of the scan until it succeeds.</summary>
    private bool ShowsScanItem;

    /// <summary>Job that fills <see cref="Games"/>, or null before <see cref="StartScan"/>.</summary>
    private Job? Scanning;

    private string FilterText = string.Empty;

    /// <summary>Text that the files in the rows have to contain, or empty for all rows.</summary>
    public string Filter
    {
        get => FilterText;
        set
        {
            if (FilterText.Length == 0)
            {
                SavePlaces();
            }

            FilterText = value;
            FilterFolder(Bookmarks);
            FilterFolder(RecentFiles);

            foreach (var game in Games)
            {
                FilterFolder(game);
            }

            UpdateRows();

            if (FilterText.Length > 0)
            {
                ScrollToStart();
            }
            else
            {
                RestorePlaces();
            }
        }
    }

    public override string? EmptyText => FilterText.Length > 0 ? "No results" : null;

    public Explorer(Application app)
    {
        App = app;
        WelcomePlace = AddPlace();
        Open(Bookmarks);
        Open(RecentFiles);
    }

    /// <summary>Starts to list the packages of all installed games, unless that has happened already.</summary>
    /// <param name="runningScan">Running <see cref="GameScan"/>, or null to start one.</param>
    public void StartScan(ChannelReader<ExplorerGame>? runningScan = null)
    {
        if (Scanning != null)
        {
            return;
        }

        ShowsScanItem = true;
        UpdateRows();
        Scanning = App.Jobs.Start("Scan game folders", job => ScanAsync(job, runningScan));
    }

    private async Task ScanAsync(Job job, ChannelReader<ExplorerGame>? runningScan)
    {
        var found = runningScan ?? GameScan.Start(job.Token);

        try
        {
            await job.Wait(InstalledSteamGames.FindAsync());

            // Add the names and icons of the games to the listed files
            UpdateFiles();

            while (await job.Wait(found.WaitToReadAsync(job.Token).AsTask()))
            {
                while (found.TryRead(out var game))
                {
                    AddGame(game);
                }
            }

            ShowsScanItem = false;
        }
        catch (Exception e) when (!job.IsCancelled)
        {
            Log.Error(nameof(Explorer), e.ToString());
            ScanItem.Text = "Failed to scan game folders, see the console for details.";
        }

        // Add the titles of the workshop items
        UpdateFiles();
    }

    /// <summary>Adds a game behind those with the same or a lower app id.</summary>
    private void AddGame(ExplorerGame game)
    {
        var index = Games.FindIndex(other => other.AppID > game.AppID);

        if (index < 0)
        {
            index = Games.Count;
        }

        Games.Insert(index, game);
        FilterFolder(game);
        UpdateRows();
    }

    /// <summary>Shows the bookmarks and recent files of <see cref="Settings.Config"/>. Call in each build, before the rows show.</summary>
    public void UpdateLists()
    {
        var hasChanged = UpdateList(Bookmarks, Settings.Config.BookmarkedFiles);
        hasChanged |= UpdateList(RecentFiles, Settings.Config.RecentFiles);

        if (hasChanged)
        {
            UpdateRows();
        }
    }

    /// <summary>Shows a changed list. When the selected file is gone, the row of the list gets selected.</summary>
    /// <returns>Whether the list has changed.</returns>
    private bool UpdateList(ExplorerFileList list, IReadOnlyList<string> paths)
    {
        if (list.Paths == paths)
        {
            return false;
        }

        var containedSelected = list.Items.Contains(SelectedItem);

        list.SetPaths(paths, Games);
        FilterFolder(list);

        if (containedSelected && !list.Items.Contains(SelectedItem))
        {
            Select(list);
        }

        return true;
    }

    /// <summary>Updates the texts and icons of the bookmarks and recent files.</summary>
    private void UpdateFiles()
    {
        Bookmarks.UpdateItems(Games);
        FilterFolder(Bookmarks);
        RecentFiles.UpdateItems(Games);
        FilterFolder(RecentFiles);
        UpdateRows();
    }

    /// <summary>Adds a bookmark, and opens the list of them.</summary>
    public void AddBookmark(string path)
    {
        Settings.AddBookmarks(path);
        Open(Bookmarks);
    }

    /// <summary>Applies the filter to a folder. Only the first match opens the folder, also one that the user has closed.</summary>
    private void FilterFolder(ExplorerFolder folder)
    {
        var filter = FilterText.Replace(Path.DirectorySeparatorChar, '/');

        if (folder.Filter(filter))
        {
            Open(folder);
        }
    }

    private void UpdateRows()
    {
        List<ExplorerItem> items = [Bookmarks, RecentFiles, .. Games];

        if (FilterText.Length > 0)
        {
            items.RemoveAll(item => !HasChildren(item));
        }
#if DEBUG
        else
        {
            items.Add(EmbeddedFiles);
        }
#endif

        if (ShowsScanItem)
        {
            items.Add(ScanItem);
        }

        SetTopItems([.. items]);
    }

    protected override bool HasChildren(ExplorerItem item) => item is ExplorerFolder { ShownItems.Length: > 0 };

    protected override ReadOnlySpan<ExplorerItem> GetChildren(ExplorerItem item) => ((ExplorerFolder)item).ShownItems;

    protected override void AppendItemText(ExplorerItem item, ref DefaultInterpolatedStringHandler text) => text.AppendLiteral(item.Text);

    protected override Icon GetItemIcon(ExplorerItem item) => item.Icon;

    protected override bool IsPath(ExplorerItem item) => item.IsPath;

    protected override bool HasMenu(ExplorerItem item) => item.FullPath != null || item == RecentFiles;
}
