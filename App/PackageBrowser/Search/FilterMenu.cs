using System.Linq;
using System.Threading.Tasks;
using ValveResourceFormat.App.Files;
using ValveResourceFormat.App.Main;
using ValveResourceFormat.IO;
using ValveResourceFormat.UI.Base;
using ValveResourceFormat.UI.Controls;
using ValveResourceFormat.UI.Core;

namespace ValveResourceFormat.App.PackageBrowser;

/// <summary>Filters for the files of a package, and the rarer options of a search, in a popover.</summary>
/// <param name="tab">Tab of the package.</param>
/// <param name="searchBar">Owner of the values.</param>
internal sealed class FilterMenu(Tab tab, SearchBar searchBar)
{
    private static readonly string[] LoadingItems = ["Loading asset info\u2026"];
    private static readonly string[] NoAssetInfoItems = ["No asset info"];

    /// <summary>Items of the dropdown for the extension. The first one stands for any.</summary>
    private string[] Extensions = [];

    /// <summary>Task of <see cref="LoadAssetInfoAsync"/>, or null before the popover first opens.</summary>
    private Task? AssetInfoLoad;

    /// <summary>Searchable values, or null before the load and for a package without any.</summary>
    private PackageAssetInfo? AssetInfo;

    /// <summary>Items of the dropdown for the key. With <see cref="AssetInfo"/>, the first one stands for no filter.</summary>
    private string[] KeyItems = LoadingItems;

    /// <summary>Key that <see cref="ValueItems"/> belongs to, or null.</summary>
    private string? ValuesKey;

    /// <summary>Items of the dropdown for the value. The first one stands for any.</summary>
    private string[] ValueItems = [];

    private FileFilter Filter => searchBar.Request.Filter;

    private Action<Ui> BuildContent => field ??= Build;

    /// <summary>Builds the button that opens the filters.</summary>
    /// <param name="ui">Builder of the content.</param>
    /// <param name="count">Number of active filters.</param>
    public void BuildButton(Ui ui, int count)
    {
        if (ui.PopoverButton("Filters", AppIcons.Icons["Filter"], count, BuildContent))
        {
            Open();
        }
    }

    /// <summary>Lists the extensions that the package has now, and starts to load the asset info.</summary>
    private void Open()
    {
        // Without a lock, because a cover blocks the tab while another thread changes the package
        var extensions = tab.Context!.CurrentPackage!.Entries?.Keys ?? Enumerable.Empty<string>();

        if (Filter.Extension is { } chosen)
        {
            extensions = extensions.Union([chosen]);
        }

        Extensions = ["Any extension", .. extensions.Order(PackageAssetInfo.NumericComparer)];
        AssetInfoLoad ??= LoadAssetInfoAsync();
    }

    /// <summary>Sets <see cref="AssetInfo"/> from the files of the package.</summary>
    private async Task LoadAssetInfoAsync()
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
                Log.Warn(nameof(FilterMenu), $"Failed to read the asset info of \"{context.FileName}\": {e}");
            }
        }).Ended;

        AssetInfo = assetInfo;
        KeyItems = assetInfo == null ? NoAssetInfoItems : ["(No filter)", .. assetInfo.Keys];
    }

    /// <summary>Builds the content of the popover.</summary>
    private void Build(Ui ui)
    {
        using (ui.Column())
        {
            for (var i = 0; i < FileKind.All.Length; i += 2)
            {
                using (ui.Row())
                {
                    BuildKind(ui, FileKind.All[i]);
                    BuildKind(ui, FileKind.All[i + 1]);
                }
            }
        }

        BuildExtension(ui);
        BuildKey(ui);

        if (Filter.AssetInfo is { } assetInfo)
        {
            BuildValue(ui, assetInfo);
        }

        BuildOptions(ui);

        if (ui.Shortcut(new(Key.Enter)))
        {
            ui.ClosePopover();
            searchBar.Submit();
        }
    }

    private void BuildKind(Ui ui, FileKind kind)
    {
        using (ui.Item(kind))
        {
            var isOn = Filter.Kind == kind;

            if (ui.FilterButton(kind.Name, kind.Icon, ref isOn))
            {
                var chosen = isOn ? kind : null;
                searchBar.Apply(Filter with { Kind = chosen, Extension = null });
            }
        }
    }

    private void BuildExtension(Ui ui)
    {
        using (ui.Column("Extension"))
        {
            var extension = FindItem(Extensions, Filter.Extension);

            if (ui.Dropdown(string.Empty, ref extension, Extensions))
            {
                searchBar.Apply(Filter with { Kind = null, Extension = GetItem(Extensions, extension) });
            }
        }
    }

    private void BuildKey(Ui ui)
    {
        using (ui.Column("Asset info filter"))
        using (ui.Disable(AssetInfo == null))
        {
            var key = FindItem(KeyItems, Filter.AssetInfo?.Key);

            if (ui.Dropdown(string.Empty, ref key, KeyItems))
            {
                var assetInfo = key == 0 ? null : new AssetInfoFilter(AssetInfo!, KeyItems[key]);
                searchBar.Apply(Filter with { AssetInfo = assetInfo });
            }
        }
    }

    private void BuildValue(Ui ui, AssetInfoFilter assetInfo)
    {
        if (assetInfo.Key != ValuesKey)
        {
            ValuesKey = assetInfo.Key;
            ValueItems = ["(Any value)", .. assetInfo.Source.GetValues(ValuesKey)];
        }

        using (ui.Column("Asset info value"))
        {
            var value = FindItem(ValueItems, assetInfo.Value);

            if (ui.Dropdown(string.Empty, ref value, ValueItems))
            {
                searchBar.Apply(Filter with { AssetInfo = assetInfo with { Value = GetItem(ValueItems, value) } });
            }
        }
    }

    /// <summary>Builds the options that count with the next search. After a change, the popover gives the focus to the search text.</summary>
    private void BuildOptions(Ui ui)
    {
        var query = searchBar.Request.Query;
        var type = (int)query.Type;

        using (ui.Column("Search type"))
        {
            if (ui.Dropdown(string.Empty, ref type, SearchBar.SearchTypeNames))
            {
                searchBar.Set(query with { Type = (PackageSearchType)type });
                searchBar.FocusText();
            }
        }

        var allWords = query.AllWords;

        using (ui.Disable(query.UseRegex || query.Type == PackageSearchType.FileContentsHex))
        {
            if (ui.Checkbox("All words", ref allWords))
            {
                searchBar.Set(query with { AllWords = allWords });
                searchBar.FocusText();
            }
        }
    }

    /// <summary>Finds the index of a value among the items of a dropdown. Null is the first item.</summary>
    private static int FindItem(string[] items, string? value) => value == null ? 0 : Array.IndexOf(items, value, 1);

    /// <summary>Gets the value of an item, or null for the first one.</summary>
    private static string? GetItem(string[] items, int index) => index == 0 ? null : items[index];
}
