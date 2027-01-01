using ValveResourceFormat.App.Main;
using ValveResourceFormat.UI.Core;

namespace ValveResourceFormat.App.Viewers;

/// <summary>View with the picture of a <see cref="GLSkyboxViewer"/>.</summary>
/// <param name="tab">Tab that owns the view.</param>
/// <param name="viewer">Viewer that draws the picture, not started yet.</param>
internal sealed class SkyboxView(Tab tab, GLSkyboxViewer viewer) : SceneView<GLSkyboxViewer>(tab, viewer)
{
    protected override void BuildSidebar(Ui ui) => BuildDebug(ui);
}
