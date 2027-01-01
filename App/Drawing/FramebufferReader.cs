using OpenTK.Graphics.OpenGL;
using SkiaSharp;
using ValveResourceFormat.Renderer;

namespace ValveResourceFormat.App.Drawing;

internal static class FramebufferReader
{
    /// <summary>Reads the pixels of a framebuffer that has the top row first, as BGRA. Waits for the GPU.</summary>
    public static SKBitmap ReadBitmap(this Framebuffer framebuffer, SKAlphaType alphaType = SKAlphaType.Opaque)
    {
        var bitmap = new SKBitmap(framebuffer.Width, framebuffer.Height, SKColorType.Bgra8888, alphaType);

        framebuffer.Bind(FramebufferTarget.ReadFramebuffer);
        GL.ReadPixels(0, 0, framebuffer.Width, framebuffer.Height, PixelFormat.Bgra, PixelType.UnsignedByte, bitmap.GetPixels());

        return bitmap;
    }
}
