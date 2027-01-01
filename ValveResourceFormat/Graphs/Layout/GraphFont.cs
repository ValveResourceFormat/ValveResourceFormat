using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Text;
using System.Threading;
using SkiaSharp;

namespace ValveResourceFormat.Graphs;

/// <summary>
/// Font of one size for the texts of a graph, with other fonts for the characters that it lacks.
/// Layout and drawing both split texts here, so a text is as wide as it was measured. Any thread can use it.
/// </summary>
[SuppressMessage("Design", "CA1001:Types that own disposable fields should be disposable", Justification = "Lives as long as the process")]
internal sealed class GraphFont
{
    /// <summary>Part of a text whose characters all have the same font.</summary>
    /// <param name="Font">The font to draw the part with.</param>
    /// <param name="Glyphs">Glyphs of <paramref name="Font"/>, from left to right.</param>
    /// <param name="Width">Distance from the first glyph to the next part.</param>
    private readonly record struct TextRun(SKFont Font, ushort[] Glyphs, float Width);

    private readonly Func<int, SKTypeface?>? findTypeface;

    private readonly Lock fallbackLock = new();
    private readonly Dictionary<int, SKFont> fallbackByCharacter = [];
    private readonly Dictionary<SKTypeface, SKFont> fallbackByTypeface = [];

    /// <summary>The font of every character that it has a glyph for.</summary>
    public SKFont Main { get; }

    /// <summary>Distance from the middle of a line down to the baseline.</summary>
    public float BaselineOffset { get; }

    /// <param name="typeface">Typeface of the main font.</param>
    /// <param name="size">Font size in graph units.</param>
    /// <param name="findTypeface">Finds a typeface that has a character, or null to draw a box for each missing one.</param>
    public GraphFont(SKTypeface typeface, float size, Func<int, SKTypeface?>? findTypeface = null)
    {
        this.findTypeface = findTypeface;

        Main = Prepare(typeface, size);
        var metrics = Main.Metrics;
        BaselineOffset = -(metrics.Ascent + metrics.Descent) / 2f;
    }

    private static SKFont Prepare(SKTypeface typeface, float size) => new(typeface, size)
    {
        Hinting = SKFontHinting.Normal,
        Subpixel = true,
        Edging = SKFontEdging.SubpixelAntialias,
    };

    /// <summary>Width of a text on one line.</summary>
    /// <param name="text">The text to measure.</param>
    public float MeasureText(string text)
    {
        var width = 0f;

        foreach (var run in Split(text))
        {
            width += run.Width;
        }

        return width;
    }

    /// <summary>Creates a text that starts at the origin on the baseline. The caller disposes it.</summary>
    /// <param name="text">The text to draw.</param>
    /// <returns>The text, or null for an empty one.</returns>
    public SKTextBlob? CreateText(string? text)
    {
        if (string.IsNullOrEmpty(text))
        {
            return null;
        }

        using var builder = new SKTextBlobBuilder();
        var x = 0f;

        foreach (var run in Split(text))
        {
            builder.AddRun(run.Glyphs, run.Font, new SKPoint(x, 0));
            x += run.Width;
        }

        return builder.Build();
    }

    /// <summary>Cuts a text into parts of one font each, from left to right.</summary>
    /// <param name="text">The text to cut.</param>
    private List<TextRun> Split(string text)
    {
        if (findTypeface == null || Main.ContainsGlyphs(text))
        {
            return [CreateRun(Main, Main.GetGlyphs(text))];
        }

        var runs = new List<TextRun>();
        var glyphs = new List<ushort>();
        var font = Main;

        foreach (var rune in text.EnumerateRunes())
        {
            if (IsInvisible(rune))
            {
                continue;
            }

            // No font has glyphs for control characters, such as a tab
            var character = Rune.IsControl(rune) ? ' ' : rune.Value;
            var nextFont = FindFont(character);

            if (nextFont != font && glyphs.Count > 0)
            {
                runs.Add(CreateRun(font, [.. glyphs]));
                glyphs.Clear();
            }

            font = nextFont;
            glyphs.Add(font.GetGlyph(character));
        }

        runs.Add(CreateRun(font, [.. glyphs]));
        return runs;
    }

    private static TextRun CreateRun(SKFont font, ushort[] glyphs) => new(font, glyphs, font.MeasureText(glyphs));

    /// <summary>Whether a character only changes those around it, such as the joiner or the style selector of emoji.</summary>
    private static bool IsInvisible(Rune character)
        => character.Value is >= 0xFE00 and <= 0xFE0F || Rune.GetUnicodeCategory(character) == UnicodeCategory.Format;

    private SKFont FindFont(int character)
    {
        if (Main.ContainsGlyph(character))
        {
            return Main;
        }

        lock (fallbackLock)
        {
            if (!fallbackByCharacter.TryGetValue(character, out var font))
            {
                font = LoadFallback(character);
                fallbackByCharacter.Add(character, font);
            }

            return font;
        }
    }

    private SKFont LoadFallback(int character)
    {
        var typeface = findTypeface!(character);

        if (typeface == null)
        {
            return Main;
        }

        // Skia returns the same object for the same file, so neighboring characters share a run
        if (!fallbackByTypeface.TryGetValue(typeface, out var font))
        {
            font = Prepare(typeface, Main.Size);
            fallbackByTypeface.Add(typeface, font);
        }

        return font;
    }
}
