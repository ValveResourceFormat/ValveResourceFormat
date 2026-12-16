namespace ValveResourceFormat.CompiledShader;

/// <summary>
/// Vertex attribute usage, as packed into <see cref="VfxShaderFileVulkan.AttribMap"/> to identify vertex
/// shader inputs. The values follow the legacy <c>D3DDECLUSAGE</c> order up to <see cref="Binormal"/>, then
/// <see cref="PositionT"/> and <see cref="Color"/>, with <see cref="TessFactor"/> last.
/// </summary>
public enum D3DVertexUsage
{
#pragma warning disable CS1591 // Missing XML comment for publicly visible type or member
    Position,
    BlendWeight,
    BlendIndices,
    Normal,
    PSize,
    TexCoord,
    Tangent,
    Binormal,
    PositionT,
    Color,
    TessFactor,
#pragma warning restore CS1591
}

/// <summary>
/// Extensions for <see cref="D3DVertexUsage"/>.
/// </summary>
internal static class D3DVertexUsageExtensions
{
    /// <summary>
    /// Gets the Direct3D semantic name for a vertex usage, as it appears in
    /// <see cref="ResourceTypes.Material.InputSignatureElement.D3DSemanticName"/>,
    /// or an empty string when the usage is unknown.
    /// </summary>
    public static string ToD3DSemanticName(this D3DVertexUsage usage) => usage switch
    {
        D3DVertexUsage.Position => "POSITION",
        D3DVertexUsage.BlendWeight => "BLENDWEIGHT",
        D3DVertexUsage.BlendIndices => "BLENDINDICES",
        D3DVertexUsage.Normal => "NORMAL",
        D3DVertexUsage.PSize => "PSIZE",
        D3DVertexUsage.TexCoord => "TEXCOORD",
        D3DVertexUsage.Tangent => "TANGENT",
        D3DVertexUsage.Binormal => "BINORMAL",
        D3DVertexUsage.PositionT => "POSITIONT",
        D3DVertexUsage.Color => "COLOR",
        D3DVertexUsage.TessFactor => "TESSFACTOR",
        _ => string.Empty,
    };
}
