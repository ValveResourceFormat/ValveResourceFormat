using OpenTK.Graphics.OpenGL;

namespace ValveResourceFormat.Renderer;

/// <summary>
/// Filtering, addressing and depth compare state a texture is read with. Equal states share one
/// sampler object per <see cref="GraphicsDevice"/>, see <see cref="GraphicsDevice.GetSampler"/>.
/// </summary>
/// <remarks>
/// There is no border color or LOD bias. <see cref="RsTextureAddressMode.Border"/> reads transparent black.
/// </remarks>
/// <param name="MinFilter">Minification filter.</param>
/// <param name="MagFilter">Magnification filter.</param>
/// <param name="AddressS">Addressing mode across the width.</param>
/// <param name="AddressT">Addressing mode across the height.</param>
/// <param name="AddressR">Addressing mode across the depth.</param>
public readonly record struct SamplerState(
    TextureMinFilter MinFilter,
    TextureMagFilter MagFilter,
    RsTextureAddressMode AddressS,
    RsTextureAddressMode AddressT,
    RsTextureAddressMode AddressR)
{
    /// <summary>Maximum anisotropic filtering samples, 1 for none.</summary>
    public float MaxAnisotropy { get; init; } = 1f;

    /// <summary>Depth compare function of a shadow sampler, or <see langword="null"/> to read depth values.</summary>
    public DepthFunction? CompareFunction { get; init; }

    /// <summary>Creates a state with one addressing mode for every dimension.</summary>
    /// <param name="minFilter">Minification filter.</param>
    /// <param name="magFilter">Magnification filter.</param>
    /// <param name="address">Addressing mode across every dimension.</param>
    public SamplerState(TextureMinFilter minFilter, TextureMagFilter magFilter, RsTextureAddressMode address)
        : this(minFilter, magFilter, address, address, address)
    {
    }

    /// <summary>Point sampling of the base level, clamped at the edges.</summary>
    public static SamplerState NearestClamp { get; } = new(TextureMinFilter.Nearest, TextureMagFilter.Nearest, RsTextureAddressMode.Clamp);

    /// <summary>Point sampling of the base level, repeating at the edges.</summary>
    public static SamplerState NearestWrap { get; } = new(TextureMinFilter.Nearest, TextureMagFilter.Nearest, RsTextureAddressMode.Wrap);

    /// <summary>Bilinear sampling of the base level, clamped at the edges.</summary>
    public static SamplerState LinearClamp { get; } = new(TextureMinFilter.Linear, TextureMagFilter.Linear, RsTextureAddressMode.Clamp);

    /// <summary>Trilinear sampling, clamped at the edges.</summary>
    public static SamplerState TrilinearClamp { get; } = new(TextureMinFilter.LinearMipmapLinear, TextureMagFilter.Linear, RsTextureAddressMode.Clamp);

    /// <summary>Trilinear sampling, repeating at the edges. The state of a texture without one of its own.</summary>
    public static SamplerState TrilinearWrap { get; } = new(TextureMinFilter.LinearMipmapLinear, TextureMagFilter.Linear, RsTextureAddressMode.Wrap);

    /// <summary>Gets this state with one addressing mode for every dimension.</summary>
    /// <param name="address">Addressing mode across every dimension.</param>
    public SamplerState WithAddress(RsTextureAddressMode address) => this with { AddressS = address, AddressT = address, AddressR = address };

    /// <summary>Gets this state with other minification and magnification filters.</summary>
    /// <param name="minFilter">Minification filter.</param>
    /// <param name="magFilter">Magnification filter.</param>
    public SamplerState WithFilter(TextureMinFilter minFilter, TextureMagFilter magFilter) => this with { MinFilter = minFilter, MagFilter = magFilter };

    /// <summary>Sets this state on a new sampler object.</summary>
    internal void ApplyTo(int handle)
    {
        GL.SamplerParameter(handle, SamplerParameterName.TextureMinFilter, (int)MinFilter);
        GL.SamplerParameter(handle, SamplerParameterName.TextureMagFilter, (int)MagFilter);
        GL.SamplerParameter(handle, SamplerParameterName.TextureWrapS, (int)AddressS.ToGLTextureWrapMode());
        GL.SamplerParameter(handle, SamplerParameterName.TextureWrapT, (int)AddressT.ToGLTextureWrapMode());
        GL.SamplerParameter(handle, SamplerParameterName.TextureWrapR, (int)AddressR.ToGLTextureWrapMode());

        if (MaxAnisotropy > 1f)
        {
            GL.SamplerParameter(handle, (SamplerParameterName)ExtTextureFilterAnisotropic.TextureMaxAnisotropyExt, MaxAnisotropy);
        }

        if (CompareFunction is { } compareFunction)
        {
            GL.SamplerParameter(handle, SamplerParameterName.TextureCompareMode, (int)TextureCompareMode.CompareRefToTexture);
            GL.SamplerParameter(handle, SamplerParameterName.TextureCompareFunc, (int)compareFunction);
        }
    }
}
