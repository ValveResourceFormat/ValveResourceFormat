namespace ValveResourceFormat.UI.Drawing;

/// <summary>Texture of a <see cref="DrawRect"/>. The shader uses the same values.</summary>
public enum TextureKind : uint
{
    /// <summary>Only the colors of the rectangle.</summary>
    None = 0,

    /// <summary>Picture of the viewport in the batch, with alpha ignored.</summary>
    Picture = 1,

    /// <summary>Glyph or mark in <see cref="Text.Fonts.CoverageAtlas"/>, in the color of the rectangle.</summary>
    Glyph = 2,

    /// <summary>Glyph or icon in <see cref="Text.Fonts.ColorAtlas"/>, multiplied with the color of the rectangle.</summary>
    ColorGlyph = 3,

    /// <summary>The <see cref="Drawing.Image"/> in the batch, with premultiplied alpha.</summary>
    Image = 4,
}
