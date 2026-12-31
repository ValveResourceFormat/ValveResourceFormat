using System.Drawing;
using System.Runtime.InteropServices;
using SkiaSharp;

namespace ValveResourceFormat.UI.Text;

/// <summary>Draws glyphs, icons and marks into memory with Skia. Can be used from any thread.</summary>
internal static class GlyphRasterizer
{
    internal static readonly GlyphImage EmptyImage = new(Rectangle.Empty, [], HasColors: false);

    /// <summary>Draws a glyph of a font.</summary>
    public static GlyphImage Rasterize(FontFace face, GlyphKey key)
    {
        using var font = new SKFont(face.Typeface, key.Size)
        {
            Hinting = SKFontHinting.None,
            LinearMetrics = true,
            Subpixel = true,
        };

        var offset = (float)key.Step / GlyphKey.StepsPerPixel;
        using var outline = font.GetGlyphPath(key.Id);

        // A glyph with colors has no outline
        if (outline == null)
        {
            return RasterizeColors(font, key.Id, offset);
        }

        using var path = face.FitsPixels ? FitToPixels(outline, face, key.Size) : outline;
        return DrawShape(path, offset);
    }

    private static GlyphImage RasterizeColors(SKFont font, ushort glyph, float offset)
    {
        ReadOnlySpan<ushort> glyphs = [glyph];
        font.MeasureText(glyphs, out var bounds);

        using var text = SKTextBlob.Create(MemoryMarshal.AsBytes(glyphs), SKTextEncoding.GlyphId, font);
        using var paint = new SKPaint { IsAntialias = true };

        return Draw(bounds, offset, SKColorType.Rgba8888, canvas => canvas.DrawText(text, 0, 0, paint));
    }

    /// <summary>Draws the lines of a mark.</summary>
    /// <param name="lines">Path of the lines.</param>
    /// <param name="width">Width of the lines in pixels.</param>
    public static GlyphImage DrawLines(SKPathBuilder lines, int width)
    {
        // Fill the outline, because Skia draws a line of one pixel without smooth edges
        using var path = lines.Detach();
        using var stroke = new SKPaint { IsStroke = true, StrokeWidth = width };
        using var outline = stroke.GetFillPath(path);
        return DrawShape(outline);
    }

    /// <summary>Fills a path with smooth edges.</summary>
    /// <param name="path">Outline of the shape.</param>
    /// <param name="offset">Distance in pixels to move the shape to the right.</param>
    public static GlyphImage DrawShape(SKPath path, float offset = 0)
    {
        using var paint = new SKPaint { IsAntialias = true };
        return Draw(path.TightBounds, offset, SKColorType.Alpha8, canvas => canvas.DrawPath(path, paint));
    }

    /// <summary>Draws into an image that is just large enough.</summary>
    /// <param name="bounds">Bounds of the drawing relative to the origin.</param>
    /// <param name="offset">Distance in pixels to move the drawing to the right.</param>
    /// <param name="format">Alpha8 to keep only the coverage, or Rgba8888 to keep the colors.</param>
    /// <param name="draw">Callback that draws at the origin.</param>
    public static GlyphImage Draw(SKRect bounds, float offset, SKColorType format, Action<SKCanvas> draw)
    {
        bounds.Offset(offset, 0);
        var place = SKRectI.Ceiling(bounds, outwards: true);

        if (bounds.IsEmpty || place.IsEmpty)
        {
            return EmptyImage;
        }

        var info = new SKImageInfo(place.Width, place.Height, format, SKAlphaType.Premul);
        using var bitmap = new SKBitmap(info, SKBitmapAllocFlags.ZeroPixels);
        using var canvas = new SKCanvas(bitmap);
        canvas.Translate(offset - place.Left, -place.Top);
        draw(canvas);

        return new GlyphImage(new Rectangle(place.Left, place.Top, place.Width, place.Height), bitmap.GetPixelSpan().ToArray(), format == SKColorType.Rgba8888);
    }

    /// <summary>
    /// Stretches an outline vertically by less than a pixel, so that letters and capitals end at whole pixels.
    /// Otherwise their upper edges look blurred at small sizes.
    /// </summary>
    private static SKPath FitToPixels(SKPath outline, FontFace font, int fontSize)
    {
        var letterHeight = font.LetterHeight * fontSize;
        var capitalHeight = font.CapitalHeight * fontSize;
        var fittedLetterHeight = MathF.Round(letterHeight);
        var fittedCapitalHeight = MathF.Round(capitalHeight);

        using var builder = new SKPathBuilder();
        using var iterator = outline.CreateRawIterator();
        Span<SKPoint> points = stackalloc SKPoint[4];

        for (var verb = iterator.Next(points); verb != SKPathVerb.Done; verb = iterator.Next(points))
        {
            foreach (ref var point in points)
            {
                point.Y = -Fit(-point.Y);
            }

            switch (verb)
            {
                case SKPathVerb.Move:
                    builder.MoveTo(points[0]);
                    break;

                case SKPathVerb.Line:
                    builder.LineTo(points[1]);
                    break;

                case SKPathVerb.Quad:
                    builder.QuadTo(points[1], points[2]);
                    break;

                case SKPathVerb.Cubic:
                    builder.CubicTo(points[1], points[2], points[3]);
                    break;

                case SKPathVerb.Close:
                    builder.Close();
                    break;
            }
        }

        return builder.Detach();

        float Fit(float height)
        {
            if (height <= 0)
            {
                return height;
            }

            if (height <= letterHeight)
            {
                return height * fittedLetterHeight / letterHeight;
            }

            if (height <= capitalHeight)
            {
                return float.Lerp(fittedLetterHeight, fittedCapitalHeight, (height - letterHeight) / (capitalHeight - letterHeight));
            }

            return height + fittedCapitalHeight - capitalHeight;
        }
    }
}
