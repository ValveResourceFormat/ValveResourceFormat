using SkiaSharp;
using ValveResourceFormat.UI.Base;
using ValveResourceFormat.UI.Drawing;

namespace ValveResourceFormat.UI.Text;

/// <summary>Fonts of the app, with caches of shaped texts, glyphs and icons for all windows. UI thread only, except for the constructor.</summary>
public sealed class Fonts
{
    /// <summary>Lowest value of <see cref="TextLimit"/>.</summary>
    private const int CachedTexts = 2000;

    private readonly JobOwner Jobs = new();
    private readonly FontFace MainFont;
    private readonly TextShaper Shaper;
    private readonly GlyphCache Glyphs;
    private readonly Dictionary<string, ShapedText> Texts = [];

    /// <summary>Number of cached texts above which <see cref="BeginBuild"/> removes old ones.</summary>
    private int TextLimit = CachedTexts;

    /// <summary>Glyphs and marks that take the color of the text, with one byte per pixel.</summary>
    public GlyphAtlas CoverageAtlas => Glyphs.CoverageAtlas;

    /// <summary>Images with colors of their own, such as icons and emoji, as RGBA with premultiplied alpha.</summary>
    public GlyphAtlas ColorAtlas => Glyphs.ColorAtlas;

    /// <inheritdoc cref="GlyphCache.AtlasVersion"/>
    internal int AtlasVersion => Glyphs.AtlasVersion;

    /// <summary>Whether no fallback font is looked up and no glyph is rasterized in the background.</summary>
    internal bool IsIdle => Jobs.IsIdle;

    public Fonts()
    {
        using var stream = typeof(Fonts).Assembly.GetManifestResourceStream("Inter-Regular.ttf");

        MainFont = new FontFace(SKTypeface.FromStream(stream), fitsPixels: true);
        Shaper = new TextShaper(MainFont, new FallbackFonts(MainFont, Jobs, RemoveIncompleteTexts));
        Glyphs = new GlyphCache(Jobs);
    }

    /// <inheritdoc cref="GlyphCache.BeginBuild"/>
    internal long BeginBuild(long lastBuild)
    {
        if (Texts.Count > TextLimit)
        {
            RemoveOldTexts();
        }

        return Glyphs.BeginBuild(lastBuild);
    }

    /// <inheritdoc cref="GlyphCache.BeginUnpaintedBuild"/>
    internal long BeginUnpaintedBuild() => Glyphs.BeginUnpaintedBuild();

    /// <inheritdoc cref="GlyphCache.MakeRoom"/>
    internal bool MakeRoom() => Glyphs.MakeRoom();

    /// <summary>Shapes a text, or finds it in the cache.</summary>
    internal ShapedText Shape(string text)
    {
        if (!Texts.TryGetValue(text, out var shaped))
        {
            shaped = new ShapedText(MainFont);
            Shaper.Shape(text, shaped);
            Texts.Add(text, shaped);
        }

        shaped.LastBuild = Glyphs.Build;
        return shaped;
    }

    /// <summary>Shapes a text that can change in each frame. Creates no objects after the first call, and leaves the cache alone.</summary>
    /// <param name="text">Text to shape.</param>
    /// <param name="last">Result of the last call, which is overwritten, or null in the first call.</param>
    internal ShapedText ShapeChanging(ReadOnlySpan<char> text, ShapedText? last)
    {
        var shaped = last ?? new ShapedText(MainFont);

        if (!shaped.IsComplete || !text.SequenceEqual(shaped.Text))
        {
            Shaper.Shape(text, shaped);
        }

        return shaped;
    }

    /// <inheritdoc cref="FontFace.GetLineHeight"/>
    internal int GetLineHeight(int fontSize) => MainFont.GetLineHeight(fontSize);

    /// <inheritdoc cref="GlyphCache.Get"/>
    internal Glyph GetGlyph(GlyphKey key, bool isUrgent) => Glyphs.Get(key, isUrgent);

    /// <summary>Gets the image of an icon for the current theme.</summary>
    /// <param name="icon">Icon to get.</param>
    /// <param name="size">Width and height in pixels.</param>
    /// <param name="isUrgent">Whether to rasterize a new image at once and not in the background.</param>
    internal Glyph GetIcon(Icon icon, int size, bool isUrgent) => GetGlyph(new GlyphKey(icon.Picture, Id: 0, size, Step: 0), isUrgent);

    /// <summary>Removes the texts that no window shows any more.</summary>
    private void RemoveOldTexts()
    {
        foreach (var (text, shaped) in Texts)
        {
            if (!Glyphs.IsRecent(shaped.LastBuild))
            {
                Texts.Remove(text);
            }
        }

        // Don't search again in each build when a window shows this many texts
        TextLimit = Math.Max(CachedTexts, Texts.Count * 2);
    }

    /// <summary>Removes the texts that a new fallback font may complete, so that the next build shapes them again.</summary>
    private void RemoveIncompleteTexts()
    {
        foreach (var (text, shaped) in Texts)
        {
            if (!shaped.IsComplete)
            {
                Texts.Remove(text);
            }
        }
    }
}
