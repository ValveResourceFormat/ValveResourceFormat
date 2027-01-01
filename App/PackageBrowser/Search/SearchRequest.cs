using System.Globalization;
using System.Linq;
using System.Threading;
using ValvePak;
using ValveResourceFormat.App.Main;
using ValveResourceFormat.IO;

namespace ValveResourceFormat.App.PackageBrowser;

/// <summary>All values of a search in a package. Never changed, so that a job can read them.</summary>
/// <param name="Query">Text to find, and the options for it.</param>
/// <param name="Filter">Filter that the files have to pass.</param>
/// <param name="Folder">Folder that limits the search with the folders inside, or null for the whole package.</param>
internal sealed record SearchRequest(PackageSearchQuery Query, FileFilter Filter, PackageFolder? Folder = null)
{
    /// <summary>Whether anything limits the search. The options of a query without a text don't.</summary>
    public bool HasLimit => Query.Text.Length > 0 || Folder != null || Filter != FileFilter.None;

    /// <summary>Whether the search has to read the files, which can take minutes.</summary>
    public bool ReadsContents => Query is { Text.Length: > 0, Type: PackageSearchType.FileContents or PackageSearchType.FileContentsHex };

    /// <summary>Finds the files. Slow, so call in the background.</summary>
    /// <param name="root">Top folder of the package.</param>
    /// <param name="package">Package with the files.</param>
    /// <param name="progress">Progress of a search in contents, or null.</param>
    /// <param name="cancellationToken">Token that stops the search, which then returns the files found so far.</param>
    /// <returns>The files, and how many could not be searched.</returns>
    public (List<PackageEntry> Matches, int NotSearched) Find(PackageFolder root, Package package, WorkProgress? progress, CancellationToken cancellationToken)
    {
        var files = (Folder ?? root).EnumerateFiles().TakeWhile(_ => !cancellationToken.IsCancellationRequested);
        PackageEntry[] candidates = [.. files.Where(Filter.IsMatch)];
        progress?.SetTotal(candidates.Length);
        progress?.Report(string.Create(CultureInfo.InvariantCulture, $"Searching {candidates.Length:N0} files"));

        return PackageSearch.Find(package, candidates, Query, progress, cancellationToken);
    }
}
