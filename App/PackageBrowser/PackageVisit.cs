using ValveResourceFormat.UI.Controls;

namespace ValveResourceFormat.App.PackageBrowser;

/// <summary>Step in the <see cref="PackageHistory"/>: a folder or a search.</summary>
internal sealed class PackageVisit
{
    /// <summary>Folder of the list, or null for a search.</summary>
    public PackageFolder? Folder { get; }

    /// <summary>Search whose results the list shows, or null for a folder. A change of the filters makes no other step.</summary>
    public SearchRequest? Search { get; set; }

    /// <summary>Place that the list had when the user left.</summary>
    public TablePlace<PackageItem> Place { get; set; }

    public PackageVisit(PackageFolder folder)
    {
        Folder = folder;
    }

    public PackageVisit(SearchRequest search)
    {
        Search = search;
    }

    /// <summary>Whether two steps show the same folder or search.</summary>
    public bool IsSamePlace(PackageVisit other) => Folder == other.Folder && Search == other.Search;
}
