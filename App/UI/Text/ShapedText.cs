using System.Runtime.InteropServices;
using Source2Viewer.UI.Core;

namespace Source2Viewer.UI.Text;

/// <summary>Text with the places of all glyphs in em, which fit every font size.</summary>
/// <param name="font">Font for the line height.</param>
internal sealed class ShapedText(FontFace font)
{
    private readonly List<char> characters = [];
    private readonly List<ShapedGlyph> glyphs = [];
    private readonly List<TextPiece> pieces = [];

    public ReadOnlySpan<char> Text => CollectionsMarshal.AsSpan(characters);

    public FontFace Font { get; } = font;

    /// <summary>Glyphs from left to right, line after line.</summary>
    public ReadOnlySpan<ShapedGlyph> Glyphs => CollectionsMarshal.AsSpan(glyphs);

    public int PieceCount => pieces.Count;

    /// <summary>Whether every glyph has a font, so that no lookup is pending. False before the first <see cref="Set"/>.</summary>
    public bool IsComplete { get; private set; }

    /// <summary>Number of the last build that contained the text.</summary>
    public long LastBuild { get; set; }

    /// <summary>Replaces the whole content.</summary>
    /// <param name="newText">Text as given.</param>
    /// <param name="newGlyphs">Glyphs from left to right, line after line.</param>
    /// <param name="newPieces">Pieces that cover all glyphs, at least one.</param>
    public void Set(ReadOnlySpan<char> newText, List<ShapedGlyph> newGlyphs, List<TextPiece> newPieces)
    {
        characters.Clear();
        characters.AddRange(newText);
        glyphs.Clear();
        glyphs.AddRange(newGlyphs);
        pieces.Clear();
        pieces.AddRange(newPieces);

        IsComplete = glyphs.TrueForAll(static glyph => glyph.Font != null);
    }

    /// <param name="fontSize">Font size in pixels per em.</param>
    /// <param name="width">Width in pixels at which the lines wrap, or <see cref="int.MaxValue"/> without a limit.</param>
    public Measurement Measure(int fontSize, int width)
    {
        var widestLine = 0;
        var lineCount = 0;

        for (var piece = 0; piece < pieces.Count; lineCount++)
        {
            var line = GetLine(piece, fontSize, width);
            widestLine = Math.Max(widestLine, line.Width);
            piece = line.EndPiece;
        }

        var widestPiece = 0;

        foreach (var piece in pieces)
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
        var first = pieces[firstPiece];
        var last = first;
        var next = firstPiece + 1;

        while (!last.EndsLine && GetWidth(first.Start, pieces[next].End, fontSize) <= width)
        {
            last = pieces[next];
            next++;
        }

        return new TextLine(first.FirstGlyph, last.EndGlyph, first.Start, GetWidth(first.Start, last.End, fontSize), next);
    }

    /// <summary>Finds the end of the glyphs that fit into a width, without cutting a character in two.</summary>
    /// <returns>Index behind the last glyph.</returns>
    public int GetFittingEnd(TextLine line, int fontSize, int width)
    {
        var end = line.FirstGlyph;

        for (var i = line.FirstGlyph; i < line.EndGlyph && GetWidth(line.Start, glyphs[i].End, fontSize) <= width; i++)
        {
            if (i + 1 == line.EndGlyph || glyphs[i + 1].Cluster != glyphs[i].Cluster)
            {
                end = i + 1;
            }
        }

        return end;
    }

    /// <summary>Converts a distance in em to pixels, rounded up.</summary>
    private static int GetWidth(float start, float end, int fontSize) => (int)MathF.Ceiling((end - start) * fontSize);
}
