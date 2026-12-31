using ValveResourceFormat.UI.Controls;
using ValveResourceFormat.UI.Core;

namespace ValveResourceFormat.App.Main;

/// <summary>View that shows a message and the path of the file, in place of the content.</summary>
/// <param name="tab">Tab that owns the view.</param>
/// <param name="message">Text for the user.</param>
internal sealed class MessageView(Tab tab, string message) : View(tab)
{
    public override void Build(Ui ui)
    {
        using (ui.Scroll("Message", isCentered: true))
        {
            ui.NextMaxWidth(ErrorPage.LargestWidth);

            // The outer column has the space around the page
            using (ui.Column(hasLargeSpacing: true))
            using (ui.Column())
            {
                ui.Label(message, wraps: true);
                ui.Label(Tab.Path, wraps: true, isSoft: true);
            }
        }
    }
}
