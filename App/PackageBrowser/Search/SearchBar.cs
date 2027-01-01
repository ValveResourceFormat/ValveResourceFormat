using System.IO;
using ValveResourceFormat.App.Files;
using ValveResourceFormat.App.Main;
using ValveResourceFormat.IO;
using ValveResourceFormat.UI.Controls;
using ValveResourceFormat.UI.Core;

namespace ValveResourceFormat.App.PackageBrowser;

/// <summary>Search text and filter button above the tree of a package, and the active filters above the files.</summary>
internal sealed class SearchBar
{
    /// <summary>Names in the order of <see cref="PackageSearchType"/>.</summary>
    public static readonly string[] SearchTypeNames = ["File name", "Full path", "File contents", "File contents hex bytes"];

    /// <summary><see cref="SearchChip.Id"/> of the folder, which shows only without results. The path has the folder of the results.</summary>
    private const string FolderChip = "folder";

    private readonly Tab Tab;
    private readonly PackageView View;
    private readonly FilterMenu FilterMenu;
    private readonly string Placeholder;

    /// <summary>Page around the search text and the buttons beside, for the focus and for Escape.</summary>
    private readonly Page Page = new();

    /// <summary>Reason why nothing can be found with the text, or null.</summary>
    private string? Error;

    /// <summary>Active filters and options of <see cref="Request"/>, with the folder at the end.</summary>
    private List<SearchChip> Chips = [];

    /// <summary>Values that the controls show. The search that shows can have another text and other options.</summary>
    public SearchRequest Request { get; private set; } = new(new PackageSearchQuery(string.Empty, PackageSearchType.FileName), FileFilter.None);

    /// <summary>Whether the search text or a button beside has the focus.</summary>
    public bool HasFocus => Tab.App.Windows[0].Content.HasFocusIn(Page);

    /// <param name="tab">Tab of the package.</param>
    /// <param name="view">View of the package, which searches and shows the results.</param>
    public SearchBar(Tab tab, PackageView view)
    {
        Tab = tab;
        View = view;
        FilterMenu = new FilterMenu(tab, this);
        Placeholder = $"Search in {Path.GetFileName(tab.Context!.FileName)}";
    }

    /// <summary>Changes <see cref="Request"/> for the next search.</summary>
    public void Set(SearchRequest request)
    {
        Request = request;
        Error = PackageSearch.GetError(request.Query);
        Chips = CreateChips(request);
    }

    /// <summary>Changes the text or an option, which count with the next search.</summary>
    public void Set(PackageSearchQuery query) => Set(Request with { Query = query });

    /// <summary>Changes a filter, which counts at once, also in the results that show.</summary>
    /// <param name="change">Callback that returns a request with the change.</param>
    private void Apply(Func<SearchRequest, SearchRequest> change)
    {
        Set(change(Request));
        View.ApplyFilters(change);
    }

    /// <summary>Shows only the files that pass a filter, in the folder or the results.</summary>
    public void Apply(FileFilter filter) => Apply(request => request with { Filter = filter });

    /// <summary>Limits the search to a folder, and the results that show at once. Null and the top folder of the package limit nothing.</summary>
    public void LimitTo(PackageFolder? folder)
    {
        var limit = folder is { IsPackage: true } ? null : folder;
        Apply(request => request with { Folder = limit });
    }

    /// <summary>Limits the search to a folder, and moves the focus into the search text.</summary>
    public void SearchInFolder(PackageFolder folder)
    {
        LimitTo(folder);
        FocusText();
    }

    /// <summary>Moves the focus into the search text, and selects the text.</summary>
    public void FocusText() => Page.FocusMain();

    /// <summary>Takes over the name of the folder after a change of the package.</summary>
    public void FollowChange() => Set(Request);

    /// <summary>Starts the search when anything limits it.</summary>
    public void Submit()
    {
        if (Error == null && Request.HasLimit)
        {
            View.Search();
        }
    }

    /// <summary>Empties the search text, and goes from the results back to the folder before.</summary>
    private void End()
    {
        var folder = View.ShowsResults ? null : Request.Folder;
        Set(Request with { Query = Request.Query with { Text = string.Empty }, Folder = folder });
        View.EndSearch();
        FocusText();
    }

