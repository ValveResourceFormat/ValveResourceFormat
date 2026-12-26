namespace ValveResourceFormat.UI.Text;

/// <summary>Identity of a rasterized glyph, icon or mark.</summary>
/// <param name="Source">Font of the glyph, or source of another image.</param>
/// <param name="Id">Index of the glyph in the font, line width in pixels for a <see cref="Drawing.CrossSource"/>, or 0 for an icon.</param>
/// <param name="Size">Font size in pixels per em, or width and height of another image in pixels.</param>
/// <param name="Step">Distance to the whole pixel on the left, in steps of 1 / <see cref="StepsPerPixel"/> pixel.</param>
internal readonly record struct GlyphKey(GlyphSource Source, ushort Id, int Size, int Step)
{
    /// <summary>Number of horizontal positions within a pixel. More would only fill the atlas.</summary>
    public const int StepsPerPixel = 4;
}
