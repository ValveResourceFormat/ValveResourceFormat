namespace Source2Viewer.UI.Drawing;

/// <summary>What fills a <see cref="DrawRect"/> beside its colors. The shader has the same numbers.</summary>
public enum TextureKind : uint
{
    /// <summary>No texture, so the rectangle shows only its colors.</summary>
    None = 0,

    /// <summary>The picture of the viewport of the batch, which is opaque whatever its alpha says.</summary>
    Picture = 1,
}
