using System.IO;
using System.Linq;
using System.Threading.Tasks;
using ValveResourceFormat.App.Main;
using ValveResourceFormat.IO;
using ValveResourceFormat.UI.Base;
using ValveResourceFormat.UI.Controls;
using ValveResourceFormat.UI.Core;

namespace ValveResourceFormat.App.PackageBrowser;

/// <summary>Controls for a search in a package, above the list of files.</summary>
/// <param name="tab">Tab of the package.</param>
/// <param name="tree">Tree of the package.</param>
internal sealed class SearchBar(Tab tab, PackageTree tree)
{
    /// <summary>Largest width of the search type, in pixels at 100% scale. The text gets the rest.</summary>
    private const int TypeWidth = 190;

    /// <summary>Names in the order of <see cref="PackageSearchType"/>.</summary>
    public static readonly string[] SearchTypeNames = ["File name", "Full path", "File contents", "File contents hex bytes"];

    private const string NoFolderText = "Search only in: no folder selected";

    private static readonly string[] LoadingItems = ["Loading asset info\u2026"];
    private static readonly string[] NoAssetInfoItems = ["No asset info"];

    private readonly string Placeholder = $"Search in {Path.GetFileName(tab.Context!.FileName)}";

    /// <summary>Page around the controls, for the focus and for Enter and Escape.</summary>
    private readonly Page Page = new();

    /// <summary>Last row that was selected in the tree.</summary>
    private PackageItem TreeItem;

    /// <summary>Whether the folder of <see cref="Request"/> is <see cref="TreeFolder"/>, also after a change of the package.</summary>
    private bool FollowsTree;

    private bool ShowsFilters;

    /// <summary>Reason why nothing can be found with the text, or null.</summary>
    private string? Error;

    private string FiltersText = "Filters";

    private string FolderText = NoFolderText;

    /// <summary>Items of the dropdown for the extension. The first one stands for any.</summary>
    private string[] Extensions = [];

    /// <summary>Task of <see cref="LoadAssetInfoAsync"/>, or null until the filters show.</summary>
    private Task<PackageAssetInfo?>? AssetInfoLoad;

    /// <summary>Items of the dropdown for the key. The first one stands for no filter.</summary>
    private string[] KeyItems = [];

    /// <summary>Key that <see cref="ValueItems"/> belongs to, or null.</summary>
    private string? ValuesKey;

    /// <summary>Items of the dropdown for the value. The first one stands for any.</summary>
    private string[] ValueItems = [];

    /// <summary>Asset info that <see cref="KeyItems"/> belongs to, or null. Never null for a <see cref="Request"/> with a key.</summary>
    public PackageAssetInfo? AssetInfo { get; private set; }

    /// <summary>Values that the controls show.</summary>
    public SearchRequest Request { get; private set; } = new(new PackageSearchQuery(string.Empty, PackageSearchType.FileName));

    /// <summary>Folder of the selected row in the tree, or null for a top folder.</summary>
    private PackageFolder? TreeFolder => GetSearchable(TreeItem.Folder ?? tree.FindFolder(TreeItem.File!));

    private bool CanSearch => Error == null && Request.HasLimit;

    /// <summary>Whether a control of the bar has the focus.</summary>
    public bool HasFocus => tab.App.Windows[0].Content.HasFocusIn(Page);

    /// <summary>Changes <see cref="Request"/> and the texts that depend on it. The folder of the tree takes the place of a removed one.</summary>
    private void Set(SearchRequest request)
    {
        if (FollowsTree || request.Folder is { IsRemoved: true })
        {
            request = request with { Folder = TreeFolder };
        }

        Request = request;
        Error = PackageSearch.GetError(request.Query);

        var count = request.FilterCount;
        FiltersText = count > 0 ? $"Filters ({count})" : "Filters";
        FolderText = request.Folder == null ? NoFolderText : $"Search only in: {request.Folder.GetPath()}/";
    }

    private void Set(PackageSearchQuery query) => Set(Request with { Query = query });

