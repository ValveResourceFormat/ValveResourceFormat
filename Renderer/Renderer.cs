using System.Diagnostics;
using System.Reflection;
using OpenTK.Graphics.OpenGL;
using ValveResourceFormat.IO;
using ValveResourceFormat.Renderer.Editor.Picking;
using ValveResourceFormat.Renderer.Entities;
using ValveResourceFormat.Renderer.Particles;
using ValveResourceFormat.Renderer.PostProcess;
using ValveResourceFormat.Renderer.SceneEnvironment;
using ValveResourceFormat.Renderer.SceneNodes;
using ValveResourceFormat.Renderer.World;
using ValveResourceFormat.ResourceTypes;
using Color4 = OpenTK.Mathematics.Color4;

namespace ValveResourceFormat.Renderer;

/// <summary>
/// Main renderer for Source 2 scenes with support for shadows, post-processing, and multiple render passes.
/// </summary>
public class Renderer : ISceneHost
{
    /// <summary>Draws into one scene for <see cref="DrawOverScenes"/>.</summary>
    /// <param name="context">The render context with the view state the scene was culled with.</param>
    /// <param name="state">The state passed through to the draw.</param>
    public delegate void OverSceneDraw<TState>(Scene.RenderContext context, ref TState state);

    /// <summary>
    /// Depth range for a single layer of the scene.
    /// </summary>
    /// <param name="Start">The starting depth value from the viewers perspective. Note: 1.0 = closest.</param>
    /// <param name="End">The ending depth value from the viewers perspective. Note: 0.0 = furthest.</param>
    public record DepthRange(float Start, float End)
    {
        /// <summary>The window-space near value.</summary>
        public float Near { get; } = End;

        /// <summary>The window-space far value.</summary>
        public float Far { get; } = Start;

        /// <summary>The whole window range, for render targets that are not part of the scene.</summary>
        public static readonly DepthRange Full = new(1f, 0f);

        /// <summary>The main scene.</summary>
        public static readonly DepthRange Scene = new(0.95f, 0.05f);

        /// <summary>Reserved for the first-person viewmodel, always in front of the main scene.</summary>
        public static readonly DepthRange Viewmodel = new(1.0f, Scene.Start);

        /// <summary>Reserved for the 3D sky, always behind the main scene.</summary>
        public static readonly DepthRange Sky = new(Scene.End, 0f);
    }

    /// <summary>
    /// Occlusion culling is held off until <see cref="Uptime"/> passes this, since the geometry, shader
    /// specialization, and camera position are all still settling right after load; culling against a
    /// depth pyramid from those first frames risks hiding things that should be visible.
    /// </summary>
    private const float OcclusionCullWarmupSeconds = 1f;

    /// <summary>
    /// Total time elapsed since the renderer was started, in seconds.
    /// </summary>
    public float Uptime { get; set; }

    /// <summary>
    /// Time elapsed since the last frame, in seconds.
    /// </summary>
    public float DeltaTime { get; set; }

    /// <summary>
    /// Shared renderer context containing loaders and caches.
    /// </summary>
    public RendererContext RendererContext { get; }

    /// <summary>
    /// Active camera used for view and projection transforms.
    /// </summary>
    public Camera Camera { get; set; }

    /// <summary>
    /// Secondary camera used to render the first-person viewmodel layer with its own FOV.
    /// Synced to <see cref="Camera"/>'s position/orientation each frame; see <see cref="RenderScenesWithView"/>.
    /// </summary>
    public Camera ViewmodelCamera { get; }

    /// <summary>
    /// Camera the 3D sky is drawn through.
    /// </summary>
    public Camera SkyCamera { get; }

    /// <summary>The fixed view screen-space particle effects are drawn through.</summary>
    private readonly Camera screenSpaceCamera = new();

    /// <summary>
    /// Per-frame rendering statistics, including CPU/GPU profiling timings
    /// </summary>
    public PerfStats PerfStats { get; }

    /// <summary>
    /// The main scene to render.
    /// </summary>
    public Scene Scene { get; }

    /// <summary>
    /// The entity world the scenes are spawned into, ticked once a frame ahead of the scenes that draw it.
    /// </summary>
    public EntitySystem EntitySystem { get; }

    /// <summary>Finds the node an entity was loaded as, in whichever scene it went into.</summary>
    /// <param name="entity">The entity to look for.</param>
    /// <returns>Its node, or <see langword="null"/> when it has none.</returns>
    public SceneNode? FindNode(EntityLump.Entity entity)
    {
        foreach (var scene in Scenes)
        {
            if (scene.Find(entity) is { } node)
            {
                return node;
            }
        }

        return null;
    }

    /// <summary>Finds the node a pick found.</summary>
    /// <param name="result">The result of the pick.</param>
    /// <returns>The node, or <see langword="null"/> when the pick hit none.</returns>
    internal SceneNode? FindPickedNode(PickResult result)
    {
        var pixel = result.Pixel;

        if (result.HitNothing || pixel.SceneIndex >= scenes.Count)
        {
            return null;
        }

        return scenes[(int)pixel.SceneIndex].Find(pixel.ObjectId);
    }

    /// <summary>Finds a node by its entity's <c>targetname</c>, in whichever scene it went into.</summary>
    /// <param name="pattern">The target name to match.</param>
    /// <returns>The first matching node, or <see langword="null"/> when there is none.</returns>
    public SceneNode? FindNodeByTargetName(string pattern)
    {
        foreach (var scene in Scenes)
        {
            if (scene.FindNodeByTargetName(pattern) is { } node)
            {
                return node;
            }
        }

        return null;
    }

    /// <summary>
    /// The world point at a pixel and depth, seen from the main camera. Each view draws into a separate
    /// slice of the reverse-Z depth range, so the slice of the depth selects the camera to unproject through.
    /// </summary>
    /// <param name="scene">The scene the pixel shows.</param>
    /// <param name="u">The horizontal position in the viewport, from 0 at the left to 1 at the right.</param>
    /// <param name="v">The vertical position in the viewport, from 0 at the top to 1 at the bottom.</param>
    /// <param name="depth">The window-space depth at the pixel.</param>
    /// <returns>The point in the viewer's world, or <see langword="null"/> when the depth is not positive or the camera cannot be inverted.</returns>
    public Vector3? Unproject(Scene scene, float u, float v, float depth)
    {
        var inSky = scene.WorldGroup != null;
        var range = DepthRange.Scene;
        var camera = Camera;

        if (inSky)
        {
            range = DepthRange.Sky;
            camera = SkyCamera;
        }
        else if (depth > DepthRange.Scene.Far)
        {
            range = DepthRange.Viewmodel;
            camera = ViewmodelCamera;
        }

        if (depth <= 0f || !Matrix4x4.Invert(camera.ViewProjectionMatrix, out var clipToWorld))
        {
            return null;
        }

        var point = Vector4.Transform(new Vector4(u * 2f - 1f, 1f - v * 2f, (depth - range.Near) / (range.Far - range.Near), 1f), clipToWorld);
        var position = point.AsVector3() / point.W;

        return inSky ? Vector3.Transform(position, scene.ToViewerWorld) : position;
    }

    /// <summary>
    /// Gets the scenes drawn, the main scene first, then the added ones in the order they were added. The main
    /// view draws those of the main world group, and the 3D sky those of the sky's world group.
    /// </summary>
    public IReadOnlyList<Scene> Scenes => scenes;

    /// <summary>Gets whether a 3D sky can be drawn, from a <c>skybox_reference</c> or a <c>sky_camera_volume</c>.</summary>
    public bool HasSky => EntitySystem.ActiveSkyboxReference != null || EntitySystem.SkyCameraVolumes.Count > 0;

    /// <summary>Gets the main scene state in the main view, or <see langword="null"/> until the first update.</summary>
    public SceneViewState? MainViewState => mainViewStates.GetValueOrDefault(Scene);

    /// <summary>Gets or sets the 2D sky drawn when no scene in view has one.</summary>
    public SceneSkybox2D? Skybox2D { get; set; }

    /// <summary>
    /// Default background used when no skybox is available.
    /// </summary>
    public SceneBackground? BaseBackground { get; protected set; }

    /// <summary>
    /// GPU uniform buffer containing per-view constants such as view-projection matrices.
    /// </summary>
    public UniformBuffer<ViewConstants>? ViewBuffer { get; set; }

    /// <summary>Gets the fullscreen tile mask overlay drawn in the tile debug render modes.</summary>
    public LightTilesOverlay LightTilesOverlay { get; }

    /// <summary>
    /// Named textures bound to reserved slots for all render passes.
    /// </summary>
    public List<(ReservedTextureSlots Slot, string Name, RenderTexture Texture)> Textures { get; } = [];

    internal Shader depthOnlyShader = null!;
    /// <summary>
    /// Depth-only framebuffer used for directional (sun) light shadow mapping.
    /// </summary>
    public Framebuffer? ShadowDepthBuffer { get; private set; }

    /// <summary>
    /// Depth-only framebuffer atlas used for barn light shadow mapping.
    /// </summary>
    public Framebuffer? BarnLightShadowBuffer { get; private set; }

    /// <summary>
    /// Depth-only framebuffer atlas used for the shadows of the lights of the volumetric fog. Maps stay in it between frames.
    /// </summary>
    public Framebuffer? FogShadowBuffer { get; private set; }

    /// <summary>
    /// Resolved (non-MSAA) scene color in rgba16f format, used for refraction, bloom input, and luminance computation.
    /// Filled by <see cref="GrabFramebufferCopy"/>.
    /// </summary>
    public RenderTexture? ResolvedSceneColor { get; private set; }

    /// <summary>
    /// Resolved (non-MSAA) scene depth in R32F format, used for the depth pyramid and occlusion culling.
    /// Filled by <see cref="GrabFramebufferCopy"/>.
    /// </summary>
    public RenderTexture? ResolvedSceneDepth { get; private set; }

    /// <summary>Scene depth with the translucent surfaces drawn over it, read as <c>g_tTranslucentSceneDepth</c>.</summary>
    public Framebuffer? TranslucentDepthBuffer { get; private set; }

    /// <summary>Screen space map of ripple, silt and foam decals that the fancy water shader reads.</summary>
    public Framebuffer? WaterEffectsBuffer { get; private set; }

    /// <summary>The water effects map's "nothing here" value; its channels are read signed around the midpoint.</summary>
    private static readonly Color4 WaterEffectsNeutral = new(32767f / 65535f, 32767f / 65535f, 32767f / 65535f, 0f);

    private Shader depthDownsampleShader = null!;

    // Per pixel, the nearest and second nearest order independent fragments, and how many there are in all
    private RenderTexture? orderIndependentLayers;
    private Shader orderIndependentCompositeShader = null!;

    // The image unit both order independent shaders declare the layers at
    private const int OrderIndependentLayersImageUnit = 0;

    /// <summary>Scene pixels per water effects texel, horizontally and vertically.</summary>
    public static (int X, int Y) WaterEffectsDownsample { get; } = (4, 2); // 6:3 in low settings

    /// <summary>Whether <see cref="WaterEffectsBuffer"/> currently holds nothing but <see cref="WaterEffectsNeutral"/>.</summary>
    private bool waterEffectsMapIsNeutral;

    /// <summary>
    /// HDR target at a reduced resolution that the effects bloom layer draws into.
    /// The bloom post process adds it in separately from the scene.
    /// </summary>
    public Framebuffer? EffectsBloomBuffer { get; private set; }

    /// <summary>Scene pixels per effects bloom texel along each axis.</summary>
    private const int EffectsBloomDownsample = 2;

    /// <summary>
    /// 8-bit target at the scene resolution holding the bloom amount that materials write per pixel, and 0 elsewhere,
    /// which the bloom threshold reads.
    /// </summary>
    public Framebuffer? BloomAmountBuffer { get; private set; }

    /// <summary>
    /// When set, forces <see cref="ResolvedSceneDepth"/> to be refreshed this frame even if no material
    /// or occlusion pass requests it. Used by overlays (e.g. world-space text) that need the scene depth
    /// to occlude themselves against geometry. Must be set before <see cref="Render(Scene.RenderContext)"/>.
    /// </summary>
    public bool ForceResolveSceneDepth { get; set; }

    // Set by the main scene pass for PostprocessRender, which runs after it with no render context
    private bool MeterSceneLuminance;

    // Injected
    /// <summary>
    /// Target framebuffer for the main scene render; must be set before calling <see cref="Render(Scene.RenderContext)"/>.
    /// </summary>
    public Framebuffer? MainFramebuffer { get; set; }

    /// <summary>
    /// Post-processing renderer handling tone mapping, bloom, and MSAA resolve.
    /// </summary>
    public PostProcessRenderer Postprocess { get; set; }

    /// <summary>
    /// When not <see langword="null"/>, culling uses this frustum instead of the camera frustum, freezing the cull state.
    /// Setting it also freezes the 3D sky's cull frustum.
    /// </summary>
    public Frustum? LockedCullFrustum
    {
        get;
        set
        {
            field = value;
            lockedSkyCullFrustum = value == null ? null : SkyCamera.ViewFrustum.Clone();
        }
    }

    private Frustum? lockedSkyCullFrustum;

    /// <summary>
    /// When not <see langword="null"/>, PVS queries use this position instead of the camera position, freezing the PVS state.
    /// </summary>
    public Vector3? LockedCullPosition { get; set; }

    // Reused so the frustum cull results stay cached across pre-warm calls
    private readonly Frustum noCullFrustum = Frustum.CreateEmpty();

    private readonly SceneView[] frameViews = new SceneView[2];

    private readonly DepthPyramid depthPyramid;

    private readonly ScreenSpaceAo screenSpaceAo;
    private readonly Action<Framebuffer> computeScreenSpaceAo;
    private bool screenSpaceAoComputed;

