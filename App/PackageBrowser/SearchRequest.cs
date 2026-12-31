using System.Linq;
using System.Threading;
using ValvePak;
using ValveResourceFormat.IO;

namespace ValveResourceFormat.App.PackageBrowser;

/// <summary>All values of a search in a package. Never changed, so that a job can read them.</summary>
/// <param name="Query">Text to find, and the options for it.</param>
/// <param name="Folder">Folder that <paramref name="IsOnlyInFolder"/> is about, or null while none is selected.</param>
/// <param name="IsOnlyInFolder">Whether to search only in <paramref name="Folder"/> and the folders inside.</param>
/// <param name="Extension">Extension as stored in the package, or null for any.</param>
/// <param name="AssetInfoKey">Key that a file needs in the asset info, or null for no filter.</param>
/// <param name="AssetInfoValue">Value of <paramref name="AssetInfoKey"/>, or null for any.</param>
internal sealed record SearchRequest(
    PackageSearchQuery Query,
    PackageFolder? Folder = null,
    bool IsOnlyInFolder = false,
    string? Extension = null,
    string? AssetInfoKey = null,
    string? AssetInfoValue = null)
{
    /// <summary>Folder that limits the search, or null for the whole package.</summary>
    public PackageFolder? SearchedFolder => IsOnlyInFolder ? Folder : null;

    /// <summary>Whether anything limits the search. The options of a query without a text don't.</summary>
    public bool HasLimit => Query.Text.Length > 0 || SearchedFolder != null || Extension != null || AssetInfoKey != null;

    /// <summary>Number of options and filters that are set, also of those that have no effect at the moment.</summary>
    public int FilterCount => Convert.ToInt32(Query.MatchCase)
        + Convert.ToInt32(Query.WholeWord)
        + Convert.ToInt32(Query.UseRegex)
        + Convert.ToInt32(Query.AllWords)
        + Convert.ToInt32(IsOnlyInFolder)
        + Convert.ToInt32(Extension != null)
        + Convert.ToInt32(AssetInfoKey != null);

    /// <summary>Finds the files. Slow, so call in the background.</summary>
    /// <param name="root">Top folder of the package.</param>
    /// <param name="package">Package with the files.</param>
    /// <param name="assetInfo">Asset info of the package, needed with <see cref="AssetInfoKey"/>.</param>
    /// <param name="cancellationToken">Token that stops a search in contents.</param>
    public List<PackageEntry> Find(PackageFolder root, Package package, PackageAssetInfo? assetInfo, CancellationToken cancellationToken)
    {
        var files = (SearchedFolder ?? root).EnumerateFiles();

        if (Extension != null)
        {
            files = files.Where(file => file.TypeName == Extension);
        }

        if (AssetInfoKey != null)
        {
            files = files.Where(file => assetInfo!.IsMatch(file, AssetInfoKey, AssetInfoValue));
        }

        return PackageSearch.Find(package, [.. files], Query, cancellationToken: cancellationToken).Matches;
    }
}
