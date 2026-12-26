namespace ValveResourceFormat.UI.Text;

/// <summary>Glyphs between two possible line breaks, such as a word and the following spaces.</summary>
/// <param name="FirstGlyph">Index of the first glyph.</param>
/// <param name="EndGlyph">Index behind the last glyph.</param>
/// <param name="Start">Left end in em.</param>
/// <param name="End">Right end in em, without the spaces.</param>
/// <param name="EndsLine">Whether a line break of the text follows, or the end of the text.</param>
internal readonly record struct TextPiece(int FirstGlyph, int EndGlyph, float Start, float End, bool EndsLine);
