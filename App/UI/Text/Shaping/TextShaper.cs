using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Text;
using HarfBuzzSharp;
using Buffer = HarfBuzzSharp.Buffer;

namespace ValveResourceFormat.UI.Text;

/// <summary>Turns text into glyphs with HarfBuzz. UI thread only.</summary>
/// <param name="fallbackFonts">Fonts for the characters that the font of a text lacks.</param>
[SuppressMessage("Design", "CA1001:Types that own disposable fields should be disposable", Justification = "Lives as long as the process")]
internal sealed class TextShaper(FallbackFonts fallbackFonts)
{
    /// <summary>Width in em while the font of a character is looked up, about that of a Japanese character or emoji.</summary>
    private const float UnknownWidth = 1;

    /// <summary>Character that only the emoji font of the system has.</summary>
    private static readonly Rune Emoji = new(0x1F600);

    /// <summary>Features of our fonts that change what a text says, such as an arrow in place of <c>-></c>.</summary>
    private static readonly Feature[] DisabledFeatures = [Disable("liga"), Disable("clig"), Disable("calt")];

    private readonly Buffer Buffer = new();
    private readonly List<ShapedGlyph> Glyphs = [];
    private readonly List<TextPiece> Pieces = [];

    /// <summary>Text index of the possible line break to the left of each glyph.</summary>
    private readonly List<int> BreakIndexes = [];

    /// <summary>Right end of the last glyph in em.</summary>
    private float End;

    private static Feature Disable(string tag) => new(Tag.Parse(tag), 0);

    /// <summary>Shapes a text without allocating, once all buffers are large enough.</summary>
    /// <param name="text">Text to shape.</param>
    /// <param name="shaped">Object that gets the result, with the font for all characters that the font has.</param>
    public void Shape(ReadOnlySpan<char> text, ShapedText shaped)
    {
        Glyphs.Clear();
        Pieces.Clear();
        BreakIndexes.Clear();
        End = 0;

        foreach (var line in text.Split('\n'))
        {
            ShapeLine(text, line.Start.Value, line.End.Value, shaped.Font);
        }

        shaped.Set(text, Glyphs, Pieces);
    }

    /// <summary>Shapes the characters between two line breaks.</summary>
    private void ShapeLine(ReadOnlySpan<char> text, int start, int end, FontFace mainFont)
    {
        var firstGlyph = Glyphs.Count;

        if (Ascii.IsValid(text[start..end]))
        {
            ShapeRun(text, start, end, mainFont, DisabledFeatures);
        }
        else
        {
            while (start < end)
            {
                var runEnd = FindRunEnd(text, start, end, mainFont, out var font);

                // Other fonts need these features to join letters and emoji parts
                Feature[] features = font == mainFont ? DisabledFeatures : [];
                ShapeRun(text, start, runEnd, font, features);
                start = runEnd;
            }
        }

        AddPieces(text, firstGlyph);
    }

    /// <summary>Finds the end of the characters that have the same font and script.</summary>
    /// <param name="text">Text that contains the run.</param>
    /// <param name="start">Index of the first character.</param>
    /// <param name="end">Index behind the last character of the line.</param>
    /// <param name="mainFont">Font of the text.</param>
    /// <param name="font">Font of the run, or null while the font is looked up.</param>
    private int FindRunEnd(ReadOnlySpan<char> text, int start, int end, FontFace mainFont, out FontFace? font)
    {
        font = null;
        var script = Script.Common;
        var position = start;

        while (position < end)
        {
            var character = text[position..end];
            character = character[..StringInfo.GetNextTextElementLength(character)];

            var nextFont = FindFont(character, mainFont);
            var nextScript = GetScript(character);
            var isOtherScript = script != Script.Common && nextScript != Script.Common && nextScript != script;

            if (position == start)
            {
                font = nextFont;
            }
            else if (nextFont != font || isOtherScript)
            {
                break;
            }

            if (nextScript != Script.Common)
            {
                script = nextScript;
            }

            position += character.Length;
        }

        return position;
    }

