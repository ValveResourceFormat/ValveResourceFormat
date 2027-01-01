using ValveResourceFormat.ResourceTypes;

namespace ValveResourceFormat.App.Viewers;

/// <summary>Part of a texture to show, and how to decode it. Changes as a whole, because a picture decoded in software has only one part.</summary>
internal readonly record struct TextureChoice
{
    /// <summary>Mip level, 0 for the largest.</summary>
    public int Level { get; init; }

    /// <summary>Slice of a volume, or index in an array.</summary>
    public int Slice { get; init; }

    /// <summary>Face of a cube map, which shows without a <see cref="Projection"/>.</summary>
    public Texture.CubemapFace Face { get; init; }

    /// <summary>Projection of a cube map that is decoded on the graphics card.</summary>
    public CubemapProjection HardwareProjection { get; init; }

    /// <summary>Whether the processor decodes the texture, and not the graphics card.</summary>
    public bool IsSoftwareDecoded { get; init; }

    /// <summary>Whether <see cref="IsSoftwareDecoded"/> limits colors to 8 bits per channel.</summary>
    public bool ForcesLdr { get; init; }

    /// <summary>Projection to show. The software decoder gives only a single face.</summary>
    public CubemapProjection Projection => IsSoftwareDecoded ? CubemapProjection.None : HardwareProjection;
}
