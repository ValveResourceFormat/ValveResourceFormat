namespace ValveResourceFormat.UI.Text;

/// <summary>Glyph of a <see cref="ShapedText"/>. All distances are in em from the left end of the baseline.</summary>
/// <param name="Font">Font of the glyph, or null while the fallback font is looked up.</param>
/// <param name="Id">Index of the glyph in the font.</param>
/// <param name="Cluster">Index of the first character that the glyph stands for. Glyphs with the same index belong together.</param>
/// <param name="Origin">Place of the glyph, with Y pointing down.</param>
/// <param name="End">Right end of the glyph, where the next one starts.</param>
internal readonly record struct ShapedGlyph(FontFace? Font, ushort Id, int Cluster, Vector2 Origin, float End);