    private readonly List<Scene> scenes = [];
    private readonly Dictionary<Scene, SceneViewState> mainViewStates = [];
    private readonly Dictionary<Scene, SceneViewState> skyViewStates = [];
    private readonly Dictionary<Scene, SceneViewState>[] sunCascadeViewStates = [[], [], []];
    private readonly Dictionary<Scene, SceneViewState>[] sunCascadeSkyViewStates = [[], [], []];

    private readonly Dictionary<Scene, SceneViewState>[] allViewStates;

    private readonly List<SceneViewState> mainViewSceneStates = [];
    private readonly List<SceneViewState> skyViewSceneStates = [];
    private readonly List<SceneViewState>[] sunCascadeSceneStates = [[], [], []];
    private readonly List<SceneViewState>[] sunCascadeSkySceneStates = [[], [], []];

    private readonly SunCascades sunCascades = new();
    private readonly SceneView[] sunCascadeViews = new SceneView[SunCascades.Count];
    private readonly SceneView?[] sunCascadeSkyViews = new SceneView?[SunCascades.Count];
    private readonly Frustum viewerSpaceCascadeFrustum = new();
    private int sunCascadeViewCount;

    private readonly List<SceneView> barnLightFaceViews = [];
    private readonly ShadowAtlasRegion[] barnLightFaceRegions = new ShadowAtlasRegion[BarnLightConstants.MAX_BARN_LIGHT_FACES];
    private int barnLightFaceViewCount;

    private SceneViewState? fogShadowState;
    private readonly Frustum fogShadowFrustum = new();

    private UniformBuffer<SeasonalSnowConstants>? seasonalSnowBuffer;
    private SeasonalSnow? seasonalSnow;
    private bool? hasSeasonalSnow;
    private SceneViewState? snowOcclusionState;
    private readonly Frustum snowOcclusionFrustum = new();
    private int? snowOcclusionNodeCount;

    private readonly Dictionary<DepthOnlyBucket, List<MeshBatchRenderer.Request>> shadowCasterDraws = SceneViewState.CreateDepthOnlyBuckets();

    private readonly WorldFogInfo skyFog = new();

    private readonly HashSet<Scene> scenesUpdated = [];
    private readonly HashSet<Scene> scenesCulled = [];
    private readonly Dictionary<string, SceneSkybox2D> skyOverrides = [];

    private RenderSettings settings = new();

    /// <summary>Gets the rendering toggles for all scenes. Each scene reads a copy that is refreshed once per frame in <see cref="Update"/>.</summary>
    public ref RenderSettings Settings => ref settings;

    /// <summary>Gets whether the game has the seasonal snow that <see cref="RenderSettings.SeasonalSnow"/> draws.</summary>
    public bool HasSeasonalSnow => hasSeasonalSnow ??= RendererContext.FileLoader.LoadFileCompiled(SeasonalSnow.MaterialName) != null;

    /// <summary>
    /// Width and height in texels of the shadow depth buffers.
    /// </summary>
    public int ShadowTextureSize { get; set; } = 1024;

    /// <summary>Gets or sets how many sun shadow cascades are drawn, 2 or 3.</summary>
    public int SunCascadeCount { get; set; } = 2;

    /// <summary>
    /// When <see langword="true"/>, geometry is rendered as wireframe lines.
    /// </summary>
    public bool IsWireframe { get; set; }

    /// <summary>
    /// Whether scene nodes simulate across the thread pool. Off runs them in scene order.
    /// </summary>
    public bool ParallelSimulation { get; set; } = true;

    /// <summary>
    /// Initializes a new renderer with the given context.
    /// </summary>
    /// <param name="rendererContext">Shared context providing loaders and caches.</param>
    public Renderer(RendererContext rendererContext)
    {
        RendererContext = rendererContext;
        allViewStates = [mainViewStates, skyViewStates, .. sunCascadeViewStates, .. sunCascadeSkyViewStates];
        PerfStats = new PerfStats();
        Postprocess = new(rendererContext);
        LightTilesOverlay = new(rendererContext);
        Camera = new Camera(rendererContext.FieldOfView);
        ViewmodelCamera = new Camera();
        SkyCamera = new Camera();
        Scene = new Scene(rendererContext) { Settings = Settings };
        EntitySystem = new EntitySystem(rendererContext);
        EntitySystem.SpawnGroupManager.Host = this;
        depthPyramid = new DepthPyramid(rendererContext);
        screenSpaceAo = new ScreenSpaceAo(rendererContext);
        computeScreenSpaceAo = ComputeScreenSpaceAo;

        Scene.PhysicsWorld = EntitySystem.PhysicsWorld;
        scenes.Add(Scene);
    }

    /// <inheritdoc/>
    public void AddScene(Scene scene)
    {
        ArgumentNullException.ThrowIfNull(scene);

        scene.Settings = Settings;
        scene.PhysicsWorld ??= EntitySystem.GetPhysicsWorld(scene.WorldGroup);
        scenes.Add(scene);
    }

    /// <inheritdoc/>
    /// <remarks>The <see cref="SpawnGroupManager"/> calls this as the spawn group that loaded the scene unloads.</remarks>
    public void RemoveScene(Scene scene)
    {
        ArgumentNullException.ThrowIfNull(scene);

        if (scene == Scene || !scenes.Remove(scene))
        {
            return;
        }

        foreach (var states in allViewStates)
        {
            if (states.Remove(scene, out var state))
            {
                state.Delete();
            }
        }

        scene.DeleteNodes();
        scene.Dispose();
    }

    private void ConfigureSkyCamera(SkyTransform sky, Camera camera)
    {
        var gameInfo = RendererContext.FileLoader.GameInfo;

        if (gameInfo.Game == Game.Csgo)
        {
            // CS2 draws its 3D sky up to a fixed distance in sky units, whatever the sky scale. Its near plane is a
            // fixed 2 sky units too, which is not copied so a free camera can fly up to sky geometry.
            var farPlane = 2f * gameInfo.MapMaxCoord * MathF.Sqrt(3f);
            sky.ConfigureCamera(SkyCamera, camera, camera.NearPlane / sky.Scale, farPlane);
            return;
        }

        sky.ConfigureCamera(SkyCamera, camera);
    }

    /// <summary>
    /// The views this frame draws, main view first, valid until the next call.
    /// Also updates <see cref="SkyCamera"/> from <paramref name="camera"/>.
    /// </summary>
    private ReadOnlySpan<SceneView> CollectViews(Camera camera)
    {
        var count = 1;

        mainViewSceneStates.Clear();
        mainViewSceneStates.Add(ViewStateFor(mainViewStates, Scene));

        foreach (var scene in scenes)
        {
            if (scene != Scene && scene.WorldGroup == null)
            {
                mainViewSceneStates.Add(ViewStateFor(mainViewStates, scene));
            }
        }

        frameViews[0] = new SceneView
        {
            States = mainViewSceneStates,
            Camera = camera,
            Fog = Scene.FogInfo,
            LockedCullFrustum = LockedCullFrustum,
        };

        if (Entities.SkyCameraVolume.FindActive(EntitySystem.SkyCameraVolumes, camera.Location) is { Target: { } target } volume)
        {
            // The map's own world seen from the target: the sky view draws what the main view draws
            var sky = new SkyTransform(volume.Transform.Translation, target.Transform.Translation, target.SkyScale);

            ConfigureSkyCamera(sky, camera);
            skyFog.SetToVolumeSkyView(Scene.FogInfo);

            skyViewSceneStates.Clear();

            foreach (var state in mainViewSceneStates)
            {
                skyViewSceneStates.Add(ViewStateFor(skyViewStates, state.Scene));
            }

            frameViews[count++] = new SceneView
            {
                States = skyViewSceneStates,
                Camera = SkyCamera,
                Sky = sky,
                Fog = skyFog,
                LockedCullFrustum = lockedSkyCullFrustum,
                SkyOverride = target.SkyMaterialName is { } skyMaterial ? SkyOverrideFor(skyMaterial) : null,
                SkyCastsSunShadows = volume.WorldReceivesSkyboxShadows,
                SkyReceivesSunShadows = volume.SkyboxReceivesWorldShadows,
            };

            return frameViews.AsSpan(0, count);
        }

        // The world group seen through a sky camera, read every frame as the game sends it to each player every
        // tick, so a moving reference takes the sky camera with it
        if (EntitySystem.ActiveSkyboxReference is not { SkyWorldGroup: { } skyWorldGroup } reference
            || reference.FindSkyCamera() is not { } skyCamera)
        {
            return frameViews.AsSpan(0, count);
        }

        skyViewSceneStates.Clear();

        foreach (var scene in scenes)
        {
            if (scene.WorldGroup == skyWorldGroup)
            {
                skyViewSceneStates.Add(ViewStateFor(skyViewStates, scene));
            }
        }

        if (skyViewSceneStates.Count > 0)
        {
            var sky = SkyTransform.FromEntities(reference.Transform.Translation, skyCamera);

            ConfigureSkyCamera(sky, camera);

            // Every frame: the sky loads part way through the map, possibly before the map fog spawns
            skyFog.SetToSkyView(Scene.FogInfo, skyViewSceneStates[0].Scene.FogInfo);

            frameViews[count++] = new SceneView
            {
                States = skyViewSceneStates,
                Camera = SkyCamera,
                Sky = sky,
                Fog = skyFog,
                LockedCullFrustum = lockedSkyCullFrustum,
            };
        }

        return frameViews.AsSpan(0, count);
    }

    private SceneSkybox2D SkyOverrideFor(string materialName)
    {
        if (skyOverrides.TryGetValue(materialName, out var skybox))
        {
            return skybox;
        }

        using var material = RendererContext.FileLoader.LoadFileCompiled(materialName);

        skybox = new SceneSkybox2D(RendererContext.MaterialLoader.LoadMaterial(material));
        skyOverrides.Add(materialName, skybox);

        return skybox;
    }

    private void DeleteSkyOverrides()
    {
        foreach (var skybox in skyOverrides.Values)
        {
            skybox.Delete();
        }

        skyOverrides.Clear();
    }

    private SceneViewState ViewStateFor(Dictionary<Scene, SceneViewState> states, Scene scene)
    {
        if (states.TryGetValue(scene, out var state))
        {
            return state;
        }

        state = new SceneViewState(scene)
        {
            DepthPyramid = depthPyramid.Texture,
        };

        states.Add(scene, state);

        scene.ShadingLightBinner ??= state.LightBinner;

        return state;
    }

    private static SceneViewState SunCascadeViewStateFor(Dictionary<Scene, SceneViewState> states, Scene scene)
    {
        if (!states.TryGetValue(scene, out var state))
        {
            state = new SceneViewState(scene, shadowCasters: true);
            states.Add(scene, state);
        }

        return state;
    }

    private void UpdateSunCascadeViews(ReadOnlySpan<SceneView> views, Camera camera)
    {
        Debug.Assert(ShadowDepthBuffer != null);

        sunCascadeViewCount = 0;

        if (!Scene.LightingInfo.EnableDynamicShadows)
        {
            return;
        }

        var main = views[0];
        SceneView? sky = Settings.ShowSkybox && views.Length > 1 && views[1].SkyCastsSunShadows ? views[1] : null;

        sunCascades.Fit(Scene, camera, ShadowDepthBuffer.Width, sky?.Sky?.Scale ?? 1f, SunCascadeCount);

        for (var cascade = 0; cascade < sunCascades.ActiveCount; cascade++)
        {
            var view = new SceneView
            {
                States = SunCascadeStates(sunCascadeViewStates[cascade], sunCascadeSceneStates[cascade], main),
                Camera = sunCascades.Cameras[cascade],
                Fog = main.Fog,
            };

            // No sky lightmap holds the shadows of the world, so its static geometry casts too while a sky shares the
            // cascades. Where the world lightmap already shadows, the two multiply into the same shadow.
            var cullFrustum = CullFrustumFor(view);
            var (depthMin, depthMax) = CollectSunCascadeCasters(view, main, cullFrustum ?? view.Camera.ViewFrustum, sunCascades.CastDirection,
                includeBakedStatic: sky != null, cascade);

            sunCascadeSkyViews[cascade] = null;

            if (sky is { Sky: { } skyTransform } skyFrom)
            {
                var skyView = view with
                {
                    States = SunCascadeStates(sunCascadeSkyViewStates[cascade], sunCascadeSkySceneStates[cascade], skyFrom),
                    Sky = skyTransform,
                };

                var skyToWorld = skyTransform.SkyToWorld;

                // A 3D sky casts from where the viewer sees it, so it culls against the cascade brought into sky space
                if (cullFrustum == null)
                {
                    viewerSpaceCascadeFrustum.Update(skyToWorld * view.Camera.ViewProjectionMatrix);
                }

                // Its depth is measured along the cast direction scaled into sky space, then offset to where the
                // viewer sees it. No world lightmap holds the shadows of the sky, so its static geometry casts too.
                var (skyDepthMin, skyDepthMax) = CollectSunCascadeCasters(skyView, skyFrom, cullFrustum ?? viewerSpaceCascadeFrustum,
                    sunCascades.CastDirection * skyTransform.Scale, includeBakedStatic: true, cascade);
                var skyDepthOffset = Vector3.Dot(skyToWorld.Translation, sunCascades.CastDirection);

                depthMin = MathF.Min(depthMin, skyDepthMin + skyDepthOffset);
                depthMax = MathF.Max(depthMax, skyDepthMax + skyDepthOffset);
                sunCascadeSkyViews[cascade] = skyView;
            }

            sunCascades.FitDepthRange(cascade, depthMin, depthMax);
            sunCascadeViews[sunCascadeViewCount++] = view;
        }
    }

    private static List<SceneViewState> SunCascadeStates(Dictionary<Scene, SceneViewState> states, List<SceneViewState> list, in SceneView from)
    {
        list.Clear();

        foreach (var state in from.States)
        {
            list.Add(SunCascadeViewStateFor(states, state.Scene));
        }

        return list;
    }

