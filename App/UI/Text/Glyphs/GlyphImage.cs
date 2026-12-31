using System.Drawing;

namespace ValveResourceFormat.UI.Text;

/// <summary>Pixels of a rasterized glyph, icon or mark, with the top row first and no space between the rows.</summary>
/// <param name="Bounds">Place of the pixels relative to the origin of the glyph on the baseline. Empty for a space.</param>
/// <param name="Pixels">Coverage with one byte per pixel, or RGBA with premultiplied alpha.</param>
/// <param name="HasColors">Whether the pixels are RGBA, as for an icon or emoji.</param>
internal sealed record GlyphImage(Rectangle Bounds, byte[] Pixels, bool HasColors);
