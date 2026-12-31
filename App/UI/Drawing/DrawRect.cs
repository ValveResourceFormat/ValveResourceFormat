using System.Runtime.InteropServices;

namespace ValveResourceFormat.UI.Drawing;

/// <summary>
/// Instance data of a rectangle, the only shape that the UI draws. All sizes are in pixels of the window.
/// The order and types of the members must match the vertex input of the shader.
/// </summary>
[StructLayout(LayoutKind.Sequential)]
public readonly record struct DrawRect
{
    /// <summary>Edges of the rectangle: left, top, right and bottom.</summary>
    public required Vector4 Place { get; init; }

    /// <summary>Edges of the clip rectangle: left, top, right and bottom.</summary>
    public required Vector4 Clip { get; init; }

    /// <summary>Color of the corner. All four colors have premultiplied alpha, with red in the lowest byte.</summary>
    public required uint TopLeftColor { get; init; }

    public required uint TopRightColor { get; init; }

    public required uint BottomLeftColor { get; init; }

    public required uint BottomRightColor { get; init; }

    /// <summary>Radii of the upper left, upper right, lower right and lower left corner. At most half of the shorter side.</summary>
    public Vector4 Radii { get; init; }

    /// <summary>Width of the line along the edges, or 0 to fill the rectangle.</summary>
    public float LineWidth { get; init; }

    /// <summary>Distance from the edges inwards over which the color fades in, or 0 for sharp edges.</summary>
    public float FadeWidth { get; init; }

    /// <summary>Texel at the upper left corner.</summary>
    public Vector2 TextureOrigin { get; init; }

    /// <summary>Size of a scaled glyph or icon in texels, or empty for one texel per pixel.</summary>
    public Vector2 TextureSize { get; init; }

    public TextureKind Texture { get; init; }
}
