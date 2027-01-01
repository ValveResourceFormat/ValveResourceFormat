using System.Linq;
using System.Threading.Tasks;
using ValvePak;
using ValveResourceFormat.App.Configuration;
using ValveResourceFormat.App.Files;
using ValveResourceFormat.App.Main;
using ValveResourceFormat.UI.Base;
using ValveResourceFormat.UI.Controls;
using ValveResourceFormat.UI.Core;

namespace ValveResourceFormat.App.PackageBrowser;

/// <summary>Content of a package, with the folders on the left. On the right are the files of one of them or of a search, or the preview of a file. One row with the search and the path is above both.</summary>
internal sealed class PackageView : View
{
    /// <summary>Smallest width of the right side in pixels at 100% scale, which the three columns of the list need.</summary>
    private const int SmallestListWidth = 190;

    /// <summary>Smallest width of the tree in pixels at 100% scale, which the search text above needs.</summary>
    private const int SmallestTreeWidth = 110;

    /// <summary>Place of the user in the package.</summary>
    /// <param name="MoveCount">Value of <see cref="MoveCount"/>.</param>
    /// <param name="TreeRow">Selected row of the tree.</param>
    /// <param name="ListRow">Focused row of the list, or the default value for none. A held key changes the row before <see cref="MoveCount"/>.</param>
    private readonly record struct UserPlace(int MoveCount, PackageItem TreeRow, PackageItem ListRow);

    /// <summary>Top folder of the package.</summary>
    private readonly PackageFolder Root;

    private readonly PackageTree Tree;
    private readonly PackageFiles Files;
    private readonly Thumbnails Thumbnails;

    /// <summary>Page around <see cref="Tree"/>, to know whether the tree has the focus.</summary>
    private readonly Page TreePage;

    /// <summary>Page around <see cref="Files"/>. The tree gets the focus of the list when a preview replaces the page.</summary>
    private readonly Page FilesPage;

    private readonly QuickPreview Preview;

    private readonly PackageMenu Menu;

    private readonly PackageHistory History = new();

    private readonly PathBar PathBar;

    private readonly ViewOptions ViewOptions;

    /// <summary>Folder that the list has shown last, which search results don't change.</summary>
    private PackageFolder ShownFolder;

    private Job? SearchJob;

    /// <summary>Last scan for deleted files, or null.</summary>
    private AppTask? Recovery;

    /// <summary>Width of the tree in pixels at 100% scale.</summary>
    private float TreeWidth;

    /// <summary>Number of steps, searches and selections in the list so far.</summary>
    private int MoveCount;

    private UserPlace CurrentPlace => new(MoveCount, Tree.SelectedRow, Files.Place.Focused);

    public SearchBar SearchBar { get; }

    /// <summary>Whether the list has the results of a search, and not a folder.</summary>
    public bool ShowsResults => Files.Folder == null;

    /// <summary>Folder that shows, or the one that limits the results.</summary>
    public PackageFolder PathFolder => ShowsResults ? Files.Visit?.Search?.Folder ?? Root : ShownFolder;

    /// <summary>Commands that change the package, or null without an editor.</summary>
    public PackageChanges? Changes { get; }

    /// <summary>Quick preview in place of the list, or null.</summary>
    public Tab? ShownPreview => Preview.Shown;

    public override bool ShowsPackage => true;

    public override IEnumerable<Tab> Previews => Preview.Tabs;

    public override View? ShownView => Preview.Shown == null ? this : Preview.Shown.ShownView;

    public override TabLabel? TitleLabel => Preview.TitleLabel;

    public override IValue<bool>? IsMuted => Preview.Shown?.View?.IsMuted;

    public override KeyHint[] KeyHints
    {
        get
        {
            if (Preview.Shown is { } shown && Tab.App.Windows[0].Content.HasFocusIn(shown.Page))
            {
                return shown.KeyHints;
            }

            return base.KeyHints;
        }
    }

    /// <summary>Whether the package can have deleted files, and no scan has added their row yet.</summary>
    public bool CanRecoverFiles => Tab.Context!.CurrentPackage!.HasChunkFiles && !Tree.HasRecoveredFiles;

