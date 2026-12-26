#if DEBUG
using System.ComponentModel;
using System.ComponentModel.DataAnnotations;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using SkiaSharp;
using ValveResourceFormat.App.Main;
using ValveResourceFormat.App.Shell;
using ValveResourceFormat.IO;

namespace ValveResourceFormat.App.Mcp;

/// <summary>Tools for the window as a whole.</summary>
internal sealed class WindowTools(Application app, UiThread uiThread)
{
    [Tool("Capture the whole window without the frame of the system, also while it is hidden behind others or minimized. Returns a downscaled JPEG. 'path' also writes the full resolution PNG.")]
    private async Task<object> ScreenshotWindow(
        [Description("Absolute path of a .png file for the full resolution capture.")] string? path = null,
        [Description("Shrink factor, applied to the PNG and the JPEG.")][Range(0.01d, 1d)] float scale = 1f,
        CancellationToken cancellationToken = default)
    {
        if (path != null && !Path.IsPathFullyQualified(path))
        {
            throw new ArgumentException($"'{nameof(path)}' must be absolute, got '{path}'.");
        }

        using var captured = await app.OnUi(uiThread.ReadWindowPixels, cancellationToken).ConfigureAwait(false);
        using var scaled = scale < 1f ? Shrink(captured, scale) : null;
        var bitmap = scaled ?? captured;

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

    private static SKBitmap Shrink(SKBitmap bitmap, float scale)
    {
        var width = Math.Max(1, (int)MathF.Round(bitmap.Width * scale));
        var height = Math.Max(1, (int)MathF.Round(bitmap.Height * scale));

        return bitmap.Resize(bitmap.Info.WithSize(width, height), new SKSamplingOptions(SKCubicResampler.Mitchell));
    }
}
#endif
