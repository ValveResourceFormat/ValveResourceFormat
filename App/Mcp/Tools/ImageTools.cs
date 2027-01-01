#if DEBUG
using System.ComponentModel;
using System.ComponentModel.DataAnnotations;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using SkiaSharp;
using ValveResourceFormat.IO;
using ValveResourceFormat.Utils;

namespace ValveResourceFormat.App.Mcp;

/// <summary>Tool that compares image files, and what the tools for images share.</summary>
internal sealed class ImageTools
{
    /// <summary>The linear value of each 8 bit sRGB value.</summary>
    private static readonly float[] SrgbToLinear = [.. Enumerable.Range(0, 256).Select(static value => ColorSpace.SrgbGammaToLinear(new Vector3(value / 255f)).X)];

    [Tool("Compare two image files pixel by pixel. Counts the pixels that differ by more than 'threshold' in any channel, with the largest and mean difference and the box around them.", Concurrent = true)]
    private static object CompareScreenshots(
        [Description("Absolute path of the first image.")] string a,
        [Description("Absolute path of the second image, of the same size unless 'resize' is true.")] string b,
        [Description("Largest channel difference, 0 to 255, that still counts as equal.")][Range(0, 255)] int threshold = 0,
        [Description("Absolute path of a .png file to write: the differing pixels in red over a dimmed 'a'.")] string? diff = null,
        [Description("Named boxes [x, y, width, height] in pixels of 'a' from the top left, such as {\"sky\": [0, 0, 200, 100]}. Each returns the mean sRGB (0 to 255) and linear (0 to 1) color of both images, and the b/a ratio of each linear channel and of the linear luminance.")] Dictionary<string, int[]>? regions = null,
        [Description("Scale 'b' to the size of 'a' first.")] bool resize = false,
        [Description("Absolute path of a .png file to write: 'a', 'b' and the diff side by side.")] string? sideBySide = null)
    {
        RequireAbsolute(diff, nameof(diff));
        RequireAbsolute(sideBySide, nameof(sideBySide));

        using var first = LoadImage(a, nameof(a));
        using var loadedSecond = LoadImage(b, nameof(b));
        var sameSize = first.Width == loadedSecond.Width && first.Height == loadedSecond.Height;

        if (!sameSize && !resize)
        {
            throw new ToolException($"The images are different sizes: {first.Width}x{first.Height} and {loadedSecond.Width}x{loadedSecond.Height}. Pass 'resize' true to scale 'b' to the size of 'a'.");
        }

        using var resized = sameSize ? null : Resize(loadedSecond, first.Width, first.Height);
        var second = resized ?? loadedSecond;

        var (width, height) = (first.Width, first.Height);
        var measured = regions?.ToDictionary(static region => region.Key, region => MeasureRegion(first, second, region.Key, region.Value));
        var firstPixels = first.GetPixelSpan();
        var secondPixels = second.GetPixelSpan();
        using var marked = diff != null || sideBySide != null ? new SKBitmap(new SKImageInfo(width, height, SKColorType.Rgba8888, SKAlphaType.Unpremul)) : null;
        var markedPixels = marked != null ? marked.GetPixelSpan() : default;

        var differing = 0;
        var maxDelta = 0;
        var deltaSum = 0L;
        var minX = width;
        var minY = height;
        var maxX = -1;
        var maxY = -1;

        for (var y = 0; y < height; y++)
        {
            for (var x = 0; x < width; x++)
            {
                var offset = (y * width + x) * 4;
                var delta = 0;

                for (var channel = 0; channel < 4; channel++)
                {
                    delta = Math.Max(delta, Math.Abs(firstPixels[offset + channel] - secondPixels[offset + channel]));
                }

                deltaSum += delta;
                maxDelta = Math.Max(maxDelta, delta);

                var differs = delta > threshold;

                if (differs)
                {
                    differing++;
                    minX = Math.Min(minX, x);
                    minY = Math.Min(minY, y);
                    maxX = Math.Max(maxX, x);
                    maxY = Math.Max(maxY, y);
                }

                if (marked != null)
                {
                    // Elsewhere the first image at a quarter of its brightness, so the red stands out
                    var gray = (byte)((firstPixels[offset] + firstPixels[offset + 1] + firstPixels[offset + 2]) / 12);
                    var color = differs ? SKColors.Red : new SKColor(gray, gray, gray);

                    markedPixels[offset] = color.Red;
                    markedPixels[offset + 1] = color.Green;
                    markedPixels[offset + 2] = color.Blue;
                    markedPixels[offset + 3] = 255;
                }
            }
        }

        if (diff != null)
        {
            File.WriteAllBytes(diff, TextureExtract.ToPngImage(marked!));
        }

        if (sideBySide != null)
        {
            WriteSideBySide(sideBySide, first, second, marked!);
        }

        var pixels = (double)width * height;

        return new
        {
            Width = width,
            Height = height,
            ResizedFrom = sameSize ? null : new[] { loadedSecond.Width, loadedSecond.Height },
            DifferingPixels = differing,
            DifferingPercent = Math.Round(differing * 100L / pixels, 3),
            MaxDelta = maxDelta,
            MeanDelta = Math.Round(deltaSum / pixels, 3),
            DifferingRegion = differing > 0 ? new[] { minX, minY, maxX - minX + 1, maxY - minY + 1 } : null,
            Regions = measured,
        };
    }

