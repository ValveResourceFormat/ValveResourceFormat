using System.Drawing;

namespace ValveResourceFormat.UI.Core;

internal static class RectangleExtensions
{
    /// <summary>Whether the place covers a pixel. <see cref="Rectangle.IsEmpty"/> is false for the intersection of two places that only touch.</summary>
    public static bool HasArea(this Rectangle place) => place.Width > 0 && place.Height > 0;

    /// <summary>Gets a part with another height in the middle of a place.</summary>
    public static Rectangle CenterY(this Rectangle place, int height) => place with { Y = place.Y + (place.Height - height) / 2, Height = height };
}
