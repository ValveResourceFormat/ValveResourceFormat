using System.IO;
using System.Linq;
using ValveResourceFormat.App.Drawing;
using ValveResourceFormat.App.Main;
using ValveResourceFormat.Blocks;
using ValveResourceFormat.Renderer;
using ValveResourceFormat.Renderer.Editor.Entities;
using ValveResourceFormat.Renderer.Editor.Picking;
using ValveResourceFormat.Renderer.SceneNodes;
using ValveResourceFormat.Renderer.World;
using ValveResourceFormat.ResourceTypes;
using ValveResourceFormat.UI.Base;
using ValveResourceFormat.Utils;

namespace ValveResourceFormat.App.Viewers;

/// <summary>Viewer for a map with its entities, or for the geometry of a single world node.</summary>
internal sealed class GLWorldViewer : GLSceneViewer
{
    /// <summary>Length of the first glide of the camera, in world units.</summary>
    private const float GlideDistance = 150f;

    private readonly Resource File;

    /// <summary>Loader of the map, which also spawns the entities again, or null for a single world node.</summary>
    private WorldLoader? Loader;

    /// <summary>Data of the loaded map, set at the end of the load. Null for a single world node.</summary>
    public LoadedMap? Map { get; private set; }

    /// <summary>Bounds of the compiled geometry, without entities, navigation or debug nodes.</summary>
    private AABB GeometryBounds;

    /// <summary>Playing, pausing and stopping the map, or null for a single world node.</summary>
    public MapSimulation? Simulation { get; }

    public ToolBrushFilter ToolBrushes { get; }

    public CollisionFilter Collision { get; }

    /// <summary>Saved places of the camera, and the cameras of the map.</summary>
    public CameraPlaces CameraPlaces { get; }

    /// <summary>Effects, culling and exposure, which the sidebar shows only for a map.</summary>
    public WorldRendering WorldRendering { get; }

    /// <summary>Blur by distance, which the sidebar shows only for a map.</summary>
    public DepthOfField DepthOfField { get; }

    public override SceneSelection Selection { get; }

    public override bool HasSound => true;

    protected override string? ModeLabel => Simulation?.Label;

    protected override Vector3? StartDirection => null;

    /// <param name="setup">Objects of the app that the viewer needs.</param>
    /// <param name="file">Map, world or world node, which stays open until the viewer has ended.</param>
    public GLWorldViewer(ViewerSetup setup, Resource file) : base(setup)
    {
        File = file;
        Selection = new SceneSelection(Values, ViewportInput, setup.UiQueue, Renderer, FindFile, selectsSeveral: true) { DescribeNode = DescribeNode };
        ToolBrushes = new ToolBrushFilter(Values, Tools);
        Collision = new CollisionFilter(Values, Renderer, Tools);
        CameraPlaces = new CameraPlaces(Values, Queue, ViewportInput, Input, Renderer);
        WorldRendering = new WorldRendering(Values, Renderer);
        DepthOfField = new DepthOfField(Values, Renderer.Postprocess.DOF);

        if (file.DataBlock is not WorldNode)
        {
            Simulation = new MapSimulation(Values, ViewportInput, Renderer.EntitySystem, Tools, RespawnEntities);
        }
    }

    protected override void PreSceneLoad()
    {
        base.PreSceneLoad();

        if (File.DataBlock is not WorldNode)
        {
            return;
        }

        LoadDefaultLighting();

        // The default cubemap looks wrong on maps, so they keep the flat reflection
        foreach (var envMap in Scene.LightingInfo.EnvMaps)
        {
            envMap.EnvMapTexture.Delete();
        }

        Scene.LightingInfo.EnvMaps.Clear();
        Scene.LightingInfo.UseSceneBoundsForSunLightFrustum = false;
        Scene.LightingInfo.SunLightShadowCoverageScale = 2f;

        AddBloom();
    }

    protected override void LoadScene()
    {
        Input.Camera.SetLocation(new Vector3(256));
        Input.Camera.LookAt(Vector3.Zero);

        switch (File.DataBlock)
        {
            case WorldNode worldNode:
                LoadWorldNode(worldNode);
                break;

            case World world:
                LoadWorld(world, externalReferences: null);
                break;

            default:
                LoadWorld(OpenWorldOfMap(), File.ExternalReferences);
                break;
        }

        ToolBrushes.List(Renderer.Scenes.SelectMany(static scene => scene.AllNodes));
        Collision.List();
    }

    private void LoadWorldNode(WorldNode worldNode)
    {
        ReportLoadingStatus("Loading world geometry…");

        var loader = new WorldNodeLoader(RendererContext, worldNode, File.ExternalReferences);
        loader.Load(Scene);
        GeometryBounds = loader.Bounds;
        Layers.List(Scene.GetListedLayers(), static _ => true);
    }

    /// <summary>Opens the world of a map, which is another file. The file loader closes it.</summary>
    private World OpenWorldOfMap()
    {
        var name = WorldLoader.GetWorldNameFromMap(File.FileName!);
        var worldFile = RendererContext.FileLoader.LoadFileCompiled(name) ?? throw new FileNotFoundException($"File '{name}' does not exist.");

        return worldFile.DataBlock as World ?? throw new InvalidDataException($"File '{name}' contains no world.");
    }

