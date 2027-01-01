namespace ValveResourceFormat.App.Configuration;

/// <summary>Answer of the update server, with the latest build of each channel. Every part can be missing.</summary>
internal sealed class UpdateManifest
{
    public StableRelease? Stable { get; init; }

    public DevBuild? Dev { get; init; }

    /// <summary>Latest tagged release.</summary>
    internal sealed class StableRelease
    {
        /// <summary>Release tag, such as "20.0".</summary>
        public string? Version { get; init; }

        public string? ReleaseNotesUrl { get; init; }

        /// <summary>Files by runtime identifier, such as "win-x64".</summary>
        public Dictionary<string, Asset>? Assets { get; init; }
    }

    /// <summary>Latest automated build of the master branch.</summary>
    internal sealed class DevBuild
    {
        /// <summary>Number of the CI run.</summary>
        public int BuildNumber { get; init; }

        /// <inheritdoc cref="StableRelease.Assets"/>
        public Dictionary<string, Asset>? Assets { get; init; }
    }

    /// <summary>File of a build for one runtime identifier.</summary>
    internal sealed class Asset
    {
        public string? Url { get; init; }

        /// <summary>Size in bytes.</summary>
        public long? Size { get; init; }

        public string? Sha256 { get; init; }

        /// <summary>Address of the attestation of the build.</summary>
        public string? Provenance { get; init; }
    }
}