    // Casters cull with the visibility boxes of the frame view they cast from, as split for its eye
    private (float Min, float Max) CollectSunCascadeCasters(in SceneView view, in SceneView from, Frustum frustum, Vector3 depthFitAxis, bool includeBakedStatic,
        int cascade)
    {
        var pvsEnabled = !Settings.DisableAllCulling && Settings.EnablePvsCulling;
        var depthMin = float.MaxValue;
        var depthMax = float.MinValue;

        for (var i = 0; i < view.States.Count; i++)
        {
            var state = view.States[i];
            var scene = state.Scene;

            state.Pvs = pvsEnabled && scene.VoxelVisibility is { } visibility ? visibility.SunVisibility : default;

            var sunShadowBaked = scene.LightingInfo.HasBakedShadowsFromLightmap && scene.LightingInfo.IsSunShadowBaked;

            // Static casters are left to the lightmap only where it holds the sun shadows, and past the cascades
            // the sun redraws them into
            var lightmapHoldsStatics = sunShadowBaked && !(Settings.StaticSunShadows && cascade <= scene.LightingInfo.LastStaticSunCascade);

            var (min, max) = state.CollectShadowCasters(frustum, includeStatic: includeBakedStatic || !lightmapHoldsStatics,
                from.States[i].VisibilityBoxes, depthFitAxis, cullAggregatesOnGpu: true, from.Camera);

            depthMin = MathF.Min(depthMin, min);
            depthMax = MathF.Max(depthMax, max);
        }

        return (depthMin, depthMax);
    }

    private void UpdateBarnLightFaceViews()
    {
        barnLightFaceViewCount = 0;

        foreach (var caster in Scene.LightingInfo.ShadowMapper.ShadowCasters)
        {
            if (caster.Region.Width == 0)
            {
                continue;
            }

            var view = NextBarnLightFaceView();

            // A face keeps only its combined matrix
            view.Camera.SetViewProjection(Matrix4x4.Identity, caster.WorldToFrustum);

            // Static shadows of stationary lights are baked
            view.States[0].CollectShadowCasters(view.Camera.ViewFrustum,
                includeStatic: caster.Light.DirectLight != SceneLight.DirectLightType.Stationary,
                Scene.VisibilityBoxes.PrepareSecondaryView(caster.Light.Position), Vector3.Zero, cullAggregatesOnGpu: false, Camera);

            barnLightFaceRegions[barnLightFaceViewCount++] = caster.Region;
        }

        // Lights out of view at load get no faces, so prewarm draws every caster into the atlas once
        if (Prewarming && Settings.EnableBarnLights && Scene.LightingInfo.HasShadowedLights
            && barnLightFaceViewCount < barnLightFaceRegions.Length)
        {
            var view = NextBarnLightFaceView();
            view.Camera.SetViewProjection(Matrix4x4.Identity, Camera.ViewProjectionMatrix);
            view.States[0].CollectShadowCasters(noCullFrustum, includeStatic: true,
                Scene.VisibilityBoxes.PrepareSecondaryView(Camera.Location), Vector3.Zero, cullAggregatesOnGpu: false, Camera);

            var atlasSize = Scene.LightingInfo.BarnLightShadowAtlasSize;
            barnLightFaceRegions[barnLightFaceViewCount++] = new ShadowAtlasRegion(0, 0, atlasSize, atlasSize);
        }
    }

    private SceneView NextBarnLightFaceView()
    {
        if (barnLightFaceViewCount == barnLightFaceViews.Count)
        {
            barnLightFaceViews.Add(new SceneView
            {
                States = [new SceneViewState(Scene, shadowCasters: true)],
                Camera = new Camera(),
                Fog = Scene.FogInfo,
            });
        }

        return barnLightFaceViews[barnLightFaceViewCount];
    }

    /// <summary>The frustum a view's CPU cull runs against, or <see langword="null"/> for the camera's own.</summary>
    private Frustum? CullFrustumFor(in SceneView view) => Settings.DisableAllCulling ? noCullFrustum : view.LockedCullFrustum;

    /// <summary>
    /// The frustum a view's GPU meshlet cull runs against, or <see langword="null"/> to leave its
    /// indirect buffers untouched, freezing the cull state. Disabled culling still has to dispatch,
    /// otherwise the indirect draw commands keep the previous contents.
    /// </summary>
    private Frustum? MeshletCullFrustumFor(in SceneView view)
    {
        if (Settings.DisableAllCulling)
        {
            return noCullFrustum;
        }

        return view.LockedCullFrustum == null ? view.Camera.ViewFrustum : null;
    }

    /// <summary>
    /// The view the first person viewmodel is drawn through: the main scene at the viewmodel field of
    /// view, reusing the lights binned for the main view.
    /// </summary>
    private SceneView ViewmodelView(in SceneView main)
        => main with { Camera = ViewmodelCamera, BinnedFor = main.Camera };

    private static void LendSun(in SceneView view)
    {
        WorldLightingInfo? donor = null;

        foreach (var state in view.States)
        {
            if (state.Scene.LightingInfo.HasOwnSun)
            {
                donor = state.Scene.LightingInfo;
                break;
            }
        }

        foreach (var state in view.States)
        {
            state.Scene.LightingInfo.BorrowSun(donor);
        }
    }

    // Last view first, as a 2D sky from the 3D sky view replaces any from the main view
    private SceneSkybox2D? BackgroundFor(ReadOnlySpan<SceneView> views)
    {
        for (var i = views.Length - 1; i >= 0; i--)
        {
            if (views[i].SkyOverride is { } skyOverride)
            {
                return skyOverride;
            }

            foreach (var state in views[i].States)
            {
                if (state.Scene.Skybox2D is { } skybox)
                {
                    return skybox;
                }
            }
        }

        return Skybox2D;
    }

    /// <summary>
    /// Default sun angles for lighting used by viewers without lighting information
    /// </summary>
    public static Vector2 DefaultSunAngles { get; } = new(80f, 170f);

    /// <summary>
    /// Default sun color for lighting used by viewers without lighting information
    /// </summary>
    public static Vector4 DefaultSunColor { get; } = new(new Vector3(255, 247, 235) / 255.0f, 2.5f);

    /// <summary>
    /// Load default lighting, used by viewers without lighting information
    /// </summary>
    public static void LoadDefaultLighting(Scene scene, Resource ibl)
    {
        var texture = scene.RendererContext.MaterialLoader.LoadTexture(ibl, true);
        var environmentMap = new SceneEnvMap(scene, new AABB(new Vector3(float.MinValue), new Vector3(float.MaxValue)))
        {
            Transform = Matrix4x4.Identity,
            EdgeFadeDists = Vector3.Zero,
            HandShake = 0,
            ProjectionMode = 0,
            EnvMapTexture = texture,
        };

        scene.LightingInfo.AddEnvironmentMap(environmentMap);
        scene.LightingInfo.UseSceneBoundsForSunLightFrustum = true;

        var sunForward = EntityTransformHelper.EulerAnglesToForwardDirection(DefaultSunAngles.AsVector3());
        scene.LightingInfo.LightingData.SunDirection = new Vector4(-sunForward, scene.LightingInfo.GetSunMinRoughness());
        scene.LightingInfo.LightingData.SunColor =
            new Vector4(DefaultSunColor.AsVector3() * DefaultSunColor.W, 1f);

        // Dota's global light shaders have no environment map term, their shadowed side only gets this ambient
        if (scene.RendererContext.FileLoader.GameInfo.Game == Game.Dota)
        {
            scene.LightingInfo.SetHemisphereAmbientLighting(new Vector3(0.6f), new Vector3(0.3f));
        }
    }

    /// <summary>
    /// Allocates GPU resources required for rendering; must be called once before <see cref="Render(Scene.RenderContext)"/>.
    /// </summary>
    public void Initialize()
    {
        ViewBuffer = new UniformBuffer<ViewConstants>(ReservedBufferSlots.View);
        seasonalSnowBuffer = new UniformBuffer<SeasonalSnowConstants>(ReservedBufferSlots.SeasonalSnow);
        Skybox2D = BaseBackground = new SceneBackground(Scene);

        ShadowDepthBuffer = Framebuffer.Prepare(nameof(ShadowDepthBuffer), ShadowTextureSize, ShadowTextureSize, 0, null, ImageFormat.D16);
        ShadowDepthBuffer.DepthLayers = SunCascades.Count;
        ShadowDepthBuffer.Initialize();
        ShadowDepthBuffer.ClearMask = ClearBufferMask.DepthBufferBit;
        Debug.Assert(ShadowDepthBuffer.Depth != null);

        ShadowDepthBuffer.SetShadowDepthSamplerState();
        Textures.Add(new(ReservedTextureSlots.ShadowDepthBufferDepth, "g_tShadowDepthBufferDepth", ShadowDepthBuffer.Depth));

        // Barn light shadow atlas
        BarnLightShadowBuffer = Framebuffer.Prepare(nameof(BarnLightShadowBuffer), 4, 4, 0, null, ImageFormat.D16);
        BarnLightShadowBuffer.Initialize();
        BarnLightShadowBuffer.ClearMask = ClearBufferMask.DepthBufferBit;
        Debug.Assert(BarnLightShadowBuffer.Depth != null);

        BarnLightShadowBuffer.SetShadowDepthSamplerState(true);
        Textures.Add(new(ReservedTextureSlots.BarnLightShadowDepth, "g_tBarnLightShadowDepth", BarnLightShadowBuffer.Depth));

        depthOnlyShader = Scene.RendererContext.ShaderLoader.LoadShader("depth_only");
        depthDownsampleShader = Scene.RendererContext.ShaderLoader.LoadShader("depth_downsample");
        orderIndependentCompositeShader = Scene.RendererContext.ShaderLoader.LoadShader("oit_composite");

        ResolvedSceneColor = RenderTexture.Create(4, 4, ImageFormat.RGBA16161616F, nameof(ResolvedSceneColor));
        ResolvedSceneColor.SetFiltering(TextureMinFilter.Linear, TextureMagFilter.Linear);
        ResolvedSceneColor.SetWrapMode(RsTextureAddressMode.Clamp);

        ResolvedSceneDepth = RenderTexture.Create(4, 4, ImageFormat.R32F, nameof(ResolvedSceneDepth));

        Textures.Add(new(ReservedTextureSlots.SceneColor, "g_tSceneColor", ResolvedSceneColor));
        Textures.Add(new(ReservedTextureSlots.SceneDepth, "g_tSceneDepth", ResolvedSceneDepth));

        SetScreenSpaceAoTexture(null);

        TranslucentDepthBuffer = Framebuffer.Prepare(nameof(TranslucentDepthBuffer), 4, 4, 0, null, ImageFormat.D32);
        TranslucentDepthBuffer.Initialize();
        TranslucentDepthBuffer.ClearMask = ClearBufferMask.DepthBufferBit;
        Textures.Add(new(ReservedTextureSlots.TranslucentSceneDepth, "g_tTranslucentSceneDepth", TranslucentDepthBuffer.Depth!));

        // The game's own target is D24S8; nothing here needs the stencil.
        WaterEffectsBuffer = Framebuffer.Prepare(nameof(WaterEffectsBuffer), 4, 4, 0,
            ImageFormat.RGBA16161616, ImageFormat.D16);
        WaterEffectsBuffer.Initialize();
        WaterEffectsBuffer.ClearColor = WaterEffectsNeutral;

        WaterEffectsBuffer.SetColorSamplerState(TextureMinFilter.Linear, TextureMagFilter.Linear, RsTextureAddressMode.Clamp);
        SetupWaterEffectsTexture();

        EffectsBloomBuffer = Framebuffer.Prepare(nameof(EffectsBloomBuffer), 4, 4, 0,
            ImageFormat.RGBA16161616F, ImageFormat.D16);
        EffectsBloomBuffer.Initialize();
        EffectsBloomBuffer.ClearColor = new Color4(0f, 0f, 0f, 0f);
        EffectsBloomBuffer.SetColorSamplerState(TextureMinFilter.Linear, TextureMagFilter.Linear, RsTextureAddressMode.Clamp);

        BloomAmountBuffer = Framebuffer.Prepare(nameof(BloomAmountBuffer), 4, 4, 0, ImageFormat.R8_UNORM, ImageFormat.D32);
        BloomAmountBuffer.Initialize();
        BloomAmountBuffer.ClearColor = new Color4(0f, 0f, 0f, 0f);
        BloomAmountBuffer.SetColorSamplerState(TextureMinFilter.Nearest, TextureMagFilter.Nearest, RsTextureAddressMode.Clamp);

        depthPyramid.LoadShaders();
        depthPyramid.EnsureSize(256, 256);
    }

    /// <summary>Slots out of <see cref="MaterialLoader.ShaderTextures"/> that have been resolved.</summary>
    private readonly HashSet<ReservedTextureSlots> loadedShaderTextures = [];
    private RenderTexture? morphAtlasTexture;
    private RenderTexture? fogVolumeTexture;

    /// <summary>
    /// Loads any used texture from the <see cref="MaterialLoader.ShaderTextures"/> list.
    /// </summary>
    private void LoadShaderTextures()
    {
        if (loadedShaderTextures.Count == MaterialLoader.ShaderTextures.Count)
        {
            return;
        }

        var declared = RendererContext.ShaderLoader.DeclaredReservedTextures;

        foreach (var (slot, name, path) in MaterialLoader.ShaderTextures)
        {
            if (!declared.Contains(name) || !loadedShaderTextures.Add(slot))
            {
                continue;
            }

            // Not disposed: a caching loader may share this texture with a material still streaming its mips
            var resource = RendererContext.FileLoader.LoadFileCompiled(path);

            var texture = resource != null
                ? RendererContext.MaterialLoader.LoadTexture(resource)
                : RendererContext.MaterialLoader.GetDefaultColor();

            Textures.Add(new(slot, name, texture));
        }
    }