    /// <param name="world">World of the map.</param>
    /// <param name="externalReferences">Files that the map refers to, which load ahead in parallel, or null.</param>
    private void LoadWorld(World world, ResourceExtRefList? externalReferences)
    {
        // Entities stand still until the user starts to play
        Renderer.EntitySystem.Enabled = false;

        Loader = new WorldLoader(world, Scene, Renderer.EntitySystem)
        {
            LoadingProgress = LoadingProgress,
            DefaultEnabledLayers = { HammerEntityVisuals.MarkerLayer },
        };

        Loader.Load(externalReferences);
        Loader.LoadingProgress = null;
        GeometryBounds = Loader.WorldNodeBounds;

        RendererContext.CancellationToken.ThrowIfCancellationRequested();
        NavMeshSceneNode.AddNavNodesToScene(Loader.NavMesh, Scene, Loader.NavigationHullNames);
        NavSpaceSceneNode.AddToScene(Loader.NavSpace, Scene);
        NavMeshSceneNode.AddFlowMapNodesToScene(Loader.NavFlowMap, Loader.NavMesh, Scene, Loader.NavigationHullNames);
        CS2BombDamageSceneNode.AddBakedBombDamageToScene(Loader.BombDamage, Scene);

        if (Loader.SpawnCameraMatrix is { } spawn)
        {
            Input.Camera.SetFromTransformMatrix(spawn);
        }

        ReportLoadingStatus("Loading player model…");

        Input.TryLoadViewmodel(Scene, Renderer.EntitySystem);
        ShowsSpeed = Input.PlayerMovement.ConfigureForMap(Loader.MapName, RendererContext.FileLoader.GameInfo.Game);
        Input.EntitySystem = Renderer.EntitySystem;
        Renderer.EntitySystem.SpawnPlayer(Input.PlayerMovement, Scene);

        var layers = Scene.GetListedLayers();

        if (layers.Count > 0)
        {
            // Listed without nodes too, because HelpersLayer also decides the helpers of selected entities
            layers.Add(HammerEntityVisuals.HelpersLayer);
        }

        Layers.List([.. layers.Distinct()], Loader.DefaultEnabledLayers.Contains);

        CameraPlaces.List(Loader.CameraNames, Loader.CameraMatrices);

        // Playing the map empties the list of the loader
        Map = new LoadedMap(world, Loader.MainWorldNode, [.. Loader.Entities]);
    }

    /// <summary>Spawns all entities again as the map loaded them, and starts the round of a map that plays.</summary>
    private void RespawnEntities(SimulationState state)
    {
        EndsOnError = true;

        // The nodes of the selection are about to be removed
        Selection.Selected.Clear();

        Renderer.RemoveEntities();
        Loader!.LoadEntities();
        CameraPlaces.List(Loader.CameraNames, Loader.CameraMatrices);

        // LoadEntities creates separate scenes again, such as the 3D sky
        foreach (var scene in Renderer.Scenes)
        {
            if (scene != Scene)
            {
                scene.Initialize();
            }
        }

        Scene.RebindLighting();
        Renderer.EntitySystem.SpawnPlayer(Input.PlayerMovement, Scene);

        // Before the round, whose logic can change the layers
        Layers.ShowsDisabledWithEntities = state != SimulationState.Stopped;
        Layers.Apply(appliesAll: true);

        if (state == SimulationState.Playing)
        {
            Renderer.EntitySystem.StartRound();
        }

        Collision.Apply();
        EndsOnError = false;
    }

    private ObjectDescription DescribeNode(SceneNode node)
    {
        var otherMaps = Renderer.EntitySystem.SpawnGroupManager.OwnSceneGroups;

        // A copy, because Play and Stop fill the list of the loader again
        EntityLump.Entity[] entities = [.. Loader?.Entities ?? [], .. otherMaps.SelectMany(static group => group.Entities)];

        return NodeDetails.Describe(node, Renderer.EntitySystem, entities, RendererContext.FileLoader);
    }

    protected override void OnLoaded()
    {
        WorldRendering.FindContent();

        // The glide starts with the first frame, because the scene time stands still until then
        Input.MoveCamera(new Vector3(0, -GlideDistance, 0));
        Input.MoveCamera(new Vector3(0, GlideDistance, 0), transition: true);
    }

    protected override AABB GetSceneBounds() => GeometryBounds;

    /// <summary>Gets the particle system of an entity, or else the file that the node draws.</summary>
    private FileToOpen? FindFile(PickResult result)
    {
        if (Renderer.FindPickedNode(result) is not { } node)
        {
            return null;
        }

        Log.Info(nameof(GLWorldViewer), $"Opening {node.Name} (Id: {node.Id})");

        var path = node.EntityData?.GetStringProperty("effect_name") ?? node.Name;

        if (string.IsNullOrEmpty(path))
        {
            return null;
        }

        return new FileToOpen(path, CreateStart(node));
    }

    /// <summary>Gets a start with the camera in the space of the node, or null when its transform is not known.</summary>
    private ViewerStart? CreateStart(SceneNode node)
    {
        // Any of the instances can have been hit
        if (node is SceneAggregate { InstanceTransforms.Count: > 0 })
        {
            return null;
        }

        var start = ViewerStart.FromCamera(Renderer.Camera, node.Transform * node.Scene.ToViewerWorld);

        if (start == null || node is not ModelSceneNode model)
        {
            return start;
        }

        return start with
        {
            Model = new ModelStart([.. model.GetActiveMeshGroups()], model.ActiveMaterialGroup, model.AnimationController.ActiveAnimation?.Name),
        };
    }
}
