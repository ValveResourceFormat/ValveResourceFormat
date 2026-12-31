using ValveResourceFormat.App.Main;

namespace ValveResourceFormat.App.Viewers;

/// <summary>View with the picture of a <see cref="GLWorldViewer"/>.</summary>
/// <param name="tab">Tab that owns the view.</param>
/// <param name="viewer">Viewer that draws the picture, not started yet.</param>
internal sealed class WorldView(Tab tab, GLWorldViewer viewer) : ViewerView<GLWorldViewer>(tab, viewer)
{
    protected override bool HasSidebar => false;
}
