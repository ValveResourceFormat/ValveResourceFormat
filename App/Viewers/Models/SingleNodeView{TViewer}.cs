using ValveResourceFormat.App.Main;
using ValveResourceFormat.UI.Controls;
using ValveResourceFormat.UI.Core;

namespace ValveResourceFormat.App.Viewers;

/// <summary><see cref="SceneView{TViewer}"/> of a single object. A derived view builds the groups of the object before the base groups.</summary>
/// <param name="tab">Tab that owns the view.</param>
/// <param name="viewer">Viewer that draws the picture, not started yet.</param>
internal class SingleNodeView<TViewer>(Tab tab, TViewer viewer) : SceneView<TViewer>(tab, viewer)
    where TViewer : GLSingleNodeViewer
{
    protected override void BuildSidebar(Ui ui)
    {
        using (ui.Group("Render"))
        {
            ui.Checkbox("Show Wireframe", Viewer.IsWireframe);
        }

        BuildDisplay(ui);
        BuildDebug(ui);
    }

    /// <summary>Builds the group "Display".</summary>
    /// <param name="ui">Builder of the content.</param>
    /// <param name="hasGrid">Whether to add "Show Grid".</param>
    protected void BuildDisplay(Ui ui, bool hasGrid = true)
    {
        using (ui.Group("Display"))
        {
            ui.Checkbox("Light Background", Viewer.Display.IsBackgroundLight);
            ui.Checkbox("Solid Background", Viewer.Display.IsBackgroundSolid);

            if (hasGrid)
            {
                ui.Checkbox("Show Grid", Viewer.Display.ShowsGrid);
            }
        }
    }
}
