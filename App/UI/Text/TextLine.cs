namespace ValveResourceFormat.UI.Text;

/// <summary>Line of a <see cref="ShapedText"/> at a certain width.</summary>
/// <param name="FirstGlyph">Index of the first glyph.</param>
/// <param name="EndGlyph">Index behind the last glyph.</param>
/// <param name="Start">Left end in em.</param>
/// <param name="Width">Width in pixels, without spaces at the end.</param>
/// <param name="EndPiece">Index of the first piece of the next line.</param>
internal readonly record struct TextLine(int FirstGlyph, int EndGlyph, float Start, int Width, int EndPiece);
