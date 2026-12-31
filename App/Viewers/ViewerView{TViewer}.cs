using ValveResourceFormat.App.Drawing;
using ValveResourceFormat.App.Main;

namespace ValveResourceFormat.App.Viewers;

/// <summary><see cref="ViewerView"/> whose controls use the values of one type of viewer.</summary>
/// <param name="tab">Tab that owns the view.</param>
/// <param name="viewer">Viewer that draws the picture, not started yet.</param>
internal abstract class ViewerView<TViewer>(Tab tab, TViewer viewer) : ViewerView(tab, viewer)
    where TViewer : GLBaseControl
{
    protected TViewer Viewer { get; } = viewer;
}
