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

/// <summary>Content of a package, with the folders on the left. On the right are the files of one of them or of a search, or the preview of a file.</summary>
internal sealed class PackageView : View
{
    /// <summary>Smallest width of the right side in pixels at 100% scale, which the three columns of the list need.</summary>
    private const int SmallestListWidth = 190;

    /// <summary>Width of the slider for the size of the icons, in pixels at 100% scale.</summary>
    private const int SizeSliderWidth = 110;

    /// <summary>Largest width of the dropdown that sorts the grid, in pixels at 100% scale.</summary>
    private const int SortWidth = 90;

    private static readonly string[] ViewNames = ["List", "Grid"];

    /// <summary>Widths and heights of the icons in the grid, in pixels at 100% scale.</summary>
    private static readonly int[] IconSizes = [24, 64, 128, 192, 256];

    /// <summary>Place of the user in the package.</summary>
    /// <param name="MoveCount">Value of <see cref="MoveCount"/>.</param>
    /// <param name="Path">Text of the path box.</param>
    /// <param name="TreeRow">Selected row of the tree.</param>
    /// <param name="ListRow">Focused row of the list, or the default value for none. A held key changes the row before <see cref="MoveCount"/>.</param>
    private readonly record struct UserPlace(int MoveCount, string Path, PackageItem TreeRow, PackageItem ListRow);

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

    /// <summary>Summary of the results in the list, or null for a folder.</summary>
    private SearchSummary? Summary;

    /// <summary>Text of the path box: path of <see cref="ShownFolder"/>, or what the user types.</summary>
    private string Path = string.Empty;

    /// <summary>Folder that the list has shown last, which search results don't change.</summary>
    private PackageFolder ShownFolder;

    private Job? SearchJob;

    /// <summary>Last scan for deleted files, or null.</summary>
    private AppTask? Recovery;

    /// <summary>Width of the tree in pixels at 100% scale.</summary>
    private float TreeWidth;

    /// <summary>Whether the files show as a grid of icons, and not as a list.</summary>
    private bool ShowsGrid = Settings.Config.PackageGridView != 0;

    /// <summary>Index in <see cref="IconSizes"/>.</summary>
    private int IconSizeIndex = Settings.Config.PackageGridSize;

    /// <summary>Number of steps, searches and selections in the list so far.</summary>
    private int MoveCount;

    private UserPlace CurrentPlace => new(MoveCount, Path, Tree.SelectedRow, Files.Place.Focused);

    public SearchBar SearchBar { get; }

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
        SearchBar = new SearchBar(tab, Tree);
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

            using (ui.Panel("Folders", ref TreeWidth))
            {
                ui.NextIsMain();

                using (ui.Page(TreePage))
                {
                    BuildTree(ui);
                }
            }

            if (TreeWidth != lastWidth)
            {
                Tab.App.PackageTreeWidth = TreeWidth;
            }

