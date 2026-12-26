namespace Source2Viewer.UI.Text;

/// <summary>Identity of a rasterized glyph.</summary>
/// <param name="Font">Font of the glyph.</param>
/// <param name="Id">Index of the glyph in the font.</param>
/// <param name="FontSize">Font size in pixels per em.</param>
/// <param name="Step">Distance to the whole pixel on the left, in steps of 1 / <see cref="StepsPerPixel"/> pixel.</param>
internal readonly record struct GlyphKey(FontFace Font, ushort Id, int FontSize, int Step)
{
    /// <summary>Number of horizontal positions within a pixel. More would only fill the atlas.</summary>
    public const int StepsPerPixel = 4;
}
