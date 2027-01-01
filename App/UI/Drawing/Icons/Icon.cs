using System.IO;
using SkiaSharp;
using ValveResourceFormat.UI.Text;

namespace ValveResourceFormat.UI.Drawing;

/// <summary>Icon from a file, rasterized at the size in pixels at which the icon shows.</summary>
public sealed class Icon
{
    private readonly GlyphSource DarkPicture;
    private readonly GlyphSource? LightPicture;

    /// <summary>Picture for the current theme.</summary>
    internal GlyphSource Picture => GetPicture(Theme.Current);

    /// <summary>Creates an icon from an SVG file.</summary>
    /// <param name="openFile">Callback that opens the file, called on any thread.</param>
    /// <param name="openLightFile">Callback that opens another file for <see cref="Theme.Light"/>, or null to use the same one.</param>
    public Icon(Func<Stream> openFile, Func<Stream>? openLightFile = null)
    {
        DarkPicture = new SvgSource(openFile);
        LightPicture = openLightFile == null ? null : new SvgSource(openLightFile);
    }

    /// <summary>Creates an icon from a picture with pixels, such as a JPEG file. Can be called on any thread.</summary>
    /// <param name="file">File of the picture, which is decoded at once.</param>
    /// <param name="cornerRadius">Radius of the corners as a part of the side, 0 for square ones.</param>
    /// <exception cref="InvalidDataException">The file is damaged or no picture.</exception>
    public Icon(Stream file, float cornerRadius)
    {
        DarkPicture = new BitmapSource(file, cornerRadius);
    }

    /// <summary>Creates an icon from a decoded picture, such as a texture. Can be called on any thread.</summary>
    /// <param name="picture">Picture, which is copied.</param>
    public Icon(SKBitmap picture)
    {
        DarkPicture = new BitmapSource(picture);
    }

    /// <summary>Gets the drawing of an SVG file, or null for a picture with pixels. Can be called on any thread.</summary>
    /// <param name="theme">Theme that chooses between the two files.</param>
    public SKPicture? GetDrawing(Theme theme) => (GetPicture(theme) as SvgSource)?.Parse();

    /// <summary>Draws the icon for the current theme into a square PNG file. Can be called from any thread.</summary>
    /// <param name="size">Width and height in pixels.</param>
    public byte[] EncodePng(int size)
    {
        var picture = Picture;
        var image = picture.Rasterize(new GlyphKey(picture, 0, size, 0));
        var info = new SKImageInfo(size, size, SKColorType.Rgba8888, SKAlphaType.Premul);

        using var pixels = SKImage.FromPixelCopy(info, image.Pixels);
        using var file = pixels.Encode(SKEncodedImageFormat.Png, 100);
        return file.ToArray();
    }

    private GlyphSource GetPicture(Theme theme) => theme == Theme.Light && LightPicture != null ? LightPicture : DarkPicture;

    /// <summary>Parses the SVG files ahead of the first use, on any thread.</summary>
    public void Parse()
    {
        (DarkPicture as SvgSource)?.Parse();
        (LightPicture as SvgSource)?.Parse();
    }
}
