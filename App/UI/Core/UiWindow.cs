using System.Drawing;
using Source2Viewer.UI.Drawing;
using Source2Viewer.UI.Text;

namespace Source2Viewer.UI.Core;

/// <summary>Handles the input of a window, and builds, lays out and paints the content, without a native window or GPU. UI thread only.</summary>
public sealed class UiWindow
{
    private readonly Fonts Fonts;
    private readonly Action<Ui> BuildContent;

    /// <summary>Page of all controls that are not in another page.</summary>
    private readonly Page Page = new();

    private readonly Layout Layout = new();
    private readonly Ui Ui;
    private readonly Focus Focus;
    private readonly InputRouter Input;
    private readonly Painter Painter;

    /// <summary><see cref="Fonts.AtlasVersion"/> that <see cref="DrawList"/> was painted with.</summary>
    private int AtlasVersion;

    /// <summary>Number of the last painted build from <see cref="Fonts.BeginBuild"/>, or 0 before the first one.</summary>
    private long LastPaintedBuild;

    /// <summary>Whether the content may have changed since the last build, or by an input in that build.</summary>
    private bool IsOutdated;

    /// <summary>Painted content of the last call of <see cref="Build"/>.</summary>
    public DrawList DrawList { get; } = new();

    /// <summary>Scale of the last call of <see cref="Build"/>, 1 for 100%.</summary>
    public float Scale { get; private set; }

    /// <summary>Time of the next build when nothing else happens until then, or null.</summary>
    public TimeSpan? WakeTime => Ui.WakeTime;

    /// <summary>Shape of the pointer over the content of the last call of <see cref="Build"/>.</summary>
    public PointerShape PointerShape => Input.PointerShape;

    /// <param name="fonts">Fonts of all windows.</param>
    /// <param name="buildContent">Callback that builds the content. Can run several times per frame, and must change state only for the result of a control.</param>
    public UiWindow(Fonts fonts, Action<Ui> buildContent)
    {
        Fonts = fonts;
        BuildContent = buildContent;
        Ui = new Ui(Layout, fonts);
        Focus = new Focus(Ui);
        Input = new InputRouter(Ui, Focus);
        Painter = new Painter(DrawList, fonts);
    }

    /// <summary>Makes the next input build the content first. Call after other code has run, which may have changed the content.</summary>
    public void SetOutdated() => IsOutdated = true;

    /// <summary>
    /// Passes an input to a control. When the control uses the input, builds the content once to return the result to the view.
    /// Call <see cref="Build"/> after the last input of a frame.
    /// </summary>
    /// <param name="input">Input to handle.</param>
    /// <param name="time">Time of the frame.</param>
    /// <returns>Whether the content was built, which may have posted work.</returns>
    public bool HandleInput(in InputEvent input, TimeSpan time)
    {
        if (IsOutdated)
        {
            // Let the input reach a control that has just opened, and no control that is gone or disabled
            BuildUnpainted(time);
            IsOutdated = false;
            UpdateFocus();
        }

        var control = Input.Handle(input);

        if (control == null)
        {
            return false;
        }

        BuildUnpainted(time);
        IsOutdated = true;
        control.IsClicked = false;
        return true;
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
        if (size != DrawList.Size || scale != Scale || time >= WakeTime || AtlasVersion != Fonts.AtlasVersion)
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

    /// <summary>Builds the content without input, and paints into <see cref="DrawList"/>.</summary>
    /// <param name="size">Size of the window in pixels.</param>
    /// <param name="scale">Scale of the window, 1 for 100%.</param>
    /// <param name="time">Time of the frame.</param>
    public void Build(Size size, float scale, TimeSpan time)
    {
        Scale = scale;

        LastPaintedBuild = Fonts.BeginBuild(LastPaintedBuild);
        RunBuild(time, LastPaintedBuild);
        IsOutdated = false;
        Ui.RemoveOldItems();
        UpdateFocus();

        Layout.Calculate(size);
        Input.OnShown();
        Paint(size);

        if (Fonts.MakeRoom())
        {
            Paint(size);
        }

        AtlasVersion = Fonts.AtlasVersion;
    }

    private void BuildUnpainted(TimeSpan time) => RunBuild(time, Fonts.BeginUnpaintedBuild());

    private void RunBuild(TimeSpan time, long build)
    {
        var scale = new Scale(Scale);

        Layout.Begin(scale);
        Ui.Begin(Page, scale, time, build);
        BuildContent(Ui);
        Ui.End();
    }

    /// <summary>Takes the focus and the mouse from removed and disabled controls. Only after a build without input.</summary>
    private void UpdateFocus()
    {
        Input.Update();
        Focus.Update();
    }

    private void Paint(Size size)
    {
        Painter.Begin(size, new Scale(Scale));
        Painter.Box(new Rectangle(Point.Empty, size), Theme.Current.AppMiddle);

        foreach (var node in Ui.Nodes)
        {
            if (node is Control control)
            {
                control.Look = control.FixedLook ?? new ControlLook(Input.GetState(control), Focus.HasRing(control));
                Painter.Draw(control);
            }
        }
    }
}