    /// <summary>Whether a scan for deleted files still runs.</summary>
    public bool IsRecovering => Recovery is { HasEnded: false };

    /// <param name="tab">Tab of the package.</param>
    /// <param name="root">Top folder of the package, sorted already.</param>
    public PackageView(Tab tab, PackageFolder root) : base(tab)
    {
        Root = root;
        ShownFolder = root;
        Tree = new PackageTree(root);
        TreePage = new Page(jobs: tab.Jobs);
        FilesPage = new Page(jobs: tab.Jobs);
        Preview = new QuickPreview(tab);
        Thumbnails = new Thumbnails(tab);
        Files = new PackageFiles(tab.Jobs, tab.IsEditor, Thumbnails);
        Menu = new PackageMenu(tab);
        SearchBar = new SearchBar(tab, this);
        PathBar = new PathBar(this, Files);
        ViewOptions = new ViewOptions(Files);
        TreeWidth = tab.App.PackageTreeWidth;

        if (tab.IsEditor)
        {
            Changes = new PackageChanges(tab, root, this);
        }
    }

    public override Task LoadAsync(Job job)
    {
        GoTo(Root);
        return job.Wait(Files.Sorted);
    }

    public override void Build(Ui ui)
    {
        if (IsFullscreen)
        {
            BuildContent(ui);
            return;
        }

        using (ui.Split(SmallestListWidth))
        {
            var lastWidth = TreeWidth;

            using (ui.Panel("Folders", ref TreeWidth, SmallestTreeWidth))
            {
                SearchBar.Build(ui);

                using (ui.Stack())
                {
                    ui.NextIsMain();

                    using (ui.Page(TreePage))
                    {
                        BuildTree(ui);
                    }

                    SearchBar.BuildError(ui);
                }
            }

            if (TreeWidth != lastWidth)
            {
                Tab.App.PackageTreeWidth = TreeWidth;
            }

            using (ui.SplitRest(isSoft: true))
            {
                BuildPathRow(ui);
                BuildContent(ui);
            }
        }

        HandleFind(ui);

        if (Preview.Shown == null)
        {
            HandleGoUp(ui);
        }
    }

    /// <summary>Handles the keys that go from the folder of the list to the one around.</summary>
    private void HandleGoUp(Ui ui)
    {
        var isBackspace = ui.Shortcut(new(Key.Backspace));
        var isAltUp = ui.Shortcut(new(Key.Up, Alt: true));

        if (isBackspace || isAltUp)
        {
            GoUp();
        }
    }

    /// <summary>Handles the key for the search of the package. A previewed text gets the key, unless the tree or the search bar has the focus.</summary>
    private void HandleFind(Ui ui)
    {
        var find = new Shortcut(Key.F, Ctrl: true);
        var hasText = Preview.Shown is { } shown && ui.HasShortcut(shown.Page, find);
        var hasFocus = SearchBar.HasFocus || Tab.App.Windows[0].Content.HasFocusIn(TreePage);

        if ((!hasText || hasFocus) && ui.Shortcut(find))
        {
            SearchBar.FocusText();
        }
    }

    /// <summary>Builds the preview or the list, with the next preview behind.</summary>
    private void BuildContent(Ui ui)
    {
        using (ui.Stack())
        {
            Preview.BuildNext(ui);

            if (Preview.Shown == null)
            {
                using (ui.Page(FilesPage))
                using (ui.Area())
                {
                    BuildFiles(ui);
                }
            }
            else
            {
                ui.BuildPage(Preview.Shown.Page);
            }

            Preview.BuildLoadingBar(ui);
        }
    }

