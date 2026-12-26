namespace Source2Viewer.UI.Core;

/// <summary>Scale of the display that a window is on. All sizes of controls are for 100% and become pixels only here.</summary>
/// <param name="Factor">Pixels for each unit of a size, 1 for 100%.</param>
internal readonly record struct Scale(float Factor)
{
    public int ToPixels(int size) => (int)MathF.Round(size * Factor, MidpointRounding.AwayFromZero);
}
