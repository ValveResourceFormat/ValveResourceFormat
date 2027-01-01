using ValveResourceFormat.UI.Controls;
using ValveResourceFormat.UI.Core;

namespace ValveResourceFormat.App.Main;

/// <summary>Dialog that asks for a name, such as the one of a new folder. The answer can be empty, and is null after a cancel.</summary>
/// <param name="title">Text in the title of the dialog, and above the field.</param>
/// <param name="action">Text of the button that agrees, such as "Create".</param>
/// <param name="text">Text of the field at the start, which is selected.</param>
internal sealed class PromptForm(string title, string action, string text = "") : Dialog<string>(title)
{
    /// <summary>Width of the field in em, which shows most names of files as a whole.</summary>
    private const int FieldWidth = 28;

    private readonly string FieldName = $"{title}:";

    private string Text = text;

    public override void Build(Ui ui)
    {
        using (ui.Column(FieldName))
        {
            ui.TextField(string.Empty, ref Text, usualWidth: FieldWidth);
        }
    }

    public override void BuildButtons(Ui ui)
    {
        if (ui.Button("Cancel"))
        {
            Cancel();
        }

        if (ui.Button(action, isDefault: true))
        {
            Close(Text);
        }
    }
}
