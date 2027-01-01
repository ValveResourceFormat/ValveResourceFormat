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

    public ModelOverlays Overlays { get; }

    public ModelParts Parts { get; }

    public ModelConfigs Configs { get; }

    /// <summary>Flex controllers of the model, set by the load.</summary>
    public ModelFlexController[] FlexControllers { get; private set; } = [];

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
        if (!hasSpawnConfig && ViewerStart?.Model is { } start)
        {
            ApplyStart(node, start);
        }

        if (node.RenderableMeshes is [var mesh])
        {
            ShowOverlay(mesh);
        }

        Overlays.Load(node);
        Parts.Load(node);
        FlexControllers = ModelFlexController.CreateAll(Values, node);

        Input.OrbitTargetProvider = () => node.BoundingBox.Center;
    }

    private static void ApplyStart(ModelSceneNode node, ModelStart start)
    {
        node.SetActiveMeshGroups(start.MeshGroups);

        if (start.Skin != null)
        {
            node.SetMaterialGroup(start.Skin);
        }

        if (start.Animation != null
            && node.Animations.TryGetValue(start.Animation, out var animation)
            && animation is not SequenceAnimation { Hidden: true })
        {
            node.SetAnimation(animation);
        }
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
