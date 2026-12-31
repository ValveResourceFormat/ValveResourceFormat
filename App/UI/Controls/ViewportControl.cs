using System.Runtime.CompilerServices;
using ValveResourceFormat.UI.Core;
using ValveResourceFormat.UI.Drawing;

namespace ValveResourceFormat.UI.Controls;

/// <summary>Shows the picture of an <see cref="IViewport"/>.</summary>
public static class ViewportControl
{
    private sealed class State : Control
    {
        public IViewport? Viewport { get; set; }

        public override bool IsInteractive => true;

        public override void BeforeBuild() => Viewport = null;

        public override void Draw(Painter painter)
        {
            painter.Picture(Place, Viewport!);

            if (Look.HasFocusRing)
            {
                painter.Border(Place, Theme.Current.FocusedFrameLine);
            }
        }
    }

    /// <summary>Shows the picture of a viewport, which can have the focus, and grows into all free space in both directions.</summary>
    /// <param name="ui">Builder of the content.</param>
    /// <param name="name">Name for automation.</param>
    /// <param name="viewport">Owner of the picture.</param>
    public static void Viewport(this Ui ui, string name, IViewport viewport, [CallerFilePath] string file = "", [CallerLineNumber] int line = 0)
    {
        var style = new LayoutStyle { Width = Sizing.Grow, Height = Sizing.Grow };
        ui.Add<State>(Role.Viewport, name, file, line, style).Viewport = viewport;
    }
}
