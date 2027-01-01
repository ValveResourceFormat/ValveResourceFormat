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

    /// <summary>Text of all fields with a fixed state.</summary>
    private string StateText = "日本語 👩‍👩‍👧 rock&roll";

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
