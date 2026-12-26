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
    }

    /// <param name="fontSize">Font size in pixels per em.</param>
    /// <param name="width">Width in pixels at which the lines wrap, or <see cref="int.MaxValue"/> without a limit.</param>
    public Measurement Measure(int fontSize, int width)
    {
        var widestLine = 0;
        var lineCount = 0;
        var nextPiece = 0;

        while (nextPiece < Pieces.Count)
        {
            var line = GetLine(nextPiece, fontSize, width);
            widestLine = Math.Max(widestLine, line.Width);
            lineCount++;
            nextPiece = line.EndPiece;
        }

        var widestPiece = 0;

        foreach (var piece in Pieces)
        {
            widestPiece = Math.Max(widestPiece, GetWidth(piece.Start, piece.End, fontSize));
        }

        return new Measurement(widestLine, lineCount * Font.GetLineHeight(fontSize), widestPiece);
    }

    /// <summary>Joins as many pieces as fit into a line. A piece that is too wide has a line of its own.</summary>
    /// <param name="firstPiece">Index of the first piece.</param>
    /// <param name="fontSize">Font size in pixels per em.</param>
    /// <param name="width">Width of the line in pixels, or <see cref="int.MaxValue"/> without a limit.</param>
    public TextLine GetLine(int firstPiece, int fontSize, int width)
    {
        var first = Pieces[firstPiece];
        var last = first;
        var next = firstPiece + 1;

        while (!last.EndsLine && GetWidth(first.Start, Pieces[next].End, fontSize) <= width)
        {
            last = Pieces[next];
            next++;
        }

        return new TextLine(first.FirstGlyph, last.EndGlyph, first.Start, GetWidth(first.Start, last.End, fontSize), next);
    }

    /// <summary>Finds the end of the glyphs that fit into a width, without cutting a character in two.</summary>
    /// <returns>Index behind the last glyph.</returns>
    public int GetFittingEnd(TextLine line, int fontSize, int width)
    {
        var end = line.FirstGlyph;

        for (var i = line.FirstGlyph; i < line.EndGlyph && GetWidth(line.Start, AllGlyphs[i].End, fontSize) <= width; i++)
        {
            if (i + 1 == line.EndGlyph || AllGlyphs[i + 1].Cluster != AllGlyphs[i].Cluster)
            {
                end = i + 1;
            }
        }

        return end;
    }

    /// <summary>Gets the width in pixels of the glyphs of a line until <paramref name="end"/>, which is excluded.</summary>
    public int GetWidth(TextLine line, int end, int fontSize)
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

            if (i + 1 < AllGlyphs.Count && AllGlyphs[i + 1].Cluster == glyph.Cluster)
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
