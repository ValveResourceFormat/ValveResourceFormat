using System.IO;
using SkiaSharp;
using Svg.Skia;
using ValveResourceFormat.UI.Text;

namespace ValveResourceFormat.UI.Drawing;

/// <summary>Square images of an SVG file, which is parsed once at the first use. Lives as long as the process.</summary>
/// <param name="openFile">Callback that opens the file.</param>
internal sealed class SvgSource(Func<Stream> openFile) : GlyphSource
{
    // Keeps the document too, because the document owns the picture
    private readonly Lazy<SKSvg> Svg = new(() => Load(openFile));

    /// <summary>Parses the file, unless that has happened already.</summary>
    public SKPicture Parse() => Svg.Value.Picture ?? throw new InvalidOperationException("SKSVG must contain an image");

    private static SKSvg Load(Func<Stream> openFile)
    {
        using var stream = openFile();
        var svg = new SKSvg();
        svg.Load(stream);
        return svg;
    }

    public override GlyphImage Rasterize(GlyphKey key)
    {
        var picture = Parse();
        var scale = Math.Min(key.Size / picture.CullRect.Width, key.Size / picture.CullRect.Height);

        return GlyphRasterizer.Draw(new SKRect(0, 0, key.Size, key.Size), offset: 0, SKColorType.Rgba8888, canvas =>
        {
            canvas.Scale(scale);
            canvas.DrawPicture(picture);
        });
    }
}
