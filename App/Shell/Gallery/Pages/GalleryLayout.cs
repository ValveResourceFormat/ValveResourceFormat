#if DEBUG
using ValveResourceFormat.App.Files;
using ValveResourceFormat.App.Main;
using ValveResourceFormat.UI.Controls;
using ValveResourceFormat.UI.Core;

namespace ValveResourceFormat.App.Shell;

/// <summary>Containers that arrange other controls.</summary>
internal sealed class GalleryLayout(Tab tab) : GalleryPage(tab, "Layout")
{
    private string Name = "";
    private string LongerName = "";
    private bool IsChecked = true;

    /// <summary>Width of the left side of the split in pixels at 100% scale.</summary>
    private float SideWidth = 120;

    /// <summary>Width of the right side of the other split in pixels at 100% scale.</summary>
    private float RightWidth = 120;

    /// <summary>Part of the width that the left half takes, from 0 to 1.</summary>
    private double LeftShare = 0.5;

    /// <summary>Part of the height that the upper panel takes, from 0 to 1.</summary>
    private double UpperShare = 0.5;

    private readonly PageSections Sections = new(
        ["First", "Second", "Third"],
        [AppIcons.Icons["SettingsGeneral"], AppIcons.Icons["SettingsViews"], AppIcons.Icons["SettingsAbout"]]);

    private static readonly string[] Choices = ["First", "Second"];
    private int Choice;

    protected override void Build(Ui ui)
    {
        BuildRows(ui);
        BuildForm(ui);
        BuildGroups(ui);
        BuildSections(ui);
        BuildBars(ui);
        BuildSplit(ui);
        BuildRightSplit(ui);
        BuildNestedSplit(ui);
        BuildPanelHeading(ui);
    }

    private static void BuildRows(Ui ui)
    {
        using (ui.Group("Rows"))
        {
            using (ui.Row(wraps: true, hasSpacing: true))
            {
                ui.Button("This");
                ui.Button("row");
                ui.Button("wraps");
                ui.Button("when");
                ui.Button("narrow");
            }

            using (ui.Row(hasSpacing: true))
            {
                ui.Label("Start of the row");
                ui.Space();
                ui.Button("End");
            }

            using (ui.Row(hasSpacing: true))
            {
                using (ui.Share(0.25))
                {
                    ui.Label("A quarter");
                }

                using (ui.Share(0.75))
                {
                    ui.Label("Three quarters of the row");
                }
            }
        }
    }

    private void BuildForm(Ui ui)
    {
        using (ui.Group("Form"))
        {
            ui.NextMaxWidth(FormWidth);

            using (ui.Form())
            {
                using (ui.Row("Name:"))
                {
                    ui.TextField("", ref Name);
                }

                using (ui.Row("Longer name:"))
                {
                    ui.TextField("", ref LongerName);
                    ui.Button("Browse");
                }

                using (ui.FieldRow())
                {
                    ui.Checkbox("Row as high as one with a field", ref IsChecked);
                }
            }
        }
    }

    private void BuildGroups(Ui ui)
    {
        using (ui.Group("Groups"))
        {
            foreach (var state in GalleryState.All)
            {
                ui.NextMaxWidth(FormWidth);

                using (state.Open(ui))
                using (ui.Group(state.Name))
                {
                    ui.Checkbox("Inside", ref IsChecked);
                }
            }

            ui.NextMaxWidth(GalleryState.Width);

            using (ui.Group("Title that is too long for the group"))
            {
                ui.Checkbox("Inside", ref IsChecked);
            }
        }

        using (ui.Group("Section of a page with short texts"))
        using (ui.Section("Heading"))
        {
            ui.Label("Texts and controls that belong together", wraps: true);
        }
    }

    private void BuildSections(Ui ui)
    {
        using (ui.Group("Page with sections of settings"))
        using (ui.Area(ListHeight))
        using (ui.SectionPage("Sections of settings", Sections))
        {
            using (ui.PageSection(Sections, 0))
            {
                using (ui.SettingRow("Switcher", SettingKind.Buttons))
                {
                    ui.Switcher("", ref Choice, Choices);
                }

                foreach (var state in GalleryState.All)
                {
                    using (state.Open(ui))
                    {
                        ui.SettingCheckbox(state.Name, ref IsChecked);
                    }
                }
            }

            using (ui.PageSection(Sections, 1))
            {
                using (ui.SettingRow("Button", SettingKind.Buttons))
                {
                    ui.Button("Button");
                }

                using (ui.SettingRow("Text", SettingKind.Text))
                {
                    ui.Label("Text at the right end, which goes on in another line when the page is too narrow for it", wraps: true, alignment: Alignment.End);
                }
            }

            using (ui.PageSection(Sections, 2))
            using (ui.SettingBlock())
            {
                ui.Label("The last section is too short to reach the top", wraps: true);
            }
        }
    }

    private void BuildBars(Ui ui)
    {
        using (ui.Group("Bars beside a list"))
        using (ui.Area(ListHeight))
        {
            using (ui.Bar("Upper bar"))
            {
                ui.TextField("Filter", ref Name, placeholder: "Filter");
            }

            ui.Placeholder("List");

            using (ui.Bar("Lower bar", isBelowList: true))
            {
                ui.Label("Summary of the list");
            }
        }
    }

    private void BuildSplit(Ui ui)
    {
        using (ui.Group("Split"))
        using (ui.Area(ListHeight))
        using (ui.Split())
        {
            using (ui.Panel("Left side", ref SideWidth))
            {
                ui.Placeholder("Left side");
            }

            using (ui.SplitRest(isSoft: true))
            {
                ui.Placeholder("Rest");
            }
        }
    }

    private void BuildRightSplit(Ui ui)
    {
        using (ui.Group("Split with a sidebar at the right"))
        using (ui.Area(ListHeight))
        using (ui.Split(panelSide: PanelSide.Right))
        {
            using (ui.Panel("Right side", ref RightWidth))
            {
                ui.SidebarTitle(AppIcons.ForExtension("vmdl_c"), "file_with_a_name_that_is_cut.vmdl_c");

                using (ui.Scroll("Right side"))
                using (ui.Sidebar())
                {
                    ui.Button("Button");
                }
            }

            using (ui.SplitRest(isSoft: true))
            {
                ui.Placeholder("Rest");
            }
        }
    }

    private void BuildNestedSplit(Ui ui)
    {
        using (ui.Group("Split with another split inside"))
        using (ui.Area(ListHeight))
        using (ui.Split())
        {
            using (ui.PanelWithShare("Left half", ref LeftShare))
            using (ui.Split(panelSide: PanelSide.Top))
            {
                using (ui.PanelWithShare("Upper panel", ref UpperShare))
                {
                    ui.Placeholder("Upper panel");
                }

                using (ui.SplitRest(isSoft: true))
                {
                    ui.Placeholder("Lower rest");
                }
            }

            using (ui.SplitRest(isSoft: true))
            {
                ui.Placeholder("Right half");
            }
        }
    }

    private static void BuildPanelHeading(Ui ui)
    {
        using (ui.Group("Heading of a panel that closes"))
        {
            ui.PanelHeading("Panel", "Heading that is cut before the button once the panel is too narrow");
        }
    }
}
#endif
