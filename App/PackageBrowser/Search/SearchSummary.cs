using System.Globalization;
using ValveResourceFormat.UI.Controls;
using ValveResourceFormat.UI.Core;

namespace ValveResourceFormat.App.PackageBrowser;

/// <summary>Text about the results of a search, such as "File name "door" in models/props, vmdl_c: 12 found".</summary>
internal sealed class SearchSummary
{
    private readonly SearchRequest Request;

    /// <summary>Kind, text and filters of the search, in front of the number of files.</summary>
    private string Start;

    /// <summary>Note about files that were left out, behind the number of files. Empty for a complete search.</summary>
    private readonly string End;

    /// <param name="request">Search that has ended.</param>
    /// <param name="notSearched">Number of files that could not be searched.</param>
    /// <param name="isCancelled">Whether the user has stopped the search.</param>
    public SearchSummary(SearchRequest request, int notSearched, bool isCancelled)
    {
        Request = request;
        Start = CreateStart(request);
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

    private static string CreateStart(SearchRequest request)
    {
        var query = request.Query;
        var start = query.Text.Length > 0 ? $"{SearchBar.SearchTypeNames[(int)query.Type]} \"{query.Text}\"" : "All files";

        if (request.SearchedFolder != null)
        {
            start += $" in {request.SearchedFolder.GetPath()}";
        }

        if (request.Extension != null)
        {
            start += $", {request.Extension}";
        }

        if (request.AssetInfoKey != null)
        {
            start += $", {request.AssetInfoKey} = {request.AssetInfoValue ?? "any"}";
        }

        return start;
    }

    /// <summary>Takes over the path of the searched folder after a change of the package.</summary>
    public void FollowChange() => Start = CreateStart(Request);

    /// <summary>Shows the text on up to two lines.</summary>
    /// <param name="ui">Builder of the content.</param>
    /// <param name="count">Number of files in the list.</param>
    public void Build(Ui ui, int count) => ui.Label($"{Start}: {count:N0} found{End}", wraps: true, lineLimit: 2);
}
