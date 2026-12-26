using SkiaSharp;
using ValveResourceFormat.UI.Text;

namespace ValveResourceFormat.UI.Drawing;

/// <summary>Images of two crossed lines. <see cref="GlyphKey.Id"/> is the width of the lines in pixels.</summary>
internal sealed class CrossSource : GlyphSource
{
    public static CrossSource Instance { get; } = new();

    private CrossSource()
    {
    }

    public override GlyphImage Rasterize(GlyphKey key)
    {
        using var lines = new SKPathBuilder();
        lines.MoveTo(0, 0);
        lines.LineTo(key.Size, key.Size);
        lines.MoveTo(0, key.Size);
        lines.LineTo(key.Size, 0);

        // Fill the outline, because Skia draws a line of one pixel without smooth edges
        using var path = lines.Detach();
        using var stroke = new SKPaint { IsStroke = true, StrokeWidth = key.Id };
        using var outline = stroke.GetFillPath(path);
        using var paint = new SKPaint { IsAntialias = true };

        return GlyphRasterizer.Draw(outline.TightBounds, offset: 0, SKColorType.Alpha8, canvas => canvas.DrawPath(outline, paint));
    }
}
