using ValveResourceFormat.App.Files;
using ValveResourceFormat.App.Main;
using ValveResourceFormat.UI.Controls;
using ValveResourceFormat.UI.Core;

namespace ValveResourceFormat.App.FileTypes;

/// <summary>Tree of the files that another file names. A double click or Enter opens one.</summary>
/// <param name="tab">Tab that owns the view.</param>
/// <param name="context">Context to search the files in, which must stay open as long as the view.</param>
/// <param name="references">Rows of the tree.</param>
internal sealed class ReferencesView(Tab tab, VrfGuiContext context, ReferenceTree references) : View(tab)
{
    public override void Build(Ui ui)
    {
        ui.NextIsMain();
        var result = ui.Tree("References", references, isSoft: true);

        if (result is { Action: RowAction.Opened, Item: { } file })
        {
            Open(file.Text);
        }
    }

    private void Open(string path) => Tab.Jobs.Start("Open file", job => Tab.App.OpenReferenceAsync(path, context, Tab, job));
}
