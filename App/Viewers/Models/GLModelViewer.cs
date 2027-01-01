using System.Diagnostics;
using System.IO;
using System.Linq;
using ValveResourceFormat.App.Drawing;
using ValveResourceFormat.App.Main;
using ValveResourceFormat.Renderer;
using ValveResourceFormat.Renderer.Editor.Collision;
using ValveResourceFormat.Renderer.Editor.Picking;
using ValveResourceFormat.Renderer.SceneNodes;
using ValveResourceFormat.ResourceTypes;
using ValveResourceFormat.ResourceTypes.ModelAnimation;
using ValveResourceFormat.Utils;

namespace ValveResourceFormat.App.Viewers;

/// <summary>Viewer for a model, or for a file with only physics.</summary>
internal sealed class GLModelViewer : GLSingleNodeViewer
{
    private readonly Resource File;

    /// <summary>Model of <see cref="File"/>, or null for a file with only physics.</summary>
    private readonly Model? Model;

    /// <summary>Node of <see cref="Model"/>, set by the load.</summary>
    private ModelSceneNode? ModelNode;

    /// <summary>Texts about <see cref="ModelNode"/>, set by the load.</summary>
    private ModelTexts? ModelTexts;

    /// <summary>Index of the chosen animation, published as <see cref="ChosenAnimation"/>.</summary>
    private int AnimationIndex;

    /// <summary>Animations to choose from, or null for a model without any. Set by the load.</summary>
    public AnimationList? Animations { get; private set; }

    /// <summary>Index in the texts of <see cref="Animations"/>.</summary>
    public ViewerValue<int> ChosenAnimation { get; }

    /// <summary>Playback of the chosen animation, or null without <see cref="Animations"/>. Set by the load.</summary>
    public AnimationPlayback? Playback { get; private set; }

    /// <summary>Root motion of the chosen animation, or null without <see cref="Animations"/>. Set by the load.</summary>
    public ModelRootMotion? RootMotion { get; private set; }

    /// <summary>Pose parameters of the model, set by the load. Empty without <see cref="Animations"/>.</summary>
    public ModelParameter[] PoseParameters { get; private set; } = [];

    public ModelOverlays Overlays { get; }

    public ModelParts Parts { get; }

    public ModelConfigs Configs { get; }

    /// <summary>Flex controllers of the model, set by the load.</summary>
    public ModelParameter[] FlexControllers { get; private set; } = [];

    public CollisionFilter Collision { get; }

    /// <summary>Selection of the model or its collision, or null for a file with only physics.</summary>
    public override SceneSelection? Selection { get; }

    public override bool HasSound => true;

    /// <param name="setup">Objects of the app that the viewer needs.</param>
    /// <param name="file">Model or physics file, which stays open until the viewer has ended.</param>
    public GLModelViewer(ViewerSetup setup, Resource file) : base(setup)
    {
        File = file;
        Model = file.DataBlock as Model;

        ChosenAnimation = Value(() => AnimationIndex, ChooseAnimation);
        Overlays = new ModelOverlays(Values);
        Parts = new ModelParts(Values);
        Configs = new ModelConfigs(Values);

        Tools.OpaqueCollision = true;
        Collision = new CollisionFilter(Values, Renderer, Tools);

        if (Model != null)
        {
            Selection = new SceneSelection(Values, ViewportInput, setup.UiQueue, Renderer, FindMeshFile, selectsSeveral: false);
        }
    }

    protected override void LoadScene()
    {
        var physics = File.DataBlock as PhysAggregateData;

        if (Model != null)
        {
            LoadModel(Model);
            physics = Model.LoadPhysics(RendererContext.FileLoader);
        }

        if (physics != null)
        {
            LoadPhysics(physics);
        }

        Collision.List(isShown: ModelNode == null || ModelNode.RenderableMeshes.Count == 0);

        AddBloom();
    }

    private void LoadModel(Model model)
    {
        var node = new ModelSceneNode(Scene, model);
        ModelNode = node;
        ModelTexts = new ModelTexts(model, node);
        Scene.Add(node, dynamic: true);

        var hasSpawnConfig = Configs.Load(node);

        // The config draws body and clothes that belong together
        var start = hasSpawnConfig ? null : ViewerStart?.Model;

        if (start != null)
        {
            ApplyStart(node, start);
        }

        if (node.RenderableMeshes is [var mesh])
        {
            ShowOverlay(mesh);
        }

        Overlays.Load(node);
        Parts.Load(node);
        FlexControllers = ModelParameter.CreateFlexControllers(Values, node);
        LoadAnimations(node, start?.Animation);

        Input.OrbitTargetProvider = () => node.BoundingBox.Center;
    }