    /// <summary>
    /// Loads the embedded BRDF LUT and cube fog textures, and the game's blue noise where it has one, into <see cref="Textures"/>.
    /// </summary>
    public void LoadRendererResources()
    {
        var rendererAssembly = Assembly.GetAssembly(typeof(RendererContext)) ?? throw new InvalidOperationException("Failed to get renderer assembly");
        const string vtexFileName = "brdf_lut.vtex_c";

        using var brdfStream = rendererAssembly.GetManifestResourceStream("Renderer.Resources." + vtexFileName)
            ?? throw new InvalidOperationException($"Failed to load embedded resource: {vtexFileName}");
        using var brdfLutResource = new Resource() { FileName = vtexFileName };
        brdfLutResource.Read(brdfStream);

        var brdfLutTexture = Scene.RendererContext.MaterialLoader.LoadTexture(brdfLutResource);
        brdfLutTexture.SetWrapMode(RsTextureAddressMode.Clamp);
        Textures.Add(new(ReservedTextureSlots.BRDFLookup, "g_tBRDFLookup", brdfLutTexture));

        using var cubeFogStream = rendererAssembly.GetManifestResourceStream("Renderer.Resources.sky_furnace.vtex_c") ?? throw new InvalidOperationException("Failed to load embedded cube fog texture.");
        using var cubeFogResource = new Resource() { FileName = "default_cube.vtex_c" };
        cubeFogResource.Read(cubeFogStream);

        var defaultCubeTexture = Scene.RendererContext.MaterialLoader.LoadTexture(cubeFogResource);
        Textures.Add(new(ReservedTextureSlots.FogCubeTexture, "g_tFogCubeTexture", defaultCubeTexture));

        const string blueNoiseName = "blue_noise_256.vtex_c";
        var blueNoiseResource = RendererContext.FileLoader.LoadFile("textures/dev/" + blueNoiseName);

        // Preferred from the game, embedded otherwise
        if (blueNoiseResource?.DataBlock is not Texture)
        {
            blueNoiseResource?.Dispose();
            blueNoiseResource = null;
        }

        try
        {
            if (blueNoiseResource == null)
            {
                var blueNoiseStream = rendererAssembly.GetManifestResourceStream("Renderer.Resources." + blueNoiseName)
                    ?? throw new InvalidOperationException($"Failed to load embedded resource: {blueNoiseName}");

                blueNoiseResource = new Resource() { FileName = blueNoiseName };
                blueNoiseResource.Read(blueNoiseStream);
            }

            var blueNoise = Scene.RendererContext.MaterialLoader.LoadTexture(blueNoiseResource);
            Postprocess.BlueNoise = blueNoise;
            Textures.Add(new(ReservedTextureSlots.BlueNoise, "g_tBlueNoise", blueNoise));
        }
        finally
        {
            blueNoiseResource?.Dispose();
        }
    }

    /// <summary>
    /// Switches drawing to a view: its view constants, its scene's buffers, and the camera and scene in
    /// the render context. These must always change together.
    /// </summary>
    private void DrawThrough(in SceneView view, SceneViewState state, ref Scene.RenderContext renderContext)
    {
        BindView(view, state);
        SetFogVolumeTexture(view.Fog.Volumetric?.Volume);
        view.Fog.BindVolumetricFog();
        view.Fog.BindGradientFogTexture();
        state.Scene.SetSceneBuffers();
        state.LightBinner.Bind();

        renderContext.Camera = view.Camera;
        renderContext.Scene = state.Scene;
        renderContext.View = state;
    }

    private void SetFogVolumeTexture(RenderTexture? volume)
    {
        var texture = volume ?? RendererContext.MaterialLoader.GetDefaultBlackVolume();

        if (texture == fogVolumeTexture)
        {
            return;
        }

        fogVolumeTexture = texture;
        Textures.RemoveAll(static t => t.Slot == ReservedTextureSlots.FogVolume);
        Textures.Add(new(ReservedTextureSlots.FogVolume, "g_tFogVolume", texture));
    }

    private void BindView(in SceneView view, SceneViewState state)
    {
        SetViewConstants(view, state);
        UploadViewConstants(view, state);
    }

    private void SetViewConstants(in SceneView view, SceneViewState state)
    {
        Debug.Assert(ViewBuffer != null);

        view.Camera.SetViewConstants(ViewBuffer.Data);

        // The depth pyramid is shared, but each view reprojects it with its own camera
        ViewBuffer.Data.WorldToProjectionPrev = state.DepthPyramidViewProjection;

        // The fog toggle and the weather of the main scene apply to every view
        Scene.SetFogConstants(ViewBuffer.Data, view.Fog, view.FogSpace, view.Camera.Forward);

        ViewBuffer.Data.IsSkybox = view.Sky != null;
        ViewBuffer.Data.RenderMode = Settings.RenderMode;
        ViewBuffer.Data.SceneIndex = (uint)scenes.IndexOf(state.Scene);

        // A sky receives the cascades from where the viewer sees it
        var toViewerWorld = view.Sky?.SkyToWorld ?? Matrix4x4.Identity;

        ViewBuffer.Data.SunShadowsEnabled = view.Sky == null || view.SkyReceivesSunShadows;
        ViewBuffer.Data.WorldToShadow = toViewerWorld * sunCascades.GetShadowMatrix(0);
        ViewBuffer.Data.WorldToShadowCascade1 = toViewerWorld * sunCascades.GetShadowMatrix(1);
        ViewBuffer.Data.WorldToShadowCascade2 = toViewerWorld * sunCascades.GetShadowMatrix(2);
    }

    private void UploadViewConstants(in SceneView view, SceneViewState state)
    {
        Debug.Assert(ViewBuffer != null);

        SetLightCullConstants(state, GetPixelRemap(view));

        ViewBuffer.BindBufferBase();
        ViewBuffer.Update();
    }

    private void SetLightCullConstants(SceneViewState state, Vector4 pixelRemap)
    {
        Debug.Assert(ViewBuffer != null);

        ViewBuffer.Data.LightCull = state.LightBinner.CullConstants;
        ViewBuffer.Data.LightCull.LightCullPixelRemap = pixelRemap;
    }

    private Vector4 GetPixelRemap(in SceneView view)
        => view.BinnedFor is { } binnedFor
            ? view.Camera.GetPixelRemapTo(binnedFor, ViewBuffer!.Data.ViewportSize)
            : ViewConstants.PixelRemapIdentity;

    private void SetViewportConstants(int width, int height, Vector2 sceneDepthFetchScale)
    {
        Debug.Assert(ViewBuffer != null);

        ViewBuffer.Data.ViewportSize = new Vector2(width, height);
        ViewBuffer.Data.InvViewportSize = Vector2.One / ViewBuffer.Data.ViewportSize;
        ViewBuffer.Data.SceneDepthFetchScale = sceneDepthFetchScale;
    }

    private void UpdateViewGpuBuffers(in SceneView view, SceneViewState state)
    {
        Debug.Assert(ViewBuffer != null);

        var scene = state.Scene;

        SetViewConstants(view, state);

        var cullWidth = (int)ViewBuffer.Data.ViewportSize.X;
        var cullHeight = (int)ViewBuffer.Data.ViewportSize.Y;

        // The main scene's tile culling toggle applies to every view
        state.LightBinner.Update(ViewBuffer.Data, cullWidth, cullHeight, Settings.EnableTiledLightCulling);

        UploadViewConstants(view, state);

        if (MeshletCullFrustumFor(view) is { } meshletCullFrustum)
        {
            if (scene.DrawMeshletsIndirect)
            {
                using var _ = new GLDebugGroup("Cull Meshlet Draws");
                state.MeshletCullGpu(meshletCullFrustum);
            }

            if (scene.CompactMeshletDraws)
            {
                using var _ = new GLDebugGroup("Compact Meshlet Draws");
                state.CompactIndirectDraws();
            }
        }

        // Also writes the all visible mask when tile culling is off, so it runs even with the cull frozen
        using (new GLDebugGroup("Cull Tiles and Depth Bins"))
        {
            state.LightBinner.Dispatch();
        }
    }

    /// <summary>Updates every view's per-frame GPU state, leaving the main view bound.</summary>
    private void UpdatePerViewGpuBuffers(ReadOnlySpan<SceneView> views, float deltaTime)
    {
        Debug.Assert(ViewBuffer != null);

        var mainCamera = views[0].Camera;

        // Skip occlusion culling if the camera moved too much -- we use last frame depth
        var moveDelta = ViewBuffer.Data.CameraPosition - mainCamera.Location;
        var eyeDelta = ViewBuffer.Data.CameraDirWs - mainCamera.Forward;

        if (moveDelta.LengthSquared() > 5000f || eyeDelta.LengthSquared() > 0.5f)
        {
            foreach (var view in views)
            {
                foreach (var state in view.States)
                {
                    state.DepthPyramidValid = false;
                }
            }
        }

        // Before the binning, which wants decals on moving entities where the entity is drawn this frame
        Scene.ProjectedDecals.Update(Uptime);

        // Backwards, so the first scene of the main view is left bound
        for (var i = views.Length - 1; i >= 0; i--)
        {
            var states = views[i].States;
            var isSky = views[i].Sky != null;

            // Named per view, as both views run the same cull passes
            using var _ = new GLDebugGroup(isSky ? "3D Sky Scene Cull" : "Main Scene Cull", collapsed: isSky);

            for (var j = states.Count - 1; j >= 0; j--)
            {
                states[j].Scene.UpdateLightingBuffer();
                UpdateViewGpuBuffers(views[i], states[j]);
            }
        }

        // With the main view bound, which the fog grid is built for
        if (Scene.FogInfo.Volumetric is { } volumetricFog)
        {
            if (Settings.FogEnabled && Settings.VolumetricFogEnabled)
            {
                using var _ = new GLDebugGroup("Volumetric Fog");
                Debug.Assert(BarnLightShadowBuffer?.Depth != null);
                volumetricFog.Render(Scene, mainCamera, BarnLightShadowBuffer.Depth, FogShadowBuffer?.Depth);
            }
            else
            {
                volumetricFog.Dispose();
            }
        }

        if (Postprocess != null)
        {
            Postprocess.State = Scene.PostProcessInfo.CurrentState;
            Postprocess.ResolveColorCorrection(Scene.PostProcessInfo.ActiveLuts);
            Postprocess.CalculateTonemapScalar(deltaTime);
        }
    }

    private void RenderOpaqueLayer(in SceneView view, ref Scene.RenderContext renderContext, Shader? depthOnlyShader = null, bool withScreenSpaceAo = false)
    {
        foreach (var state in view.States)
        {
            DrawThrough(view, state, ref renderContext);

            Action<Framebuffer>? afterDepthPrepass = null;

            if (withScreenSpaceAo && state.WantsSsao && !screenSpaceAoComputed)
            {
                afterDepthPrepass = computeScreenSpaceAo;
            }

            state.RenderOpaqueLayer(renderContext, depthOnlyShader, afterDepthPrepass);
        }
    }

    private void RenderSkyOccluders(in SceneView view, ref Scene.RenderContext renderContext, bool restoreDepth)
    {
        foreach (var state in view.States)
        {
            if (!state.HasSkyOccluders)
            {
                continue;
            }

            DrawThrough(view, state, ref renderContext);

            if (restoreDepth)
            {
                state.RenderSkyOccluderDepth(renderContext, depthOnlyShader);
            }
            else
            {
                state.RenderSkyOccluderMask(renderContext, depthOnlyShader);
            }
        }
    }

    /// <summary>Resolves the depth of the prepass that just drew and computes the occlusion from it. The opaque draws that follow sample the result.</summary>
    private void ComputeScreenSpaceAo(Framebuffer framebuffer)
    {
        Debug.Assert(ResolvedSceneDepth != null);

        screenSpaceAoComputed = true;

        GrabFramebufferCopy(framebuffer, copyColor: false, copyDepth: true);
        screenSpaceAo.Run(ResolvedSceneDepth);

        SetScreenSpaceAoTexture(screenSpaceAo.Result);
    }

    private void SetScreenSpaceAoTexture(RenderTexture? texture)
    {
        Textures.RemoveAll(static t => t.Slot == ReservedTextureSlots.Ssao);
        Textures.Add(new(ReservedTextureSlots.Ssao, "g_tSsao", texture ?? RendererContext.MaterialLoader.GetDefaultMask()));
    }

    // Translucents sort per scene, so a later scene draws over an earlier one
    private void RenderTranslucentLayer(in SceneView view, ref Scene.RenderContext renderContext)
    {
        // Not the 3D sky, which draws in its own depth range, nor the passes that replace or count the shaders
        var orderIndependent = view.Sky == null
            && renderContext.ReplacementShader == null
            && renderContext.OverdrawShader == null
            && ReferenceEquals(renderContext.Framebuffer, MainFramebuffer);

        foreach (var state in view.States)
        {
            DrawThrough(view, state, ref renderContext);

            state.RenderOpaqueRefractLayer(renderContext);
            state.RenderWaterLayer(renderContext);

            using var _ = GraphicsContext.RenderState.Scope(depthWrite: false, blend: true);

            state.RenderTranslucentLayer(renderContext with { OrderIndependentTranslucency = orderIndependent });

            if (orderIndependent && state.HasOrderIndependentFills)
            {
                RenderOrderIndependentFills(state, renderContext.Framebuffer);
            }
        }
    }

