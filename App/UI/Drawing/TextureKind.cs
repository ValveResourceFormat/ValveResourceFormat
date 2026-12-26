namespace Source2Viewer.UI.Drawing;

/// <summary>Texture of a <see cref="DrawRect"/>. The shader uses the same values.</summary>
public enum TextureKind : uint
{
    /// <summary>Only the colors of the rectangle.</summary>
    None = 0,

    /// <summary>Picture of the viewport in the batch, with alpha ignored.</summary>
    Picture = 1,
}
