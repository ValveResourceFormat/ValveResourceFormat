using System.Globalization;
using System.Linq;
using ValvePak;
using ValveResourceFormat.IO;

namespace ValveResourceFormat.App.PackageBrowser;

/// <summary>Searchable values of files, such as the surface of a material, from the asset info of a game.</summary>
internal sealed class PackageAssetInfo
{
    /// <summary>Largest number of values in <see cref="GetValues"/>, which are the first ones in the file.</summary>
    private const int LargestValueCount = 100;

    /// <summary>Order of names without regard to case, and with digits by their value.</summary>
    public static readonly StringComparer NumericComparer =
        StringComparer.Create(CultureInfo.InvariantCulture, CompareOptions.IgnoreCase | CompareOptions.NumericOrdering);

    /// <summary>Files with searchable values, by path in any case.</summary>
    private readonly Dictionary<string, ToolsAssetInfo.ToolsAssetInfo.File> Files = new(StringComparer.OrdinalIgnoreCase);

    private readonly Dictionary<string, string[]> Values = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Sorted keys of all files. Never empty.</summary>
    public string[] Keys { get; }

    private PackageAssetInfo(ToolsAssetInfo.ToolsAssetInfo assetInfo)
    {
        var valuesByKey = new Dictionary<string, HashSet<string>>(StringComparer.OrdinalIgnoreCase);

        foreach (var (path, file) in assetInfo.Files)
        {
            if (file.SearchableUserData.Count == 0)
            {
                continue;
            }

            Files[path] = file;

            foreach (var (key, value) in file.SearchableUserData)
            {
                if (!valuesByKey.TryGetValue(key, out var values))
                {
                    values = [];
                    valuesByKey.Add(key, values);
                }

                if (values.Count < LargestValueCount)
                {
                    values.Add(GetText(value));
                }
            }
        }

        Keys = [.. valuesByKey.Keys.Order(NumericComparer)];

        foreach (var (key, values) in valuesByKey)
        {
            Values.Add(key, [.. values.Order(NumericComparer).ThenBy(static value => value, StringComparer.Ordinal)]);
        }
    }

    /// <summary>Collects the searchable values of a game. Slow for a large one, so call in the background.</summary>
    /// <returns>Null without any values.</returns>
    public static PackageAssetInfo? Create(ToolsAssetInfo.ToolsAssetInfo toolsAssetInfo)
    {
        var assetInfo = new PackageAssetInfo(toolsAssetInfo);
        return assetInfo.Keys.Length > 0 ? assetInfo : null;
    }

    /// <summary>Gets the different values of a key, sorted.</summary>
    public string[] GetValues(string key) => Values[key];

    /// <summary>Whether a file has a key, with a value or with any. A compiled file without searchable values counts as the uncompiled one.</summary>
    /// <param name="file">File in the package.</param>
    /// <param name="key">Key in any case.</param>
    /// <param name="value">Exact value, or null for any.</param>
    public bool IsMatch(PackageEntry file, string key, string? value)
    {
        if (FindFile(file.GetFullPath()) is not { } found)
        {
            return false;
        }

        foreach (var (fileKey, fileValue) in found.SearchableUserData)
        {
            if (fileKey.Equals(key, StringComparison.OrdinalIgnoreCase))
            {
                return value == null || value == GetText(fileValue);
            }
        }

        return false;
    }

    private ToolsAssetInfo.ToolsAssetInfo.File? FindFile(string path)
    {
        if (Files.TryGetValue(path, out var file))
        {
            return file;
        }

        var isCompiled = path.EndsWith(GameFileLoader.CompiledFileSuffix, StringComparison.Ordinal);
        return isCompiled ? Files.GetValueOrDefault(path[..^GameFileLoader.CompiledFileSuffix.Length]) : null;
    }

    private static string GetText(object value) => Convert.ToString(value, CultureInfo.InvariantCulture) ?? string.Empty;
}
