using System.Collections.Immutable;
using System.Diagnostics;
using ValveResourceFormat.App.Drawing;
using ValveResourceFormat.Renderer;
using ValveResourceFormat.Renderer.SceneNodes;
using ValveResourceFormat.UI.Controls;

namespace ValveResourceFormat.App.Viewers;

/// <summary>Skeleton, attachment points, hitboxes and particles over a model. All methods are for the viewer thread.</summary>
internal sealed class ModelOverlays
{
    private SkeletonSceneNode? Skeleton;
    private HitboxSetSceneNode? Hitboxes;
    private List<ParticleSceneNode> Particles = [];

    /// <summary>Skeleton and hitboxes, which draw the pose of the model at their own transform.</summary>
    public SceneNode[] PosedNodes => Hitboxes == null ? [Skeleton!] : [Skeleton!, Hitboxes];

    /// <summary>Names of the checked attachment points, published as <see cref="CheckedAttachments"/>.</summary>
    private ImmutableHashSet<string> AttachmentNames = [];

    /// <summary>Index in <see cref="HitboxSets"/>, published as <see cref="HitboxSet"/>.</summary>
    private int HitboxSetIndex;

    /// <summary>Whether the model has bones. Set by the load.</summary>
    public bool HasBones { get; private set; }

    public ViewerValue<bool> ShowsBones { get; }

    /// <summary>Whether the model has attachment points. Set by the load.</summary>
    public bool HasAttachments { get; private set; }

    public ViewerValue<bool> ShowsAttachments { get; }

    /// <summary>Names of the attachment points, set by the load.</summary>
    public CheckItems Attachments { get; private set; } = new([]);

    /// <summary>Attachment points that <see cref="ShowsAttachments"/> shows.</summary>
    public ViewerValue<ImmutableHashSet<string>> CheckedAttachments { get; }

    /// <summary>Whether the model has particles of its own that could be loaded. Set by the load.</summary>
    public bool HasParticles => Particles.Count > 0;

    public ViewerValue<bool> ShowsParticles { get; }

    /// <summary>Names of the hitbox sets after an empty one for none, or empty for a model without hitboxes. Set by the load.</summary>
    public IReadOnlyList<string> HitboxSets { get; private set; } = [];

    /// <summary>Index of the shown set in <see cref="HitboxSets"/>.</summary>
    public ViewerValue<int> HitboxSet { get; }

    /// <param name="values">Values of the viewer.</param>
    public ModelOverlays(ViewerValues values)
    {
        ShowsBones = values.Add(() => Skeleton is { ShowBones: true }, isOn => Skeleton!.ShowBones = isOn);
        ShowsAttachments = values.Add(() => Skeleton is { ShowAttachments: true }, isOn => Skeleton!.ShowAttachments = isOn);
        CheckedAttachments = values.Add(() => AttachmentNames, SelectAttachments);
        ShowsParticles = values.Add(() => Particles is [{ Visible: true }, ..], ShowParticles);
        HitboxSet = values.Add(() => HitboxSetIndex, ShowHitboxSet);
    }

    /// <summary>Adds the nodes to the scene of the model. Only the particles show at first.</summary>
    /// <param name="node">Node of the model.</param>
    public void Load(ModelSceneNode node)
    {
        var scene = node.Scene;
        var model = node.Model;

        HasBones = model.Skeleton.Bones.Length > 0;
        Skeleton = new SkeletonSceneNode(scene, node.AnimationController.Pose, model.Skeleton, model.Attachments);
        scene.Add(Skeleton, dynamic: true);

        HasAttachments = model.Attachments.Count > 0;
        Attachments = new CheckItems(model.Attachments.Keys);
        SelectAttachments([.. model.Attachments.Keys]);

        if (model.HitboxSets.Count > 0)
        {
            HitboxSets = [string.Empty, .. model.HitboxSets.Keys];
            Hitboxes = new HitboxSetSceneNode(scene, node.AnimationController, model.HitboxSets);
            scene.Add(Hitboxes, dynamic: true);
        }

        Particles = ParticleSceneNode.CreateModelParticles(scene, model, node);

        foreach (var particles in Particles)
        {
            scene.Add(particles, dynamic: true);
        }
    }

    private void SelectAttachments(ImmutableHashSet<string> names)
    {
        Debug.Assert(Skeleton != null);

        AttachmentNames = names;
        Skeleton.SelectedAttachments.Clear();
        Skeleton.SelectedAttachments.UnionWith(names);
    }

    private void ShowParticles(bool isShown)
    {
        foreach (var particles in Particles)
        {
            particles.Visible = isShown;
        }
    }

    private void ShowHitboxSet(int index)
    {
        HitboxSetIndex = index;
        var name = index == 0 ? null : HitboxSets[index];
        Hitboxes!.SetHitboxSet(name);
    }
}
