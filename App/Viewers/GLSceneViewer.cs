using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.IO;
using System.Linq;
using OpenTK.Graphics.OpenGL;
using ValveResourceFormat.App.Configuration;
using ValveResourceFormat.App.Drawing;
using ValveResourceFormat.CompiledShader;
using ValveResourceFormat.Renderer;
using ValveResourceFormat.Renderer.Editor;
using ValveResourceFormat.Renderer.Editor.Entities;
using ValveResourceFormat.Renderer.Editor.Selection;
using ValveResourceFormat.Renderer.Editor.ToolRender;
using ValveResourceFormat.Renderer.Input;
using ValveResourceFormat.Renderer.SceneNodes;
using ValveResourceFormat.UI.Base;
using ValveResourceFormat.Utils;

namespace ValveResourceFormat.App.Viewers;

/// <summary>Viewer that draws a <see cref="ValveResourceFormat.Renderer.Scene"/>.</summary>
[SuppressMessage("Design", "CA1001:Types that own disposable fields should be disposable", Justification = "Disposed in DisposeGraphics")]
internal abstract class GLSceneViewer : GLBaseControl
{
    private const string DefaultCubemap = "ValveResourceFormat.App.Viewers.industrial_sunset_puresky.vtex_c";

    private readonly TextRenderer TextRenderer;

    private Framebuffer? MainFramebuffer;

    /// <summary>Nodes selected in the viewer, drawn with an outline and helpers.</summary>
    private readonly SelectionSet Selection = new();

    /// <summary>Hammer helpers of the entities.</summary>
    private readonly HammerEntityVisuals EntityVisuals;

    private readonly ToolGeometry OverlayShapes = new();
    private SelectionVisuals? SelectionVisuals;
    private ToolsPass? ToolsPass;

    internal ValveResourceFormat.Renderer.Renderer Renderer { get; }
    protected Scene Scene => Renderer.Scene;

    /// <summary>Movement of the camera. During a glide, <see cref="UserInput.Camera"/> is already at the end.</summary>
    internal UserInput Input { get; }

    /// <summary>Filter for tools materials and other content that the game doesn't show.</summary>
    protected ToolsVisibility Tools { get; } = new();

    protected GLSceneViewer(ViewerSetup setup) : base(setup)
    {
        Renderer = new(RendererContext);
        Input = new UserInput(Renderer);
        EntityVisuals = new HammerEntityVisuals(RendererContext.FileLoader, RendererContext.Logger);
        Renderer.EntitySystem.ToolVisuals = EntityVisuals;
        Renderer.Settings.DrawFilter = Tools;
        TextRenderer = new(RendererContext, Renderer.Camera);
    }

    protected override void DisposeGraphics()
    {
        OverlayShapes.Delete();
        SelectionVisuals?.Delete();
        ToolsPass?.Dispose();
        Renderer.Dispose();
        MainFramebuffer?.Delete();

        base.DisposeGraphics();
    }

    protected override void Load()
    {
        base.Load();

        MainFramebuffer = Framebuffer.Prepare(nameof(MainFramebuffer), 4, 4, NumSamples, ImageFormat.RGBA16161616F, ImageFormat.D32FS8);
        MainFramebuffer.Initialize();

        ReportLoadingStatus("Preparing renderer…");

        // Needed to fix crash on certain drivers
        var frametimeQuery = GraphicsDevice.CreateQuery(QueryTarget.TimeElapsed, "Frame Time Query");
        GL.BeginQuery(QueryTarget.TimeElapsed, frametimeQuery);
        GL.EndQuery(QueryTarget.TimeElapsed);

        TextRenderer.Load();
        Renderer.Postprocess.Load(NumSamples);

        SelectionVisuals = new(Selection, EntityVisuals, Tools, RendererContext);
        ToolsPass = new(RendererContext, MainFramebuffer);

        var shadowQuality = Settings.Config.ShadowResolution;
        Renderer.ShadowTextureSize = Math.Min(shadowQuality, 2048);
        Renderer.SunCascadeCount = shadowQuality >= 4096 ? 3 : 2;
        Renderer.Settings.StaticSunShadows = shadowQuality >= 1024; // All but Low
        Renderer.Initialize();

        Renderer.MainFramebuffer = MainFramebuffer;

        MainFramebuffer.Bind(FramebufferTarget.Framebuffer);

        var started = Stopwatch.GetTimestamp();
        PreSceneLoad();
        LoadScene();
        Log.Debug(GetType().Name, $"Loading scene time: {Stopwatch.GetElapsedTime(started)}, shader variants: {RendererContext.ShaderLoader.ShaderCount}, materials: {RendererContext.MaterialLoader.MaterialCount}");

        RendererContext.CancellationToken.ThrowIfCancellationRequested();
        ReportLoadingStatus("Initializing scene…");

        PostSceneLoad();

        var hasSky = Scene.Skybox2D != null || Renderer.Skybox2D != Renderer.BaseBackground;
        IsEmpty = !hasSky && !Scene.AllNodes.Any() && Scene.ProjectedDecals.Count == 0;

        ReportLoadingStatus("Compiling shaders…");
        PrewarmDrawCalls();
        OnLoaded();
    }

