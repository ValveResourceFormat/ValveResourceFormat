using ValveResourceFormat.UI.Controls;
using ValveResourceFormat.UI.Core;

namespace ValveResourceFormat.App.Main;

/// <summary>Dialog that shows a text until the user closes it.</summary>
internal sealed class MessageDialog(MessageIcon icon, string title, string message) : MessageDialog<bool?>(icon, title, message)
{
    public override void BuildButtons(Ui ui)
    {
        if (ui.Button("OK", isDefault: true))
        {
            Close(true);
        }
    }
}
