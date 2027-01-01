using System.IO;
using SkiaSharp;
using Svg;
using Svg.Model;
using Svg.Skia;

namespace ValveResourceFormat.App.Files;

/// <summary>SVG file that is not part of the app. Any thread can draw it, in any size.</summary>
internal sealed class UntrustedSvg : IDisposable
{
    /// <summary>Largest side of a texture that OpenGL 4.6 guarantees, in pixels.</summary>
    private const float LargestSide = 16384f;

    /// <summary>Options that block network and local file fetches for images, <c>use</c> targets and fonts. Embedded data images still load.</summary>
    private static readonly SvgParameters Parameters = new(null, null, null, new SvgDocumentLoadOptions
    {
        ExternalResources = SvgExternalResourcePolicy.SameDocumentAndDataOnly,
    });

    private readonly SKSvg Content = new();

    private SKPicture Picture => Content.Picture!;

    /// <summary>Size from the file in pixels, or the size of the shapes when the file has none.</summary>
    public Vector2 Size => new(Picture.CullRect.Width, Picture.CullRect.Height);

    static UntrustedSvg()
    {
        // The options don't cover the address of an SVG font. Nothing else in the app loads from outside of a file.
        SvgDocument.ResolveExternalElements = ExternalType.None;
        SvgDocument.ResolveExternalImages = ExternalType.None;
    }

    /// <summary>Parses a file, which loads nothing from outside.</summary>
    /// <param name="stream">Content of the file, which the caller closes.</param>
    public UntrustedSvg(Stream stream)
    {
        try
        {
            Content.Load(stream, Parameters);
            ArgumentNullException.ThrowIfNull(Content.Picture);
        }
        catch
        {
            Content.Dispose();
            throw;
        }
    }

    /// <summary>Draws the whole image, with colors that are multiplied by alpha.</summary>
    /// <param name="size">
    /// Size in pixels, of which the fractions are cut off. A narrow image still gets one pixel.
    /// A size above <see cref="LargestSide"/> is reduced.
    /// </param>
    public SKBitmap Draw(Vector2 size)
    {
        var longerSide = Math.Max(size.X, size.Y);
        size *= Math.Min(1f, LargestSide / longerSide);
        size = Vector2.Max(size, Vector2.One);

        var bitmap = new SKBitmap(new SKImageInfo((int)size.X, (int)size.Y, SKColorType.Bgra8888, SKAlphaType.Premul));
        var scale = size / Size;

        using var canvas = new SKCanvas(bitmap);
        canvas.Scale(scale.X, scale.Y);
        canvas.DrawPicture(Picture);

        return bitmap;
    }

    /// <summary>
    /// Gets the size for a copy. The longer side is a power of two from 1024 to 4096.
    /// Up to there, it is at least as long as in the file and in the view.
    /// </summary>
    /// <param name="zoom">Zoom of the view.</param>
    public Vector2 GetCopySize(float zoom)
    {
        var longerSide = Math.Max(Size.X, Size.Y);
        var shownSide = (int)MathF.Ceiling(longerSide * Math.Max(1f, zoom));
        var copiedSide = BitOperations.RoundUpToPowerOf2((uint)Math.Clamp(shownSide, 1024, 4096));

        return Vector2.Round(Size * (copiedSide / longerSide));
    }

    public void Dispose() => Content.Dispose();
}