    /// <summary>Finds the font for a character with all marks and emoji parts that belong to it.</summary>
    private FontFace? FindFont(ReadOnlySpan<char> character, FontFace mainFont)
    {
        // Our font has the digit or heart of such an emoji, but not the emoji
        if (character.Contains(CharacterCells.EmojiSelector))
        {
            return fallbackFonts.Find(Emoji);
        }

        foreach (var part in character.EnumerateRunes())
        {
            if (!IsInvisible(part) && !mainFont.HasGlyph(part.Value))
            {
                return fallbackFonts.Find(part);
            }
        }

        return mainFont;
    }

    /// <summary>Whether a character is never drawn, so that the font doesn't have to know it.</summary>
    private static bool IsInvisible(Rune character) => Rune.IsControl(character) || Rune.GetUnicodeCategory(character) == UnicodeCategory.Format;

    /// <summary>Gets the script of the first letter, or <see cref="Script.Common"/> for text that fits any script.</summary>
    private static Script GetScript(ReadOnlySpan<char> character)
    {
        foreach (var part in character.EnumerateRunes())
        {
            var script = UnicodeFunctions.Default.GetScript(part.Value);

            if (script != Script.Common && script != Script.Inherited && script != Script.Unknown)
            {
                return script;
            }
        }

        return Script.Common;
    }

    private void ShapeRun(ReadOnlySpan<char> text, int start, int end, FontFace? font, Feature[] features)
    {
        if (font == null)
        {
            AddUnknownGlyphs(text, start, end);
            return;
        }

        Buffer.ClearContents();
        Buffer.ContentType = ContentType.Unicode;

        var position = start;

        foreach (var character in text[start..end].EnumerateRunes())
        {
            // A font has no glyphs for control characters, such as a tab
            var shapedCharacter = Rune.IsControl(character) ? ' ' : character.Value;
            Buffer.Add(shapedCharacter, position);
            position += character.Utf16SequenceLength;
        }

        Buffer.GuessSegmentProperties();

        font.Font.Shape(Buffer, features);

        var infos = Buffer.GetGlyphInfoSpan();
        var positions = Buffer.GetGlyphPositionSpan();
        var previousCluster = start;

        for (var i = 0; i < infos.Length; i++)
        {
            var origin = new Vector2(End + (float)positions[i].XOffset / font.UnitsPerEm, -(float)positions[i].YOffset / font.UnitsPerEm);
            End += (float)positions[i].XAdvance / font.UnitsPerEm;

            var cluster = (int)infos[i].Cluster;
            Glyphs.Add(new ShapedGlyph(font, (ushort)infos[i].Codepoint, cluster, origin, End));

            // In right-to-left text, the glyph on the left comes later in the text
            var breakIndex = i == 0 ? start : Math.Max(cluster, previousCluster);
            BreakIndexes.Add(breakIndex);
            previousCluster = cluster;
        }
    }

    private void AddUnknownGlyphs(ReadOnlySpan<char> text, int start, int end)
    {
        while (start < end)
        {
            var origin = new Vector2(End, 0);
            End += UnknownWidth;
            Glyphs.Add(new ShapedGlyph(null, 0, start, origin, End));
            BreakIndexes.Add(start);
            start += StringInfo.GetNextTextElementLength(text[start..end]);
        }
    }

    /// <summary>Divides the glyphs of a line at all possible line breaks.</summary>
    private void AddPieces(ReadOnlySpan<char> text, int firstGlyph)
    {
        var start = firstGlyph > 0 ? Glyphs[firstGlyph - 1].End : 0;
        var end = start;

        for (var i = firstGlyph; i < Glyphs.Count; i++)
        {
            var glyph = Glyphs[i];

            if (i > firstGlyph)
            {
                var previous = Glyphs[i - 1];

                if (glyph.Cluster != previous.Cluster && LineBreaks.IsAllowed(text, BreakIndexes[i]))
                {
                    Pieces.Add(new TextPiece(i, start, end, EndsLine: false));
                    firstGlyph = i;
                    start = previous.End;
                    end = start;
                }
            }

            if (!char.IsWhiteSpace(text[glyph.Cluster]))
            {
                end = glyph.End;
            }
        }

        Pieces.Add(new TextPiece(Glyphs.Count, start, end, EndsLine: true));
    }
}