    /// <summary>
    /// Draws the fills that skipped the sorted translucent layer in one pass that keeps the two nearest fragments
    /// of each pixel and counts them all, and then blends them over the scene as sorted layers of
    /// <see cref="ShapeSceneNode.OrderIndependentFillAlpha"/> would. The shapes' edge lines go over them last.
    /// </summary>
    private void RenderOrderIndependentFills(SceneViewState state, Framebuffer sceneFramebuffer)
    {
        using var _ = new GLDebugGroup("Order Independent Fills");

        var layers = PrepareOrderIndependentLayers(sceneFramebuffer.Width, sceneFramebuffer.Height);
        GL.BindImageTexture(OrderIndependentLayersImageUnit, layers.Handle, 0, true, 0, TextureAccess.ReadWrite, SizedInternalFormat.R32ui);

        // The fills only write the layers, still testing against the scene depth
        using (GraphicsContext.RenderState.Scope(colorWriteMask: RsColorWriteEnableBits.None))
        {
            state.RenderOrderIndependentFills();
        }

        GL.MemoryBarrier(MemoryBarrierFlags.ShaderImageAccessBarrierBit);

        // The composite outputs the premultiplied color of the layers, and the fraction of the scene they let through as alpha
        using (GraphicsContext.RenderState.Scope(fillMode: RsFillMode.Solid, cullMode: RsCullMode.None, depthTest: false, srcBlend: RsBlendMode.One, dstBlend: RsBlendMode.SrcAlpha))
        {
            orderIndependentCompositeShader.Use();

            GL.BindVertexArray(RendererContext.MeshBufferCache.EmptyVAO);
            GL.DrawArrays(PrimitiveType.Triangles, 0, 3);
        }

        // The lines go over the composite, and read the layers to fade behind the fills in front of them
        using (new GLDebugGroup("Order Independent Lines"))
        using (GraphicsContext.RenderState.Scope(srcBlend: RsBlendMode.SrcAlpha, dstBlend: RsBlendMode.InvSrcAlpha))
        {
            state.RenderOrderIndependentLines();
        }
    }

    /// <summary>Clears the order independent layers, created or recreated to match the scene size.</summary>
    private RenderTexture PrepareOrderIndependentLayers(int width, int height)
    {
        if (orderIndependentLayers == null || orderIndependentLayers.Width != width || orderIndependentLayers.Height != height)
        {
            orderIndependentLayers?.Delete();
            orderIndependentLayers = RenderTexture.Create3D(TextureTarget.Texture2DArray, width, height, 3, ImageFormat.R32_UINT, 1, "OrderIndependentLayers");
        }

        GL.ClearTexImage(orderIndependentLayers.Handle, 0, PixelFormat.RedInteger, PixelType.UnsignedInt, IntPtr.Zero);

        return orderIndependentLayers;
    }

    /// <summary>
    /// Removes every entity, every spawn group, and the lighting volumes, post process info and projected decals
    /// the entities registered with the scene. The loaded world stays in place for the entities to spawn again.
    /// </summary>
    public void RemoveEntities()
    {
        EntitySystem.RemoveAllEntities();
        Scene.ClearEntityState();
    }

    /// <summary>
    /// Empties the entity world and every scene, leaving the renderer ready to load something else.
    /// </summary>
    public void Clear()
    {
        // The scenes go first: emptying them leaves the entities nothing to unhook themselves from
        foreach (var scene in scenes)
        {
            scene.Clear();
        }

        // Takes back the scenes of the spawn groups through RemoveScene
        EntitySystem.Clear();

        DeleteViewStates();
        DeleteSkyOverrides();

        scenes.Clear();
        scenes.Add(Scene);
    }

    private void DeleteViewStates()
    {
        foreach (var view in barnLightFaceViews)
        {
            view.States[0].Delete();
        }

        barnLightFaceViews.Clear();
        barnLightFaceViewCount = 0;

        fogShadowState?.Delete();
        fogShadowState = null;

        snowOcclusionState?.Delete();
        snowOcclusionState = null;
        snowOcclusionNodeCount = null;

        foreach (var states in allViewStates)
        {
            foreach (var state in states.Values)
            {
                state.Delete();
            }

            states.Clear();
        }
    }

    /// <summary>
    /// Renders the opaque and translucent layers of the main view to <see cref="MainFramebuffer"/>.
    /// </summary>
    public void DrawMainScene()
    {
        if (MainFramebuffer is null)
        {
            throw new InvalidOperationException("MainFramebuffer must be set before rendering");
        }

        var renderContext = new Scene.RenderContext
        {
            Camera = Camera,
            Framebuffer = MainFramebuffer,
            Scene = Scene,
            Textures = Textures,
        };

        LoadShaderTextures();

        var views = CollectViews(Camera);
        UpdatePerViewGpuBuffers(views, DeltaTime);

        var mainView = views[0];

        RenderOpaqueLayer(mainView, ref renderContext);

        // No grab of its own, so resolve the depth the water effects pass occludes against.
        if (NeedsWaterEffectsMap(mainView))
        {
            GrabFramebufferCopy(renderContext.Framebuffer, false, true);
        }

        RenderWaterEffectsMap(mainView, renderContext);
        RenderTranslucentLayer(mainView, ref renderContext);
    }

    /// <summary>
    /// Renders the scene to the specified framebuffer. The result will be in linear space.
    /// </summary>
    /// <param name="framebuffer">Framebuffer with hdr color support.</param>
    public void Render(Framebuffer framebuffer)
    {
        var renderContext = new Scene.RenderContext
        {
            Camera = Camera,
            Framebuffer = framebuffer,
            Scene = Scene,
            Textures = Textures,
        };

        Render(renderContext);
    }

    /// <summary>
    /// Renders shadows and then the full scene using the provided render context.
    /// </summary>
    public void Render(Scene.RenderContext renderContext)
    {
        LoadShaderTextures();

        CullClutter(renderContext.Camera);

        RenderSceneShadows(renderContext);
        RenderBarnLightShadows(renderContext);
        RenderFogLightShadows(renderContext);
        RenderSnowOcclusion(renderContext);

        RenderScenesWithView(renderContext);
    }

    /// <summary>Thins the clutter of every scene the views of this frame draw, as seen from each scene's own view.</summary>
    private void CullClutter(Camera camera)
    {
        scenesCulled.Clear();

        foreach (var view in CollectViews(camera))
        {
            foreach (var state in view.States)
            {
                if (scenesCulled.Add(state.Scene) && state.Scene is { ClutterCuller: { } culler, TransformBufferGpu: { } transforms })
                {
                    using var _ = new GLDebugGroup("Cull Clutter");
                    culler.Cull(view.Camera, transforms);
                }
            }
        }
    }

    /// <summary>
    /// Renders every view using the camera and framebuffer specified in the render context.
    /// </summary>
    public void RenderScenesWithView(Scene.RenderContext renderContext)
    {
        if (ViewBuffer == null)
        {
            throw new InvalidOperationException("Initialize() must be called before rendering");
        }

        // Picking can get here before the first Render has loaded the shader textures
        LoadShaderTextures();

        var (w, h) = (renderContext.Framebuffer.Width, renderContext.Framebuffer.Height);

        GraphicsContext.RenderState.SetViewport(0, 0, w, h);
        SetViewportConstants(w, h, Vector2.One);

        using var frameScope = GraphicsContext.RenderState.Scope(multisampleEnable: renderContext.Framebuffer.NumSamples > 1);
        renderContext.Framebuffer.BindAndClear();

        var isMainFramebuffer = ReferenceEquals(renderContext.Framebuffer, MainFramebuffer);
        var isMaterialPass = renderContext.ReplacementShader == null && isMainFramebuffer;
        var isStandardPass = isMaterialPass && renderContext.OverdrawShader == null;

        if (!isStandardPass)
        {
            PerfStats.Active.SuspendTriangleCounter();
        }

        var isWireframe = IsWireframe && isStandardPass; // To avoid toggling it mid frame
        MeterSceneLuminance = isStandardPass && Postprocess.State.ExposureSettings.AutoExposureEnabled;

        // TODO: check if renderpass allows wireframe mode
        // TODO+: replace wireframe shaders with solid color
        var wireframeScope = isWireframe
            ? GraphicsContext.RenderState.Scope(fillMode: RsFillMode.Wireframe)
            : default;

        var views = CollectViews(renderContext.Camera);
        var mainView = views[0];

        var mainState = mainView.States[0];

        UpdatePerViewGpuBuffers(views, DeltaTime);

        ViewmodelCamera.CopyFrom(mainView.Camera);
        ViewmodelCamera.FieldOfView = ComputeViewmodelFov();
        ViewmodelCamera.CreateProjectionMatrix();
        ViewmodelCamera.RecalculateMatrices();

        using (new GLDebugGroup("Main Scene Opaque Render"))
        {
            screenSpaceAoComputed = false;
            SetScreenSpaceAoTexture(null);

            var withScreenSpaceAo = isMaterialPass && Settings.EnableScreenSpaceAo;
            RenderOpaqueLayer(mainView, ref renderContext, isMaterialPass ? depthOnlyShader : null, withScreenSpaceAo);

            if (isStandardPass && !isWireframe && Settings.SeasonalSnow && seasonalSnow != null)
            {
                DrawThrough(mainView, mainState, ref renderContext);
                seasonalSnow.RenderSnowfall(mainView.Camera, RendererContext.MeshBufferCache.EmptyVAO);
            }
        }

        var skyOccluders = isMaterialPass && !isWireframe && renderContext.Framebuffer.DepthFormat == ImageFormat.D32FS8;

        if (skyOccluders)
        {
            RenderSkyOccluders(mainView, ref renderContext, restoreDepth: false);
        }

        //using (new GLDebugGroup("Sky Render"))
        {
            GraphicsContext.RenderState.SetDepthRange(DepthRange.Sky);

            SceneView? skyView = Settings.ShowSkybox && views.Length > 1 ? views[1] : null;
            var copyColor = false;
            var copyDepth = ForceResolveSceneDepth;

            foreach (var view in views)
            {
                foreach (var state in view.States)
                {
                    copyColor |= state.WantsSceneColor;
                    copyDepth |= state.WantsSceneDepth;
                }
            }

            if (skyView is { } skyOpaque)
            {
                using (new GLDebugGroup("3D Sky Scene"))
                {
                    RenderOpaqueLayer(skyOpaque, ref renderContext);
                }
            }

            DrawThrough(mainView, mainState, ref renderContext);

            // The sky draws with its own shader, which would write colors into the ids of a replacement pass
            if (!isWireframe && renderContext.ReplacementShader == null)
            {
                using (new GLDebugGroup("2D Sky Render"))
                {
                    BackgroundFor(views)?.Render(Settings.FogEnabled ? Scene.FogInfo.LinearFog : null, mainView.Camera);
                }
            }

            // The 2D sky only fills pixels no depth was written to, so it goes before the translucents that do not write any
            if (skyView is { } skyTranslucent)
            {
                var skyWantsSceneTextures = false;

                foreach (var state in skyTranslucent.States)
                {
                    skyWantsSceneTextures |= state.WantsSceneColor || state.WantsSceneDepth;
                }

                if (isMainFramebuffer && skyWantsSceneTextures)
                {
                    GrabFramebufferCopy(renderContext.Framebuffer, copyColor, copyDepth);
                }

                using (new GLDebugGroup("3D Sky Scene Translucent Render"))
                {
                    RenderTranslucentLayer(skyTranslucent, ref renderContext);
                }
            }

            if (skyOccluders)
            {
                using var sceneRange = GraphicsContext.RenderState.ScopeDynamic(depthRange: DepthRange.Scene);

                RenderSkyOccluders(mainView, ref renderContext, restoreDepth: true);
            }

            if (isMainFramebuffer)
            {
                var generateDepthPyramid = Settings.EnableOcclusionCulling
                    && Scene.DrawMeshletsIndirect
                    && LockedCullFrustum == null
                    && !Settings.DisableAllCulling
                    && Uptime >= OcclusionCullWarmupSeconds;

                copyDepth |= generateDepthPyramid || NeedsWaterEffectsMap(mainView) || NeedsLayerMap(mainView, RenderLayer.Bloom) || NeedsLayerMap(mainView, RenderLayer.BloomAmount);

                var depthPyramidValid = !Settings.DisableAllCulling && (generateDepthPyramid || LockedCullFrustum != null);

                foreach (var view in views)
                {
                    foreach (var state in view.States)
                    {
                        state.DepthPyramidValid = depthPyramidValid;
                    }
                }

                GrabFramebufferCopy(renderContext.Framebuffer, copyColor, copyDepth);

                if (generateDepthPyramid)
                {
                    Debug.Assert(ResolvedSceneColor != null && ResolvedSceneDepth != null);
                    depthPyramid.EnsureSize(renderContext.Framebuffer.Width, renderContext.Framebuffer.Height);
                    depthPyramid.Generate(ResolvedSceneDepth);

                    // All views were drawn into the same depth buffer, so they share the pyramid
                    foreach (var view in views)
                    {
                        foreach (var state in view.States)
                        {
                            state.DepthPyramid = depthPyramid.Texture;
                            state.DepthPyramidViewProjection = view.Camera.ViewProjectionMatrix;
                            state.DepthPyramidValid = true;
                        }
                    }
                }

                // After the grab, so it occludes against the depth resolved there rather than resolving
                // its own. The particles are scene geometry, not sky.
                GraphicsContext.RenderState.SetDepthRange(DepthRange.Scene);
                RenderWaterEffectsMap(mainView, renderContext);
            }

            GraphicsContext.RenderState.SetDepthRange(DepthRange.Scene);
        }

        using (new GLDebugGroup("Main Scene Translucent Render"))
        {
            // Only the main framebuffer has its depth grabbed for decals to read
            var drawDecals = isStandardPass && !isWireframe && Scene.ProjectedDecals.Count > 0;
            var decalTranslucentSurfaces = drawDecals && RenderTranslucentSceneDepth(mainView, ref renderContext);

            if (drawDecals)
            {
                DrawThrough(mainView, mainState, ref renderContext);
                Scene.ProjectedDecals.Render(renderContext);
            }

            RenderTranslucentLayer(mainView, ref renderContext);

            if (decalTranslucentSurfaces)
            {
                DrawThrough(mainView, mainState, ref renderContext);
                Scene.ProjectedDecals.Render(renderContext, translucentSurfaces: true);
            }
        }

        using (new GLDebugGroup("Viewmodel"))
        {
            GraphicsContext.RenderState.SetDepthRange(DepthRange.Viewmodel);

            DrawThrough(ViewmodelView(mainView), mainState, ref renderContext);
            mainState.RenderViewmodelOpaqueLayer(renderContext, isMaterialPass ? depthOnlyShader : null);
            mainState.RenderViewmodelTranslucentLayer(renderContext);

            GraphicsContext.RenderState.SetDepthRange(DepthRange.Scene);

            DrawThrough(mainView, mainState, ref renderContext);
        }

        if (renderContext.ReplacementShader == null)
        {
            RenderScreenSpaceLayer(mainView, ref renderContext);
        }

        wireframeScope.Dispose();

        if (isStandardPass)
        {
            RenderEffectsBloomMap(mainView, renderContext);
            RenderBloomAmountMap(mainView, renderContext);
        }

        if (isStandardPass)
        {
            var overlayBatch = ValveResourceFormat.Renderer.LightTilesOverlay.BatchFor(Settings.RenderMode);

            if (overlayBatch != ValveResourceFormat.Renderer.LightTilesOverlay.Batch.None)
            {
                var mainBinner = mainState.LightBinner;
                var (tileBase, words) = mainBinner.GetOverlayRegion(
                    overlayBatch == ValveResourceFormat.Renderer.LightTilesOverlay.Batch.EnvMaps);

                LightTilesOverlay.Render(mainBinner.CullBits, tileBase, words);
            }

            foreach (var view in views)
            {
                foreach (var state in view.States)
                {
                    state.LightBinner.SubmitVisibilityReadback();
                }
            }
        }
        else
        {
            PerfStats.Active.ResumeTriangleCounter();
        }
    }

