using System.Drawing;
using SkiaSharp;

namespace Source2Viewer.UI.Text;

/// <summary>Draws single glyphs into memory with Skia. Can be used from any thread.</summary>
internal static class GlyphRasterizer
{
    private static readonly GlyphImage EmptyImage = new(Rectangle.Empty, [], HasColors: false);

    public static GlyphImage Rasterize(GlyphKey key)
    {
        using var font = new SKFont(key.Font.Typeface, key.FontSize)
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

        using var path = key.Font.FitsPixels ? FitToPixels(outline, key.Font, key.FontSize) : outline;
        using var paint = new SKPaint { IsAntialias = true };

        return Draw(path.TightBounds, offset, SKColorType.Alpha8, canvas => canvas.DrawPath(path, paint));
    }

    private static GlyphImage RasterizeColors(SKFont font, ushort glyph, float offset)
    {
        var widths = new float[1];
        var bounds = new SKRect[1];
        font.GetGlyphWidths([glyph], widths, bounds);

        using var builder = new SKTextBlobBuilder();
        builder.AddRun([glyph], font, SKPoint.Empty);
        using var text = builder.Build();
        using var paint = new SKPaint { IsAntialias = true };

        return Draw(bounds[0], offset, SKColorType.Rgba8888, canvas => canvas.DrawText(text, 0, 0, paint));
    }

    /// <param name="bounds">Bounds of the drawing relative to the origin.</param>
    /// <param name="offset">Distance in pixels to move the drawing to the right.</param>
    /// <param name="format">Format of the pixels.</param>
    /// <param name="draw">Callback that draws at the origin.</param>
    private static GlyphImage Draw(SKRect bounds, float offset, SKColorType format, Action<SKCanvas> draw)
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