    /// <summary>Builds the row above the tree.</summary>
    public void Build(Ui ui)
    {
        using (ui.Page(Page))
        using (ui.ToolRow("Search"))
        {
            BuildText(ui);

            FilterMenu.BuildButton(ui, CountChips());

            if (ui.Shortcut(new(Key.Escape)))
            {
                Page.ReturnFocus();
            }
        }
    }

    /// <summary>Counts the filters that <see cref="BuildChips"/> shows in a wide window.</summary>
    private int CountChips() => View.ShowsResults && Request.Folder != null ? Chips.Count - 1 : Chips.Count;

    private void BuildText(Ui ui)
    {
        using (ui.FieldFrame())
        {
            var query = Request.Query;
            var text = query.Text;
            ui.NextIsMain();

            if (ui.TextField("Search text", ref text, out var isSubmitted, Placeholder))
            {
                Set(query with { Text = text });
            }

            if (isSubmitted)
            {
                Submit();
            }

            var matchCase = query.MatchCase;
            var wholeWord = query.WholeWord;
            var useRegex = query.UseRegex;

            using (ui.Disable(query.Type == PackageSearchType.FileContentsHex))
            {
                if (BuildToggle(ui, "Match case", "Aa", ref matchCase))
                {
                    Set(query with { MatchCase = matchCase });
                }

                if (BuildToggle(ui, "Whole word", "ab", ref wholeWord))
                {
                    Set(query with { WholeWord = wholeWord });
                }

                if (BuildToggle(ui, "Regex", ".*", ref useRegex))
                {
                    Set(query with { UseRegex = useRegex });
                }
            }

            using (ui.Disable(text.Length == 0 && !View.ShowsResults))
            {
                if (ui.FieldCross("End search"))
                {
                    End();
                }
            }
        }
    }

    /// <summary>Builds an option of the text. A narrow row hides one that is on last.</summary>
    private static bool BuildToggle(Ui ui, string name, string text, ref bool isOn)
    {
        var order = isOn ? 2 : 1;

        using (ui.Item(name))
        {
            ui.NextHideOrder(order);
            return ui.FieldToggle(name, text, ref isOn);
        }
    }

    /// <summary>Shows the reason why nothing can be found, while the user works on the search.</summary>
    public void BuildError(Ui ui)
    {
        if (Error != null && HasFocus)
        {
            ui.FieldError(Error);
        }
    }

    /// <summary>Builds the active filters, of which a narrow row hides the last one first.</summary>
    public void BuildChips(Ui ui)
    {
        for (var i = 0; i < Chips.Count; i++)
        {
            var chip = Chips[i];

            if (chip.Id == FolderChip && View.ShowsResults)
            {
                continue;
            }

            using (ui.Item(chip.Id))
            {
                ui.NextHideOrder(Chips.Count - i);

                if (ui.Chip(chip.Text, chip.Icon))
                {
                    Apply(chip.Remove);
                    return;
                }
            }
        }
    }

    private static List<SearchChip> CreateChips(SearchRequest request)
    {
        var (query, filter, folder) = request;
        List<SearchChip> chips = [];

        if (filter.Kind is { } kind)
        {
            chips.Add(new SearchChip("type", kind.Name, static request => request with { Filter = request.Filter with { Kind = null } }, kind.Icon));
        }

        if (filter.Extension is { } extension)
        {
            chips.Add(new SearchChip("extension", $"Extension: {extension}", static request => request with { Filter = request.Filter with { Extension = null } }));
        }

        if (filter.AssetInfo is { } assetInfo)
        {
            chips.Add(new SearchChip("asset info", $"{assetInfo.Key} = {assetInfo.Value ?? "any"}", static request => request with { Filter = request.Filter with { AssetInfo = null } }));
        }

        if (query.Type != PackageSearchType.FileName)
        {
            chips.Add(new SearchChip("search type", SearchTypeNames[(int)query.Type], static request => request with { Query = request.Query with { Type = PackageSearchType.FileName } }));
        }

        if (query.AllWords)
        {
            chips.Add(new SearchChip("all words", "All words", static request => request with { Query = request.Query with { AllWords = false } }));
        }

        if (folder != null)
        {
            var path = new PackageItem(folder).GetPath();

            // The top folder of the recovered files has no path
            var name = path.Length > 0 ? path : folder.Name;
            chips.Add(new SearchChip(FolderChip, $"In {name}", static request => request with { Folder = null }));
        }

        return chips;
    }
}
