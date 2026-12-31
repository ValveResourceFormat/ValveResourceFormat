using System.Drawing;

namespace ValveResourceFormat.UI.Core;

internal static class RectangleExtensions
{
    /// <summary>Whether the place covers a pixel. <see cref="Rectangle.IsEmpty"/> is false for the intersection of two places that only touch.</summary>
    public static bool HasArea(this Rectangle place) => place.Width > 0 && place.Height > 0;
}
