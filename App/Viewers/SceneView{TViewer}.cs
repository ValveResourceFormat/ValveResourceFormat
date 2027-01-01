using System.Threading.Tasks;
using ValveResourceFormat.App.Files;
using ValveResourceFormat.App.Main;
using ValveResourceFormat.UI.Base;
using ValveResourceFormat.UI.Controls;
using ValveResourceFormat.UI.Core;

namespace ValveResourceFormat.App.Viewers;

/// <summary><see cref="ViewerView"/> of a 3D scene, with the render modes and the move speed.</summary>
/// <param name="tab">Tab that owns the view.</param>
/// <param name="viewer">Viewer that draws the picture, not started yet.</param>
internal abstract class SceneView<TViewer>(Tab tab, TViewer viewer) : ViewerView<TViewer>(tab, viewer)
    where TViewer : GLSceneViewer
{
    private static readonly KeyHint[] Hints =
    [
        new("Z", "Mouselook", AppIcons.Icons["Keys.Z"]),
        new("Alt", "Orbit", AppIcons.Icons["Keys.Alt"]),
        new("Shift", "Pan", AppIcons.Icons["Keys.Shift"]),
        new("Ctrl", "Adjust sun", AppIcons.Icons["Keys.Ctrl"]),
        new("F11", "Fullscreen", AppIcons.Icons["Keys.F11"]),
        new("Ctrl+C", "Screenshot", AppIcons.Icons["Keys.Ctrl"], AppIcons.Icons["Keys.C"]),
    ];

    public override KeyHint[] KeyHints => Hints;

    public override IValue<bool>? IsMuted => Viewer is { HasSound: true, Error: null } ? Viewer.IsMuted : null;

    public override async Task LoadAsync(Job job)
    {
        await base.LoadAsync(job);

        Viewer.Selection?.FileOpened += OpenFile;
    }

    private void OpenFile(FileToOpen file)
        => Tab.Jobs.Start("Open file", job => Tab.App.OpenNamedFileAsync(file.Path, Tab.Context!, Tab, job, file.Start));

    protected override void BuildRightButtons(Ui ui)
    {
        var current = Viewer.RenderModes.Current;
        var modes = Viewer.RenderModes.Available.Value;
        var index = modes.IndexOf(current.Value);

        if (ui.Dropdown("Render mode", ref index, modes.Names, modes.Headers))
        {
            current.Set(modes.Names[index]);
        }
    }

    /// <summary>Builds the group "Debug".</summary>
    /// <param name="ui">Builder of the content.</param>
    /// <param name="hasTools">Whether to add "Show Tools", for views without that button over the picture.</param>
    /// <param name="hasOccludedBounds">Whether to add "Show Occluded Bounds".</param>
    protected void BuildDebug(Ui ui, bool hasTools = true, bool hasOccludedBounds = false)
    {
        var debug = Viewer.SceneDebug;

        using (ui.Group("Debug"))
        {
            ui.Checkbox("Lock Cull Frustum", debug.LocksCulling);

            if (hasTools)
            {
                ui.Checkbox("Show Tools", Viewer.Layers.ShowTools);
            }

            if (debug.HasLightProbes)
            {
                using (ui.Column("Light Probe Grid:"))
                {
                    ui.Dropdown("", debug.LightProbeGrid, SceneDebug.LightProbeGrids);
                }

                using (ui.Column("Light Probe Grid Surface:"))
                {
                    ui.Dropdown("", debug.LightProbeSurface, SceneDebug.LightProbeSurfaces);
                }
            }

            if (debug.HasCubemaps)
            {
                using (ui.Hide(Viewer.RenderModes.Current.Value != RenderModeList.Cubemaps))
                using (ui.Column("Cubemap Debug Colors:"))
                {
                    ui.Dropdown("", debug.CubemapColors, SceneDebug.CubemapColorModes);
                }
            }

            if (hasOccludedBounds)
            {
                ui.Checkbox("Show Occluded Bounds", debug.ShowsOccludedBounds);
            }

            if (debug.HasVisibility)
            {
                ui.Checkbox("Show Vis Debug", debug.ShowsVisibility);
            }

            if (debug.HasPhysics)
            {
                ui.Checkbox("Debug Physics Traces", debug.ShowsPhysicsTraces);
            }

            ui.Checkbox("Debug Sound Sources", debug.ShowsSounds);
            ui.Checkbox("Disable threaded sim", debug.IsSimulationSerial);

            using (ui.Column("Debug Performance:"))
            {
                ui.Dropdown("", Viewer.PerformanceTexts.Page, PerformanceTexts.Pages);
            }
        }
    }

    protected override void BuildStatus(Ui ui)
    {
        var (isOrbiting, value) = Viewer.MoveStatus.Value;

        if (isOrbiting)
        {
            ui.Label($"Orbit distance: {value:0.0} (scroll to change)", wraps: true);
        }
        else
        {
            ui.Label($"Move speed: {value:0} u/s (scroll to change)", wraps: true);
        }
    }
}
