using System.Runtime.CompilerServices;
using Source2Viewer.UI.Core;
using Source2Viewer.UI.Drawing;

namespace Source2Viewer.UI.Controls;

/// <summary>Shows the picture of an <see cref="IViewport"/>.</summary>
public static class ViewportControl
{
    private sealed class State : Control
    {
        public IViewport? Viewport { get; set; }

        public override void Draw(Painter painter) => painter.Picture(Place, Viewport!);
    }

    /// <summary>Shows a picture that somebody else draws, in all of the space that is left in both directions.</summary>
    /// <param name="ui">The builder of the screen.</param>
    /// <param name="name">Name for automation.</param>
    /// <param name="viewport">Owner of the picture.</param>
    public static void Viewport(this Ui ui, string name, IViewport viewport, [CallerFilePath] string file = "", [CallerLineNumber] int line = 0)
    {
        var style = new LayoutStyle { Width = Sizing.Grow, Height = Sizing.Grow };
        ui.Add<State>(Role.Viewport, name, file, line, style).Viewport = viewport;
    }
}
