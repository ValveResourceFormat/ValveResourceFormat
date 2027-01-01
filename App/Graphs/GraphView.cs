using ValveResourceFormat.App.Main;
using ValveResourceFormat.App.Viewers;
using ValveResourceFormat.UI.Controls;
using ValveResourceFormat.UI.Core;

namespace ValveResourceFormat.App.Graphs;

/// <summary>View with the picture of a <see cref="GLGraphViewer"/>.</summary>
/// <param name="tab">Tab that owns the view.</param>
/// <param name="viewer">Viewer that draws the picture, not started yet.</param>
internal sealed class GraphView(Tab tab, GLGraphViewer viewer) : ViewerView<GLGraphViewer>(tab, viewer)
{
    protected override bool HasShaders => false;

    protected override void BuildOverlay(Ui ui)
    {
        if (Viewer.HasNothingToShow.Value)
        {
            ui.Placeholder("Nothing to show");
        }
    }
}