    private float ComputeViewmodelFov()
    {
        var fovRatio = RendererContext.FieldOfView / 90f;

        return RendererContext.ViewmodelFieldOfView * fovRatio;
    }

    /// <summary>
    /// Renders opaque shadow casters for the directional (sun) light into <see cref="ShadowDepthBuffer"/>.
    /// </summary>
    public void RenderSceneShadows(Scene.RenderContext renderContext)
    {
        if (ShadowDepthBuffer is null || ViewBuffer is null)
        {
            throw new InvalidOperationException("Initialize() must be called before rendering");
        }

        using var _ = GraphicsContext.RenderState.Scope(multisampleEnable: ShadowDepthBuffer.NumSamples > 1,
            slopeScaledDepthBias: -2f);

        using var shadowDepth = GraphicsContext.RenderState.ScopeDynamic(DepthRange.Full);

        GraphicsContext.RenderState.SetViewport(0, 0, ShadowDepthBuffer.Width, ShadowDepthBuffer.Height);
        ShadowDepthBuffer.Bind(FramebufferTarget.Framebuffer);

        renderContext.Framebuffer = ShadowDepthBuffer;
        renderContext.Scene = Scene;

        ViewBuffer.Data.SunLightShadowBias = sunCascades.ShadowBias;

        using (new GLDebugGroup("Direct Light Shadows"))
        {
            for (var cascade = 0; cascade < SunCascades.Count; cascade++)
            {
                ShadowDepthBuffer.AttachDepthLayer(cascade);
                GL.Clear(ClearBufferMask.DepthBufferBit);

                if (cascade >= sunCascadeViewCount)
                {
                    continue;
                }

                PerfStats.Active.Count(Counter.DirectionalShadowMap);

                RenderSunCascadeCasters(renderContext, sunCascadeViews[cascade]);

                if (sunCascadeSkyViews[cascade] is { } skyView)
                {
                    RenderSunCascadeCasters(renderContext, skyView);
                }
            }
        }
    }

    private void RenderSunCascadeCasters(Scene.RenderContext renderContext, in SceneView view)
    {
        Debug.Assert(ViewBuffer != null);

        ViewBuffer.Data.WorldToProjection = (view.Sky?.SkyToWorld ?? Matrix4x4.Identity) * view.Camera.ViewProjectionMatrix;
        ViewBuffer.Update();

        foreach (var state in view.States)
        {
            using var cull = GraphicsContext.RenderState.Scope(cullMode: ShadowCullMode(state.Scene));

            renderContext.Scene = state.Scene;
            state.Scene.BindDrawBuffers();
            state.RenderShadowCasters(renderContext, depthOnlyShader, shadowCasterDraws);
        }
    }

    /// <summary>Lightmapped scenes cast shadows with each material's own cull state, and the rest from both sides.</summary>
    /// <remarks>Without a lightmap to fill them in, single sided geometry facing away from the light would leak it.</remarks>
    private static RsCullMode? ShadowCullMode(Scene scene) => scene.LightingInfo.HasValidLightmaps ? null : RsCullMode.None;

    /// <summary>Like <see cref="ShadowCullMode"/>, for the barn light projections, which are left handed.</summary>
    /// <remarks>The mirrored projection reverses the winding, so culling front faces actually culls the back faces.</remarks>
    private static RsCullMode BarnLightShadowCullMode(Scene scene) => scene.LightingInfo.HasValidLightmaps ? RsCullMode.Front : RsCullMode.None;

    private void RenderBarnLightShadows(Scene.RenderContext renderContext)
    {
        Debug.Assert(ViewBuffer != null);

        if (barnLightFaceViewCount == 0)
        {
            return;
        }

        using var _ = new GLDebugGroup("Barn Light Shadows");
        Debug.Assert(BarnLightShadowBuffer != null);

        // The barn shadow atlas uses forward depth, unlike the reverse-Z main view.
        using var forwardDepth = GraphicsContext.RenderState.Scope(depthFunc: RsComparison.FartherEqual,
            slopeScaledDepthBias: 2f, multisampleEnable: BarnLightShadowBuffer.NumSamples > 1, cullMode: BarnLightShadowCullMode(Scene));

        using var atlasDepth = GraphicsContext.RenderState.ScopeDynamic(DepthRange.Full, clearDepth: 1f, scissorTest: true);

        BarnLightShadowBuffer.Bind(FramebufferTarget.Framebuffer);

        var atlasSize = Scene.LightingInfo.BarnLightShadowAtlasSize;

        if (BarnLightShadowBuffer.Resize(atlasSize, atlasSize))
        {
            Textures.RemoveAll(t => t.Slot == ReservedTextureSlots.BarnLightShadowDepth);
            Textures.Add(new(ReservedTextureSlots.BarnLightShadowDepth, "g_tBarnLightShadowDepth", BarnLightShadowBuffer.Depth!));
        }

        GraphicsContext.RenderState.SetViewport(0, 0, BarnLightShadowBuffer.Width, BarnLightShadowBuffer.Height);
        GraphicsContext.RenderState.SetScissor(0, 0, BarnLightShadowBuffer.Width, BarnLightShadowBuffer.Height);
        GL.Clear(ClearBufferMask.DepthBufferBit);

        // The sun pass leaves the buffers of whichever scene cast last bound
        renderContext.Scene = Scene;
        Scene.BindDrawBuffers();

        for (var face = 0; face < barnLightFaceViewCount; face++)
        {
            var view = barnLightFaceViews[face];
            var region = barnLightFaceRegions[face];

            PerfStats.Active.Count(Counter.BarnShadowMap);

            GraphicsContext.RenderState.SetViewport(region.X, region.Y, region.Width, region.Height);
            GraphicsContext.RenderState.SetScissor(region.X, region.Y, region.Width, region.Height);

            ViewBuffer.Data.WorldToProjection = view.Camera.ViewProjectionMatrix;
            ViewBuffer.Update();

            view.States[0].RenderShadowCasters(renderContext, depthOnlyShader, shadowCasterDraws);
        }
    }

    /// <summary>Renders the shadow maps of the lights the volumetric fog shadows into <see cref="FogShadowBuffer"/>.</summary>
    private void RenderFogLightShadows(Scene.RenderContext renderContext)
    {
        Debug.Assert(ViewBuffer != null);

        if (!Settings.FogEnabled || !Settings.VolumetricFogEnabled || Scene.FogInfo.Volumetric is not { } volumetricFog)
        {
            return;
        }

        // The maps stay in the atlas between frames, so a new atlas has none of them
        if (FogShadowBuffer == null && volumetricFog.UsesShadowAtlas)
        {
            FogShadowBuffer = Framebuffer.Prepare(nameof(FogShadowBuffer), VolumetricFog.ShadowAtlasSize, VolumetricFog.ShadowAtlasSize, 0, null, ImageFormat.D16);
            FogShadowBuffer.Initialize();
            FogShadowBuffer.ClearMask = ClearBufferMask.DepthBufferBit;
            FogShadowBuffer.SetShadowDepthSamplerState(true);
            volumetricFog.InvalidateShadows();
        }

        volumetricFog.PrepareShadows(Scene, renderContext.Camera);

        var faces = volumetricFog.ShadowFaces;

        if ((faces.IsEmpty && !Prewarming) || FogShadowBuffer == null)
        {
            return;
        }

        using var _ = new GLDebugGroup("Fog Light Shadows");

        fogShadowState ??= new SceneViewState(Scene, shadowCasters: true);

        using var forwardDepth = GraphicsContext.RenderState.Scope(depthFunc: RsComparison.FartherEqual,
            slopeScaledDepthBias: 2f, multisampleEnable: false, cullMode: BarnLightShadowCullMode(Scene));

        using var atlasDepth = GraphicsContext.RenderState.ScopeDynamic(DepthRange.Full, clearDepth: 1f, scissorTest: true);

        FogShadowBuffer.Bind(FramebufferTarget.Framebuffer);

        renderContext.Scene = Scene;
        Scene.BindDrawBuffers();

        foreach (var face in faces)
        {
            var region = face.Region;

            GraphicsContext.RenderState.SetViewport(region.X, region.Y, region.Width, region.Height);
            GraphicsContext.RenderState.SetScissor(region.X, region.Y, region.Width, region.Height);
            GL.Clear(ClearBufferMask.DepthBufferBit);

            fogShadowFrustum.Update(face.WorldToProjection);
            fogShadowState.CollectShadowCasters(fogShadowFrustum, includeStatic: true,
                Scene.VisibilityBoxes.PrepareSecondaryView(face.Eye), Vector3.Zero, cullAggregatesOnGpu: false, renderContext.Camera);

            ViewBuffer.Data.WorldToProjection = face.WorldToProjection;
            ViewBuffer.Update();

            fogShadowState.RenderShadowCasters(renderContext, depthOnlyShader, shadowCasterDraws);
        }

        // Lights out of view at load get no maps, so prewarm draws every caster into the atlas once
        if (Prewarming)
        {
            GraphicsContext.RenderState.SetViewport(0, 0, FogShadowBuffer.Width, FogShadowBuffer.Height);
            GraphicsContext.RenderState.SetScissor(0, 0, FogShadowBuffer.Width, FogShadowBuffer.Height);
            GL.Clear(ClearBufferMask.DepthBufferBit);

            fogShadowState.CollectShadowCasters(noCullFrustum, includeStatic: true,
                Scene.VisibilityBoxes.PrepareSecondaryView(renderContext.Camera.Location), Vector3.Zero, cullAggregatesOnGpu: false, renderContext.Camera);

            ViewBuffer.Data.WorldToProjection = renderContext.Camera.ViewProjectionMatrix;
            ViewBuffer.Update();

            fogShadowState.RenderShadowCasters(renderContext, depthOnlyShader, shadowCasterDraws);

            // The draw overwrote the maps kept in the atlas
            volumetricFog.InvalidateShadows();
        }
    }

    /// <summary>
    /// Renders the scene seen from straight above into the occlusion map of the seasonal snow, whenever the snow is
    /// turned on or the static geometry changes.
    /// </summary>
    private void RenderSnowOcclusion(Scene.RenderContext renderContext)
    {
        Debug.Assert(ViewBuffer != null && seasonalSnowBuffer != null);

        if (!Settings.SeasonalSnow || !HasSeasonalSnow)
        {
            if (seasonalSnow != null && snowOcclusionNodeCount != null)
            {
                seasonalSnowBuffer.Data = seasonalSnow.GetConstants(enabled: false);
                snowOcclusionNodeCount = null;
            }

            return;
        }

        if (seasonalSnow == null)
        {
            seasonalSnow = SeasonalSnow.Load(Scene);
            Debug.Assert(seasonalSnow != null);

            Textures.AddRange(seasonalSnow.Textures);
        }

        if (snowOcclusionNodeCount == Scene.StaticSet.Count)
        {
            return;
        }

        var bounds = Scene.StaticSet.GetBounds();

        if (bounds.Size.MaxComponent() <= 0f)
        {
            return;
        }

        snowOcclusionNodeCount = Scene.StaticSet.Count;
        seasonalSnow.FitOcclusion(bounds);

        using var _ = new GLDebugGroup("Seasonal Snow Occlusion");

        if (snowOcclusionState == null)
        {
            snowOcclusionState = new SceneViewState(Scene, shadowCasters: true) { SnowOcclusion = true };
            Scene.VisibilityBoxes.BuildView(snowOcclusionState.VisibilityBoxes, null);
        }

        using var occlusionState = GraphicsContext.RenderState.Scope(multisampleEnable: false, slopeScaledDepthBias: -2f, cullMode: RsCullMode.None);
        using var occlusionDepth = GraphicsContext.RenderState.ScopeDynamic(DepthRange.Full);

        var occlusionBuffer = seasonalSnow.OcclusionBuffer;
        GraphicsContext.RenderState.SetViewport(0, 0, occlusionBuffer.Width, occlusionBuffer.Height);
        occlusionBuffer.Bind(FramebufferTarget.Framebuffer);
        GL.Clear(ClearBufferMask.DepthBufferBit);

        renderContext.Scene = Scene;
        Scene.BindDrawBuffers();

        snowOcclusionFrustum.Update(seasonalSnow.WorldToOcclusionClip);
        snowOcclusionState.CollectShadowCasters(snowOcclusionFrustum, includeStatic: true, snowOcclusionState.VisibilityBoxes, Vector3.Zero,
            cullAggregatesOnGpu: false, renderContext.Camera);

        ViewBuffer.Data.WorldToProjection = seasonalSnow.WorldToOcclusionClip;
        ViewBuffer.Update();

        snowOcclusionState.RenderShadowCasters(renderContext, depthOnlyShader, shadowCasterDraws);

        seasonalSnowBuffer.Data = seasonalSnow.GetConstants(enabled: true);
    }

