namespace ValveResourceFormat.UI.Text;

/// <summary>Font for code, in which all characters have the same width.</summary>
internal sealed class CodeFont
{
    /// <summary>Glyphs of the ASCII characters, or null for one that leaves the cell empty.</summary>
    private readonly ushort?[] Glyphs = new ushort?[128];

    public FontFace Face { get; }

    public CodeFont(FontFace face)
    {
        Face = face;

        for (var character = 0; character < Glyphs.Length; character++)
        {
            // Other control characters show the box of the font
            var isEmpty = character is '\0' or '\t' or ' ' or 0x7F;
            Glyphs[character] = isEmpty ? null : face.GetGlyph(character);
        }
    }

    /// <summary>Gets the glyph of an ASCII character, or null for one that leaves the cell empty.</summary>
    public ushort? GetGlyph(char character) => Glyphs[character];
}
