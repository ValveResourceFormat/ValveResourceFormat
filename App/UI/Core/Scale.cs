namespace ValveResourceFormat.UI.Core;

/// <summary>Scale of the display that a window is on. Control sizes are at 100% scale until <see cref="ToPixels"/>.</summary>
/// <param name="Factor">Pixels per unit of a size, 1 for 100%.</param>
internal readonly record struct Scale(float Factor)
{
    /// <summary>Pixels per point of a font size, at 100% scale.</summary>
    private const float PixelsPerPoint = 96 / 72f;

    public int ToPixels(int size) => Round(size * Factor);

    /// <summary>Converts a size in the title bar, which is cut to whole pixels like the sizes of the system.</summary>
    public int ToFramePixels(int size) => (int)(size * Factor);

    /// <summary>Converts a font size in points to whole pixels per em.</summary>
    public int ToFontPixels(float points) => Round(points * PixelsPerPoint * Factor);

    private static int Round(float pixels) => (int)MathF.Round(pixels, MidpointRounding.AwayFromZero);
}
