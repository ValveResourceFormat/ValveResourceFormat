using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.IO;
using System.Text;
using System.Threading;
using ValveKeyValue;
using ValvePak;
using ValveResourceFormat.App.Files;
using ValveResourceFormat.App.Main;
using ValveResourceFormat.IO;
using ValveResourceFormat.Serialization.KeyValues;
using ValveResourceFormat.UI.Syntax;
using ValveResourceFormat.UI.Text;
using Asset = ValveResourceFormat.ToolsAssetInfo.ToolsAssetInfo.File;

namespace ValveResourceFormat.App.PackageBrowser;

/// <summary>Everything that a package and the asset info of its game know about a file.</summary>
internal sealed class SingleAssetInfo
{
    /// <summary>Path of the asset that belongs to the file, or of the file itself without one.</summary>
    public string AssetPath { get; }

    /// <summary>Place and size of the file in the package.</summary>
    public TextDocument Facts { get; }

    /// <summary>Data of the asset as KeyValues, or null without an asset.</summary>
    public TextDocument? Data { get; }

    /// <summary>Assets that refer to this one, or null without an asset.</summary>
    public ReferenceTree? References { get; }

    [MemberNotNullWhen(true, nameof(Data), nameof(References))]
    public bool HasAsset => Data != null;

    /// <summary>Goes through all assets of the game, so call in the background.</summary>
    /// <param name="packagePath">Path of the package, whose folder has the name of the game.</param>
    /// <param name="file">File in the package.</param>
    /// <param name="assetInfo">Asset info of the game, or null without any.</param>
    /// <param name="cancellationToken">Token that stops the search.</param>
    public SingleAssetInfo(string packagePath, PackageEntry file, ToolsAssetInfo.ToolsAssetInfo? assetInfo, CancellationToken cancellationToken)
    {
        AssetPath = file.GetFullPath();

        if (assetInfo != null)
        {
            var gameFolder = Path.GetFileName(Path.GetDirectoryName(packagePath)) ?? string.Empty;

            var assetPath = FindAsset(assetInfo, AssetPath, gameFolder, cancellationToken);

            if (assetPath != null)
            {
                AssetPath = assetPath;
                Data = CreateDocument(CreateText(assetInfo.Files[assetPath]), cancellationToken);
                References = new ReferenceTree(FindReferences(assetInfo, assetPath, cancellationToken));
            }
        }

        Facts = CreateDocument(CreateFacts(AssetPath, file), cancellationToken);
    }

    private static TextDocument CreateDocument(string text, CancellationToken cancellationToken)
        => new(new TextBlock(text.AsMemory(), SyntaxLanguage.KeyValues, cancellationToken));

    private static string CreateFacts(string path, PackageEntry file)
    {
        var facts = new StringBuilder();
        facts.AppendLine(CultureInfo.InvariantCulture, $"Name: {path}");
        facts.AppendLine(CultureInfo.InvariantCulture, $"CRC: {file.CRC32:X2}");
        facts.AppendLine(CultureInfo.InvariantCulture, $"Archive: {file.ArchiveIndex}");
        facts.AppendLine(CultureInfo.InvariantCulture, $"Offset: {file.Offset}");
        facts.AppendLine(CultureInfo.InvariantCulture, $"Size: {file.Length} ({HumanReadableByteSizeFormatter.Format(file.Length)})");
        facts.AppendLine(CultureInfo.InvariantCulture, $"Preloaded bytes: {file.SmallData.Length}");
        return facts.ToString();
    }

    /// <summary>Finds the path of the asset for a file, also without <c>_c</c> at the end.</summary>
    private static string? FindAsset(ToolsAssetInfo.ToolsAssetInfo assetInfo, string path, string gameFolder, CancellationToken cancellationToken)
    {
        var found = FindExactAsset(assetInfo, path, gameFolder, cancellationToken);

        if (found == null && path.EndsWith(GameFileLoader.CompiledFileSuffix, StringComparison.Ordinal))
        {
            var uncompiledPath = path[..^GameFileLoader.CompiledFileSuffix.Length];
            return FindExactAsset(assetInfo, uncompiledPath, gameFolder, cancellationToken);
        }

        return found;
    }

    /// <summary>Finds the path of an asset, or else of the first one with that path as a game file.</summary>
    private static string? FindExactAsset(ToolsAssetInfo.ToolsAssetInfo assetInfo, string path, string gameFolder, CancellationToken cancellationToken)
    {
        if (assetInfo.Files.ContainsKey(path))
        {
            return path;
        }

        var gamePath = $"{gameFolder}/{path}";
        Predicate<Asset.SearchPath> isGameFile = file => file.Filename == gamePath;

        foreach (var (assetPath, asset) in assetInfo.Files)
        {
            cancellationToken.ThrowIfCancellationRequested();

            if (asset.SearchPathsGameRoot.Exists(isGameFile))
            {
                return assetPath;
            }
        }

        return null;
    }

    /// <summary>Lists the assets that name a path as a resource, a related file or an input.</summary>
    private static List<string> FindReferences(ToolsAssetInfo.ToolsAssetInfo assetInfo, string path, CancellationToken cancellationToken)
    {
        var references = new List<string>();
        Predicate<Asset.InputDependency> isPath = input => input.Filename == path;

        foreach (var (assetPath, asset) in assetInfo.Files)
        {
            cancellationToken.ThrowIfCancellationRequested();

            var isResource = asset.ChildResources.Contains(path) || asset.ExternalReferences.Contains(path) || asset.WeakReferences.Contains(path);
            var isRelatedFile = asset.AdditionalRelatedFiles.Contains(path);
            var isInput = asset.InputDependencies.Exists(isPath) || asset.AdditionalInputDependencies.Exists(isPath);

            if (isResource || isRelatedFile || isInput)
            {
                references.Add(assetPath);
            }
        }

        return references;
    }

    /// <summary>Writes all data of an asset as KeyValues.</summary>
    public static string CreateText(Asset asset)
    {
        var data = asset.ToKeyValues();
        data[nameof(asset.SearchPathsGameRoot)] = asset.SearchPathsGameRoot.ToIndexedCollection(CreateSearchPath);
        data[nameof(asset.SearchPathsContentRoot)] = asset.SearchPathsContentRoot.ToIndexedCollection(CreateSearchPath);

        return KVSerializer.Create(KVSerializationFormat.KeyValues1Text).SerializeWithSourceMap(data, "Asset Info").Text;
    }

    /// <summary>Creates the data of a search path with the modification time as a number too.</summary>
    private static KVObject CreateSearchPath(Asset.SearchPath path)
    {
        var data = KVObject.ListCollection();

        foreach (var (name, value) in path.ToKeyValues())
        {
            if (name == nameof(path.ModificationTime))
            {
                data.Add(nameof(path.ModificationTimeFileTime), path.ModificationTimeFileTime);
            }

            data.Add(name, value);
        }

        return data;
    }
}
