using ValveResourceFormat.UI.Controls;
using ValveResourceFormat.UI.Core;

namespace ValveResourceFormat.App.Main;

/// <summary>Dialog that asks for one of two actions. The answer is true for the first, false for the second, and null after "Cancel".</summary>
/// <param name="icon">Icon beside the text.</param>
/// <param name="title">Text in the title of the dialog.</param>
/// <param name="heading">Large first line, or null for none.</param>
/// <param name="message">Text of the dialog, which can have line breaks.</param>
/// <param name="first">Text of the first button.</param>
/// <param name="second">Text of the second button.</param>
/// <param name="isFirstDefault">Whether Enter presses the first button and not the second. The default must not destroy anything.</param>
internal sealed class ChoiceDialog(MessageIcon icon, string title, string? heading, string message, string first, string second, bool isFirstDefault)
    : MessageDialog<bool?>(icon, title, message)
{
    protected override string? Heading => heading;

    public override void BuildButtons(Ui ui)
    {
        if (ui.Button(first, isDefault: isFirstDefault))
        {
            Close(true);
        }

        if (ui.Button(second, isDefault: !isFirstDefault))
        {
            Close(false);
        }

        if (ui.Button("Cancel"))
        {
            Cancel();
        }
    }
}
