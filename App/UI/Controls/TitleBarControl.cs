using System.Drawing;
using System.Runtime.CompilerServices;
using Source2Viewer.UI.Core;
using Source2Viewer.UI.Drawing;

namespace Source2Viewer.UI.Controls;

/// <summary>The bar at the top of a window, with a colored area for each button of the window.</summary>
public static class TitleBarControl
{
    private static readonly Color Background = Color.FromArgb(218, 218, 218);
    private static readonly Color MinimizeBackground = Color.FromArgb(170, 170, 170);
    private static readonly Color MaximizeBackground = Color.FromArgb(99, 161, 255);
    private static readonly Color CloseBackground = Color.FromArgb(240, 20, 20);

    private sealed class State : Control
    {
        public int Height { get; set; }
        public Rectangle Minimize { get; set; }
        public Rectangle Maximize { get; set; }
        public Rectangle Close { get; set; }

        public override Measurement Measure(int width) => new(0, Height);

        public override void Draw(Painter painter)
        {
            painter.Box(Place, Background);
            painter.Box(Minimize, MinimizeBackground);
            painter.Box(Maximize, MaximizeBackground);
            painter.Box(Close, CloseBackground);
        }
    }

    /// <summary>Shows the bar over the whole width. All places are in pixels of the window, because the system decides them.</summary>
    /// <param name="ui">The builder of the screen.</param>
    /// <param name="height">Height of the bar.</param>
    /// <param name="minimize">Place of the button that minimizes the window.</param>
    /// <param name="maximize">Place of the button that maximizes or restores the window.</param>
    /// <param name="close">Place of the button that closes the window.</param>
    public static void TitleBar(this Ui ui, int height, Rectangle minimize, Rectangle maximize, Rectangle close, [CallerFilePath] string file = "", [CallerLineNumber] int line = 0)
    {
        var bar = ui.Add<State>(Role.TitleBar, "Title bar", file, line, new LayoutStyle { Width = Sizing.Grow });

        bar.Height = height;
        bar.Minimize = minimize;
        bar.Maximize = maximize;
        bar.Close = close;
    }
}
