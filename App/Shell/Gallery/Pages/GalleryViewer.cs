#if DEBUG
using ValveResourceFormat.App.Drawing;
using ValveResourceFormat.App.Files;
using ValveResourceFormat.App.Main;
using ValveResourceFormat.UI.Controls;
using ValveResourceFormat.UI.Core;

namespace ValveResourceFormat.App.Shell;

/// <summary>Buttons and dropdowns over the picture of a viewer, and a button that opens a <see cref="GalleryViewerView"/>.</summary>
internal sealed class GalleryViewer(Tab tab) : GalleryPage(tab, "Viewer")
{
    private int Mode = 3;
    private bool IsWalking;

    protected override void Build(Ui ui)
    {
        using (ui.Group("Viewer with a sidebar"))
        {
            if (ui.Button("Open viewer"))
            {
                GalleryViewerView.Open(Tab.App);
            }
        }

        using (ui.Group("Buttons over a picture"))
        using (ui.Row(wraps: true, hasSpacing: true))
        {
            foreach (var state in GalleryState.All)
            {
                using (state.OpenNamed(ui))
                {
                    BuildState(ui, state);
                }
            }
        }
    }

    private void BuildState(Ui ui, GalleryState state)
    {
        using (ui.Toolbar())
        using (ui.ToolbarPanel(ToolbarSide.Left))
        {
            // The panel is the first control of the scope
            state.ApplyTo(ui);
            ui.Dropdown("Render mode", ref Mode, ColorViewer.Modes, ColorViewer.ModeHeaders);
            state.ApplyTo(ui);
            ui.ToggleButton("Walk", AppIcons.Icons["RendererWalk"], ref IsWalking);
        }
    }
}
#endif