    /// <summary>Called at the end of the load, after the hidden frame of <see cref="PrewarmDrawCalls"/>.</summary>
    protected virtual void OnLoaded()
    {
    }

    /// <summary>Loads the textures of the renderer, and the light of files without their own.</summary>
    protected virtual void PreSceneLoad() => Renderer.LoadRendererResources();

    /// <summary>Loads the nodes of the scene, and places the camera.</summary>
    protected abstract void LoadScene();

    private void PostSceneLoad()
    {
        Renderer.InitializeScenes();

        Input.PhysicsWorld = Renderer.EntitySystem.PhysicsWorld;
        Input.SetMoveSpeedRange(GetSceneBounds().Size.MaxComponent());
    }

    /// <summary>Gets the bounds of the scene, which decide the speed of flying.</summary>
    protected virtual AABB GetSceneBounds() => Scene.GetNodeBounds();

    protected void LoadDefaultLighting()
    {
        using var stream = typeof(GLSceneViewer).Assembly.GetManifestResourceStream(DefaultCubemap)
            ?? throw new FileNotFoundException(DefaultCubemap);

        using var resource = new Resource
        {
            FileName = "vrf_default_cubemap.vtex_c",
        };
        resource.Read(stream);

        ValveResourceFormat.Renderer.Renderer.LoadDefaultLighting(Scene, resource);
    }

    /// <summary>Sets the field of view of this view, and leaves the setting alone.</summary>
    /// <param name="fieldOfView">Field of view in degrees.</param>
    internal void SetFieldOfView(float fieldOfView)
    {
        RendererContext.FieldOfView = fieldOfView;
        Input.Camera.FieldOfView = fieldOfView;
        Input.Camera.CreateProjectionMatrix();
        Renderer.Camera.FieldOfView = fieldOfView;
        Renderer.Camera.CreateProjectionMatrix();
    }

    /// <summary>
    /// Draws one hidden frame with culling disabled. The driver prepares each combination of
    /// program, vertex layout and framebuffer in it. Looking around would stutter otherwise.
    /// </summary>
    private void PrewarmDrawCalls()
    {
        var started = Stopwatch.GetTimestamp();
        var cancellationToken = RendererContext.CancellationToken;

        RendererContext.ShaderLoader.LinkLoadedShaders();

        Renderer.Settings.DisableAllCulling = true;
        Renderer.Prewarming = true;
        Renderer.Camera.CopyFrom(Input.Camera);

        var decals = Scene.ProjectedDecals;
        var prewarmDecal = decals.SpawnImpactDecal(Renderer.Camera.Location, Vector3.UnitZ, -Vector3.UnitZ, surfacePropertyHash: 0);

        cancellationToken.ThrowIfCancellationRequested();

        // A non-zero time so that particles actually simulate
        PaintHidden(1f / 60f);

        foreach (var particleNode in Scene.AllNodes.OfType<ParticleSceneNode>())
        {
            cancellationToken.ThrowIfCancellationRequested();
            particleNode.Prewarm(Renderer.Camera);
        }

        decals.Remove(prewarmDecal);
        Renderer.Settings.DisableAllCulling = false;
        Renderer.Prewarming = false;

        Log.Debug(GetType().Name, $"Prewarm time: {Stopwatch.GetElapsedTime(started)}");
    }

    protected override void OnResize(int w, int h)
    {
        // Also applies a changed number of samples
        MainFramebuffer!.Resize(w, h, NumSamples);
        Renderer.Camera.SetViewportSize(w, h);

        // Input.Camera needs the aspect ratio to frame objects
        Input.Camera.SetViewportSize(w, h);
    }

    // TODO: Pass the keys and the mouse
    protected override void OnUpdate(float frameTime) => Input.Tick(frameTime, TrackedKeys.None, Vector2.Zero, Renderer.Camera);

    protected override void OnPaint(float frameTime, Framebuffer target)
    {
        Debug.Assert(MainFramebuffer != null);
        Debug.Assert(SelectionVisuals != null);
        Debug.Assert(ToolsPass != null);

        var renderContext = new Scene.RenderContext
        {
            Camera = Renderer.Camera,
            Framebuffer = MainFramebuffer,
            Textures = Renderer.Textures,
            Scene = Scene,
        };

        using (new GLDebugGroup("Update Loop"))
        {
            var updateContext = new Scene.UpdateContext
            {
                TextRenderer = TextRenderer,
                Timestep = frameTime,
                Camera = Renderer.Camera,
            };

            Renderer.Update(updateContext);
            SelectionVisuals.Update(renderContext, updateContext);
        }

        using (new GLDebugGroup("Scenes Render"))
        {
            Renderer.Render(renderContext);
        }

        // The tools and overlays are drawn over the final image, so they keep their colors whatever the exposure
        ToolsPass.Render(Renderer, SelectionVisuals, OverlayShapes, TextRenderer);
        ToolsPass.Present(target);

        TextRenderer.Render(Renderer.Camera, Renderer.ResolvedSceneDepth);
    }
}