    private void UpdateMorphAtlas()
    {
        var atlas = RendererContext.MorphAtlas;
        atlas.Render();

        // Growing the atlas replaces its texture
        if (atlas.Texture is { } texture && texture != morphAtlasTexture)
        {
            morphAtlasTexture = texture;
            Textures.RemoveAll(static t => t.Slot == ReservedTextureSlots.MorphCompositeTexture);
            Textures.Add(new(ReservedTextureSlots.MorphCompositeTexture, "g_tCompositeMorphTextureAtlas", texture));
        }
    }

    /// <summary>Points the reserved <c>g_tWaterEffectsMap</c> slot at the current color attachment.</summary>
    private void SetupWaterEffectsTexture()
    {
        Debug.Assert(WaterEffectsBuffer?.Color != null);

        Textures.RemoveAll(static t => t.Slot == ReservedTextureSlots.WaterEffectsMap);
        Textures.Add(new(ReservedTextureSlots.WaterEffectsMap, "g_tWaterEffectsMap", WaterEffectsBuffer.Color));
    }

    private static bool NeedsWaterEffectsMap(in SceneView view)
    {
        var hasWater = false;
        var hasWaterEffects = false;

        foreach (var state in view.States)
        {
            hasWater |= state.HasWater;
            hasWaterEffects |= state.HasWaterEffects;
        }

        return hasWater && hasWaterEffects;
    }