    /// <summary>Offers the folder of the selected row of the tree, once after each change and each click. Call in each build.</summary>
    /// <param name="item">Item of the selected row.</param>
    /// <param name="isClicked">Whether the user has just chosen the row, also when it was selected before.</param>
    public void FollowTree(PackageItem item, bool isClicked)
    {
        if (item == TreeItem && !isClicked)
        {
            return;
        }

        TreeItem = item;
        FollowsTree = true;
        Set(Request);
    }

    /// <summary>Keeps the folder of <see cref="Request"/>, although the tree goes to the row of a file from the list.</summary>
    public void IgnoreTree(PackageItem item)
    {
        TreeItem = item;
        FollowsTree = false;
    }

    /// <summary>Shows the values of an earlier search again.</summary>
    public void Restore(SearchRequest request)
    {
        // The filter goes on with the folder of the tree when the search has none
        FollowsTree = request.Folder == null;
        Set(request);
        UpdateExtensions();
    }

    /// <summary>Moves the focus into the search text, and selects the text.</summary>
    public void FocusText() => Page.FocusMain();

    /// <summary>Limits the next search to a folder, and moves the focus into the search text. A top folder limits nothing.</summary>
    public void SearchInFolder(PackageFolder folder)
    {
        FollowsTree = false;
        Set(Request with { Folder = GetSearchable(folder), IsOnlyInFolder = true });
        ShowsFilters = true;
        OpenFilters();
        FocusText();
    }

    /// <summary>Prepares the items of the filters, and starts to load the asset info.</summary>
    private void OpenFilters()
    {
        UpdateExtensions();
        AssetInfoLoad ??= LoadAssetInfoAsync();
    }

    /// <summary>Takes over the extensions and the name of the folder after a change of the package.</summary>
    public void FollowChange()
    {
        UpdateExtensions();
        Set(Request);
    }

    /// <summary>Lists the extensions that the package has now, and the chosen one, which can be gone.</summary>
    private void UpdateExtensions()
    {
        // Without a lock, because a cover blocks the tab while another thread changes the package
        var extensions = tab.Context!.CurrentPackage!.Entries?.Keys ?? Enumerable.Empty<string>();

        if (Request.Extension is { } chosen)
        {
            extensions = extensions.Union([chosen]);
        }

        Extensions = ["Any extension", .. extensions.Order(PackageAssetInfo.NumericComparer)];
    }

    /// <summary>Collects the searchable values from the asset info of the package.</summary>
    /// <returns>Task that ends with null for no values, and for a file that can't be read.</returns>
    private async Task<PackageAssetInfo?> LoadAssetInfoAsync()
    {
        PackageAssetInfo? assetInfo = null;
        var context = tab.Context!;

        await tab.Jobs.Start("Load asset info", async job =>
        {
            try
            {
                if (await job.Wait(context.LoadToolsAssetInfoAsync(tab.App.Jobs)) is { } toolsAssetInfo)
                {
                    assetInfo = await job.RunLong(() => PackageAssetInfo.Create(toolsAssetInfo));
                }
            }
            catch (Exception e) when (!job.IsCancelled)
            {
                // The search still works without the filter
                Log.Warn(nameof(SearchBar), $"Failed to read the asset info of \"{context.FileName}\": {e}");
            }
        }).Ended;

        return assetInfo;
    }

    /// <summary>Builds the bar over the free width.</summary>
    /// <returns>Whether the user starts a search with <see cref="Request"/>.</returns>
    public bool Build(Ui ui)
    {
        using (ui.Page(Page))
        {
            var starts = BuildText(ui);

            if (Error != null)
            {
                ui.Label(Error, wraps: true);
            }

            if (ShowsFilters)
            {
                BuildOptions(ui);
                BuildFilters(ui);
            }

            if (ui.Shortcut(new(Key.Escape)))
            {
                Page.ReturnFocus();
            }

            return starts;
        }
    }

    private bool BuildText(Ui ui)
    {
        using (ui.Row(wraps: true, hasSpacing: true))
        {
            var text = Request.Query.Text;
            ui.NextIsMain();

            if (ui.TextField("Search text", ref text, Placeholder))
            {
                Set(Request.Query with { Text = text });
            }

            var type = (int)Request.Query.Type;
            ui.NextMaxWidth(TypeWidth);

            if (ui.Dropdown("Search type", ref type, SearchTypeNames))
            {
                Set(Request.Query with { Type = (PackageSearchType)type });
            }

            bool starts;

            using (ui.Disable(!CanSearch))
            {
                var isPressed = ui.Button("Find");
                var isEnter = ui.Shortcut(new(Key.Enter));
                starts = isPressed || isEnter;
            }

            if (ui.FoldButton(FiltersText, ref ShowsFilters, isOn: Request.FilterCount > 0) && ShowsFilters)
            {
                OpenFilters();
            }

            return starts;
        }
    }

