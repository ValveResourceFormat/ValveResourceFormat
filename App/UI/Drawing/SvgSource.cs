using System.IO;
using SkiaSharp;
using Source2Viewer.UI.Text;
using Svg.Skia;

namespace Source2Viewer.UI.Drawing;

/// <summary>Square images of an SVG file, which is parsed once at the first use. Lives as long as the process.</summary>
/// <param name="openFile">Callback that opens the file.</param>
/// <param name="hasOneColor">Whether the images keep only the coverage, without the colors of the file.</param>
internal sealed class SvgSource(Func<Stream> openFile, bool hasOneColor) : GlyphSource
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
        var format = hasOneColor ? SKColorType.Alpha8 : SKColorType.Rgba8888;

        return GlyphRasterizer.Draw(new SKRect(0, 0, key.Size, key.Size), offset: 0, format, canvas =>
        {
            canvas.Scale(scale);
            canvas.DrawPicture(picture);
        });
    }
}
