namespace ValveResourceFormat.UI.Core;

/// <summary>Speed of an area that scrolls while the pointer is dragged beside it.</summary>
internal static class DragScroll
{
    /// <summary>Pixels per second for each pixel between the pointer and the area.</summary>
    private const double Rate = 60;

    /// <summary>Smallest distance that counts for a pointer at the edge of the screen, in pixels at 100% scale.</summary>
    private const int ScreenEdgeDistance = 20;

    /// <summary>Gets the pixels per second for <see cref="Scrollbar.ScrollOn"/>, negative to the start. 0 inside of the area, unless the edge of the screen stops the pointer there.</summary>
    /// <param name="pointer">X or Y of the pointer in pixels of the window.</param>
    /// <param name="start">Left or top edge of the area.</param>
    /// <param name="end">Right or bottom edge of the area.</param>
    /// <param name="screenEdge">X or Y of <see cref="InputEvent.ScreenEdge"/>.</param>
    /// <param name="scale">Scale of the window.</param>
    public static double GetSpeed(int pointer, int start, int end, int screenEdge, Scale scale)
    {
        var distance = 0;

        if (pointer < start)
        {
            distance = pointer - start;
        }
        else if (pointer >= end)
        {
            distance = pointer - end + 1;
        }

        if (screenEdge < 0)
        {
            distance = Math.Min(distance, -scale.ToPixels(ScreenEdgeDistance));
        }
        else if (screenEdge > 0)
        {
            distance = Math.Max(distance, scale.ToPixels(ScreenEdgeDistance));
        }

        return distance * Rate;
    }
}
