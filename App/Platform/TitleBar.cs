using System.Drawing;

namespace Source2Viewer.Platform;

/// <summary>Places in the title bar that the app draws, in pixels of the content. Everything beside the buttons moves the window.</summary>
/// <param name="Height">Height of the bar, which begins at the top of the content and is as wide as the window.</param>
/// <param name="Minimize">Button that minimizes the window, left of <paramref name="Maximize"/>.</param>
/// <param name="Maximize">Button that maximizes or restores the window, left of <paramref name="Close"/>.</param>
/// <param name="Close">Button that closes the window, at the right edge.</param>
internal readonly record struct TitleBar(int Height, Rectangle Minimize, Rectangle Maximize, Rectangle Close)
{
    // Sizes in pixels at 100% scale
    private const int BarHeight = 48;
    private const int ButtonWidth = 45;
    private const int ButtonHeight = 35;

    /// <summary>Places the buttons in a window of this width.</summary>
    /// <param name="windowWidth">Width of the content in pixels.</param>
    /// <param name="scale">Scale of the window, 1 for 100%.</param>
    public static TitleBar Create(int windowWidth, float scale)
    {
        var width = (int)(ButtonWidth * scale);
        var height = (int)(ButtonHeight * scale);

        var close = new Rectangle(windowWidth - width, 0, width, height);
        var maximize = close with { X = close.X - width };
        var minimize = close with { X = maximize.X - width };

        return new TitleBar((int)(BarHeight * scale), minimize, maximize, close);
    }
}
