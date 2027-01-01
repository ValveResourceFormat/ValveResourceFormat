#if DEBUG
using ValveResourceFormat.App.Files;
using ValveResourceFormat.App.Main;
using ValveResourceFormat.UI.Controls;
using ValveResourceFormat.UI.Core;
using ValveResourceFormat.UI.Drawing;

namespace ValveResourceFormat.App.Shell;

/// <summary>Buttons with a text or an icon, and links.</summary>
internal sealed class GalleryButtons(Tab tab) : GalleryPage(tab, "Buttons")
{
    private readonly CopyButton Copy = new(tab.App, tab.Jobs, "Copy to clipboard", null, static () => "Text");

    /// <summary>Number of clicks on the first button.</summary>
    private int Clicks;

    /// <summary>Whether the fold buttons are open.</summary>
    private bool IsOpen = true;

    protected override void Build(Ui ui)
    {
        BuildButtons(ui);
        BuildAccentButtons(ui);
        BuildIconButtons(ui);
        BuildFoldButtons(ui);
        BuildLinks(ui);

        using (ui.Group("Button that copies"))
        {
            Copy.Build(ui);
        }
    }

    private void BuildButtons(Ui ui)
    {
        using (ui.Group("Buttons"))
        {
            using (ui.Row(wraps: true, hasSpacing: true))
            {
                if (ui.Button("Click me"))
                {
                    Clicks++;
                }

                foreach (var state in GalleryState.Fixed)
                {
                    using (state.Open(ui))
                    {
                        ui.Button(state.Name);
                    }
                }

                ui.NextLooks(new ControlLook(ControlState.Pressed, HasFocusRing: true));
                ui.Button("Pressed by key");
            }

            ui.Label($"Clicked {Clicks} times");

            using (ui.Row(wraps: true, hasSpacing: true))
            {
                ui.Button("Small size", TextSize.Small);
                ui.Button("Wide enough", widestText: "Wide enough for a longer text");
                ui.Button("rock&roll_01.vfx");
                ui.NextMaxWidth(80);
                ui.Button("Text that is too long");
                ui.NextMaxWidth(80);
                ui.Button("Text that wraps", wraps: true);
            }
        }
    }

    private static void BuildAccentButtons(Ui ui)
    {
        using (ui.Group("Buttons in the accent color"))
        using (ui.Row(wraps: true, hasSpacing: true))
        {
            foreach (var state in GalleryState.All)
            {
                using (state.Open(ui))
                {
                    ui.Button(state.Name, isAccented: true);
                }
            }
        }
    }

    private static void BuildIconButtons(Ui ui)
    {
        using (ui.Group("Icon buttons"))
        using (ui.Row(wraps: true, hasSpacing: true))
        {
            foreach (var state in GalleryState.All)
            {
                using (state.OpenNamed(ui))
                {
                    ui.IconButton("", AppIcons.Icons["AudioPlay"]);
                }
            }
        }
    }

    private void BuildFoldButtons(Ui ui)
    {
        using (ui.Group("Fold buttons"))
        {
            using (ui.Row(wraps: true, hasSpacing: true))
            {
                ui.FoldButton("More", ref IsOpen);

                foreach (var state in GalleryState.Fixed)
                {
                    using (state.Open(ui))
                    {
                        ui.FoldButton(state.Name, ref IsOpen);
                    }
                }

                ui.FoldButton("More (1)", ref IsOpen, isOn: true);
            }

            if (IsOpen)
            {
                ui.Label("Shows while the buttons are open");
            }
        }
    }

    private static void BuildLinks(Ui ui)
    {
        using (ui.Group("Links"))
        using (ui.Row(wraps: true, hasSpacing: true))
        {
            foreach (var state in GalleryState.All)
            {
                using (state.Open(ui))
                {
                    ui.Link(state.Name);
                }
            }

            ui.NextMaxWidth(80);
            ui.Link("Link that is too long");
        }
    }
}
#endif
