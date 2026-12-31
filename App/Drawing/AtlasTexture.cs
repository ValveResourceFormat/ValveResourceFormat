using System.Runtime.InteropServices;
using OpenTK.Graphics.OpenGL;
using ValveResourceFormat.CompiledShader;
using ValveResourceFormat.Renderer;
using ValveResourceFormat.UI.Text;

namespace ValveResourceFormat.App.Drawing;

/// <summary>Texture with the glyphs of a <see cref="GlyphAtlas"/>. UI thread only.</summary>
/// <param name="atlas">Atlas with the glyphs.</param>
/// <param name="format">Format of the pixels in <see cref="GlyphAtlas.Uploads"/>.</param>
/// <param name="label">Label of the texture in graphics debuggers.</param>
internal sealed class AtlasTexture(GlyphAtlas atlas, ImageFormat format, string label)
{
    private RenderTexture? Texture;

    /// <summary>Uploads the new glyphs, and returns the texture with all of them.</summary>
    public RenderTexture Update()
    {
        if (Texture == null || Texture.Width != atlas.Size)
        {
            Texture?.Delete();
            Texture = RenderTexture.Create(atlas.Size, atlas.Size, format, label);
            Texture.SetFiltering(TextureMinFilter.Linear, TextureMagFilter.Linear);
        }

        foreach (var upload in atlas.Uploads)
        {
            GL.TextureSubImage2D(Texture.Handle, 0, upload.Place.X, upload.Place.Y, upload.Place.Width, upload.Place.Height,
                format.ToGLPixelFormat(), format.ToGLPixelType(), ref MemoryMarshal.GetReference(upload.Pixels.Span));
        }

        atlas.ClearUploads();
        return Texture;
    }

    public void Delete() => Texture?.Delete();
}
