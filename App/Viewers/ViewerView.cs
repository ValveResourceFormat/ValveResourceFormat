using System.Drawing;
using System.Threading.Tasks;
using ValveResourceFormat.App.Drawing;
using ValveResourceFormat.App.Main;
using ValveResourceFormat.UI.Base;
using ValveResourceFormat.UI.Controls;
using ValveResourceFormat.UI.Core;

namespace ValveResourceFormat.App.Viewers;

/// <summary>Picture of a viewer below groups of buttons, and a sidebar beside it that scrolls. Starts and closes the viewer.</summary>
/// <param name="tab">Tab that owns the view.</param>
/// <param name="viewer">Viewer that draws the picture, not started yet.</param>
internal abstract class ViewerView(Tab tab, GLBaseControl viewer) : View(tab)
{
    /// <summary>Width of the sidebar in pixels at 100% scale. A constructor can set another one to start with.</summary>
    protected float SidebarWidth = 220;

    /// <summary>Task that ends when the viewer and all pictures are freed.</summary>
    private Task Ended = Task.CompletedTask;

    private readonly PictureCopy PictureCopy = new(tab, viewer);

#if DEBUG
    private readonly ShaderHotReload ShaderHotReload = new(tab, viewer);

    public override TabLabel? TitleLabel => PictureCopy.BusyLabel ?? ShaderHotReload.BusyLabel;
#else
    public override TabLabel? TitleLabel => PictureCopy.BusyLabel;
#endif

    protected AppWindow Window => Tab.App.Windows[0];

    /// <summary>Size of the picture in pixels for the tools, cut to the window. Null to follow the window.</summary>
    public Size? FixedSize { get; set; }

    public GLBaseControl GLViewer => viewer;

    /// <summary>Context menu over the picture, which a view opens for what is under the pointer.</summary>
    protected ViewportMenu Menu { get; } = new();

    /// <summary>Whether the sidebar is at the right with the name of the file above. True in the quick preview of a package.</summary>
    protected virtual bool HasSidebarAtRight => Tab.PreviewedIn != null;

    /// <summary>Smallest width that a wide sidebar leaves for <see cref="BuildPicture"/>, in pixels at 100% scale.</summary>
    protected virtual int SmallestPictureWidth => SplitControl.SmallestSideSize;

    /// <summary>Whether the picture uses shaders of the renderer, which a Debug build can reload.</summary>
    protected virtual bool HasShaders => true;

    public override bool IsReady => viewer.IsEmpty || viewer.Pictures.Shown != null;

    public override Exception? Error => viewer.Error;

    /// <summary>Last error of a change that the viewer could not apply, after which the viewer goes on. Null for none.</summary>
    public Exception? LastFailure { get; private set; }

    public override async Task LoadAsync(Job job)
    {
        viewer.LoadingProgress = new Progress<string>(status => job.Status = status);
        viewer.FailedWork = new Progress<Exception>(ReportFailedWork);
        Ended = Window.RunViewerAsync(viewer);

        // Stop loading at once, because a closed tab disposes the view only after the frame
        using var closing = job.Token.Register(() => viewer.CloseAsync());

        await job.Wait(viewer.Loaded);
        viewer.ThrowIfFailed();
    }

    private void ReportFailedWork(Exception error)
    {
        LastFailure = error;
        ErrorReport.ShowError(Tab.App, error, Tab.Jobs, Tab.ReportedPath);
    }

    public override void Build(Ui ui)
    {
        viewer.ThrowIfFailed();
#if DEBUG
        ShaderHotReload.Update(ui);
#endif
        PictureCopy.Update(ui);
        viewer.Pictures.WantedScale = Window.Content.Scale;

        var side = HasSidebarAtRight ? PanelSide.Right : PanelSide.Left;

        using (ui.Split(SmallestPictureWidth, side))
        {
            if (!IsFullscreen)
            {
                using (ui.Panel("Sidebar", ref SidebarWidth, smallestWidth: 0))
                {
                    if (HasSidebarAtRight)
                    {
                        ui.SidebarTitle(Tab.Icon, Tab.Title);
                    }

                    using (ui.Scroll("Sidebar"))
                    {
                        BuildSidebarColumn(ui);
                    }
                }
            }

            using (ui.SplitRest())
            {
                BuildPicture(ui);
            }
        }
    }

