using System.Drawing;
using Source2Viewer.UI.Drawing;

namespace Source2Viewer.UI.Core;

/// <summary>The content of one window, without a system or graphics card: builds the screen, lays it out and paints it. Belongs to the UI thread.</summary>
public sealed class UiWindow
{
    private static readonly Color Background = Color.FromArgb(236, 236, 236);

    private readonly Action<Ui> BuildContent;

    /// <summary>Page of the controls that are in no other page.</summary>
    private readonly Page Page = new();

    private readonly Layout Layout = new();
    private readonly Ui Ui;
    private readonly Painter Painter;

    /// <summary>What the last build shows.</summary>
    public DrawList DrawList { get; } = new();

    /// <summary>Scale of the last build, 1 for 100%.</summary>
    public float Scale { get; private set; }

    /// <summary>Time at which the window has to be built again although nothing happens, or null.</summary>
    public TimeSpan? WakeTime => Ui.WakeTime;

    /// <param name="buildContent">Method that builds the screen. It may run several times for one frame, and changes nothing.</param>
    public UiWindow(Action<Ui> buildContent)
    {
        BuildContent = buildContent;
        Ui = new Ui(Layout);
        Painter = new Painter(DrawList);
    }

    /// <summary>
    /// Finds out whether <see cref="DrawList"/> is too old to be drawn again, although no code has run since the last
    /// build. A new picture alone needs no build while it has the size of the one before.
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

    /// <summary>Builds the screen, and fills <see cref="DrawList"/> with it.</summary>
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