            using (ui.SplitRest(isSoft: true))
            {
                using (ui.Bar("Search"))
                {
                    BuildPath(ui);

                    if (SearchBar.Build(ui))
                    {
                        Search();
                    }
                }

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
                    BuildViewOptions(ui);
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

    /// <summary>Builds Back, Forward and the path box in a row.</summary>
    private void BuildPath(Ui ui)
    {
        using (ui.Row(hasSpacing: true))
        {
            using (ui.Disable(!History.CanGoBack))
            {
                var isPressed = ui.IconButton("Back", AppIcons.Icons["NavigateBack"]);
                var isKey = ui.Shortcut(new(Key.Back));
                var isAltLeft = ui.Shortcut(new(Key.Left, Alt: true));

                if (isPressed || isKey || isAltLeft)
                {
                    ShowVisit(History.GoBack());
                }
            }

            using (ui.Disable(!History.CanGoForward))
            {
                var isPressed = ui.IconButton("Forward", AppIcons.Icons["NavigateForward"]);
                var isKey = ui.Shortcut(new(Key.Forward));
                var isAltRight = ui.Shortcut(new(Key.Right, Alt: true));

                if (isPressed || isKey || isAltRight)
                {
                    ShowVisit(History.GoForward());
                }
            }

            ui.TextField("Path", ref Path, out var isSubmitted, placeholder: "Path");

            if (isSubmitted)
            {
                EnterPath(Path);
            }
        }
    }

    private void BuildTree(Ui ui)
    {
        ui.NextIsMain();
        var result = ui.Tree("Folders", Tree);
        SearchBar.FollowTree(result.Item, isClicked: result.Action == RowAction.Selected);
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

    /// <summary>Builds the row with the form of the list and the text about the results. Part of the list, so that the next preview has the whole height behind.</summary>
    private void BuildViewOptions(Ui ui)
    {
        using (ui.Column(hasSpacing: true))
        using (ui.Row(wraps: true, hasLargeSpacing: true))
        {
            var view = ShowsGrid ? 1 : 0;

            if (ui.RadioButtons("View", ref view, ViewNames, isRow: true))
            {
                SetView(view);
            }

            if (ShowsGrid)
            {
                BuildSizeSlider(ui);
                BuildSorting(ui);
            }

            Summary?.Build(ui, Files.ItemCount);
        }
    }

    private void BuildSizeSlider(Ui ui)
    {
        var size = (float)IconSizeIndex;
        ui.NextMaxWidth(SizeSliderWidth);

        if (ui.Slider("Thumbnail size", ref size, 0, IconSizes.Length - 1, step: 1, hasTicks: true))
        {
            SetIconSize((int)size);
        }
    }

    /// <summary>Builds the controls for the order of the grid, which has no headers.</summary>
    private void BuildSorting(Ui ui)
    {
        using (ui.Row(hasSpacing: true))
        {
            var column = Files.SortIndex;
            ui.NextMaxWidth(SortWidth);

            if (ui.Dropdown("Sort by", ref column, Files.SortTitles))
            {
                Files.SortBy(column);
            }

            var direction = Files.WantedIsDescending ? "Descending" : "Ascending";
            var icon = Files.WantedIsDescending ? "SortDown" : "SortUp";

            if (ui.IconButton(direction, AppIcons.Icons[icon]))
            {
                Files.TurnAround();
            }
        }
    }

    /// <param name="view">Index in <see cref="ViewNames"/>.</param>
    private void SetView(int view)
    {
        ShowsGrid = view == 1;
        Settings.Change(config => config with { PackageGridView = view });
    }

    /// <summary>Changes the size of the icons in the grid.</summary>
    /// <param name="index">Index in <see cref="IconSizes"/>. The closest one counts when there is none.</param>
    private void SetIconSize(int index)
    {
        var size = Math.Clamp(index, 0, IconSizes.Length - 1);
        IconSizeIndex = size;
        Settings.Change(config => config with { PackageGridSize = size });
    }

    /// <summary>Builds the grid or the table. Both show the same rows, with the same selection and place.</summary>
    private RowResult<PackageItem> BuildRows(Ui ui)
    {
        ui.NextIsMain();

        if (!ShowsGrid)
        {
            Thumbnails.Stop();
            return ui.Table("Files", Files);
        }

        var iconSize = IconSizes[IconSizeIndex];
        var result = ui.Grid("Files", Files, iconSize, out var zoomSteps);
        Thumbnails.Update(Files, ui.ToPixels(iconSize));

        if (zoomSteps != 0)
        {
            SetIconSize(IconSizeIndex + zoomSteps);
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
        else if (item.File != null && button == MouseButton.Right && Tree.Reveal(item.File))
        {
            SearchBar.IgnoreTree(item);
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

    /// <summary>Puts a folder into the list and the path box. A preview stays.</summary>
    /// <inheritdoc cref="ShowFolder" path="/param"/>
    private void SetFolder(PackageVisit visit, PackageFolder folder, PackageFolder? left)
    {
        Files.Show(visit, folder, left);
        Summary = null;
        ShownFolder = folder;
        Path = new PackageItem(folder).GetPath();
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

        SearchBar.Restore(visit.Search!);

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

    /// <summary>Goes to a folder from the list. The way up leads to the place of the last visit.</summary>
    private void EnterFolder(PackageFolder folder)
    {
        var visit = new PackageVisit(folder);

        // Files.Folder is null while search results are sorted, though the rows of a folder still show
        if (Files.Folder?.Parent == folder && History.FindLast(folder) is { } last)
        {
            visit.Place = last.Place;
        }

        ShowVisit(History.Add(visit));
    }

    private void GoUp()
    {
        if (Files.Folder?.Parent is { } parent)
        {
            EnterFolder(parent);
        }
    }

    /// <summary>Goes to the deepest folder of a path that exists. A file at the end is only selected in the tree. The text stays as typed.</summary>
    private void EnterPath(string path)
    {
        var (folder, file) = Root.FindDeepest(path);
        GoTo(folder);
        Path = path;

        if (file == null)
        {
            Tree.Reveal(folder, opens: true);
        }
        else
        {
            Tree.Reveal(file);
        }
    }

    private void Search()
    {
        // A folder that doesn't limit the search makes no other step of the history
        var folder = SearchBar.Request.SearchedFolder;
        var request = SearchBar.Request with { Folder = folder, IsOnlyInFolder = folder != null };
        var visit = History.Add(new PackageVisit(request));

        // The same search again also shows from the start
        visit.Place = default;
        MoveCount++;
        StartSearch(visit);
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
        var assetInfo = SearchBar.AssetInfo;

        using var cover = request.ReadsContents ? new TabCover(Tab, "Searching file contents…", job) : null;

        try
        {
            var (files, notSearched) = await job.RunLong(() =>
            {
                var (matches, notSearched) = request.Find(Root, package, assetInfo, cover?.Progress, cover?.Token ?? job.Token);

                // Rows with the same type or folder keep this order
                var sorted = matches.OrderBy(static file => file.GetFileName(), StringComparer.Ordinal);
                return (sorted.Select(static file => new PackageItem(file)).ToArray(), notSearched);
            });

            ShowResults(visit, files, new SearchSummary(request, notSearched, cover is { IsCancelled: true }));
        }
        catch (Exception) when (!job.IsCancelled)
        {
            // Behind the dialog with the error
            ShowResults(visit, files: [], new SearchSummary(request, notSearched: 0, isCancelled: false));
            throw;
        }
    }

    private void ShowResults(PackageVisit visit, PackageItem[] files, SearchSummary summary)
    {
        Files.ShowResults(visit, files);
        Preview.CloseAfter(Files.Sorted);
        Summary = summary;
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
        var hasStayed = Tab.App.ActiveTab == Tab && CurrentPlace == place;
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
        Summary?.FollowChange();
        SearchBar.FollowChange();
        Preview.FollowChange(removed);
        UpdateShownFolder();
    }

    /// <summary>Starts a running search again, or leaves a removed folder. Then shows the path that the folder has now.</summary>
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

        Path = new PackageItem(ShownFolder).GetPath();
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
