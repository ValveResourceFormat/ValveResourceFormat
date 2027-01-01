#if DEBUG
using System.Linq;
using ValveResourceFormat.App.Drawing;
using ValveResourceFormat.App.Files;
using ValveResourceFormat.App.Main;
using ValveResourceFormat.UI.Controls;
using ValveResourceFormat.UI.Core;
using ValveResourceFormat.UI.Drawing;

namespace ValveResourceFormat.App.Shell;

/// <summary>Dropdowns, check boxes, radio buttons, switchers, and buttons that stay on.</summary>
internal sealed class GalleryChoices(Tab tab) : GalleryPage(tab, "Choices")
{
    private static readonly string[] Sizes = ["Tiny", "Small", "Medium", "Large", "Very large", "Huge"];
    private static readonly string[] Choices = ["First", "Second"];
    private static readonly string[] Qualities = ["Low", "Medium", "High"];

    /// <summary>Icon of each choice in <see cref="Choices"/>.</summary>
    private static readonly Icon[] ChoiceIcons = [AppIcons.Icons["ViewList"], AppIcons.Icons["ViewGrid"]];
    private static readonly string[] Animations = [.. Enumerable.Range(1, 200).Select(static number => $"animation_{number:000}")];
    private static readonly string[] Paths = ["materials/de_inferno/brick/inferno_brick_01.vmat_c", "日本語", "rock&roll", ""];

    /// <summary>Names that begin the same and are too long for their dropdown.</summary>
    private static readonly string[] Categories = ["weapon_category_knife", "weapon_category_pistol", "weapon_category_sniper_with_a_long_name"];

    private int Size = 2;
    private int Animation = 100;
    private int Mode = 2;
    private int Path;
    private int Category = 2;
    private int NothingChosen = -1;
    private int WithoutItems = -1;

    private bool IsChecked = true;
    private bool IsEmpty;

    private int Choice;
    private int Quality = 2;

    private bool IsOn = true;
    private bool IsOff;

    protected override void Build(Ui ui)
    {
        BuildDropdowns(ui);
        BuildCheckboxes(ui);
        BuildRadioButtons(ui);
        BuildSwitchers(ui);
        BuildToggleButtons(ui);
    }

    private void BuildDropdowns(Ui ui)
    {
        using (ui.Group("Dropdowns"))
        {
            ui.NextMaxWidth(FormWidth);

            using (ui.Form())
            {
                using (ui.Row("Many items:"))
                {
                    ui.Dropdown("", ref Animation, Animations);
                }

                using (ui.Row("With headers:"))
                {
                    ui.Dropdown("", ref Mode, ColorViewer.Modes, ColorViewer.ModeHeaders);
                }

                using (ui.Row("Nothing chosen:"))
                {
                    ui.Dropdown("", ref NothingChosen, Sizes);
                }

                using (ui.Row("Without items:"))
                {
                    ui.Dropdown("", ref WithoutItems, []);
                }
            }

            using (ui.Row(wraps: true, hasSpacing: true))
            {
                foreach (var state in GalleryState.All)
                {
                    using (state.OpenNamed(ui))
                    {
                        ui.Dropdown("", ref Size, Sizes);
                    }
                }

                using (OpenNamed(ui, "Long item"))
                {
                    ui.Dropdown("", ref Path, Paths);
                }

                using (OpenNamed(ui, "Item without the start"))
                {
                    ui.Dropdown("", ref Category, Categories, cutsStart: true);
                }

                using (OpenNamed(ui, "Narrow", GalleryState.NarrowWidth))
                {
                    ui.Dropdown("", ref Size, Sizes);
                }
            }
        }
    }

    private void BuildCheckboxes(Ui ui)
    {
        using (ui.Group("Check boxes"))
        {
            using (ui.Row(wraps: true, hasSpacing: true, isTopAligned: true))
            {
                foreach (var state in GalleryState.All)
                {
                    using (state.OpenNamed(ui))
                    {
                        ui.Checkbox("Checked", ref IsChecked);
                        state.ApplyTo(ui);
                        ui.Checkbox("Empty", ref IsEmpty);
                    }
                }

                using (OpenNamed(ui, "Narrow", 80))
                {
                    ui.Checkbox("Text that is too long", ref IsChecked);
                }
            }

            ui.NextMaxWidth(FormWidth);
            ui.Checkbox("Takes clicks in the whole row", ref IsChecked, fillsRow: true);
        }
    }

    private void BuildRadioButtons(Ui ui)
    {
        using (ui.Group("Radio buttons"))
        using (ui.Row(wraps: true, hasSpacing: true))
        {
            foreach (var state in GalleryState.All)
            {
                using (state.OpenNamed(ui))
                {
                    ui.RadioButtons("", ref Choice, Choices);
                }
            }

            foreach (var state in GalleryState.All)
            {
                using (state.OpenNamed(ui))
                {
                    ui.RadioButtons("", ref Choice, Choices, ChoiceIcons);
                }
            }
        }
    }

    private void BuildSwitchers(Ui ui)
    {
        using (ui.Group("Switchers"))
        using (ui.Row(wraps: true, hasSpacing: true))
        {
            foreach (var state in GalleryState.All)
            {
                using (state.OpenNamed(ui))
                {
                    ui.Switcher("", ref Choice, Choices);
                }
            }

            using (OpenNamed(ui, "Longer texts", FormWidth))
            {
                ui.Switcher("", ref Quality, Qualities);
            }
        }
    }

    private void BuildToggleButtons(Ui ui)
    {
        using (ui.Group("Buttons that stay on"))
        using (ui.Row(wraps: true, hasSpacing: true))
        {
            var icon = AppIcons.Icons["RendererWalk"];

            foreach (var state in GalleryState.All)
            {
                using (state.OpenNamed(ui))
                {
                    ui.ToggleButton("On", ref IsOn);
                    state.ApplyTo(ui);
                    ui.ToggleButton("Off", ref IsOff);
                    state.ApplyTo(ui);
                    ui.ToggleButton("Icon that is on", icon, ref IsOn);
                    state.ApplyTo(ui);
                    ui.ToggleButton("Icon that is off", icon, ref IsOff);
                }
            }
        }
    }
}
#endif
