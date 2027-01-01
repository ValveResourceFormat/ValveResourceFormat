#if DEBUG
using ValveResourceFormat.App.Main;
using ValveResourceFormat.UI.Controls;
using ValveResourceFormat.UI.Core;

namespace ValveResourceFormat.App.Shell;

/// <summary>Text fields.</summary>
internal sealed class GalleryTextFields(Tab tab) : GalleryPage(tab, "Text fields")
{
    /// <summary>Text of the field that submits.</summary>
    private string Text = "";

    private static readonly string[] Folders = ["pak01_dir.vpk", "materials", "de_inferno", "brick"];

    /// <summary>Text of all fields with a fixed state.</summary>
    private string StateText = "日本語 👩‍👩‍👧 rock&roll";

    /// <summary>Whether the options beside a text are on.</summary>
    private bool IsOn = true;

    private string LongText = "materials/de_inferno/brick/inferno_brick_01.vmat_c";

    /// <summary>Number of times that Enter submitted the first field.</summary>
    private int Submits;

    protected override void Build(Ui ui)
    {
        using (ui.Group("Field that submits"))
        {
            ui.NextMaxWidth(FormWidth);

            using (ui.Row(hasSpacing: true))
            {
                ui.TextField("Text", ref Text, out var isSubmitted, placeholder: "Type here, Enter submits");

                if (isSubmitted)
                {
                    Submits++;
                }

                if (ui.Button("Clear"))
                {
                    Text = "";
                }
            }

            ui.Label($"{Text.Length} characters, submitted {Submits} times");
        }

        using (ui.Group("States"))
        using (ui.Row(wraps: true, hasSpacing: true))
        {
            BuildStates(ui);
        }

        using (ui.Group("Buttons inside of a field"))
        {
            BuildFieldFrames(ui);
            ui.NextMaxWidth(FormWidth);

            using (ui.Column())
            {
                ui.FieldError("Error of the text above, which goes on in the next line when the column is too narrow");
            }
        }

        using (ui.Group("Path with folders"))
        {
            ui.PathField("Path", Folders, "materials/de_inferno/brick/");
            ui.PathField("Path of results", Folders, "materials/de_inferno/brick/", lead: "12 results in", crossName: "Search everywhere");
            ui.NextMaxWidth(GalleryState.Width);
            ui.PathField("Short path", Folders, "materials/de_inferno/brick/");
            GalleryState.Focused.ApplyTo(ui);
            ui.PathField("Focused path", Folders, "materials/de_inferno/brick/");
        }
    }

    private void BuildFieldFrames(Ui ui)
    {
        using (ui.Row(wraps: true, hasSpacing: true))
        {
            foreach (var state in GalleryState.All)
            {
                using (state.OpenNamed(ui))
                using (ui.FieldFrame())
                {
                    BuildFieldFrame(ui);
                }
            }

            using (OpenNamed(ui, "Narrow", GalleryState.NarrowWidth * 2))
            using (ui.FieldFrame())
            {
                BuildFieldFrame(ui);
            }
        }
    }

    private void BuildFieldFrame(Ui ui)
    {
        ui.TextField("", ref LongText);
        ui.NextHideOrder(1);
        ui.FieldToggle("Match case", "Aa", ref IsOn);
        ui.FieldCross("Empty the text");
    }

    private void BuildStates(Ui ui)
    {
        foreach (var state in GalleryState.All)
        {
            using (state.OpenNamed(ui))
            {
                ui.TextField("", ref StateText);
            }
        }

        using (OpenNamed(ui, "Selected"))
        {
            ui.NextLooks(new ControlLook(ControlState.Normal, HasFocusRing: true, HasSelection: true));
            ui.TextField("", ref StateText);
        }

        using (OpenNamed(ui, "Long text"))
        {
            ui.TextField("", ref LongText);
        }

        using (OpenNamed(ui, "Narrow", GalleryState.NarrowWidth))
        {
            ui.TextField("", ref LongText);
        }
    }
}
#endif
