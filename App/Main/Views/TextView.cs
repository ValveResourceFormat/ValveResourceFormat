using ValveResourceFormat.App.Configuration;
using ValveResourceFormat.UI.Controls;
using ValveResourceFormat.UI.Core;
using ValveResourceFormat.UI.Text;

namespace ValveResourceFormat.App.Main;

/// <summary>View that shows a text in the whole tab.</summary>
/// <param name="tab">Tab that owns the view.</param>
/// <param name="document">Text to show.</param>
internal sealed class TextView(Tab tab, TextDocument document) : View(tab)
{
    public override void Build(Ui ui)
    {
        ui.NextIsMain();
        ui.TextViewer("Text", document, Settings.Config.TextViewerFontSize);
    }
}
