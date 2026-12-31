using System.Threading.Tasks;
using ValveResourceFormat.App.Drawing;
using ValveResourceFormat.App.Main;
using ValveResourceFormat.UI.Base;
using ValveResourceFormat.UI.Controls;
using ValveResourceFormat.UI.Core;

namespace ValveResourceFormat.App.Viewers;

/// <summary>Picture of a viewer below small panels with buttons, and a sidebar at the left that scrolls. Starts and closes the viewer.</summary>
/// <param name="tab">Tab that owns the view.</param>
/// <param name="viewer">Viewer that draws the picture, not started yet.</param>
internal abstract class ViewerView(Tab tab, GLBaseControl viewer) : View(tab)
{
    /// <summary>Width of the sidebar in pixels at 100% scale.</summary>
    private float SidebarWidth = 220;

    /// <summary>Task that ends when the viewer and all pictures are freed.</summary>
    private Task Ended = Task.CompletedTask;

    public GLBaseControl GLViewer => viewer;

    public override bool IsReady => viewer.IsEmpty || viewer.Pictures.Shown != null;

    /// <summary>Whether the view has a sidebar.</summary>
    protected virtual bool HasSidebar => true;

    public override async Task LoadAsync(Job job)
    {
        viewer.LoadingProgress = new Progress<string>(status => job.Status = status);
        Ended = Tab.App.Windows[0].RunViewerAsync(viewer);

        await job.Wait(viewer.Loaded);
        viewer.ThrowIfFailed();
    }

    public override void Build(Ui ui)
    {
        viewer.ThrowIfFailed();

        using (ui.Split())
        {
            if (HasSidebar)
            {
                using (ui.Panel("Sidebar", ref SidebarWidth, smallestWidth: 0))
                using (ui.Scroll("Sidebar"))
                using (ui.Sidebar())
                {
                    BuildSidebar(ui);
                    ui.Space();
                    BuildStatus(ui);
                }
            }

            using (ui.SplitRest())
            {
                if (viewer.IsEmpty)
                {
                    ui.Placeholder("Nothing to show");
                }
                else
                {
                    using (ui.Stack())
                    {
                        // Before the viewport, which is the last stop of the Tab key
                        BuildToolbar(ui);
                        ui.NextIsMain();
                        ui.Viewport("Viewer", viewer.Pictures);
                    }
                }
            }
        }
    }

    private void BuildToolbar(Ui ui)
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

    /// <summary>Builds the groups and controls of the sidebar, from top to bottom.</summary>
    protected virtual void BuildSidebar(Ui ui)
    {
    }

    /// <summary>Builds the text at the lower end of the sidebar, such as the speed of the camera.</summary>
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
