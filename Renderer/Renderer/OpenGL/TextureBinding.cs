namespace ValveResourceFormat.Renderer;

/// <summary>A texture together with the sampler state and color space a shader reads it with.</summary>
/// <param name="Texture">The texture read.</param>
/// <param name="Sampler">Filtering and addressing of the reads.</param>
/// <param name="Srgb">Whether reads decode sRGB, through a view of the sRGB format.</param>
public readonly record struct TextureBinding(RenderTexture Texture, SamplerState Sampler, bool Srgb = false)
{
    /// <summary>Creates a binding that reads a texture with the sampler state its file suggests.</summary>
    /// <param name="texture">The texture read.</param>
    /// <param name="srgb">Whether reads decode sRGB.</param>
    public TextureBinding(RenderTexture texture, bool srgb = false)
        : this(texture, texture.DefaultSampler, srgb)
    {
    }

#pragma warning disable CA2225 // Provide a method named alternate for operator overloads
    /// <summary>Reads a texture linearly with its <see cref="RenderTexture.DefaultSampler"/>.</summary>
    /// <param name="texture">The texture read.</param>
    public static implicit operator TextureBinding(RenderTexture texture) => new(texture);
#pragma warning restore CA2225

    /// <summary>Gets the texture object the reads go through.</summary>
    internal int ReadHandle => Texture.GetReadHandle(Srgb);
}
