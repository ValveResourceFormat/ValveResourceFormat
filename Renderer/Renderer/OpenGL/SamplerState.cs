using OpenTK.Graphics.OpenGL;

namespace ValveResourceFormat.Renderer;

/// <summary>
/// Addressing a trilinear filtered texture is read with. Equal states share one sampler object per
/// <see cref="GraphicsDevice"/>, see <see cref="GraphicsDevice.GetSampler"/>.
/// </summary>
/// <param name="AddressS">Addressing mode across the width.</param>
/// <param name="AddressT">Addressing mode across the height.</param>
public readonly record struct SamplerState(RsTextureAddressMode AddressS, RsTextureAddressMode AddressT)
{
    /// <summary>Maximum anisotropic filtering samples, 1 for none.</summary>
    public float MaxAnisotropy { get; init; } = 1f;

    /// <summary>Sets this state on a new sampler object.</summary>
    internal void ApplyTo(int handle)
    {
        GL.SamplerParameter(handle, SamplerParameterName.TextureMinFilter, (int)TextureMinFilter.LinearMipmapLinear);
        GL.SamplerParameter(handle, SamplerParameterName.TextureMagFilter, (int)TextureMagFilter.Linear);
        GL.SamplerParameter(handle, SamplerParameterName.TextureWrapS, (int)AddressS.ToGLTextureWrapMode());
        GL.SamplerParameter(handle, SamplerParameterName.TextureWrapT, (int)AddressT.ToGLTextureWrapMode());

        if (MaxAnisotropy > 1f)
        {
            GL.SamplerParameter(handle, (SamplerParameterName)ExtTextureFilterAnisotropic.TextureMaxAnisotropyExt, MaxAnisotropy);
        }
    }
}