    /// <summary>Builds the row above the files.</summary>
    private void BuildPathRow(Ui ui)
    {
        using (ui.ToolRow("Path", roundsContent: true))
        {
            using (ui.Disable(!History.CanGoBack))
            {
                var isPressed = ui.IconButton("Back", AppIcons.Icons["NavigateBack"], isFlat: true);
                var isKey = ui.Shortcut(new(Key.Back));
                var isAltLeft = ui.Shortcut(new(Key.Left, Alt: true));

                if (isPressed || isKey || isAltLeft)
                {
                    ShowVisit(History.GoBack());
                }
            }

            using (ui.Disable(!History.CanGoForward))
            {
                var isPressed = ui.IconButton("Forward", AppIcons.Icons["NavigateForward"], isFlat: true);
                var isKey = ui.Shortcut(new(Key.Forward));
                var isAltRight = ui.Shortcut(new(Key.Right, Alt: true));

                if (isPressed || isKey || isAltRight)
                {
                    ShowVisit(History.GoForward());
                }
            }

            PathBar.Build(ui);
            SearchBar.BuildChips(ui);

            if (Preview.Shown == null)
            {
                ViewOptions.Build(ui);
            }
        }
    }

    private void BuildTree(Ui ui)
    {
        ui.NextIsMain();
        var result = ui.Tree("Folders", Tree);
        Preview.FollowSelection(result.Item.File);

        if (result is { Action: RowAction.Opened, Item.File: { } file })
        {
            Preview.Close();
            OpenFile(file);
        }

        // The right button only selects the row for its commands
        if (result is { Action: RowAction.Selected, Button: not MouseButton.Right })
        {
            Show(result.Item);
        }

        if (result.Menu is { } menu)
        {
            BuildMenu(ui, menu);
        }
    }

    /// <summary>Shows the folder or the preview of a file that the user has selected in the tree.</summary>
    private void Show(PackageItem item)
    {
        if (item.Folder != null)
        {
            GoTo(item.Folder);
        }
        else if (QuickPreview.CanPreview(item.File!))
        {
            // The load of the same file goes on
            SearchJob?.Cancel();
            Preview.Load(item.File!);
        }
        else
        {
            Preview.Close();
        }
    }

    /// <summary>Builds the grid or the table. Both show the same rows, with the same selection and place.</summary>
    private RowResult<PackageItem> BuildRows(Ui ui)
    {
        ui.NextIsMain();

        if (!ViewOptions.ShowsGrid)
        {
            Thumbnails.Stop();
            return ui.Table("Files", Files);
        }

        var iconSize = ViewOptions.IconSize;
        var result = ui.Grid("Files", Files, iconSize, out var zoomSteps);
        Thumbnails.Update(Files, ui.ToPixels(iconSize));

        if (zoomSteps != 0)
        {
            ViewOptions.Zoom(zoomSteps);
        }

        return result;
    }

