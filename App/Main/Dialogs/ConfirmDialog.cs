using ValveResourceFormat.UI.Controls;
using ValveResourceFormat.UI.Core;

namespace ValveResourceFormat.App.Main;

/// <summary>Dialog that asks whether to do something. The answer is true, or null after "Cancel".</summary>
/// <param name="icon">Icon beside the text.</param>
/// <param name="title">Text in the title of the dialog.</param>
/// <param name="message">Text of the dialog, which can have line breaks.</param>
/// <param name="action">Text of the button that agrees, such as "Replace".</param>
/// <param name="isDestructive">Whether the action destroys something, so that Enter presses "Cancel".</param>
internal sealed class ConfirmDialog(MessageIcon icon, string title, string message, string action, bool isDestructive)
    : MessageDialog<bool?>(icon, title, message)
{
    public override void BuildButtons(Ui ui)
    {
        if (ui.Button(action, isDefault: !isDestructive))
        {
            Close(true);
        }

        if (ui.Button("Cancel", isDefault: isDestructive))
        {
            Cancel();
        }
    }
}