    /// <summary>Builds the picture with the buttons, which fills the space beside the sidebar.</summary>
    protected virtual void BuildPicture(Ui ui)
    {
        if (viewer.IsEmpty)
        {
            ui.Placeholder("Nothing to show");
            return;
        }

        using (ui.Stack())
        {
            if (IsFullscreen)
            {
                viewer.CoveredHeight = 0;
            }
            else
            {
                // Before the viewport, which is the last stop of the Tab key
                BuildToolbar(ui);
            }

            ui.NextIsMain();
            Run(ui.Viewport("Viewer", viewer.Pictures, viewer.ViewportInput, IsFullscreen, FixedSize, viewer.ViewportRows, Menu));

            if (Menu.IsOpen)
            {
                using (ui.ContextMenu())
                {
                    BuildMenu(ui);
                }
            }

            BuildOverlay(ui);
        }
    }

    private void Run(ViewportCommand command)
    {
        switch (command)
        {
            case ViewportCommand.ToggleFullscreen:
                Window.FullscreenView = IsFullscreen ? null : this;
                break;

            case ViewportCommand.CopyPicture:
                PictureCopy.Start();
                break;
        }
    }

    /// <summary>Builds the sidebar and the buttons from left to right, without the picture, for automation.</summary>
    internal void BuildControls(Ui ui)
    {
        if (!HasSidebarAtRight)
        {
            BuildSidebarColumn(ui);
        }

        if (!viewer.IsEmpty)
        {
            BuildButtons(ui);
        }

        if (HasSidebarAtRight)
        {
            ui.SidebarTitle(Tab.Icon, Tab.Title);
            BuildSidebarColumn(ui);
        }
    }

    private void BuildSidebarColumn(Ui ui)
    {
        using (ui.Sidebar())
        {
#if DEBUG
            if (HasShaders)
            {
                ShaderHotReload.BuildButton(ui);
            }
#endif
            BuildSidebar(ui);
            ui.Space();
            BuildStatus(ui);
        }
    }

    private void BuildToolbar(Ui ui)
    {
        BuildButtons(ui);

        if (viewer.CoveredHeight != ui.ToolbarHeight)
        {
            viewer.CoveredHeight = ui.ToolbarHeight;

            // The next build has the new layout, such as after a change of the scale
            ui.WakeAt(ui.Time);
        }
    }

    private void BuildButtons(Ui ui)
    {
        using (ui.Toolbar())
        {
            using (ui.ToolbarPanel(ToolbarSide.Left))
            {
                BuildLeftButtons(ui);
            }

            using (ui.ToolbarPanel(ToolbarSide.Middle))
            {
                BuildMiddleButtons(ui);
            }

            using (ui.ToolbarPanel(ToolbarSide.Right))
            {
                BuildRightButtons(ui);
            }
        }
    }

    /// <summary>Builds the panel at the upper left corner of the picture, which shows only with content.</summary>
    protected virtual void BuildLeftButtons(Ui ui)
    {
    }

    /// <summary>Builds the panel in the middle of the upper edge of the picture, which shows only with content.</summary>
    protected virtual void BuildMiddleButtons(Ui ui)
    {
    }

    /// <summary>Builds the panel at the upper right corner of the picture, which shows only with content.</summary>
    protected virtual void BuildRightButtons(Ui ui)
    {
    }

    /// <summary>Builds the items of the open <see cref="Menu"/>, also in fullscreen.</summary>
    protected virtual void BuildMenu(Ui ui)
    {
    }

    /// <summary>Builds texts over the whole picture, also in fullscreen. The pointer goes through them.</summary>
    protected virtual void BuildOverlay(Ui ui)
    {
    }

    /// <summary>Builds the groups and controls of the sidebar, from top to bottom.</summary>
    protected virtual void BuildSidebar(Ui ui)
    {
    }

    /// <summary>Builds the status text at the lower end of the sidebar, in at most two lines.</summary>
    protected virtual void BuildStatus(Ui ui)
    {
    }

    public override async ValueTask DisposeAsync()
    {
        await viewer.CloseAsync();
        await Ended;
        await base.DisposeAsync();
    }
}