    private void BuildFiles(Ui ui)
    {
        var result = BuildRows(ui);

        if (result.Action == RowAction.Selected)
        {
            MoveCount++;
        }

        if (result.Action == RowAction.Opened)
        {
            if (result.Item is { IsParent: true, Folder: { } parent })
            {
                ReturnTo(parent);
            }
            else if (result.Item.Folder is { } folder)
            {
                ShowVisit(History.Add(new PackageVisit(folder)));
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
            BuildMenu(ui, menu);
        }
    }

    private void BuildMenu(Ui ui, RowMenu<PackageItem> menu)
    {
        if (Changes != null)
        {
            PackageEditorMenu.Build(ui, Tab, Changes, menu);
        }
        else
        {
            Menu.Build(ui, this, menu);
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
            Tree.Reveal(item.File);
        }
    }

    /// <summary>Shows a folder as a new step of the history, from the start.</summary>
    private void GoTo(PackageFolder folder)
    {
        MoveCount++;
        ShowFolder(History.Add(new PackageVisit(folder)), folder);
    }

    /// <summary>Cancels the search and the preview that load. The content stays.</summary>
    private void CancelLoads()
    {
        SearchJob?.Cancel();
        Preview.CancelLoad();
    }

    /// <summary>Shows a folder at the place of a step, in place of a preview or a search that still runs.</summary>
    /// <param name="visit">Current step of the history.</param>
    /// <param name="folder">Folder of the step.</param>
    /// <param name="left">Folder that gets the focus when the list has a row for it, or null.</param>
    private void ShowFolder(PackageVisit visit, PackageFolder folder, PackageFolder? left = null)
    {
        CancelLoads();
        SetFolder(visit, folder, left);
        Preview.CloseAfter(Files.Sorted);
    }

    /// <summary>Puts a folder into the list and the path. A preview stays.</summary>
    /// <inheritdoc cref="ShowFolder" path="/param"/>
    private void SetFolder(PackageVisit visit, PackageFolder folder, PackageFolder? left)
    {
        Files.ApplyFilter(SearchBar.Request.Filter);
        Files.Show(visit, folder, left);
        ShownFolder = folder;
    }

    /// <summary>Shows a step at the place where the list was, with the focus on the folder that the user leaves. Opens a folder in the tree too.</summary>
    /// <param name="visit">Current step of the history.</param>
    private void ShowVisit(PackageVisit visit)
    {
        MoveCount++;

        if (visit.Folder is { } folder)
        {
            ShowFolder(visit, folder, left: Files.Folder);
            Tree.Reveal(folder, opens: true);
            return;
        }

        SearchBar.Set(visit.Search!);

        if (visit == Files.Visit)
        {
            // The list still has the results, because a newer search has not ended
            CancelLoads();
            Preview.Close();
        }
        else
        {
            StartSearch(visit);
        }
    }

    /// <summary>Goes to a folder that is open or was open before, at the place of the last visit.</summary>
    public void ReturnTo(PackageFolder folder)
    {
        var visit = new PackageVisit(folder);

        if (History.FindLast(folder) is { } last)
        {
            visit.Place = last.Place;
        }

        ShowVisit(History.Add(visit));
    }

    private void GoUp()
    {
        if (Files.Folder?.Parent is { } parent)
        {
            ReturnTo(parent);
        }
    }

    /// <summary>Goes to the deepest folder of a path that exists. A file at the end is only selected in the tree.</summary>
    public void EnterPath(string path)
    {
        var (folder, file) = Root.FindDeepest(path);
        GoTo(folder);

        if (file == null)
        {
            Tree.Reveal(folder, opens: true);
        }
        else
        {
            Tree.Reveal(file);
        }
    }

    /// <summary>Shows the results of the values in the search bar.</summary>
    public void Search()
    {
        var visit = History.Add(new PackageVisit(SearchBar.Request));

        // The same search again also shows from the start
        visit.Place = default;
        MoveCount++;
        StartSearch(visit);
    }

    /// <summary>Goes from the results of a search, or one that still runs, to the folder before.</summary>
    public void EndSearch()
    {
        if (History.CurrentVisit.Search != null)
        {
            ReturnTo(ShownFolder);
        }
    }

    /// <summary>Changes the filters or the folder of the current search, which then starts again. Without one, filters the folder.</summary>
    /// <param name="change">Callback that returns a request with the change.</param>
    public void ApplyFilters(Func<SearchRequest, SearchRequest> change)
    {
        var visit = History.CurrentVisit;

        if (visit.Search is { } search)
        {
            var changed = change(search);

            if (!changed.HasLimit)
            {
                // Back then shows the results again
                EndSearch();
                return;
            }

            visit.Search = changed;
            visit.Place = default;
            History.DropEqualSteps();
            MoveCount++;
            StartSearch(visit);
        }
        else if (SearchBar.Request.Filter != Files.Filter)
        {
            MoveCount++;
            CancelLoads();
            Files.ApplyFilter(SearchBar.Request.Filter);
            Preview.CloseAfter(Files.Sorted);
        }
    }

    private void StartSearch(PackageVisit visit)
    {
        CancelLoads();
        Tab.Jobs.Restart(ref SearchJob, "Search", job => SearchAsync(visit, job));
    }

    private async Task SearchAsync(PackageVisit visit, Job job)
    {
        var request = visit.Search!;
        var package = Tab.Context!.CurrentPackage!;

        using var cover = request.ReadsContents ? new TabCover(Tab, "Searching file contents…", job) : null;

        try
        {
            var (files, notSearched) = await job.RunLong(() =>
            {
                var (matches, notSearched) = request.Find(Root, package, cover?.Progress, cover?.Token ?? job.Token);

                // Rows with the same type or folder keep this order
                var sorted = matches.OrderBy(static file => file.GetFileName(), StringComparer.Ordinal);
                return (sorted.Select(static file => new PackageItem(file)).ToArray(), notSearched);
            });

            ShowResults(visit, files, notSearched, isCancelled: cover is { IsCancelled: true });
        }
        catch (Exception) when (!job.IsCancelled)
        {
            // Behind the dialog with the error
            ShowResults(visit, files: [], notSearched: 0, isCancelled: false);
            throw;
        }
    }

    private void ShowResults(PackageVisit visit, PackageItem[] files, int notSearched, bool isCancelled)
    {
        Files.ShowResults(visit, files);
        Preview.CloseAfter(Files.Sorted);
        PathBar.SetResult(notSearched, isCancelled);
    }

    /// <summary>Starts a task that scans for deleted files, and adds their row to the tree at the end.</summary>
    public void RecoverFiles()
    {
        var place = CurrentPlace;

        Recovery = Tab.App.StartTask("Scanning for deleted files…", path: null, Tab.Context, async (task, job) =>
        {
            task.Progress.Report("Scanning for deleted files. This may take a while…");

            var scan = new DeletedFileScan(task.Context!.CurrentPackage!, task.Progress, job.Token);
            var folder = await job.RunLong(() => DeletedFileScan.CreateFolder(scan.Run()));

            task.Result = scan.Summary;
            ShowRecoveredFiles(folder, place);
        });
    }

    /// <summary>Adds the row for the recovered files, and shows them unless the user has gone somewhere else.</summary>
    /// <param name="folder">Top folder of the recovered files.</param>
    /// <param name="place">Place of the user at the start of the scan.</param>
    private void ShowRecoveredFiles(PackageFolder folder, UserPlace place)
    {
        var hasStayed = Tab.App.ActiveTab == Tab && CurrentPlace == place && !PathBar.IsEditing;
        Tree.AddRecoveredFiles(folder);

        if (hasStayed && folder.SortedItems.Length > 0)
        {
            GoTo(folder);
            Tree.Reveal(folder, opens: true);
        }
    }

    /// <summary>Shows a folder that was created, and scrolls the tree there without selecting it.</summary>
    public void ShowNewFolder(PackageFolder folder)
    {
        Tree.ShowFolder(folder);
        Files.Refresh(replaced: [], removed: []);
    }

    /// <summary>Shows the files and folders that the package has now, also after a rename. The list leaves a removed folder for the closest one that is left.</summary>
    /// <param name="replaced">New file for each replaced one.</param>
    /// <param name="removed">Files that were removed without a new one.</param>
    /// <param name="opened">Folder to open in the tree, or null.</param>
    public void ShowChange(Dictionary<PackageEntry, PackageEntry> replaced, HashSet<PackageEntry> removed, PackageFolder? opened)
    {
        var replacedRows = replaced.ToDictionary(static file => new PackageItem(file.Key), static file => new PackageItem(file.Value));
        History.FollowChange(replacedRows, removed);
        Tree.ShowChange(replacedRows, opened);
        Thumbnails.FollowChange(replaced, removed);
        Files.Refresh(replacedRows, removed);
        SearchBar.FollowChange();
        PathBar.FollowChange();
        Preview.FollowChange(removed);
        UpdateShownFolder();
    }

    /// <summary>Starts a running search again, or leaves a removed folder.</summary>
    private void UpdateShownFolder()
    {
        ShownFolder = ShownFolder.FindClosest();

        // The search can have found removed files already
        if (SearchJob is { IsCancelled: false, Ended.IsCompleted: false })
        {
            StartSearch(History.CurrentVisit);
        }
        else if (Files.Folder is { IsRemoved: true })
        {
            SetFolder(History.Add(new PackageVisit(ShownFolder)), ShownFolder, left: null);
        }
    }

    public override void Stop()
    {
        foreach (var preview in Previews)
        {
            preview.View?.Stop();
        }
    }

    /// <summary>Closes the previews, and cancels the scan for deleted files, whose result has no place any more.</summary>
    public override async ValueTask DisposeAsync()
    {
        Recovery?.Job.Cancel();
        await Preview.CloseAsync();
        await base.DisposeAsync();
    }

    private void OpenFile(PackageEntry file) => Tab.App.Open(new VrfGuiContext(file, Tab.Context!), openedFrom: Tab);
}