    private static void ApplyStart(ModelSceneNode node, ModelStart start)
    {
        node.SetActiveMeshGroups(start.MeshGroups);

        if (start.Skin != null)
        {
            node.SetMaterialGroup(start.Skin);
        }
    }

    /// <summary>Lists the animations that the model doesn't hide, and starts with one of them. Call after <see cref="ModelOverlays.Load"/>.</summary>
    /// <param name="node">Node of the model.</param>
    /// <param name="startAnimation">Full name of the animation to start with, or null for the bind pose.</param>
    private void LoadAnimations(ModelSceneNode node, string? startAnimation)
    {
        var names = node.Animations.Values
            .Where(static animation => animation is not SequenceAnimation { Hidden: true })
            .Select(static animation => animation.Name)
            .ToArray();

        if (names.Length == 0)
        {
            return;
        }

        Animations = new AnimationList(names, node.Model.SequenceGroup.GetFaceposerFolders());
        Playback = new AnimationPlayback(Values, node.AnimationController);
        RootMotion = new ModelRootMotion(Values, Input, node.AnimationController, [node, .. Overlays.PosedNodes]);
        PoseParameters = ModelParameter.CreatePoseParameters(Values, node.AnimationController);
        ChooseAnimation(Animations.IndexOf(startAnimation));
    }

    /// <summary>Plays an animation from the first frame, and moves the model back to the origin.</summary>
    /// <param name="index">Index in the texts of <see cref="Animations"/>.</param>
    private void ChooseAnimation(int index)
    {
        Debug.Assert(ModelNode != null);
        Debug.Assert(Animations != null);
        Debug.Assert(RootMotion != null);

        AnimationIndex = index;
        var name = Animations.GetAnimation(index);
        var animation = name == null ? null : ModelNode.Animations[name];

        ModelNode.SetAnimation(animation);
        RootMotion.Restart(isOn: animation?.HasMovementData() ?? false);
    }

    protected override void OnUpdate(float frameTime)
    {
        // Before the input, which applies the moved camera to this frame
        RootMotion?.Update();
        base.OnUpdate(frameTime);
    }

    /// <summary>Draws a mesh with nothing but overlays as a usual one, because there is no surface below it.</summary>
    private static void ShowOverlay(RenderableMesh mesh)
    {
        if (mesh.DrawCallsOpaque.Count > 0 || mesh.DrawCallsBlended.Count > 0)
        {
            return;
        }

        foreach (var drawCall in mesh.DrawCallsOverlay)
        {
            drawCall.Material.IsOverlay = false;
        }
    }

    private void LoadPhysics(PhysAggregateData physics)
    {
        if (physics.Parts.Length > 0)
        {
            var world = Renderer.EntitySystem.PhysicsWorld;
            world.Add(Scene, new Rubikon(physics), Matrix4x4.Identity);

            // The collision of a map brings its own ground
            var isMap = Path.GetFileNameWithoutExtension(File.FileName.AsSpan()).Equals("world_physics", StringComparison.OrdinalIgnoreCase);
            world.GroundPlane = isMap ? null : 0f;
        }

        foreach (var node in PhysSceneNode.Create(Scene, physics, null))
        {
            Scene.Add(node, dynamic: false);
        }
    }

    protected override bool HasContent()
        => Scene.AllNodes.Any(static node => node is PhysSceneNode or ParticleSceneNode or ModelSceneNode { HasMeshes: true });

    /// <summary>Gets the file of the mesh that was hit, which only models of older games have.</summary>
    private FileToOpen? FindMeshFile(PickResult result)
    {
        foreach (var mesh in ModelNode!.GetReferenceMeshes())
        {
            if (mesh.MeshIndex == result.Pixel.MeshId)
            {
                return new FileToOpen(mesh.MeshName, new ViewerStart(Renderer.Camera.Location, Renderer.Camera.GetQAngle()));
            }
        }

        return null;
    }

    protected override void AddTexts()
    {
        base.AddTexts();

        if (ModelTexts == null)
        {
            return;
        }

        ModelTexts.Update();

        if (Selection is { Selected.IsEmpty: false })
        {
            AddUpperCornerText(ModelTexts.GetMeshText());
        }

        // "Paused" stands alone in the corner
        if (ModelTexts.LevelText != null && !StandsStill)
        {
            AddLowerCornerText(ModelTexts.LevelText, Color32.White, line: 1);
        }
    }
}
