namespace ValveResourceFormat.App.PackageBrowser;

/// <summary>Value of the asset info that a file needs.</summary>
/// <param name="Source">Asset info of the package.</param>
/// <param name="Key">Key from <see cref="PackageAssetInfo.Keys"/>.</param>
/// <param name="Value">Value of <paramref name="Key"/>, or null for any.</param>
internal sealed record AssetInfoFilter(PackageAssetInfo Source, string Key, string? Value = null);
