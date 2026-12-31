using ValveResourceFormat.UI.Drawing;

namespace ValveResourceFormat.UI.Core;

/// <summary>Scale of the display that a window is on. Control sizes are at 100% scale until <see cref="ToPixels"/>.</summary>
/// <param name="Factor">Pixels per unit of a size, 1 for 100%.</param>
internal readonly record struct Scale(float Factor)
{
    /// <summary>Pixels per point of a font size, at 100% scale.</summary>
    private const float PixelsPerPoint = 96 / 72f;

    public int ToPixels(float size) => Round(size * Factor);

    /// <summary>Converts a size in the mark of a window button. Cut to whole pixels, as the system does.</summary>
    public int ToFramePixels(int size) => (int)(size * Factor);

    /// <summary>Converts a font size in points to whole pixels per em.</summary>
    public int ToFontPixels(float points) => Round(points * PixelsPerPoint * Factor);

    /// <summary>Gets the whole pixels per em of a font size.</summary>
    public int ToFontPixels(TextSize size) => ToFontPixels(Theme.GetFontSize(size));

    private static int Round(float pixels) => (int)MathF.Round(pixels, MidpointRounding.AwayFromZero);
}
