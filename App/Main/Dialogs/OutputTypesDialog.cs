using ValveResourceFormat.UI.Controls;
using ValveResourceFormat.UI.Core;

namespace ValveResourceFormat.App.Main;

/// <summary>Dialog that asks for the format of each type of file in an export. The answer is true, or null after a cancel.</summary>
/// <param name="types">Rows of the dialog, which keep the choices.</param>
internal sealed class OutputTypesDialog(IReadOnlyList<OutputType> types) : Dialog<bool?>("Select output file types…")
{
    /// <summary>Part of the width for the extension, and for the number of files.</summary>
    private const double TextShare = 0.3;

    /// <summary>Part of the width for the dropdown.</summary>
    private const double OutputShare = 1 - 2 * TextShare;

    public override string Introduction => "Select which output types you would like each compiled file to export as.";

    public override void Build(Ui ui)
    {
        using (ui.Row(hasSpacing: true))
        {
            using (ui.Share(TextShare))
            {
                ui.Label("Input");
            }

            using (ui.Share(OutputShare))
            {
                ui.Label("Output");
            }

            using (ui.Share(TextShare))
            {
                ui.Label("Count");
            }
        }

        foreach (var type in types)
        {
            using (ui.Item(type))
            {
                BuildRow(ui, type);
            }
        }
    }

    private static void BuildRow(Ui ui, OutputType type)
    {
        using (ui.Row(hasSpacing: true))
        {
            using (ui.Share(TextShare))
            {
                ui.Label(type.Extension);
            }

            using (ui.Share(OutputShare, type.Extension))
            {
                var selected = type.Selected;

                if (ui.Dropdown(string.Empty, ref selected, type.Items))
                {
                    type.Selected = selected;
                }
            }

            using (ui.Share(TextShare))
            {
                ui.Label(type.CountText);
            }
        }
    }

    public override void BuildButtons(Ui ui)
    {
        if (ui.Button("Continue", isDefault: true))
        {
            Close(true);
        }
    }
}
