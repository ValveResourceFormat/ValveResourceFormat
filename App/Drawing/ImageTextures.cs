using System.Diagnostics;
using System.Runtime.InteropServices;
using OpenTK.Graphics.OpenGL;
using ValveResourceFormat.CompiledShader;
using ValveResourceFormat.Renderer;
using ValveResourceFormat.UI.Drawing;

namespace ValveResourceFormat.App.Drawing;

/// <summary>Textures of the images that the windows show, or have shown a moment ago. UI thread only.</summary>
internal sealed class ImageTextures
{
    /// <summary>Time without being drawn after which a texture is deleted. Short, because the image also stays in memory until then.</summary>
    private static readonly TimeSpan Lifetime = TimeSpan.FromSeconds(1);

    /// <summary>Texture of each image, with the timestamp of <see cref="Stopwatch"/> when it was last drawn.</summary>
    private readonly Dictionary<Image, (RenderTexture Texture, long DrawnAt)> Textures = [];

    /// <summary>Gets the texture to draw an image, which is uploaded the first time.</summary>
    public RenderTexture Get(Image image)
    {
        var texture = Textures.TryGetValue(image, out var known) ? known.Texture : Upload(image);
        Textures[image] = (texture, Stopwatch.GetTimestamp());
        return texture;
    }

    private static RenderTexture Upload(Image image)
    {
        const ImageFormat Format = ImageFormat.RGBA8888;

        var texture = RenderTexture.Create(image.Size.Width, image.Size.Height, Format, nameof(Image));
        GL.TextureSubImage2D(texture.Handle, 0, 0, 0, texture.Width, texture.Height,
            Format.ToGLPixelFormat(), Format.ToGLPixelType(), ref MemoryMarshal.GetReference(image.Pixels));
        return texture;
    }

    /// <summary>Deletes the textures that were not drawn for the <see cref="Lifetime"/>. Call after drawing a frame, because a window that stands still keeps its images.</summary>
    public void DeleteUnused()
    {
        foreach (var (image, (texture, drawnAt)) in Textures)
        {
            if (Stopwatch.GetElapsedTime(drawnAt) > Lifetime)
            {
                texture.Delete();
                Textures.Remove(image);
            }
        }
    }

    public void Delete()
    {
        foreach (var (texture, _) in Textures.Values)
        {
            texture.Delete();
        }
    }
}
