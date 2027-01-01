#if DEBUG
using System.Threading.Tasks;
using ValveResourceFormat.App.Drawing;
using ValveResourceFormat.App.Files;
using ValveResourceFormat.App.Main;
using ValveResourceFormat.App.Viewers;
using ValveResourceFormat.UI.Controls;
using ValveResourceFormat.UI.Core;

namespace ValveResourceFormat.App.Shell;

/// <summary>Sidebar beside a <see cref="ColorViewer"/>, with controls that show and change the values of the viewer.</summary>
/// <param name="tab">Tab that owns the view.</param>
/// <param name="viewer">Viewer that draws the picture, not started yet.</param>
internal sealed class GalleryViewerView(Tab tab, ColorViewer viewer) : ViewerView<ColorViewer>(tab, viewer)
{
    private static readonly string[] Animations = ["idle", "a_name_that_is_too_long_for_the_width_of_the_sidebar", "models/props/a folder with a long name/crate.vmdl_c"];

    /// <summary>Items of a dropdown that is a command and always shows the first one.</summary>
    private static readonly string[] HueNames = ["Set hue to...", "Red", "Green", "Blue"];

    private readonly GallerySidebarRows Rows = new(tab);

    private readonly GalleryChecks Checks = new(viewer.CheckedRows, viewer.Check);

    private bool ShowsAttachments;

    private int Animation;

    private bool ShowsTools = true;

    private bool IsWalking;

    public static void Open(Application app)
        => app.ActiveTabs.Add(new Tab(app, "Viewer", AppIcons.ForExtension(""), static (tab, _) =>
            Task.FromResult<View>(new GalleryViewerView(tab, new ColorViewer(tab.App.Platform, tab.App.UiQueue)))));

    protected override void BuildSidebar(Ui ui)
    {
        using (ui.Group("Color"))
        {
            ui.Checkbox("Pause", Viewer.IsPaused);
            ui.Slider("Hue", Viewer.Hue, 0, 360);

            using (ui.Column("Mode:"))
            {
                ui.Dropdown("", Viewer.Mode, ColorViewer.Modes, ColorViewer.ModeHeaders);
            }

            using (ui.Column("Fixed hue:"))
            {
                var index = 0;

                if (ui.Dropdown("", ref index, HueNames))
                {
                    Viewer.Hue.Set((index - 1) * 120);
                }
            }
        }

        using (ui.Group("Slow viewer"))
        {
            ui.Label($"Delay of a frame: {Viewer.Delay.Value:0} ms", wraps: true);
            ui.Slider("Delay", Viewer.Delay, 0, 1000);
        }

        using (ui.Group("Model"))
        {
            using (ui.Column("Animation with a name that is too long:"))
            {
                ui.Dropdown("", ref Animation, Animations);
            }

            using (ui.Disable(!ShowsTools))
            {
                using (ui.Column("Disabled without tools:"))
                {
                    ui.Dropdown("", ref Animation, Animations);
                }

                ui.Slider("Delay without tools", Viewer.Delay, 0, 1000);
            }

            ui.Checkbox("Show attachments", ref ShowsAttachments);

            if (ShowsAttachments)
            {
                Checks.BuildAttachments(ui);
            }
        }

        using (ui.Group("Rows of the viewer"))
        using (ui.PropertyRows())
        {
            using (ui.PropertyRow("Hue in a row"))
            {
                // The viewer limits a typed hue
                ui.SliderWithField("", Viewer.Hue, 0, 360);
            }

            using (ui.PropertyRow("Pause in a row"))
            {
                ui.Checkbox("", Viewer.IsPaused, fillsRow: true);
            }
        }

        Rows.BuildGroups(ui);

        Checks.Build(ui, hasCollision: ShowsTools);
    }

    protected override void BuildLeftButtons(Ui ui) => ui.ToggleButton("Show Tools", ref ShowsTools);

    protected override void BuildMiddleButtons(Ui ui)
    {
        var isPaused = Viewer.IsPaused.Value;
        var playName = isPaused ? "Play" : "Pause";
        var playIcon = isPaused ? "RendererPlay" : "RendererPause";

        if (ui.IconButton(playName, AppIcons.Icons[playIcon], focusesMain: true))
        {
            Viewer.IsPaused.Set(!isPaused);
        }

        using (ui.Disable(isPaused))
        {
            if (ui.IconButton("Stop", AppIcons.Icons["RendererStop"], focusesMain: true))
            {
                Viewer.IsPaused.Set(true);
            }
        }

        ui.ToggleButton("Walk", AppIcons.Icons["RendererWalk"], ref IsWalking, focusesMain: true);
    }

    protected override void BuildRightButtons(Ui ui) => ui.Dropdown("Render mode", Viewer.Mode, ColorViewer.Modes, ColorViewer.ModeHeaders);

    protected override void BuildStatus(Ui ui) => ui.Label($"Hue: {Viewer.Hue.Value:0} degrees (drag to change)", wraps: true, lineLimit: 2);
}
#endif
