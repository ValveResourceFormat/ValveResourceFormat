using System.IO;
using SkiaSharp;
using ValveResourceFormat.UI.Text;

namespace ValveResourceFormat.UI.Drawing;

/// <summary>Square images of a picture with pixels, such as a JPEG file. A picture that is not square is stretched. Lives as long as the process.</summary>
internal sealed class BitmapSource : GlyphSource
{
    private readonly SKImage Image;

    /// <param name="file">File of the picture, which is decoded at once.</param>
    /// <exception cref="InvalidDataException">The file is damaged or no picture.</exception>
    public BitmapSource(Stream file)
    {
        using var bitmap = SKBitmap.Decode(file) ?? throw new InvalidDataException("Failed to decode the picture");
        Image = SKImage.FromBitmap(bitmap);
    }

    /// <param name="picture">Decoded picture, which is copied.</param>
    public BitmapSource(SKBitmap picture)
    {
        Image = SKImage.FromBitmap(picture);
    }

    public override GlyphImage Rasterize(GlyphKey key)
    {
        var place = new SKRect(0, 0, key.Size, key.Size);

        // The cubic filter would skip pixels of a picture that shrinks to less than half
        var shrinksALot = Math.Max(Image.Width, Image.Height) > 2 * key.Size;
        var sampling = shrinksALot
            ? new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.Linear)
            : new SKSamplingOptions(SKCubicResampler.Mitchell);

        return GlyphRasterizer.Draw(place, offset: 0, SKColorType.Rgba8888, canvas => canvas.DrawImage(Image, place, sampling));
    }
}
