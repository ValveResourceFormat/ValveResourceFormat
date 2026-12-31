#if DEBUG
using System.Linq;
using ValveResourceFormat.App.Drawing;
using ValveResourceFormat.UI.Controls;
using ValveResourceFormat.UI.Core;

namespace ValveResourceFormat.App.Shell;

/// <summary>Groups, check boxes, dropdowns and lists of paths in the <see cref="Gallery"/>.</summary>
internal static class GalleryChoices
{
    private static readonly string[] Sizes = ["Tiny", "Small", "Medium", "Large", "Very large", "Huge"];
    private static readonly string[] Animations = [.. Enumerable.Range(1, 200).Select(static number => $"animation_{number:000}")];
    private static readonly string[] Paths = ["materials/de_inferno/brick/inferno_brick_01.vmat_c", "日本語", "rock&roll", ""];

    private static bool IsChecked = true;
    private static bool IsEmpty;
    private static int Size = 2;
    private static int Animation = 100;
    private static int Path;
    private static int Mode = 2;

    private static int NothingChosen = -1;
    private static int WithoutItems = -1;

    private static readonly string[] SearchPaths = [.. Enumerable.Range(1, 9).Select(static number => $@"D:\Steam\steamapps\common\Game with a long name {number}\game\csgo\pak01_dir.vpk")];
    private static readonly TextRows SelectedPaths = new(SearchPaths) { SelectedText = SearchPaths[1] };
    private static readonly TextRows FocusedPaths = new(SearchPaths);
    private static readonly TextRows NoPaths = new([]);

    public static void Build(Ui ui)
    {
        using (ui.Column(hasSpacing: true))
        {
            BuildCheckboxes(ui);
            BuildDropdowns(ui);
            BuildPathLists(ui);
            BuildGroups(ui);
        }
    }

    private static void BuildGroups(Ui ui)
    {
        ui.NextLooks(new ControlLook(ControlState.Hovered));

        using (ui.Group("Hovered group"))
        {
            ui.Checkbox("Inside", ref IsChecked);
        }

        ui.NextLooks(new ControlLook(ControlState.Normal, HasFocusRing: true));

        using (ui.Group("Focused group"))
        {
            ui.Checkbox("Inside", ref IsChecked);
        }

        using (ui.Disable(true))
        using (ui.Group("Disabled group"))
        {
            ui.Checkbox("Inside", ref IsChecked);
        }
    }

    private static void BuildPathLists(Ui ui)
    {
        using (ui.Group("Lists of paths"))
        {
            ui.NextMaxWidth(300);
            ui.PathList("Selected", SelectedPaths);
            ui.NextMaxWidth(300);
            ui.NextLooks(new ControlLook(ControlState.Normal, HasFocusRing: true));
            ui.PathList("Nothing selected and focused", FocusedPaths);
            ui.NextMaxWidth(300);
            ui.PathList("Without paths", NoPaths);
        }
    }

    private static void BuildCheckboxes(Ui ui)
    {
        using (ui.Group("Check boxes"))
        {
            ui.Checkbox("Checked", ref IsChecked);
            ui.Checkbox("Empty", ref IsEmpty);

            ui.NextLooks(new ControlLook(ControlState.Hovered));
            ui.Checkbox("Checked and hovered", ref IsChecked);
            ui.NextLooks(new ControlLook(ControlState.Hovered));
            ui.Checkbox("Empty and hovered", ref IsEmpty);
            ui.NextLooks(new ControlLook(ControlState.Normal, HasFocusRing: true));
            ui.Checkbox("Checked and focused", ref IsChecked);
            ui.NextLooks(new ControlLook(ControlState.Normal, HasFocusRing: true));
            ui.Checkbox("Empty and focused", ref IsEmpty);

            using (ui.Disable(true))
            {
                ui.Checkbox("Checked and disabled", ref IsChecked);
                ui.Checkbox("Empty and disabled", ref IsEmpty);
            }
        }
    }

    private static void BuildDropdowns(Ui ui)
    {
        using (ui.Group("Dropdowns with a title that is too long for the width of the group"))
        using (ui.Form())
        {
            using (ui.Row("Size:"))
            {
                ui.Dropdown("", ref Size, Sizes);
            }

            using (ui.Row("Animation:"))
            {
                ui.Dropdown("", ref Animation, Animations);
            }

            using (ui.Row("With headers:"))
            {
                ui.Dropdown("", ref Mode, ColorViewer.Modes, ColorViewer.ModeHeaders);
            }

            using (ui.Row("Long item:"))
            {
                ui.NextMaxWidth(100);
                ui.Dropdown("", ref Path, Paths);
            }

            using (ui.Row("Hovered:"))
            {
                ui.NextLooks(new ControlLook(ControlState.Hovered));
                ui.Dropdown("", ref Size, Sizes);
            }

            using (ui.Row("Focused:"))
            {
                ui.NextLooks(new ControlLook(ControlState.Normal, HasFocusRing: true));
                ui.Dropdown("", ref Size, Sizes);
            }

            using (ui.Row("Disabled:"))
            using (ui.Disable(true))
            {
                ui.Dropdown("", ref Size, Sizes);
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
    }
}
#endif
