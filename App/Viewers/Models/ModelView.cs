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
            BuildFlexControllers(ui);
        }

        ui.CheckTree("Collision", CollisionRows, Viewer.Collision.Checked);
        base.BuildSidebar(ui);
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

    private void BuildFlexControllers(Ui ui)
    {
        using (ui.Group("Flex Controllers"))
        using (ui.PropertyRows())
        {
            foreach (var (controller, value) in Viewer.FlexControllers)
            {
                using (ui.Item(controller))
                using (ui.PropertyRow(controller.Name))
                {
                    ui.SliderWithField("", value, controller.Min, controller.Max);
                }
            }
        }
    }
}
