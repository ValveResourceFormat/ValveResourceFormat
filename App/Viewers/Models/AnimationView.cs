using ValveResourceFormat.App.Main;
using ValveResourceFormat.UI.Controls;
using ValveResourceFormat.UI.Core;

namespace ValveResourceFormat.App.Viewers;

/// <summary>View with the picture of a <see cref="GLAnimationViewer"/>. The sidebar of a skeleton has no controls.</summary>
/// <param name="tab">Tab that owns the view.</param>
/// <param name="viewer">Viewer that draws the picture, not started yet.</param>
internal sealed class AnimationView(Tab tab, GLAnimationViewer viewer) : SceneView<GLAnimationViewer>(tab, viewer)
{
    protected override void BuildSidebar(Ui ui)
    {
        if (Viewer is not { Playback: { } playback, RootMotion: { } rootMotion })
        {
            return;
        }

        using (ui.Group("Animation"))
        {
            AnimationControls.Build(ui, playback, rootMotion);
        }

        if (Viewer.SkeletonNames.Length > 1)
        {
            ui.SidebarGap();

            using (ui.Column("Secondary:"))
            {
                ui.Dropdown("", Viewer.ChosenClip, Viewer.SkeletonNames);
            }
        }
    }

    /// <summary>Builds nothing, because lines have no render modes.</summary>
    protected override void BuildRightButtons(Ui ui)
    {
    }
}
