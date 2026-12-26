using System.Drawing;
using Source2Viewer.UI.Drawing;

namespace Source2Viewer.UI.Core;

/// <summary>Builds, lays out and paints the content of a window, without a native window or GPU. UI thread only.</summary>
public sealed class UiWindow
{
    private static readonly Color Background = Color.FromArgb(236, 236, 236);

    private readonly Action<Ui> BuildContent;

    /// <summary>Page of all controls that are not in another page.</summary>
    private readonly Page Page = new();

    private readonly Layout Layout = new();
    private readonly Ui Ui;
    private readonly Painter Painter;

    /// <summary>Painted content of the last build.</summary>
    public DrawList DrawList { get; } = new();

    /// <summary>Scale of the last build, 1 for 100%.</summary>
    public float Scale { get; private set; }

    /// <summary>Time of the next build when nothing else happens until then, or null.</summary>
    public TimeSpan? WakeTime => Ui.WakeTime;

    /// <param name="buildContent">Callback that builds the content. Can run several times per frame, and must not change state.</param>
    public UiWindow(Action<Ui> buildContent)
    {
        BuildContent = buildContent;
        Ui = new Ui(Layout);
        Painter = new Painter(DrawList);
    }

    /// <summary>
    /// Whether <see cref="DrawList"/> is outdated, even though no code has run since the last build.
    /// A new picture in a viewport needs a build only when the size of the picture has changed.
    /// </summary>
    /// <param name="size">Size of the window in pixels.</param>
    /// <param name="scale">Scale of the window, 1 for 100%.</param>
    /// <param name="time">Time of the frame.</param>
    public bool NeedsBuild(Size size, float scale, TimeSpan time)
    {
        if (size != DrawList.Size || scale != Scale || time >= WakeTime)
        {
            return true;
        }

        foreach (var place in DrawList.Viewports)
        {
            if (place.PictureSize != place.Viewport.PictureSize)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Builds the content and paints into <see cref="DrawList"/>.</summary>
    /// <param name="size">Size of the window in pixels.</param>
    /// <param name="scale">Scale of the window, 1 for 100%.</param>
    /// <param name="time">Time of the frame.</param>
    public void Build(Size size, float scale, TimeSpan time)
    {
        Scale = scale;
        var windowScale = new Scale(scale);

        Layout.Begin(windowScale);
        Ui.Begin(Page, time);
        BuildContent(Ui);
        Ui.End();

        Layout.Calculate(size);

        Painter.Begin(size, windowScale);
        Painter.Box(new Rectangle(Point.Empty, size), Background);

        foreach (var node in Ui.Nodes)
        {
            if (node is Control control)
            {
                Painter.Draw(control);
            }
        }
    }
}
