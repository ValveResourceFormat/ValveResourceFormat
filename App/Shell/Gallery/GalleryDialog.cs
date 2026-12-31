#if DEBUG
using System.Globalization;
using ValveResourceFormat.UI.Controls;
using ValveResourceFormat.UI.Core;

namespace ValveResourceFormat.App.Shell;

/// <summary>Dialog of the <see cref="GalleryView"/> that asks for a text.</summary>
/// <param name="lines">Number of lines above the field, to try a dialog that is higher than the window.</param>
internal sealed class GalleryDialog(int lines) : Dialog<string>("Dialog")
{
    private string Text = "Text";

    public override void Build(Ui ui)
    {
        for (var i = 0; i < lines; i++)
        {
            using (ui.Item(i.ToString(CultureInfo.InvariantCulture)))
            {
                ui.Label($"Line {i + 1}");
            }
        }

        using (ui.Row("Name:"))
        {
            ui.TextField("", ref Text);
        }
    }

    public override void BuildButtons(Ui ui)
    {
        if (ui.Button("OK", isDefault: true))
        {
            Close(Text);
        }

        if (ui.Button("Cancel"))
        {
            Cancel();
        }
    }
}
#endif
