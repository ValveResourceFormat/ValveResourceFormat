using System.Threading.Tasks;
using ValveResourceFormat.App.Main;
using ValveResourceFormat.ResourceTypes.ModelAnimation;
using ValveResourceFormat.UI.Base;
using ValveResourceFormat.UI.Controls;
using ValveResourceFormat.UI.Core;

namespace ValveResourceFormat.App.Viewers;

/// <summary>View with the picture of a <see cref="GLModelViewer"/>.</summary>
/// <param name="tab">Tab that owns the view.</param>
/// <param name="viewer">Viewer that draws the picture, not started yet.</param>
internal sealed class ModelView(Tab tab, GLModelViewer viewer) : SingleNodeView<GLModelViewer>(tab, viewer)
{
    /// <summary>Rows of the lists and trees, set by <see cref="LoadAsync"/>.</summary>
    private CheckRows AttachmentRows = null!;
    private CheckRows MeshGroupRows = null!;
    private CheckRows CollisionRows = null!;

    public override async Task LoadAsync(Job job)
    {
        await base.LoadAsync(job);

        AttachmentRows = new CheckRows(Viewer.Overlays.Attachments);
        MeshGroupRows = new CheckRows(Viewer.Parts.MeshGroups);
        CollisionRows = new CheckRows(Viewer.Collision.Items, startsFolded: true);
    }

    protected override void BuildSidebar(Ui ui)
    {
        if (Viewer is { Animations: { } animations, Playback: { } playback, RootMotion: { } rootMotion })
        {
            using (ui.Group("Animation"))
            {
                BuildAnimation(ui, animations, playback, rootMotion);
            }
        }

        using (ui.Group("Model"))
        {
            BuildOverlays(ui);
            BuildParts(ui);
        }

        if (Viewer.Configs.Names.Length > 0)
        {
            BuildConfigs(ui);
        }

        if (Viewer.FlexControllers.Length > 0)
        {
            using (ui.Group("Flex Controllers"))
            {
                BuildParameters(ui, Viewer.FlexControllers);
            }
        }

        ui.CheckTree("Collision", CollisionRows, Viewer.Collision.Checked);
        base.BuildSidebar(ui);
    }

    private void BuildAnimation(Ui ui, AnimationList animations, AnimationPlayback playback, ModelRootMotion rootMotion)
    {
        var animation = playback.Animation.Value;

        using (ui.Column("Animation:"))
        {
            ui.Dropdown("", Viewer.ChosenAnimation, animations.Texts, animations.Headers);
        }

        if (animation != null)
        {
            using (ui.Column())
            {
                ui.Label($"Frame: {playback.Frame.Value + 1,4} / {animation.FrameCount}", hasEqualDigits: true);
                ui.Label($"Time: {playback.Time.Value:F2} / {animation.Duration:F2}", hasEqualDigits: true);
                ui.Label($"FPS: {animation.Fps:F2}", hasEqualDigits: true);
            }
        }

        var hasRootMotion = animation?.HasMovementData() ?? false;

        // Sequences of a model can lack the mark of an additive one
        var canBeAdditive = animation is SequenceAnimation or { IsAdditive: true };

        using (ui.Disable(animation == null))
        {
            ui.Checkbox("Autoplay", playback.Autoplays);
            ui.Slider("Animation Frame", playback.Frame, 0, animation?.CycleFrames ?? 0, step: 1);
            ui.Slider("Animation Speed", playback.Speed, 0, 1);
        }

        using (ui.Disable(!hasRootMotion))
        {
            ui.Checkbox("Show Root Motion", rootMotion.IsShown);
        }

        using (ui.Disable(!canBeAdditive))
        {
            ui.Checkbox("Additive (over bind pose)", playback.IsAdditive);
        }

        if (Viewer.PoseParameters.Length > 0)
        {
            BuildParameters(ui, Viewer.PoseParameters);
        }
    }

    private void BuildOverlays(Ui ui)
    {
        var overlays = Viewer.Overlays;

        if (overlays.HasBones)
        {
            ui.Checkbox("Show skeleton", overlays.ShowsBones);
        }

        if (overlays.HasAttachments)
        {
            ui.Checkbox("Show attachments", overlays.ShowsAttachments);

            using (ui.Hide(!overlays.ShowsAttachments.Value))
            {
                ui.CheckList("Attachments", AttachmentRows, overlays.CheckedAttachments);
            }
        }

        if (overlays.HasParticles)
        {
            ui.Checkbox("Show particles", overlays.ShowsParticles);
        }

        if (overlays.HitboxSets.Count > 0)
        {
            using (ui.Column("Hitbox Set:"))
            {
                ui.Dropdown("", overlays.HitboxSet, overlays.HitboxSets);
            }
        }
    }

    private void BuildParts(Ui ui)
    {
        var parts = Viewer.Parts;

        if (parts.Levels.Count > 0)
        {
            using (ui.Column("Level of Detail:"))
            {
                ui.Dropdown("", parts.Level, parts.Levels);
            }
        }

        foreach (var group in parts.BodyGroups)
        {
            using (ui.Item(group))
            using (ui.Column(group.Title))
            {
                ui.Dropdown("", group.Chosen, group.Choices);
            }
        }

        ui.CheckList("Mesh Group", MeshGroupRows, parts.ActiveMeshGroups);

        if (parts.Skins.Length > 0)
        {
            using (ui.Column("Material Group:"))
            {
                ui.Dropdown("", parts.Skin, parts.Skins);
            }
        }
    }

    private void BuildConfigs(Ui ui)
    {
        var configs = Viewer.Configs;
        var state = configs.State.Value;

        using (ui.Group("Model Config"))
        {
            using (ui.Column("Config:"))
            {
                var config = state.Config;

                if (ui.Dropdown("", ref config, configs.Names))
                {
                    configs.ChooseConfig(config);
                }
            }

            using (ui.Disable(!state.CanReroll))
            {
                if (ui.Button("Reroll"))
                {
                    configs.Reroll();
                }
            }

            foreach (var pick in state.Picks)
            {
                using (ui.Item(pick.Element.StateKey))
                using (ui.Column(pick.Title))
                {
                    var chosen = pick.Chosen;

                    if (ui.Dropdown("", ref chosen, pick.Items))
                    {
                        configs.Choose(pick, chosen);
                    }
                }
            }
        }
    }

    private static void BuildParameters(Ui ui, ModelParameter[] parameters)
    {
        using (ui.PropertyRows())
        {
            foreach (var parameter in parameters)
            {
                using (ui.Item(parameter))
                using (ui.PropertyRow(parameter.Name))
                {
                    ui.SliderWithField("", parameter.Value, parameter.Min, parameter.Max);
                }
            }
        }
    }
}
