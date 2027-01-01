using SkiaSharp;
using ValveResourceFormat.Utils;

namespace ValveResourceFormat.App.Graphs;

/// <summary>Dots behind a graph, in several grids that fade in while the user zooms in.</summary>
internal sealed class GraphDots : IDisposable
{
    /// <summary>Distances between the dots in units.</summary>
    private static readonly float[] Steps = [20, 100, 500, 2500];

    /// <summary>Number of dots above which a grid is left out.</summary>
    private const int LargestCount = 40000;

    /// <summary>Distance between the dots in pixels at which a grid begins to show.</summary>
    private const float SmallestSpacing = 10f;

    /// <summary>Distance between the dots in pixels from which a grid shows in full strength.</summary>
    private const float FullSpacing = 30f;

    /// <summary>Opacity of a grid in full strength, from 0 to 255.</summary>
    private const float LargestAlpha = 170f;

    /// <summary>Dots of each grid, in buffers that only grow.</summary>
    private readonly SKPoint[][] Dots = [[], [], [], []];

    private readonly SKPaint Paint = new() { IsAntialias = true, Style = SKPaintStyle.Stroke, StrokeCap = SKStrokeCap.Round };

    public void Dispose() => Paint.Dispose();

    public void Draw(in GraphFrame frame, SKColor color)
    {
        for (var level = 0; level < Steps.Length; level++)
        {
            var spacing = Steps[level] * frame.PixelsPerUnit;

            if (spacing < SmallestSpacing || !FillDots(level, frame.Visible))
            {
                continue;
            }

            var fade = MathUtils.Saturate((spacing - SmallestSpacing) / (FullSpacing - SmallestSpacing));
            var radius = Math.Clamp(spacing / 12f, 1.2f, 2.6f);

            Paint.Color = color.WithAlpha((byte)(fade * fade * LargestAlpha));
            Paint.StrokeWidth = 2f * radius / frame.PixelsPerUnit;
            frame.Canvas.DrawPoints(SKPointMode.Points, Dots[level], Paint);
        }
    }

    /// <summary>Puts the dots of a grid into the buffer.</summary>
    /// <returns>Whether there are dots, and not too many.</returns>
    private bool FillDots(int level, SKRect visible)
    {
        var step = Steps[level];
        var startX = MathF.Floor(visible.Left / step) * step;
        var startY = MathF.Floor(visible.Top / step) * step;
        var countX = (int)((visible.Right - startX) / step) + 1;
        var countY = (int)((visible.Bottom - startY) / step) + 1;
        var count = countX * countY;

        if (count > LargestCount)
        {
            return false;
        }

        if (Dots[level].Length < count)
        {
            Dots[level] = new SKPoint[count];
        }

        var dots = Dots[level];
        var index = 0;

        for (var x = 0; x < countX; x++)
        {
            for (var y = 0; y < countY; y++)
            {
                dots[index++] = new SKPoint(startX + x * step, startY + y * step);
            }
        }

        // Skia always draws the whole buffer, so the rest goes outside of the picture
        dots.AsSpan(index).Fill(new SKPoint(visible.Left - step, visible.Top - step));
        return true;
    }
}
