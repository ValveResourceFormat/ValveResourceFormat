#if DEBUG
using ValveResourceFormat.App.Drawing;
using ValveResourceFormat.App.Files;
using ValveResourceFormat.UI.Controls;
using ValveResourceFormat.UI.Core;

namespace ValveResourceFormat.App.Shell;

/// <summary>Buttons and dropdowns of a toolbar in the <see cref="Gallery"/>.</summary>
internal static class GalleryToolbar
{
    private static bool IsOn = true;
    private static bool IsOff;
    private static int FirstMode;
    private static int OtherMode = 3;

    public static void Build(Ui ui)
    {
        using (ui.Column(hasSpacing: true))
        {
            using (ui.Row(wraps: true, hasSpacing: true))
            {
                ui.ToggleButton("On", ref IsOn);
                ui.ToggleButton("Off", ref IsOff);
                ui.NextLooks(new ControlLook(ControlState.Hovered));
                ui.ToggleButton("On and hovered", ref IsOn);
                ui.NextLooks(new ControlLook(ControlState.Hovered));
                ui.ToggleButton("Off and hovered", ref IsOff);
                ui.NextLooks(new ControlLook(ControlState.Normal, HasFocusRing: true));
                ui.ToggleButton("On and focused", ref IsOn);
            }

            BuildPanels(ui);

            using (ui.Toolbar())
            using (ui.ToolbarPanel(ToolbarSide.Left))
            {
                ui.NextLooks(new ControlLook(ControlState.Hovered));
                ui.Dropdown("Hovered", ref FirstMode, ColorViewer.Modes, ColorViewer.ModeHeaders);
                ui.NextLooks(new ControlLook(ControlState.Normal, HasFocusRing: true));
                ui.Dropdown("Focused", ref OtherMode, ColorViewer.Modes, ColorViewer.ModeHeaders);
            }
        }
    }

    private static void BuildPanels(Ui ui)
    {
        using (ui.Toolbar())
        {
            using (ui.ToolbarPanel(ToolbarSide.Left))
            {
                ui.IconButton("Play", AppIcons.Icons["RendererPlay"]);

                using (ui.Disable(true))
                {
                    ui.IconButton("Stop", AppIcons.Icons["RendererStop"]);
                }
            }

            using (ui.ToolbarPanel(ToolbarSide.Middle))
            {
            }

            using (ui.ToolbarPanel(ToolbarSide.Right))
            {
                ui.Dropdown("Mode", ref FirstMode, ColorViewer.Modes, ColorViewer.ModeHeaders);
            }
        }

        using (ui.Toolbar())
        using (ui.ToolbarPanel(ToolbarSide.Left))
        {
            var icon = AppIcons.Icons["RendererWalk"];
            ui.ToggleButton("Icon that is on", icon, ref IsOn);
            ui.NextLooks(new ControlLook(ControlState.Hovered));
            ui.ToggleButton("Icon that is off and hovered", icon, ref IsOff);
        }
    }
}
#endif
