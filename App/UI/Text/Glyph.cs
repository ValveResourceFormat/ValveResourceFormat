using System.Drawing;

namespace ValveResourceFormat.UI.Text;

/// <summary>Entry of the <see cref="GlyphCache"/>.</summary>
internal sealed class Glyph
{
    /// <summary>Pixels of the glyph, or null until the glyph is rasterized.</summary>
    public GlyphImage? Image { get; set; }

    /// <summary>Upper left corner in the <see cref="GlyphAtlas"/>, or null without room there.</summary>
    public Point? AtlasPlace { get; set; }

    /// <summary>Number of the last build that drew the glyph.</summary>
    public long LastBuild { get; set; }
}
