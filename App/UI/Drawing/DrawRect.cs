using System.Runtime.InteropServices;

namespace Source2Viewer.UI.Drawing;

/// <summary>
/// The one shape that everything is drawn with. The graphics card reads it in this order, so a member that is added,
/// moved or gets another type also changes the input of the shader. All sizes are pixels of the window.
/// </summary>
[StructLayout(LayoutKind.Sequential)]
public readonly record struct DrawRect
{
    /// <summary>Edges of the rectangle: left, top, right and bottom.</summary>
    public required Vector4 Place { get; init; }

    /// <summary>Edges of the area outside of which the rectangle is cut: left, top, right and bottom.</summary>
    public required Vector4 Clip { get; init; }

    /// <summary>Color of the upper left corner, multiplied with its alpha, with red in the lowest byte.</summary>
    public required uint TopLeftColor { get; init; }

    /// <summary>Color of the upper right corner.</summary>
    public required uint TopRightColor { get; init; }

    /// <summary>Color of the lower left corner.</summary>
    public required uint BottomLeftColor { get; init; }

    /// <summary>Color of the lower right corner.</summary>
    public required uint BottomRightColor { get; init; }

    /// <summary>Radii of the upper left, upper right, lower right and lower left corner, 0 for a square one, and at most half of the shorter side.</summary>
    public Vector4 Radii { get; init; }

    /// <summary>Width of the line along the edges, or 0 to fill the rectangle.</summary>
    public float LineWidth { get; init; }

    /// <summary>Pixel of the texture that is at the upper left corner. The texture is never scaled.</summary>
    public Vector2 TextureOrigin { get; init; }

    public TextureKind Texture { get; init; }
}
