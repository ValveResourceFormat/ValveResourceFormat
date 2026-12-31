namespace ValveResourceFormat.App.Export;

/// <summary>Format in which an export writes a file.</summary>
internal enum ExportFormat
{
    /// <summary>Copy of the file.</summary>
    AsIs,

    /// <summary>Format that the file was compiled from.</summary>
    Decompiled,

    /// <summary><c>.gltf</c> or <c>.glb</c>, by the extension of the written file.</summary>
    Gltf,
}
