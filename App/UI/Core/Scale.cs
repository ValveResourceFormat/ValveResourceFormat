namespace Source2Viewer.UI.Core;

/// <summary>Scale of the display that a window is on. Control sizes are at 100% scale until <see cref="ToPixels"/>.</summary>
/// <param name="Factor">Pixels per unit of a size, 1 for 100%.</param>
internal readonly record struct Scale(float Factor)
{
    public int ToPixels(int size) => (int)MathF.Round(size * Factor, MidpointRounding.AwayFromZero);
}
