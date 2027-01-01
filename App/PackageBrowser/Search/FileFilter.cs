using ValvePak;

namespace ValveResourceFormat.App.PackageBrowser;

/// <summary>Limits which files of a folder or a search show. Never changed, so that a job can read it.</summary>
/// <param name="Kind">Kind of the files, or null for any.</param>
/// <param name="Extension">Extension as stored in the package, or null for any.</param>
/// <param name="AssetInfo">Key that a file needs in the asset info, or null for no such filter.</param>
internal sealed record FileFilter(FileKind? Kind = null, string? Extension = null, AssetInfoFilter? AssetInfo = null)
{
    /// <summary>Filter that every file passes.</summary>
    public static readonly FileFilter None = new();

    public bool IsMatch(PackageEntry file)
    {
        if (Kind != null && !Kind.IsMatch(file))
        {
            return false;
        }

        if (Extension != null && file.TypeName != Extension)
        {
            return false;
        }

        return AssetInfo == null || AssetInfo.Source.IsMatch(file, AssetInfo.Key, AssetInfo.Value);
    }
}