    private static bool NeedsLayerMap(in SceneView view, RenderLayer layer)
    {
        foreach (var state in view.States)
        {
            if (HasLayerDraws(state, layer))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Draws the effects bloom layer into <see cref="EffectsBloomBuffer"/> and hands it to the post
    /// process. A frame with nothing in the layer hands over nothing, so the bloom pass skips it.
    /// </summary>
    private void RenderEffectsBloomMap(in SceneView view, Scene.RenderContext renderContext)
    {
        Debug.Assert(EffectsBloomBuffer != null);

        if (!NeedsLayerMap(view, RenderLayer.Bloom))
        {
            Postprocess.EffectsBloom = null;
            return;
        }

        using var _ = new GLDebugGroup("Effects Bloom");

        EffectsBloomBuffer.Resize(
            Math.Max(1, MathUtils.DivideRoundUp(renderContext.Framebuffer.Width, EffectsBloomDownsample)),
            Math.Max(1, MathUtils.DivideRoundUp(renderContext.Framebuffer.Height, EffectsBloomDownsample)));

        RenderReducedResolutionLayer(view, renderContext, EffectsBloomBuffer, new Vector2(EffectsBloomDownsample), RenderLayer.Bloom);

        Postprocess.EffectsBloom = EffectsBloomBuffer.Color;
    }

    /// <summary>
    /// Draws the bloom amounts of the materials that override them into <see cref="BloomAmountBuffer"/> and hands it
    /// to the post process. A frame with no such material hands over nothing.
    /// </summary>
    private void RenderBloomAmountMap(in SceneView view, Scene.RenderContext renderContext)
    {
        Debug.Assert(BloomAmountBuffer != null);

        if (!NeedsLayerMap(view, RenderLayer.BloomAmount))
        {
            Postprocess.BloomAmount = null;
            return;
        }

        using var _ = new GLDebugGroup("Bloom Amount");

        BloomAmountBuffer.Resize(renderContext.Framebuffer.Width, renderContext.Framebuffer.Height);

        RenderReducedResolutionLayer(view, renderContext, BloomAmountBuffer, Vector2.One, RenderLayer.BloomAmount);

        Postprocess.BloomAmount = BloomAmountBuffer.Color;
    }

    /// <summary>
    /// Draws the screen-space particle effects of every scene in <paramref name="view"/> over the finished
    /// scene, through the fixed screen-space view. Fog is off, since the effects' positions are not places
    /// in the world. Leaves <paramref name="view"/>'s first scene bound.
    /// </summary>
    /// <remarks>The layer is drawn at full resolution rather than into a half resolution target that is upscaled.</remarks>
    private void RenderScreenSpaceLayer(in SceneView view, ref Scene.RenderContext renderContext)
    {
        Debug.Assert(ViewBuffer != null);

        var hasDraws = false;

        foreach (var state in view.States)
        {
            hasDraws |= state.HasScreenSpaceEffects;
        }

        if (!hasDraws)
        {
            return;
        }

        using var _ = new GLDebugGroup("Screen Space Effects");

        ParticleScreenSpaceView.Configure(screenSpaceCamera, view.Camera.WindowSize);

        // The light cull remap assumes two perspective views, so the orthographic one keeps the identity
        var screenSpaceView = view with { Camera = screenSpaceCamera, BinnedFor = null };

        // Drawn straight onto the scene at full resolution with no depth, rather than into a cleared
        // half-resolution target composited over it afterwards
        using (GraphicsContext.RenderState.Scope(depthTest: false, depthWrite: false, blend: true))
        {
            foreach (var state in view.States)
            {
                if (!state.HasScreenSpaceEffects)
                {
                    continue;
                }

                DrawThrough(screenSpaceView, state, ref renderContext);

                Scene.FogInfo.SetFogUniforms(ViewBuffer.Data, viewerFogEnabled: false, FogSpace.World);
                ViewBuffer.Update();

                state.RenderScreenSpaceLayer(renderContext);
            }
        }

        DrawThrough(view, view.States[0], ref renderContext);
    }

    // Must run before any water layer this frame
    private void RenderWaterEffectsMap(in SceneView view, Scene.RenderContext renderContext)
    {
        Debug.Assert(WaterEffectsBuffer != null);

        if (!NeedsWaterEffectsMap(view))
        {
            if (!waterEffectsMapIsNeutral)
            {
                ClearWaterEffectsMap();
                GraphicsContext.RenderState.SetViewport(0, 0, renderContext.Framebuffer.Width, renderContext.Framebuffer.Height);
                renderContext.Framebuffer.Bind(FramebufferTarget.Framebuffer);
            }

            return;
        }

        using var _ = new GLDebugGroup("Fancy Water Effects");

        var (downsampleX, downsampleY) = WaterEffectsDownsample;
        var width = Math.Max(1, MathUtils.DivideRoundUp(renderContext.Framebuffer.Width, downsampleX));
        var height = Math.Max(1, MathUtils.DivideRoundUp(renderContext.Framebuffer.Height, downsampleY));

        if (WaterEffectsBuffer.Resize(width, height))
        {
            SetupWaterEffectsTexture();
        }

        RenderReducedResolutionLayer(view, renderContext, WaterEffectsBuffer, new Vector2(downsampleX, downsampleY), RenderLayer.WaterEffects);
        waterEffectsMapIsNeutral = false;
    }

    // Water samples the map in normalized coordinates with a neutral border, so with nothing drawn in it a
    // single neutral pixel reads the same as a full map. Leaves the map bound.
    private void ClearWaterEffectsMap()
    {
        Debug.Assert(WaterEffectsBuffer != null);

        if (WaterEffectsBuffer.Resize(1, 1))
        {
            SetupWaterEffectsTexture();
        }

        GraphicsContext.RenderState.SetViewport(0, 0, 1, 1);
        WaterEffectsBuffer.BindAndClear();
        waterEffectsMapIsNeutral = true;
    }

    /// <summary>
    /// Clears <paramref name="target"/> and draws the <paramref name="layer"/> draw calls of every scene in
    /// <paramref name="view"/> into it, occluded by the scene depth. The target is smaller than the scene
    /// framebuffer by <paramref name="downsample"/>, so the view constants and light binners are set for
    /// its pixels while it draws. Leaves the scene framebuffer and <paramref name="view"/>'s first scene bound.
    /// </summary>
    private void RenderReducedResolutionLayer(in SceneView view, Scene.RenderContext renderContext, Framebuffer target, Vector2 downsample, RenderLayer layer)
    {
        Debug.Assert(ViewBuffer != null);

        var sceneFramebuffer = renderContext.Framebuffer;
        var viewRemap = GetPixelRemap(view);
        var targetRemap = new Vector4(viewRemap.X * downsample.X, viewRemap.Y * downsample.Y, viewRemap.Z, viewRemap.W);

        GraphicsContext.RenderState.SetViewport(0, 0, target.Width, target.Height);
        target.BindAndClear();

        renderContext.Framebuffer = target;

        SetViewportConstants(target.Width, target.Height, downsample);
        ViewBuffer.Update();

        SeedDepthFromScene(downsample);

        // The amount map is single sampled, so its alpha tested surfaces discard rather than lean on coverage, and
        // the amounts replace each other
        var isBloomAmount = layer == RenderLayer.BloomAmount;

        using (GraphicsContext.RenderState.Scope(
            multisampleEnable: isBloomAmount ? false : null,
            depthTest: true,
            depthWrite: false,
            depthFunc: RsComparison.CloserEqual,
            blend: isBloomAmount ? false : null))
        {
            foreach (var state in view.States)
            {
                if (!HasLayerDraws(state, layer))
                {
                    continue;
                }

                SetViewConstants(view, state);

                if (layer == RenderLayer.WaterEffects)
                {
                    // disable fog here
                    Scene.FogInfo.SetFogUniforms(ViewBuffer.Data, viewerFogEnabled: false, FogSpace.World);
                }

                state.Scene.SetSceneBuffers();
                state.LightBinner.Bind();

                SetLightCullConstants(state, targetRemap);
                ViewBuffer.Update();

                renderContext.Camera = view.Camera;
                renderContext.Scene = state.Scene;
                renderContext.View = state;

                switch (layer)
                {
                    case RenderLayer.Bloom:
                        state.RenderEffectsBloomLayer(renderContext);
                        break;

                    case RenderLayer.BloomAmount:
                        state.RenderBloomAmountLayer(renderContext);
                        break;

                    default:
                        state.RenderWaterEffectsLayer(renderContext);
                        break;
                }
            }
        }

        GraphicsContext.RenderState.SetViewport(0, 0, sceneFramebuffer.Width, sceneFramebuffer.Height);
        sceneFramebuffer.Bind(FramebufferTarget.Framebuffer);

        SetViewportConstants(sceneFramebuffer.Width, sceneFramebuffer.Height, Vector2.One);

        var firstState = view.States[0];
        BindView(view, firstState);
        firstState.Scene.SetSceneBuffers();
        firstState.LightBinner.Bind();
    }

    private static bool HasLayerDraws(SceneViewState state, RenderLayer layer) => layer switch
    {
        RenderLayer.Bloom => state.HasEffectsBloom,
        RenderLayer.BloomAmount => state.HasBloomAmount,
        _ => state.HasWaterEffects,
    };

    // Returns whether there was any translucent surface to draw
    private bool RenderTranslucentSceneDepth(in SceneView view, ref Scene.RenderContext renderContext)
    {
        var hasDraws = false;

        foreach (var state in view.States)
        {
            hasDraws |= state.HasTranslucentDepthDraws;
        }

        if (!hasDraws)
        {
            return false;
        }

        Debug.Assert(TranslucentDepthBuffer != null && ResolvedSceneDepth != null);

        using var _ = new GLDebugGroup("Translucent Depth Prepass");

        var sceneFramebuffer = renderContext.Framebuffer;

        if (TranslucentDepthBuffer.Resize(sceneFramebuffer.Width, sceneFramebuffer.Height))
        {
            Textures.RemoveAll(static t => t.Slot == ReservedTextureSlots.TranslucentSceneDepth);
            Textures.Add(new(ReservedTextureSlots.TranslucentSceneDepth, "g_tTranslucentSceneDepth", TranslucentDepthBuffer.Depth!));
        }

        TranslucentDepthBuffer.Bind(FramebufferTarget.Framebuffer);

        // Opaque depth first, so surfaces behind it stay hidden
        SeedDepthFromScene(Vector2.One);

        // Single sampled, so alpha tested surfaces have to discard rather than lean on coverage
        using (GraphicsContext.RenderState.Scope(multisampleEnable: false, depthTest: true, depthWrite: true,
            depthFunc: RsComparison.Closer, blend: false, colorWriteMask: RsColorWriteEnableBits.None))
        {
            foreach (var state in view.States)
            {
                DrawThrough(view, state, ref renderContext);
                state.RenderTranslucentDepthLayer(renderContext, depthOnlyShader);
            }
        }

        sceneFramebuffer.Bind(FramebufferTarget.Framebuffer);

        return true;
    }

    // Writes the furthest scene depth of each block into the bound depth buffer
    private void SeedDepthFromScene(Vector2 downsample)
    {
        Debug.Assert(ResolvedSceneDepth != null);

        using (GraphicsContext.RenderState.Scope(depthTest: true, depthWrite: true, depthFunc: RsComparison.Always, blend: false, colorWriteMask: RsColorWriteEnableBits.None))
        {
            depthDownsampleShader.Use();
            depthDownsampleShader.SetTexture("g_tSceneDepth", ResolvedSceneDepth);
            depthDownsampleShader.SetUniform("g_vDownsampleFactor", downsample);
            GL.BindVertexArray(RendererContext.MeshBufferCache.EmptyVAO);
            GL.DrawArrays(PrimitiveType.Triangles, 0, 3);
        }
    }

    private void EnsureResolvedTextureSize(int width, int height)
    {
        if (ResolvedSceneColor!.Width != width ||
            ResolvedSceneColor.Height != height)
        {
            ResolvedSceneColor.Delete();
            ResolvedSceneColor = RenderTexture.Create(width, height, ImageFormat.RGBA16161616F, nameof(ResolvedSceneColor));
            ResolvedSceneColor.SetFiltering(TextureMinFilter.Linear, TextureMagFilter.Linear);
            ResolvedSceneColor.SetWrapMode(RsTextureAddressMode.Clamp);

            ResolvedSceneDepth!.Delete();
            ResolvedSceneDepth = RenderTexture.Create(width, height, ImageFormat.R32F, nameof(ResolvedSceneDepth));

            Textures.RemoveAll(static t => t.Slot is ReservedTextureSlots.SceneColor or ReservedTextureSlots.SceneDepth);
            Textures.Add(new(ReservedTextureSlots.SceneColor, "g_tSceneColor", ResolvedSceneColor));
            Textures.Add(new(ReservedTextureSlots.SceneDepth, "g_tSceneDepth", ResolvedSceneDepth));
        }
    }

    /// <summary>Shrinks the render targets to their lowest memory footprint.</summary>
    public void TrimRenderTargets()
    {
        EnsureResolvedTextureSize(1, 1);

        if (TranslucentDepthBuffer?.Resize(1, 1) == true)
        {
            Textures.RemoveAll(static t => t.Slot == ReservedTextureSlots.TranslucentSceneDepth);
            Textures.Add(new(ReservedTextureSlots.TranslucentSceneDepth, "g_tTranslucentSceneDepth", TranslucentDepthBuffer.Depth!));
        }

        if (WaterEffectsBuffer != null)
        {
            ClearWaterEffectsMap();
        }

        EffectsBloomBuffer?.Resize(1, 1);
        BloomAmountBuffer?.Resize(1, 1);

        if (BarnLightShadowBuffer?.Resize(4, 4) == true)
        {
            Textures.RemoveAll(static t => t.Slot == ReservedTextureSlots.BarnLightShadowDepth);
            Textures.Add(new(ReservedTextureSlots.BarnLightShadowDepth, "g_tBarnLightShadowDepth", BarnLightShadowBuffer.Depth!));
        }

        orderIndependentLayers?.Delete();
        orderIndependentLayers = null;

        screenSpaceAo.Delete();
        SetScreenSpaceAoTexture(null);
    }

    /// <summary>
    /// Resolves MSAA and copies color and/or depth from the framebuffer into <see cref="ResolvedSceneColor"/> and <see cref="ResolvedSceneDepth"/>.
    /// </summary>
    public void GrabFramebufferCopy(Framebuffer framebuffer, bool copyColor, bool copyDepth)
    {
        if (!copyColor && !copyDepth)
        {
            return;
        }

        using var _ = new GLDebugGroup("Framebuffer Copy");

        EnsureResolvedTextureSize(framebuffer.Width, framebuffer.Height);

        Postprocess.ResolveMsaa(framebuffer, ResolvedSceneColor!, ResolvedSceneDepth!, copyColor, copyDepth);

        framebuffer.Bind(FramebufferTarget.Framebuffer);
    }

    /// <summary>
    /// Binds every scene the main camera sees in turn, the 3D sky first and the main scene last, with the view
    /// constants and buffers it was rendered with, for drawing in the world over a frame that has already been
    /// rendered. The scene textures stay bound. The caller binds the target and sets the render state.
    /// </summary>
    /// <param name="framebuffer">Framebuffer drawn into, the size of the scene.</param>
    /// <param name="state">State passed to <paramref name="draw"/>, so it does not need to capture it.</param>
    /// <param name="draw">Draws into one scene, given a render context with the view state it was culled with.</param>
    public void DrawOverScenes<TState>(Framebuffer framebuffer, ref TState state, OverSceneDraw<TState> draw)
    {
        ArgumentNullException.ThrowIfNull(framebuffer);
        ArgumentNullException.ThrowIfNull(draw);

        var renderContext = new Scene.RenderContext
        {
            Scene = Scene,
            Camera = Camera,
            Framebuffer = framebuffer,
            Textures = Textures,
        };

        GraphicsContext.RenderState.SetViewport(0, 0, framebuffer.Width, framebuffer.Height);
        SetViewportConstants(framebuffer.Width, framebuffer.Height, Vector2.One);

        var views = CollectViews(Camera);

        for (var i = views.Length - 1; i >= 0; i--)
        {
            var states = views[i].States;

            for (var j = states.Count - 1; j >= 0; j--)
            {
                DrawThrough(views[i], states[j], ref renderContext);
                draw(renderContext, ref state);
            }
        }
    }

    /// <summary>
    /// Draws some nodes of the last frame again over every scene they were drawn in, each node all at once, with a
    /// shader that replaces their materials. The draws can test against the resolved scene depth. The caller binds
    /// and clears the target and sets the render state.
    /// </summary>
    /// <param name="framebuffer">Framebuffer drawn into, the size of the scene.</param>
    /// <param name="shader">The shader every draw is made with.</param>
    /// <param name="nodes">The nodes to draw. Those the last frame did not draw are left out.</param>
    /// <returns>Whether anything was drawn.</returns>
    public bool RenderNodes(Framebuffer framebuffer, Shader shader, IReadOnlySet<SceneNode> nodes)
    {
        ArgumentNullException.ThrowIfNull(shader);
        ArgumentNullException.ThrowIfNull(nodes);

        if (nodes.Count == 0)
        {
            return false;
        }

        var state = (Shader: shader, Nodes: nodes, DrewAny: false);

        DrawOverScenes(framebuffer, ref state, static (context, ref state) =>
        {
            state.DrewAny |= context.View!.RenderNodes(context with { ReplacementShader = state.Shader }, state.Nodes);
        });

        return state.DrewAny;
    }

    /// <summary>
    /// Multisampling resolve, postprocess the image, and convert to gamma.
    /// </summary>
    public void PostprocessRender(Framebuffer inputFramebuffer, Framebuffer outputFramebuffer)
    {
        using var _ = new GLDebugGroup("Post Processing");

        inputFramebuffer.Bind(FramebufferTarget.ReadFramebuffer);
        outputFramebuffer.Bind(FramebufferTarget.DrawFramebuffer);

        Debug.Assert(inputFramebuffer.NumSamples > 0);

        EnsureResolvedTextureSize(inputFramebuffer.Width, inputFramebuffer.Height);

        var meterLuminance = MeterSceneLuminance && ReferenceEquals(inputFramebuffer, MainFramebuffer);

        Postprocess.Render(inputFramebuffer, outputFramebuffer, ResolvedSceneColor!, Camera, meterLuminance);
    }

    /// <summary>
    /// Gets or sets whether the vsnd name of every active positioned sound is billboarded in the world.
    /// </summary>
    public bool ShowSoundDebug { get; set; }

    // Reused buffers for the sound debug billboards and 2D (non-positioned) sound list
    private readonly List<(Vector3 Position, string Text)> debugWorldSounds = [];
    private readonly List<string> debugFlatSounds = [];

    /// <summary>
    /// Releases GPU resources owned by this renderer.
    /// </summary>
    public void Dispose()
    {
        ViewBuffer?.Delete();
        seasonalSnowBuffer?.Delete();

        DeleteViewStates();
        DeleteSkyOverrides();
        depthPyramid.Delete();
        screenSpaceAo.Delete();

        EntitySystem.SpawnGroupManager.Clear();

        scenes.Clear();
        Scene.Dispose();

        PerfStats?.Dispose();
        ResolvedSceneColor?.Delete();
        ResolvedSceneDepth?.Delete();
        TranslucentDepthBuffer?.Delete();
        orderIndependentLayers?.Delete();
        ShadowDepthBuffer?.Delete();
        BarnLightShadowBuffer?.Delete();
        FogShadowBuffer?.Delete();
        seasonalSnow?.Delete();
        Postprocess.Delete();
        WaterEffectsBuffer?.Delete();
        EffectsBloomBuffer?.Delete();
        BloomAmountBuffer?.Delete();
        Skybox2D?.Delete();

        if (BaseBackground != Skybox2D && BaseBackground != null)
        {
            BaseBackground.Delete();
        }
    }

    /// <summary>Set while the shader specialization prewarm frame is being drawn.</summary>
    public bool Prewarming { get; set; }

    /// <summary>
    /// Advances the simulation, updates scene draw calls, and prepares shadow data for the next frame.
    /// </summary>
    public void Update(Scene.UpdateContext updateContext)
    {
        if (ViewBuffer is null || ShadowDepthBuffer is null)
        {
            throw new InvalidOperationException("Initialize() must be called before updating");
        }

        RendererContext.ParallelSimulation = ParallelSimulation;

        foreach (var scene in scenes)
        {
            scene.Settings = Settings;
        }

        Uptime += updateContext.Timestep;
        DeltaTime = updateContext.Timestep;
        ViewBuffer.Data.Time = Uptime;
        Scene.RendererContext.Uptime = Uptime;

        updateContext = updateContext with { Uptime = Uptime };

        Camera.RecalculateMatrices();

        // Entities simulate on their own fixed tick, then the scene nodes of every view pick the result up
        EntitySystem.Update(updateContext.Timestep);

        var views = CollectViews(updateContext.Camera);

        var boxEye = LockedCullPosition ?? updateContext.Camera.Location;

        var cullsWithBoxes = EntitySystem.Enabled && Settings.EnableVisBoxCulling && !Settings.DisableAllCulling;

        scenesUpdated.Clear();

        foreach (var view in views)
        {
            foreach (var state in view.States)
            {
                if (scenesUpdated.Add(state.Scene))
                {
                    state.Scene.Update(updateContext with { Camera = view.Camera });
                    state.Scene.VisibilityBoxes.PrepareView(cullsWithBoxes ? view.Sky?.ToSky(boxEye) ?? boxEye : null);
                }
            }
        }

        UpdateMorphAtlas();

        // Each view state splits the boxes for its own eye, as a sky view may see the same scene from elsewhere
        foreach (var view in views)
        {
            Vector3? viewBoxEye = cullsWithBoxes ? view.Sky?.ToSky(boxEye) ?? boxEye : null;

            foreach (var state in view.States)
            {
                state.Scene.VisibilityBoxes.BuildView(state.VisibilityBoxes, viewBoxEye);
            }
        }

        foreach (var scene in scenesUpdated)
        {
            scene.UpdateInstanceTransformBuffers();
            scene.UpdateIndirectRenderingState();
        }

        // Volumes are entered by the player's origin, not the eyes
        var postProcessPosition = EntitySystem.Player is { IsRemoved: false, Controller.IsActive: true } player
            ? player.Controller.Position
            : updateContext.Camera.Location;

        Scene.PostProcessInfo.UpdatePostProcessing(postProcessPosition, updateContext.Timestep);

        LendSun(views[0]);

        UpdateSunCascadeViews(views, updateContext.Camera);

        Scene.LightingInfo.UpdateMixedShadows(updateContext.Camera.Location, updateContext.Timestep);

        if (Settings.EnableBarnLights)
        {
            Scene.LightingInfo.BinBarnLights(Camera, ShadowTextureSize);
        }
        else
        {
            Scene.LightingInfo.ClearBarnLights();
        }

        UpdateBarnLightFaceViews();

        var pvsPosition = LockedCullPosition ?? updateContext.Camera.Location;
        var pvsEnabled = !Settings.DisableAllCulling && Settings.EnablePvsCulling;

        var streaming = RendererContext.TextureStreaming;
        var measureTextureDemand = !Prewarming && streaming.BeginDemandPass(updateContext.Timestep);

        foreach (var view in views)
        {
            // Sky views cull from the main eye mapped into sky space; an eye outside the sky visibility culls nothing
            var viewPvsPosition = view.Sky?.ToSky(pvsPosition) ?? pvsPosition;

            foreach (var state in view.States)
            {
                var scene = state.Scene;

                state.Pvs = pvsEnabled && scene.VoxelVisibility is { } visibility
                    ? visibility.GetVisibilityRowForPoint(Vector3.Transform(viewPvsPosition, scene.WorldToVisibility))
                    : default;

                state.CollectSceneDrawCalls(view.Camera, CullFrustumFor(view), measureTextureDemand ? streaming : null);
            }
        }

        if (ShowSoundDebug && Sound.Player != null)
        {
            CollectSoundDebugText(updateContext);
        }

        if (!Prewarming)
        {
            if (measureTextureDemand)
            {
                streaming.EndDemandPass();
            }

            if (streaming.Mode == TextureStreamingMode.Immediate)
            {
                streaming.FinishAllStreaming(RendererContext.CancellationToken);
            }
            else
            {
                streaming.Timeslice(DeltaTime);
            }
        }
    }

    /// <summary>
    /// Queues a billboard per audible positioned sound, and a bottom-right corner list of the
    /// non-positioned (2D) ones.
    /// </summary>
    private void CollectSoundDebugText(Scene.UpdateContext updateContext)
    {
        debugWorldSounds.Clear();
        debugFlatSounds.Clear();
        Sound.Player!.CollectDebugSounds(debugWorldSounds, debugFlatSounds);

        foreach (var (position, text) in debugWorldSounds)
        {
            updateContext.TextRenderer.AddTextBillboard(position, new TextRenderer.TextRenderRequest
            {
                Scale = 8f,
                Text = text,
                CenterHorizontal = true,
                Color = new Color32(0.4f, 1f, 0.4f, 1f),
            }, updateContext.Camera);
        }

        if (debugFlatSounds.Count == 0)
        {
            return;
        }

        const float scale = 10f;
        const float lineHeight = scale * 1.5f;
        const float marginRight = 8f;
        const float marginBottom = 8f;

        // Right edge every line is aligned to, so the ".vsnd" suffix lines up flush against the screen corner.
        var cornerX = updateContext.Camera.WindowSize.X - marginRight;
        var y = updateContext.Camera.WindowSize.Y - marginBottom - (debugFlatSounds.Count * lineHeight);

        foreach (var text in debugFlatSounds)
        {
            updateContext.TextRenderer.AddText(new TextRenderer.TextRenderRequest
            {
                X = cornerX - TextRenderer.MeasureTextWidth(text, scale),
                Y = y,
                Scale = scale,
                Text = text,
                Color = new Color32(0.4f, 1f, 1f, 1f),
            });

            y += lineHeight;
        }
    }
}
