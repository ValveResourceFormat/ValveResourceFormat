using ValveResourceFormat.App.Files;
using ValveResourceFormat.UI.Controls;
using ValveResourceFormat.UI.Core;
using ValveResourceFormat.UI.Drawing;

namespace ValveResourceFormat.App.Main;

/// <summary>Dialog that only shows a text. The derived class builds the buttons, each of which gives an answer.</summary>
/// <typeparam name="T">Type of the answer, which is null after a cancel. A value type has to be nullable.</typeparam>
/// <param name="icon">Icon beside the text.</param>
/// <param name="title">Text in the title of the dialog.</param>
/// <param name="message">Text of the dialog, which can have line breaks.</param>
internal abstract class MessageDialog<T>(MessageIcon icon, string title, string message) : Dialog<T>(title)
{
    /// <summary>Width and height of the icon in pixels at 100% scale.</summary>
    private const int IconSize = 32;

    private readonly Icon Icon = AppIcons.Icons[$"Dialog{icon}"];

    public override string Message => message;

    public override void Build(Ui ui)
    {
        if (ui.Shortcut(new(Key.C, Ctrl: true)))
        {
            ui.Copy($"{Title}{Environment.NewLine}{message}");
        }

        // Without spacing, which would center the icon beside a long text
        using (ui.Row())
        {
            ui.Icon(Icon, IconSize);

            using (ui.Column(hasSpacing: true))
            {
                ui.Label(message, wraps: true);
            }
        }
    }
}
