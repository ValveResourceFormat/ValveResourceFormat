using System.Globalization;
using ValveResourceFormat.UI.Controls;
using ValveResourceFormat.UI.Core;

namespace ValveResourceFormat.App.PackageBrowser;

/// <summary>Text about the results of a search, such as "File name "door" in models/props, vmdl_c: 12 found".</summary>
internal sealed class SearchSummary
{
    /// <summary>Kind, text and filters of the search, in front of the number of files.</summary>
    private readonly string Start;

    /// <summary>Note about files that were left out, behind the number of files. Empty for a complete search.</summary>
    private readonly string End;

    /// <param name="request">Search that has ended.</param>
    /// <param name="notSearched">Number of files that could not be searched.</param>
    /// <param name="isCancelled">Whether the user has stopped the search.</param>
    public SearchSummary(SearchRequest request, int notSearched, bool isCancelled)
    {
        var query = request.Query;
        Start = query.Text.Length > 0 ? $"{SearchBar.SearchTypeNames[(int)query.Type]} \"{query.Text}\"" : "All files";

        if (request.SearchedFolder != null)
        {
            Start += $" in {request.SearchedFolder.GetPath()}";
        }

        if (request.Extension != null)
        {
            Start += $", {request.Extension}";
        }

        if (request.AssetInfoKey != null)
        {
            Start += $", {request.AssetInfoKey} = {request.AssetInfoValue ?? "any"}";
        }

        End = string.Empty;

        if (notSearched > 0)
        {
            End = string.Create(CultureInfo.InvariantCulture, $", {notSearched:N0} not searched");
        }

        if (isCancelled)
        {
            End += ", cancelled";
        }
    }

    /// <summary>Shows the text on up to two lines.</summary>
    /// <param name="ui">Builder of the content.</param>
    /// <param name="count">Number of files in the list.</param>
    public void Build(Ui ui, int count) => ui.Label($"{Start}: {count:N0} found{End}", wraps: true, lineLimit: 2);
}