    private void BuildOptions(Ui ui)
    {
        using (ui.Row(wraps: true, hasSpacing: true))
        {
            var query = Request.Query;
            var matchCase = query.MatchCase;
            var wholeWord = query.WholeWord;
            var useRegex = query.UseRegex;
            var allWords = query.AllWords;

            using (ui.Disable(query.Type == PackageSearchType.FileContentsHex))
            {
                if (ui.Checkbox("Match case", ref matchCase))
                {
                    Set(query with { MatchCase = matchCase });
                }

                if (ui.Checkbox("Whole word", ref wholeWord))
                {
                    Set(query with { WholeWord = wholeWord });
                }

                if (ui.Checkbox("Regex", ref useRegex))
                {
                    Set(query with { UseRegex = useRegex });
                }

                using (ui.Disable(query.UseRegex))
                {
                    if (ui.Checkbox("All words", ref allWords))
                    {
                        Set(query with { AllWords = allWords });
                    }
                }
            }

            var isOnlyInFolder = Request.IsOnlyInFolder;

            using (ui.Disable(Request.Folder == null))
            {
                if (ui.Checkbox(FolderText, ref isOnlyInFolder))
                {
                    Set(Request with { IsOnlyInFolder = isOnlyInFolder });
                }
            }
        }
    }

    private void BuildFilters(Ui ui)
    {
        using (ui.Row(wraps: true, hasSpacing: true))
        {
            using (ui.Row("Extension:", wraps: true))
            {
                var extension = FindItem(Extensions, Request.Extension);

                if (ui.Dropdown(string.Empty, ref extension, Extensions))
                {
                    Set(Request with { Extension = GetItem(Extensions, extension) });
                }
            }

            using (ui.Row("Asset info filter:", wraps: true))
            {
                BuildKey(ui);
            }

            if (Request.AssetInfoKey != null)
            {
                BuildValue(ui);
            }
        }
    }

    private void BuildKey(Ui ui)
    {
        var loading = AssetInfoLoad!;

        if (loading.IsCompleted && loading.Result != AssetInfo)
        {
            AssetInfo = loading.Result;
            KeyItems = ["(No filter)", .. AssetInfo!.Keys];
        }

        var items = KeyItems;

        if (AssetInfo == null)
        {
            items = loading.IsCompleted ? NoAssetInfoItems : LoadingItems;
        }

        var key = FindItem(items, Request.AssetInfoKey);

        using (ui.Disable(AssetInfo == null))
        {
            if (ui.Dropdown(string.Empty, ref key, items))
            {
                Set(Request with { AssetInfoKey = GetItem(items, key), AssetInfoValue = null });
            }
        }
    }

    private void BuildValue(Ui ui)
    {
        if (Request.AssetInfoKey != ValuesKey)
        {
            ValuesKey = Request.AssetInfoKey;
            ValueItems = ["(Any value)", .. AssetInfo!.GetValues(ValuesKey!)];
        }

        var value = FindItem(ValueItems, Request.AssetInfoValue);

        if (ui.Dropdown("Asset info value", ref value, ValueItems))
        {
            Set(Request with { AssetInfoValue = GetItem(ValueItems, value) });
        }
    }

    /// <summary>Returns the folder, or null for a top folder or a removed one, which no search is limited to.</summary>
    private static PackageFolder? GetSearchable(PackageFolder? folder) => folder is { Parent: not null, IsRemoved: false } ? folder : null;

    /// <summary>Finds the index of a value among the items of a dropdown. Null is the first item.</summary>
    private static int FindItem(string[] items, string? value) => value == null ? 0 : Array.IndexOf(items, value, 1);

    /// <summary>Gets the value of an item, or null for the first one.</summary>
    private static string? GetItem(string[] items, int index) => index == 0 ? null : items[index];
}
