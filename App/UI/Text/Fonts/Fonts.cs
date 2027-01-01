using System.Drawing;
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
    private readonly FontFace Regular = Open("Inter-Regular.ttf");
    private readonly FontFace Bold = Open("Inter-Bold.ttf");

    /// <summary>Fonts for code in Regular, Bold and Italic, which all have the same character width and line height.</summary>
    private readonly CodeFont[] CodeFonts =
    [
        new(Open("JetBrainsMono-Regular.ttf")),
        new(Open("JetBrainsMono-Bold.ttf")),
        new(Open("JetBrainsMono-Italic.ttf")),
    ];

    private readonly TextShaper Shaper;
    private readonly GlyphCache Glyphs;

    /// <summary>All fonts of the app, which hold the shaped texts.</summary>
    private readonly FontFace[] Faces;

    /// <summary>Number of cached texts and characters above which <see cref="BeginBuild"/> removes old ones.</summary>
    private int TextLimit = CachedTexts;

    /// <summary>Glyphs and marks that take the color of the text, with one byte per pixel.</summary>
    public GlyphAtlas CoverageAtlas => Glyphs.CoverageAtlas;

    /// <summary>Images with colors of their own, such as icons and emoji, as RGBA with premultiplied alpha.</summary>
    public GlyphAtlas ColorAtlas => Glyphs.ColorAtlas;

    /// <inheritdoc cref="GlyphCache.AtlasVersion"/>
    internal int AtlasVersion => Glyphs.AtlasVersion;

    /// <summary>Typeface of Inter Regular, for texts that are drawn without the UI. Any thread can use it.</summary>
    public SKTypeface RegularTypeface => Regular.Typeface;

    /// <summary>Number of cached texts and characters of all fonts.</summary>
    private int TextCount
    {
        get
        {
            var count = 0;

            foreach (var face in Faces)
            {
                count += face.Texts.Count;
            }

            return count;
        }
    }

    /// <summary>Whether no fallback font is looked up and no glyph is rasterized in the background.</summary>
    internal bool IsIdle => Jobs.IsIdle;

    public Fonts()
    {
        Faces = [Regular, Bold, CodeFonts[0].Face, CodeFonts[1].Face, CodeFonts[2].Face];
        Shaper = new TextShaper(new FallbackFonts(Regular, Jobs, RemoveIncompleteTexts));
        Glyphs = new GlyphCache(Jobs);
    }

    /// <summary>Opens a font that is embedded in the assembly.</summary>
    private static FontFace Open(string name)
    {
        using var stream = typeof(Fonts).Assembly.GetManifestResourceStream(name);
        return new FontFace(SKTypeface.FromStream(stream), fitsPixels: true);
    }

    /// <inheritdoc cref="GlyphCache.BeginBuild"/>
    internal long BeginBuild(long lastBuild)
    {
        if (TextCount > TextLimit)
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
    internal ShapedText Shape(string text, TextFont font = TextFont.Regular) => Shape(text, GetFace(font));

    private FontFace GetFace(TextFont font) => font switch
    {
        TextFont.Bold => Bold,
        TextFont.Code or TextFont.BoldCode or TextFont.ItalicCode => GetCodeFont(font).Face,
        _ => Regular,
    };

    /// <inheritdoc cref="Shape(string, TextFont)"/>
    internal ShapedText Shape(ReadOnlySpan<char> text, FontFace font)
    {
        var texts = font.Texts.GetAlternateLookup<ReadOnlySpan<char>>();

        if (!texts.TryGetValue(text, out var shaped))
        {
            shaped = new ShapedText(font);
            Shaper.Shape(text, shaped);
            texts[text] = shaped;
        }

        shaped.LastBuild = Glyphs.Build;
        return shaped;
    }

    /// <summary>Shapes the "..." that shows in place of the cut part of a text.</summary>
    /// <param name="font">Font of the text.</param>
    internal ShapedText ShapeDots(FontFace font) => Shape("...", font);

    /// <summary>Shapes a text that can change in each frame. Creates no objects after the first call, and leaves the cache alone.</summary>
    /// <param name="text">Text to shape.</param>
    /// <param name="last">Result of the last call, which is overwritten, or null in the first call.</param>
    /// <param name="font">Font of the text, the same in each call.</param>
    internal ShapedText ShapeChanging(ReadOnlySpan<char> text, ShapedText? last, TextFont font = TextFont.Regular)
    {
        var shaped = last ?? new ShapedText(GetFace(font));

        if (!shaped.IsComplete || !text.SequenceEqual(shaped.Text))
        {
            Shaper.Shape(text, shaped);
        }

        return shaped;
    }

    /// <summary>Gets one of the fonts for code.</summary>
    internal CodeFont GetCodeFont(TextFont font) => font switch
    {
        TextFont.BoldCode => CodeFonts[1],
        TextFont.ItalicCode => CodeFonts[2],
        _ => CodeFonts[0],
    };

    /// <summary>Gets the size of a character in the fonts for code, in whole pixels.</summary>
    /// <param name="fontSize">Font size in pixels per em.</param>
    internal Size GetCodeCell(int fontSize)
    {
        var face = GetCodeFont(TextFont.Code).Face;
        var width = (int)MathF.Round(face.GetCharacterWidth('0') * fontSize);
        return new Size(width, face.GetLineHeight(fontSize));
    }

    /// <inheritdoc cref="FontFace.GetLineHeight"/>
    internal int GetLineHeight(int fontSize) => Regular.GetLineHeight(fontSize);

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
        RemoveTexts(shaped => !Glyphs.IsRecent(shaped.LastBuild));

        // Don't search again in each build when a window shows this many texts
        TextLimit = Math.Max(CachedTexts, TextCount * 2);
    }

    /// <summary>Removes the texts that a new fallback font may complete, so that the next build shapes them again.</summary>
    private void RemoveIncompleteTexts() => RemoveTexts(static shaped => !shaped.IsComplete);

    /// <summary>Removes cached texts from all fonts.</summary>
    /// <param name="isOutdated">Callback that chooses the texts to remove.</param>
    private void RemoveTexts(Predicate<ShapedText> isOutdated)
    {
        foreach (var face in Faces)
        {
            foreach (var (text, shaped) in face.Texts)
            {
                if (isOutdated(shaped))
                {
                    face.Texts.Remove(text);
                }
            }
        }
    }
}
