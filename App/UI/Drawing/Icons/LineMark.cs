using SkiaSharp;
using ValveResourceFormat.UI.Text;

namespace ValveResourceFormat.UI.Drawing;

/// <summary>Images of a mark made of lines. <see cref="GlyphKey.Id"/> is the width of the lines in pixels.</summary>
/// <param name="addLines">Callback that adds the lines for a width and height in pixels.</param>
internal sealed class LineMark(Action<SKPathBuilder, float> addLines) : GlyphSource
{
    /// <summary>Mark in a check box.</summary>
    public static LineMark CheckMark { get; } = new(AddCheckMark);

    /// <summary>Arrow made of two lines that points to the right.</summary>
    public static LineMark ChevronRight { get; } = new(AddChevronRight);

    /// <summary>Arrow made of two lines that points down.</summary>
    public static LineMark ChevronDown { get; } = new(AddChevronDown);

    /// <summary>Two crossed lines.</summary>
    public static LineMark Cross { get; } = new(AddCross);

    /// <summary>Magnifying glass.</summary>
    public static LineMark Magnifier { get; } = new(AddMagnifier);

    public override GlyphImage Rasterize(GlyphKey key)
    {
        using var lines = new SKPathBuilder();
        addLines(lines, key.Size);
        return GlyphRasterizer.DrawLines(lines, key.Id);
    }

    private static void AddCheckMark(SKPathBuilder lines, float size)
    {
        lines.MoveTo(0, size * 0.5f);
        lines.LineTo(size * 0.35f, size * 0.85f);
        lines.LineTo(size, size * 0.15f);
    }

    private static void AddChevronRight(SKPathBuilder lines, float size)
    {
        lines.MoveTo(size * 0.25f, 0);
        lines.LineTo(size * 0.75f, size * 0.5f);
        lines.LineTo(size * 0.25f, size);
    }

    private static void AddChevronDown(SKPathBuilder lines, float size)
    {
        lines.MoveTo(0, size * 0.25f);
        lines.LineTo(size * 0.5f, size * 0.75f);
        lines.LineTo(size, size * 0.25f);
    }

    private static void AddCross(SKPathBuilder lines, float size)
    {
        lines.MoveTo(0, 0);
        lines.LineTo(size, size);
        lines.MoveTo(0, size);
        lines.LineTo(size, 0);
    }

    private static void AddMagnifier(SKPathBuilder lines, float size)
    {
        var radius = size * 0.35f;
        var edge = radius + radius * MathF.Sqrt(0.5f);

        lines.AddCircle(radius, radius, radius);
        lines.MoveTo(edge, edge);
        lines.LineTo(size, size);
    }
}
