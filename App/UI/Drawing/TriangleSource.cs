using SkiaSharp;
using ValveResourceFormat.UI.Text;

namespace ValveResourceFormat.UI.Drawing;

/// <summary>Images of a triangle, half as wide as high. <see cref="GlyphKey.Id"/> is 0 for one that points to the left, and 1 for the right.</summary>
internal sealed class TriangleSource : GlyphSource
{
    public static TriangleSource Instance { get; } = new();

    private TriangleSource()
    {
    }

    public override GlyphImage Rasterize(GlyphKey key)
    {
        var left = key.Size / 4f;
        var right = left + key.Size / 2f;
        var (tip, back) = key.Id == 0 ? (left, right) : (right, left);

        using var lines = new SKPathBuilder();
        lines.MoveTo(back, 0);
        lines.LineTo(tip, key.Size / 2f);
        lines.LineTo(back, key.Size);
        lines.Close();

        using var path = lines.Detach();
        using var paint = new SKPaint { IsAntialias = true };

        return GlyphRasterizer.Draw(path.TightBounds, offset: 0, SKColorType.Alpha8, canvas => canvas.DrawPath(path, paint));
    }
}
