using ValveResourceFormat.App.Main;
using ValveResourceFormat.UI.Controls;
using ValveResourceFormat.UI.Core;

namespace ValveResourceFormat.App.Viewers;

/// <summary><see cref="ViewerView"/> of a flat picture, with the zoom at the end of the sidebar.</summary>
/// <param name="tab">Tab that owns the view.</param>
/// <param name="viewer">Viewer that draws the picture, not started yet.</param>
internal abstract class FlatView<TViewer>(Tab tab, TViewer viewer) : ViewerView<TViewer>(tab, viewer)
    where TViewer : GLFlatViewer
{
    protected override void BuildStatus(Ui ui) => ui.Label($"Zoom: {Viewer.Zoom.Value * 100:0.0}% (scroll to change)", wraps: true);
}
