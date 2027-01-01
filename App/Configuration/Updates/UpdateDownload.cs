using System.Runtime.InteropServices;

namespace ValveResourceFormat.App.Configuration;

/// <summary>File of a build that can be verified after the download.</summary>
/// <param name="Url">Address of the file.</param>
/// <param name="Sha256">Hash that the file must have.</param>
/// <param name="Size">Size in bytes, or null when unknown.</param>
/// <param name="ProvenanceUrl">Address of the attestation of the build.</param>
internal sealed record UpdateDownload(string Url, string Sha256, long? Size, string ProvenanceUrl)
{
    /// <summary>Finds the file for this system, or returns null when there is none that can be verified.</summary>
    /// <param name="assets">Files of a build by runtime identifier, or null for none.</param>
    public static UpdateDownload? Find(Dictionary<string, UpdateManifest.Asset>? assets)
    {
        var asset = assets?.GetValueOrDefault(RuntimeInformation.RuntimeIdentifier);

        if (asset?.Url == null || asset.Sha256 == null || asset.Provenance == null)
        {
            return null;
        }

        // The file is verified after the download, but the requests should not go out in the clear either
        var isFileSecure = asset.Url.StartsWith("https://", StringComparison.Ordinal);
        var isProvenanceSecure = asset.Provenance.StartsWith("https://", StringComparison.Ordinal);

        if (!isFileSecure || !isProvenanceSecure)
        {
            return null;
        }

        return new UpdateDownload(asset.Url, asset.Sha256, asset.Size, asset.Provenance);
    }
}
