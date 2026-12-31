namespace ValveResourceFormat.UI.Text;

/// <summary>Source of images for the <see cref="GlyphCache"/>, such as a font or an icon.</summary>
internal abstract class GlyphSource
{
    /// <summary>Draws an image into memory, on any thread.</summary>
    /// <param name="key">Identity of the image, with this source.</param>
    public abstract GlyphImage Rasterize(GlyphKey key);
}
