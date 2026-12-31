using System.Diagnostics.CodeAnalysis;
using System.Runtime.InteropServices;
using HarfBuzzSharp;
using SkiaSharp;
using ValveResourceFormat.UI.Base;

namespace ValveResourceFormat.UI.Text;

/// <summary>Font for shaping with HarfBuzz on the UI thread and rasterizing with Skia on any thread. All sizes are in em.</summary>
[SuppressMessage("Design", "CA1001:Types that own disposable fields should be disposable", Justification = "Lives as long as the process")]
internal sealed class FontFace : GlyphSource
{
    /// <summary>Height above the baseline.</summary>
    private readonly float Ascent;

    /// <summary>Depth below the baseline.</summary>
    private readonly float Descent;

    public SKTypeface Typeface { get; }

    public Font Font { get; }

    public int UnitsPerEm { get; }

    /// <summary>Height of a small letter without ascender.</summary>
    public float LetterHeight { get; }

    public float CapitalHeight { get; }

    /// <summary>Whether <see cref="GlyphRasterizer"/> aligns letters and capitals to whole pixels.</summary>
    public bool FitsPixels { get; }

    /// <summary>Texts that <see cref="Fonts.Shape(string, TextFont)"/> has shaped with this font as the main one. UI thread only.</summary>
    public Dictionary<string, ShapedText> Texts { get; } = [];

    public FontFace(SKTypeface typeface, bool fitsPixels)
    {
        Typeface = typeface;
        FitsPixels = fitsPixels;
        UnitsPerEm = typeface.UnitsPerEm;

        using var face = new Face(CopyTable) { UnitsPerEm = UnitsPerEm };
        Font = new Font(face);

        using var font = new SKFont(typeface, size: 1) { LinearMetrics = true };
        var metrics = font.Metrics;
        Ascent = -metrics.Ascent;
        Descent = metrics.Descent;
        LetterHeight = metrics.XHeight;
        CapitalHeight = metrics.CapHeight;
    }

    /// <summary>Gets the distance in pixels from the top of a line to the baseline.</summary>
    /// <param name="fontSize">Font size in pixels per em.</param>
    public int GetBaseline(int fontSize) => (int)MathF.Round(Ascent * fontSize);

    /// <summary>Gets the height of a line in pixels.</summary>
    /// <param name="fontSize">Font size in pixels per em.</param>
    public int GetLineHeight(int fontSize) => GetBaseline(fontSize) + (int)MathF.Round(Descent * fontSize);

    public override GlyphImage Rasterize(GlyphKey key) => GlyphRasterizer.Rasterize(this, key);

    /// <summary>Gets the glyph of a character, or the box of the font for a character that the font lacks.</summary>
    public ushort GetGlyph(int character) => Font.TryGetNominalGlyph(character, out var glyph) ? (ushort)glyph : (ushort)0;

    /// <summary>Gets the distance in em from a character to the next one.</summary>
    public float GetCharacterWidth(int character) => (float)Font.GetHorizontalGlyphAdvance(GetGlyph(character)) / UnitsPerEm;

    public bool HasGlyph(int character) => Font.TryGetNominalGlyph(character, out _);

    /// <summary>Copies a font table for HarfBuzz, which needs only a few of them. A damaged one counts as empty.</summary>
    private Blob CopyTable(Face face, Tag tag)
    {
        var size = Typeface.GetTableSize(tag);

        if (size == 0)
        {
            return Blob.Empty;
        }

        var data = Marshal.AllocHGlobal(size);

        if (!Typeface.TryGetTableData(tag, 0, size, data))
        {
            Marshal.FreeHGlobal(data);
            Log.Error(nameof(FontFace), $"Failed to read the table \"{tag}\" of the font \"{Typeface.FamilyName}\"");
            return Blob.Empty;
        }

        return new Blob(data, size, MemoryMode.ReadOnly, () => Marshal.FreeHGlobal(data));
    }
}
