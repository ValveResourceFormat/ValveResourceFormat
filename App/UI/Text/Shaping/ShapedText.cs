using System.Runtime.InteropServices;
using ValveResourceFormat.UI.Core;

namespace ValveResourceFormat.UI.Text;

/// <summary>Text with the places of all glyphs in em, which fit every font size.</summary>
/// <param name="font">Font for the line height.</param>
internal sealed class ShapedText(FontFace font)
{
    private readonly List<char> Characters = [];
    private readonly List<ShapedGlyph> AllGlyphs = [];
    private readonly List<TextPiece> Pieces = [];

    /// <summary>Width of the widest character in em, spaces excluded.</summary>
    private float WidestCharacter;

    public ReadOnlySpan<char> Text => CollectionsMarshal.AsSpan(Characters);

    public FontFace Font { get; } = font;

    /// <summary>Glyphs from left to right, line after line.</summary>
    public ReadOnlySpan<ShapedGlyph> Glyphs => CollectionsMarshal.AsSpan(AllGlyphs);

    public int PieceCount => Pieces.Count;

    /// <summary>Whether every glyph has a font, so that no lookup is pending. False before the first <see cref="Set"/>.</summary>
    public bool IsComplete { get; private set; }

    /// <summary>Number of the last build that contained the text.</summary>
    public long LastBuild { get; set; }

    /// <summary>Replaces the whole content.</summary>
    /// <param name="text">Text as given.</param>
    /// <param name="glyphs">Glyphs from left to right, line after line.</param>
    /// <param name="pieces">Pieces that cover all glyphs, at least one.</param>
    public void Set(ReadOnlySpan<char> text, List<ShapedGlyph> glyphs, List<TextPiece> pieces)
    {
        Characters.Clear();
        Characters.AddRange(text);
        AllGlyphs.Clear();
        AllGlyphs.AddRange(glyphs);
        Pieces.Clear();
        Pieces.AddRange(pieces);

        IsComplete = AllGlyphs.TrueForAll(static glyph => glyph.Font != null);
        WidestCharacter = 0;
        var start = 0f;

        for (var i = 0; i < AllGlyphs.Count; i++)
        {
            if (!EndsCharacter(i))
            {
                continue;
            }

            var glyph = AllGlyphs[i];

            if (!char.IsWhiteSpace(text[glyph.Cluster]))
            {
                WidestCharacter = Math.Max(WidestCharacter, glyph.End - start);
            }

            start = glyph.End;
        }
    }

    /// <summary>Whether a glyph is the last one of a character.</summary>
    private bool EndsCharacter(int glyph) => glyph + 1 == AllGlyphs.Count || AllGlyphs[glyph + 1].Cluster != AllGlyphs[glyph].Cluster;

    /// <param name="fontSize">Font size in pixels per em.</param>
    /// <param name="width">Width in pixels at which the lines wrap, or <see cref="int.MaxValue"/> without a limit.</param>
    /// <param name="lineLimit">Largest number of lines that count for the height.</param>
    public Measurement Measure(int fontSize, int width, int lineLimit = int.MaxValue)
    {
        var widestLine = 0;
        var lineCount = 0;
        var line = default(TextLine);

        while (line.EndPiece < Pieces.Count)
        {
            line = GetNextLine(line, fontSize, width);
            widestLine = Math.Max(widestLine, line.Width);
            lineCount++;
        }

        var widestPiece = 0;

        foreach (var piece in Pieces)
        {
            widestPiece = Math.Max(widestPiece, GetWidth(piece.Start, piece.End, fontSize));
        }

        var height = Math.Min(lineCount, lineLimit) * Font.GetLineHeight(fontSize);
        return new Measurement(widestLine, height, GetWidth(0, WidestCharacter, fontSize), widestPiece);
    }

    /// <summary>Measures a text on one line, which can shrink to the first letter in front of "...".</summary>
    /// <param name="fontSize">Font size in pixels per em.</param>
    /// <param name="dots">Shaped "..." in the same font.</param>
    public Measurement MeasureCut(int fontSize, ShapedText dots)
    {
        var whole = Measure(fontSize, int.MaxValue);
        var firstLetter = (int)MathF.Ceiling(GetPosition(1) * fontSize);
        var cutWidth = firstLetter + dots.Measure(fontSize, int.MaxValue).Width;

        return new Measurement(whole.Width, whole.Height, Math.Min(whole.Width, cutWidth));
    }

