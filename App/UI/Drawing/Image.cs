using System.Drawing;
using SkiaSharp;
using ValveResourceFormat.UI.Text;

namespace ValveResourceFormat.UI.Drawing;

/// <summary>Picture that a control shows without scaling, such as a thumbnail. Never changes. Any thread can create one.</summary>
public sealed class Image
{
    private readonly byte[] Data;

    /// <summary>Width and height in pixels.</summary>
    public Size Size { get; }

    /// <summary>RGBA with premultiplied alpha, with the top row first and no space between the rows.</summary>
    public ReadOnlySpan<byte> Pixels => Data;

    /// <param name="size">Width and height in pixels.</param>
    /// <param name="draw">Callback that draws on a transparent canvas.</param>
    public Image(Size size, Action<SKCanvas> draw)
    {
        Size = size;

        var place = new SKRect(0, 0, size.Width, size.Height);
        Data = GlyphRasterizer.Draw(place, offset: 0, SKColorType.Rgba8888, draw).Pixels;
    }
}
