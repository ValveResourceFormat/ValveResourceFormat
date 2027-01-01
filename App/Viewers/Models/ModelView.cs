using System.Threading.Tasks;
using ValveResourceFormat.App.Main;
using ValveResourceFormat.UI.Base;
using ValveResourceFormat.UI.Controls;
using ValveResourceFormat.UI.Core;

namespace ValveResourceFormat.App.Viewers;

/// <summary>View with the picture of a <see cref="GLModelViewer"/>.</summary>
/// <param name="tab">Tab that owns the view.</param>
/// <param name="viewer">Viewer that draws the picture, not started yet.</param>
internal sealed class ModelView(Tab tab, GLModelViewer viewer) : SingleNodeView<GLModelViewer>(tab, viewer)
{
    /// <summary>Rows of the tree, set by <see cref="LoadAsync"/>.</summary>
    private CheckRows CollisionRows = null!;

    public override async Task LoadAsync(Job job)
    {
        await base.LoadAsync(job);

        CollisionRows = new CheckRows(Viewer.Collision.Items, startsFolded: true);
    }

    protected override void BuildSidebar(Ui ui)
    {
        ui.CheckTree("Collision", CollisionRows, Viewer.Collision.Checked);
        base.BuildSidebar(ui);
    }
}