    /// <summary>Joins as many pieces as fit into a line. A piece that is wider than the line is broken after a character.</summary>
    /// <param name="previous">Line before, or the default for the first line.</param>
    /// <param name="fontSize">Font size in pixels per em.</param>
    /// <param name="width">Width of the line in pixels, or <see cref="int.MaxValue"/> without a limit.</param>
    public TextLine GetNextLine(TextLine previous, int fontSize, int width)
    {
        var firstGlyph = previous.EndGlyph;
        var start = firstGlyph == 0 ? 0 : AllGlyphs[firstGlyph - 1].End;
        var last = Pieces[previous.EndPiece];
        var next = previous.EndPiece + 1;
        var line = new TextLine(firstGlyph, last.EndGlyph, start, GetWidth(start, last.End, fontSize), next);

        if (line.Width > width)
        {
            var end = Math.Max(GetFittingEnd(line, fontSize, width), GetCharacterEnd(firstGlyph));

            // Behind the last character are only spaces, which stay in the line
            if (AllGlyphs[end - 1].End < last.End)
            {
                return line with { EndGlyph = end, Width = GetWidth(line, end, fontSize), EndPiece = previous.EndPiece };
            }
        }

        while (!last.EndsLine && GetWidth(start, Pieces[next].End, fontSize) <= width)
        {
            last = Pieces[next];
            next++;
        }

        return new TextLine(firstGlyph, last.EndGlyph, start, GetWidth(start, last.End, fontSize), next);
    }

    /// <summary>Finds the index behind the last glyph of the character that starts with a glyph.</summary>
    private int GetCharacterEnd(int firstGlyph)
    {
        var last = firstGlyph;

        while (!EndsCharacter(last))
        {
            last++;
        }

        return last + 1;
    }

    /// <summary>Finds the end of the glyphs that fit into a width, without cutting a character in two.</summary>
    /// <returns>Index behind the last glyph.</returns>
    public int GetFittingEnd(TextLine line, int fontSize, int width)
    {
        var end = line.FirstGlyph;

        for (var i = line.FirstGlyph; i < line.EndGlyph && GetWidth(line.Start, AllGlyphs[i].End, fontSize) <= width; i++)
        {
            if (EndsCharacter(i))
            {
                end = i + 1;
            }
        }

        return end;
    }

    /// <summary>Finds the glyphs at the end of a line that fit into a width, without cutting a character in two.</summary>
    /// <returns>Part of the line, which has no glyphs when none fit.</returns>
    public TextLine GetFittingTail(TextLine line, int fontSize, int width)
    {
        var right = AllGlyphs[line.EndGlyph - 1].End;
        var tail = line with { FirstGlyph = line.EndGlyph, Start = right, Width = 0 };

        for (var i = line.EndGlyph - 1; i > line.FirstGlyph; i--)
        {
            var start = AllGlyphs[i - 1].End;
            var tailWidth = GetWidth(start, right, fontSize);

            if (tailWidth > width)
            {
                break;
            }

            if (EndsCharacter(i - 1))
            {
                tail = line with { FirstGlyph = i, Start = start, Width = tailWidth };
            }
        }

        return tail;
    }

    /// <summary>Gets the width in pixels of the glyphs of a line until <paramref name="end"/>, which is excluded.</summary>
    private int GetWidth(TextLine line, int end, int fontSize)
        => end == line.FirstGlyph ? 0 : GetWidth(line.Start, AllGlyphs[end - 1].End, fontSize);

    /// <summary>Gets the left end of a character in em, for a text on one line. An index behind the last character gives the right end.</summary>
    public float GetPosition(int index)
    {
        var position = 0f;

        foreach (var glyph in AllGlyphs)
        {
            if (glyph.Cluster >= index)
            {
                break;
            }

            position = glyph.End;
        }

        return position;
    }

    /// <summary>Finds the character under a position in em, for a text on one line.</summary>
    /// <returns>Index of the character, or the length of the text.</returns>
    public int GetIndexAt(float position)
    {
        foreach (var glyph in AllGlyphs)
        {
            if (position < glyph.End)
            {
                return glyph.Cluster;
            }
        }

        return Characters.Count;
    }

    /// <summary>Finds the start of a character that is closest to a position in em, for a text on one line.</summary>
    /// <returns>Index of the character, or the length of the text.</returns>
    public int GetClosestIndex(float position)
    {
        var start = 0f;

        for (var i = 0; i < AllGlyphs.Count; i++)
        {
            var glyph = AllGlyphs[i];

            if (!EndsCharacter(i))
            {
                continue;
            }

            if (position < (start + glyph.End) / 2)
            {
                return glyph.Cluster;
            }

            start = glyph.End;
        }

        return Characters.Count;
    }

    /// <summary>Converts a distance in em to pixels, rounded up.</summary>
    private static int GetWidth(float start, float end, int fontSize) => (int)MathF.Ceiling((end - start) * fontSize);
}