    /// <summary>Writes three images of the same size next to each other as a PNG file.</summary>
    private static void WriteSideBySide(string path, SKBitmap left, SKBitmap middle, SKBitmap right)
    {
        var (width, height) = (left.Width, left.Height);
        using var combined = new SKBitmap(new SKImageInfo(width * 3, height, SKColorType.Rgba8888, SKAlphaType.Premul));

        using (var canvas = new SKCanvas(combined))
        {
            canvas.DrawBitmap(left, new SKPoint(0, 0), SKSamplingOptions.Default);
            canvas.DrawBitmap(middle, new SKPoint(width, 0), SKSamplingOptions.Default);
            canvas.DrawBitmap(right, new SKPoint(width * 2, 0), SKSamplingOptions.Default);
        }

        File.WriteAllBytes(path, TextureExtract.ToPngImage(combined));
    }

    /// <summary>The mean colors of a box in two images of the same size, and how the second compares to the first.</summary>
    private static object MeasureRegion(SKBitmap first, SKBitmap second, string name, int[] region)
    {
        var bounds = RegionBounds(region, first.Width, first.Height, $"regions.{name}");
        var (firstSrgb, firstLinear) = MeanColor(first, bounds);
        var (secondSrgb, secondLinear) = MeanColor(second, bounds);

        var ratio = new double?[3];

        for (var channel = 0; channel < 3; channel++)
        {
            ratio[channel] = Ratio(secondLinear[channel], firstLinear[channel]);
        }

        return new
        {
            A = new { Srgb = Rounded(firstSrgb, 2), Linear = Rounded(firstLinear, 5) },
            B = new { Srgb = Rounded(secondSrgb, 2), Linear = Rounded(secondLinear, 5) },
            Ratio = ratio,
            LuminanceRatio = Ratio(Luminance(secondLinear), Luminance(firstLinear)),
        };
    }

    /// <summary>The mean 8 bit sRGB color of a box, and the mean of its pixels converted to linear, as [r, g, b].</summary>
    private static (double[] Srgb, double[] Linear) MeanColor(SKBitmap bitmap, SKRectI bounds)
    {
        var pixels = bitmap.GetPixelSpan();
        var srgb = new double[3];
        var linear = new double[3];

        for (var y = bounds.Top; y < bounds.Bottom; y++)
        {
            for (var x = bounds.Left; x < bounds.Right; x++)
            {
                var offset = (y * bitmap.Width + x) * 4;

                for (var channel = 0; channel < 3; channel++)
                {
                    var value = pixels[offset + channel];
                    srgb[channel] += value;
                    linear[channel] += SrgbToLinear[value];
                }
            }
        }

        var count = (double)bounds.Width * bounds.Height;

        for (var channel = 0; channel < 3; channel++)
        {
            srgb[channel] /= count;
            linear[channel] /= count;
        }

        return (srgb, linear);
    }

