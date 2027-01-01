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

    private static readonly string[] Items = ["First item", "Second item", "Third item"];

    /// <summary>Number of clicks on the first button.</summary>
    private int Clicks;

    /// <summary>Whether the filters are on.</summary>
    private bool IsOn = true;

    /// <summary>Index in <see cref="Items"/>.</summary>
    private int Chosen;

    private Action<Ui> BuildPopoverContent => field ??= BuildPopover;

    protected override void Build(Ui ui)
    {
        BuildButtons(ui);
        BuildAccentButtons(ui);
        BuildIconButtons(ui);
        BuildFilterButtons(ui);
        BuildPopoverButtons(ui);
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
        using (ui.Group("Buttons that stand out"))
        using (ui.Row(wraps: true, hasSpacing: true))
        {
            foreach (var state in GalleryState.All)
            {
                using (state.OpenNamed(ui))
                {
                    ui.Button("Strong", accent: ButtonAccent.Strong);
                    state.ApplyTo(ui);
                    ui.Button("Soft", accent: ButtonAccent.Soft);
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

            foreach (var state in GalleryState.All)
            {
                using (state.OpenNamed(ui))
                {
                    ui.IconButton("", AppIcons.Icons["NavigateBack"], isFlat: true);
                }
            }
        }
    }

    private void BuildFilterButtons(Ui ui)
    {
        using (ui.Group("Filters and chips"))
        {
            using (ui.Row(wraps: true, hasSpacing: true))
            {
                foreach (var state in GalleryState.All)
                {
                    using (state.Open(ui))
                    {
                        ui.NextMaxWidth(GalleryState.Width);
                        ui.FilterButton(state.Name, AppIcons.ForExtension("vmdl"), ref IsOn);
                    }
                }
            }

            using (ui.Row(wraps: true, hasSpacing: true))
            {
                foreach (var state in GalleryState.Enabled)
                {
                    using (state.Open(ui))
                    {
                        ui.Chip(state.Name, AppIcons.ForExtension("vmdl"));
                    }
                }

                ui.Chip("Text that is too long for a chip, as the path of a folder");
            }
        }
    }

    private void BuildPopoverButtons(Ui ui)
    {
        using (ui.Group("Buttons that open a popover"))
        using (ui.Row(wraps: true, hasSpacing: true))
        {
            foreach (var state in GalleryState.All)
            {
                using (state.OpenNamed(ui))
                {
                    ui.PopoverButton("", AppIcons.Icons["Filter"], number: 2, BuildPopoverContent);
                }
            }

            using (OpenNamed(ui, "Arrow"))
            {
                ui.PopoverArrow("", BuildPopoverContent);
            }
        }
    }

    private void BuildPopover(Ui ui)
    {
        ui.FilterButton("Filter", AppIcons.ForExtension("vmdl"), ref IsOn);
        ui.Dropdown("Dropdown", ref Chosen, Items);

        if (ui.Button("Close"))
        {
            ui.ClosePopover();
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
