using System.Drawing;
using System.IO;
using System.Threading;
using SkiaSharp;
using ValveResourceFormat.App.Files;
using ValveResourceFormat.ResourceTypes;
using ValveResourceFormat.UI.Drawing;

namespace ValveResourceFormat.App.PackageBrowser;

/// <summary>Draws the content of files as square images. Any thread but the UI thread can use it.</summary>
internal static class ThumbnailFactory
{
    private const string TextureType = "vtex_c";
    private const string VectorImageType = "vsvg_c";

    /// <summary>Whether files of a type have a thumbnail.</summary>
    /// <param name="typeName">Extension as stored in the package. Only lower case counts.</param>
    public static bool IsSupported(string typeName) => typeName is TextureType or VectorImageType;

    /// <summary>Draws the content of a file.</summary>
    /// <param name="resource">File that was read.</param>
    /// <param name="typeName">Extension of the file, which is supported.</param>
    /// <param name="size">Width and height of the image in pixels.</param>
    /// <param name="cancellationToken">Token that stops the work between two steps.</param>
    /// <returns>Null for a vector image that can't be parsed.</returns>
    public static Image? Create(Resource resource, string typeName, int size, CancellationToken cancellationToken)
    {
        return typeName == VectorImageType
            ? DrawVectorImage((Panorama)resource.DataBlock!, size, cancellationToken)
            : DrawTexture((Texture)resource.DataBlock!, size, cancellationToken);
    }

    /// <summary>Draws the first slice of a texture, or the first face of a cube map.</summary>
    private static Image DrawTexture(Texture texture, int size, CancellationToken cancellationToken)
    {
        using var decoded = texture.GenerateBitmap(mipLevel: FindMipLevel(texture, size));
        cancellationToken.ThrowIfCancellationRequested();

        // The decoded face lies on its side
        var isCubeMap = texture.Flags.HasFlag(VTexFlags.CUBE_TEXTURE);
        return DrawBitmap(decoded, size, isTurned: isCubeMap);
    }

    /// <summary>Finds the smallest mip level whose width and height are at least the size, or the largest one.</summary>
    private static uint FindMipLevel(Texture texture, int size)
    {
        var shorterSide = Math.Min(texture.ActualWidth, texture.ActualHeight);
        var level = BitOperations.Log2((uint)(shorterSide / size));
        return (uint)Math.Min(level, texture.NumMipLevels - 1);
    }

    /// <summary>Scales a bitmap, smoothly to a smaller size and with sharp pixels to a larger one.</summary>
    /// <param name="bitmap">Bitmap with any kind of alpha.</param>
    /// <param name="size">Width and height of the image in pixels.</param>
    /// <param name="isTurned">Whether to turn the bitmap clockwise by 90 degrees.</param>
    public static Image DrawBitmap(SKBitmap bitmap, int size, bool isTurned = false)
    {
        // The filter would mix the colors of transparent pixels into soft edges
        using var premultiplied = new SKBitmap(bitmap.Width, bitmap.Height, SKColorType.Rgba8888, SKAlphaType.Premul);
        using var pixels = bitmap.PeekPixels();
        pixels.ReadPixels(premultiplied.Info, premultiplied.GetPixels(), premultiplied.RowBytes);

        // DrawBitmap copies the pixels of a mutable bitmap
        premultiplied.SetImmutable();

        var place = FitIntoSquare(new Vector2(bitmap.Width, bitmap.Height), size);
        var isSmaller = place.Width < bitmap.Width || place.Height < bitmap.Height;
        var sampling = isSmaller ? new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.Linear) : SKSamplingOptions.Default;

        return new Image(new Size(size, size), canvas =>
        {
            if (isTurned)
            {
                canvas.RotateDegrees(90, size / 2f, size / 2f);
            }

            canvas.DrawBitmap(premultiplied, place, sampling);
        });
    }

    private static Image? DrawVectorImage(Panorama file, int size, CancellationToken cancellationToken)
    {
        using var stream = new MemoryStream(file.Data);
        using var svg = TryParse(stream);
        cancellationToken.ThrowIfCancellationRequested();

        if (svg == null)
        {
            return null;
        }

        var square = new Size(size, size);

        if (svg.Size.X <= 0 || svg.Size.Y <= 0)
        {
            // No shapes
            return new Image(square, static _ => { });
        }

        var place = FitIntoSquare(svg.Size, size);
        using var bitmap = svg.Draw(new Vector2(place.Width, place.Height));
        return new Image(square, canvas => canvas.DrawBitmap(bitmap, place, SKSamplingOptions.Default));
    }

    private static UntrustedSvg? TryParse(Stream stream)
    {
        try
        {
            return new UntrustedSvg(stream);
        }
        catch (Exception)
        {
            return null;
        }
    }

    /// <summary>Centers a picture in a square, with the longer side as long as the square.</summary>
    /// <param name="picture">Width and height of the picture.</param>
    /// <param name="size">Width and height of the square in pixels.</param>
    private static SKRectI FitIntoSquare(Vector2 picture, int size)
    {
        var fitted = picture * (size / Math.Max(picture.X, picture.Y));
        var width = Math.Max((int)MathF.Round(fitted.X), 1);
        var height = Math.Max((int)MathF.Round(fitted.Y), 1);

        return SKRectI.Create((size - width) / 2, (size - height) / 2, width, height);
    }
}