    private static double Luminance(double[] linear)
        => MathUtils.LuminanceWeights.X * linear[0] + MathUtils.LuminanceWeights.Y * linear[1] + MathUtils.LuminanceWeights.Z * linear[2];

    /// <summary>The ratio of two values, or null when the divisor is zero.</summary>
    private static double? Ratio(double value, double divisor) => divisor > 0 ? Math.Round(value / divisor, 4) : null;

    private static double[] Rounded(double[] values, int digits) => [.. values.Select(value => Math.Round(value, digits))];

    /// <summary>Decodes an image file into 8 bit RGBA, so two of them compare channel by channel.</summary>
    private static SKBitmap LoadImage(string path, string argument)
    {
        RequireAbsolute(path, argument);

        using var decoded = SKBitmap.Decode(path) ?? throw new ToolException($"'{path}' is missing or not an image.");

        return decoded.Copy(SKColorType.Rgba8888) ?? throw new ToolException($"'{path}' could not be converted to RGBA.");
    }

    /// <summary>Throws for a relative path. Null counts as an argument that was left out.</summary>
    public static void RequireAbsolute(string? path, string argument)
    {
        if (path != null && !Path.IsPathFullyQualified(path))
        {
            throw new ArgumentException($"'{argument}' must be absolute, got '{path}'.");
        }
    }

    /// <summary>The box of an [x, y, width, height] argument, which must lie inside an image of the given size.</summary>
    public static SKRectI RegionBounds(int[] region, int width, int height, string argument)
    {
        if (region.Length != 4 || region[2] <= 0 || region[3] <= 0)
        {
            throw new ArgumentException($"'{argument}' must be [x, y, width, height] with a width and height more than zero.");
        }

        var bounds = SKRectI.Create(region[0], region[1], region[2], region[3]);

        if (!SKRectI.Create(width, height).Contains(bounds))
        {
            throw new ArgumentException($"'{argument}' [{string.Join(", ", region)}] is not inside the {width}x{height} image.");
        }

        return bounds;
    }

    public static SKBitmap Crop(SKBitmap bitmap, int[] region)
    {
        var bounds = RegionBounds(region, bitmap.Width, bitmap.Height, nameof(region));
        using var subset = new SKBitmap();

        if (!bitmap.ExtractSubset(subset, bounds))
        {
            throw new ToolException("The capture could not be cropped.");
        }

        // The subset still has the row length of the whole bitmap
        return subset.Copy();
    }

    public static SKBitmap Shrink(SKBitmap bitmap, float scale)
    {
        var width = Math.Max(1, (int)MathF.Round(bitmap.Width * scale));
        var height = Math.Max(1, (int)MathF.Round(bitmap.Height * scale));

        return Resize(bitmap, width, height);
    }

    /// <summary>Creates the reply of a tool that takes a picture, with the size and a JPEG.</summary>
    /// <param name="bitmap">Picture in full resolution.</param>
    /// <param name="path">Path of a PNG to write too, or null for none.</param>
    /// <param name="cancellationToken">Token of the tool.</param>
    public static async Task<ImageReply> CreateReply(SKBitmap bitmap, string? path, CancellationToken cancellationToken)
    {
        if (path != null)
        {
            await File.WriteAllBytesAsync(path, TextureExtract.ToPngImage(bitmap), cancellationToken).ConfigureAwait(false);
        }

        // A full resolution frame is megabytes of base64, so the inline copy is smaller and lossy
        const int InlineWidth = 1600;
        using var inline = bitmap.Width > InlineWidth ? Shrink(bitmap, (float)InlineWidth / bitmap.Width) : null;
        using var jpeg = (inline ?? bitmap).Encode(SKEncodedImageFormat.Jpeg, 85);

        return new ImageReply(new { bitmap.Width, bitmap.Height }, jpeg.ToArray());
    }

    private static SKBitmap Resize(SKBitmap bitmap, int width, int height)
        => bitmap.Resize(bitmap.Info.WithSize(width, height), new SKSamplingOptions(SKCubicResampler.Mitchell));
}
#endif
