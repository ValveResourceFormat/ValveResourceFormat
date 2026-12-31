using System.Collections.Frozen;
using System.IO;
using System.Linq;
using ValveResourceFormat.App.Drawing;
using ValveResourceFormat.Blocks;
using ValveResourceFormat.Renderer;
using ValveResourceFormat.Renderer.Editor;
using ValveResourceFormat.Renderer.Editor.Entities;
using ValveResourceFormat.Renderer.SceneEnvironment;
using ValveResourceFormat.Renderer.SceneNodes;
using ValveResourceFormat.Renderer.World;
using ValveResourceFormat.ResourceTypes;
using ValveResourceFormat.Utils;

namespace ValveResourceFormat.App.Viewers;

/// <summary>Viewer for a map with its entities, or for the geometry of a single world node.</summary>
/// <param name="setup">Objects of the app that the viewer needs.</param>
/// <param name="file">Map, world or world node, which stays open until the viewer has ended.</param>
internal sealed class GLWorldViewer(ViewerSetup setup, Resource file) : GLSceneViewer(setup)
{
    /// <summary>Length of the first glide of the camera, in world units.</summary>
    private const float GlideDistance = 150f;

    /// <summary>Bounds of the compiled geometry, without entities, navigation or debug nodes.</summary>
    private AABB GeometryBounds;

    protected override void PreSceneLoad()
    {
        base.PreSceneLoad();

        if (file.DataBlock is not WorldNode)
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

        var post = new ScenePostProcessVolume(Scene)
        {
            HasBloom = true,
            IsMaster = true,
        };

        Scene.PostProcessInfo.AddPostProcessVolume(post);
    }

    protected override void LoadScene()
    {
        Tools.HiddenToolBrushGroups = ToolBrushGroups.HiddenByDefault.Select(static group => (group, (string?)null)).ToFrozenSet();

        Input.Camera.SetLocation(new Vector3(256));
        Input.Camera.LookAt(Vector3.Zero);

        switch (file.DataBlock)
        {
            case WorldNode worldNode:
                LoadWorldNode(worldNode);
                break;

            case World world:
                LoadWorld(world, externalReferences: null);
                break;

            default:
                LoadWorld(OpenWorldOfMap(), file.ExternalReferences);
                break;
        }
    }

    private void LoadWorldNode(WorldNode worldNode)
    {
        ReportLoadingStatus("Loading world geometry…");

        var loader = new WorldNodeLoader(RendererContext, worldNode, file.ExternalReferences);
        loader.Load(Scene);
        GeometryBounds = loader.Bounds;
    }

    /// <summary>Opens the world of a map, which is another file. The file loader closes it.</summary>
    private World OpenWorldOfMap()
    {
        var name = WorldLoader.GetWorldNameFromMap(file.FileName!);
        var worldFile = RendererContext.FileLoader.LoadFileCompiled(name) ?? throw new FileNotFoundException($"File '{name}' does not exist.");

        return worldFile.DataBlock as World ?? throw new InvalidDataException($"File '{name}' contains no world.");
    }

    /// <param name="world">World of the map.</param>
    /// <param name="externalReferences">Files that the map refers to, which load ahead in parallel, or null.</param>
    private void LoadWorld(World world, ResourceExtRefList? externalReferences)
    {
        // TODO: Create the sound player here, because the entities start the soundscapes

        // Entities stand still until the user starts to play
        Renderer.EntitySystem.Enabled = false;

        var loader = new WorldLoader(world, Scene, Renderer.EntitySystem)
        {
            LoadingProgress = LoadingProgress,
            DefaultEnabledLayers = { HammerEntityVisuals.MarkerLayer },
        };

        loader.Load(externalReferences);
        GeometryBounds = loader.WorldNodeBounds;

        RendererContext.CancellationToken.ThrowIfCancellationRequested();
        NavMeshSceneNode.AddNavNodesToScene(loader.NavMesh, Scene, loader.NavigationHullNames);
        NavSpaceSceneNode.AddToScene(loader.NavSpace, Scene);
        NavMeshSceneNode.AddFlowMapNodesToScene(loader.NavFlowMap, loader.NavMesh, Scene, loader.NavigationHullNames);
        CS2BombDamageSceneNode.AddBakedBombDamageToScene(loader.BombDamage, Scene);

        if (loader.SpawnCameraMatrix is { } spawn)
        {
            Input.Camera.SetFromTransformMatrix(spawn);
        }

        ReportLoadingStatus("Loading player model…");

        Input.TryLoadViewmodel(Scene, Renderer.EntitySystem);
        Input.PlayerMovement.ConfigureForMap(loader.MapName, RendererContext.FileLoader.GameInfo.Game);
        Input.EntitySystem = Renderer.EntitySystem;
        Renderer.EntitySystem.SpawnPlayer(Input.PlayerMovement, Scene);

        ShowDefaultLayers(loader.DefaultEnabledLayers);
    }

    /// <summary>Shows only the default layers, and hides collision. Call before the hidden frame, which builds the geometry of shown layers.</summary>
    private void ShowDefaultLayers(HashSet<WorldLayer> defaultLayers)
    {
        // TODO: Let the user choose the layers and the collision
        var hiddenLayers = Scene.GetListedLayers().Except(defaultLayers).Append(HammerEntityVisuals.HelpersLayer).ToArray();

        foreach (var scene in Renderer.Scenes)
        {
            scene.SetLayersEnabled(hiddenLayers, false);
        }

        Tools.ApplyCollisionVisibility(Scene.AllNodes);
    }

    protected override void OnLoaded()
    {
        // The glide starts with the first frame, because the scene time stands still until then
        Input.MoveCamera(new Vector3(0, -GlideDistance, 0));
        Input.MoveCamera(new Vector3(0, GlideDistance, 0), transition: true);
    }

    protected override AABB GetSceneBounds() => GeometryBounds;
}
