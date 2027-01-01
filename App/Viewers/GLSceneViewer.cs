using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading;
using OpenTK.Graphics.OpenGL;
using ValveResourceFormat.App.Configuration;
using ValveResourceFormat.App.Drawing;
using ValveResourceFormat.App.Main;
using ValveResourceFormat.CompiledShader;
using ValveResourceFormat.Renderer;
using ValveResourceFormat.Renderer.Audio;
using ValveResourceFormat.Renderer.Editor;
using ValveResourceFormat.Renderer.Editor.Entities;
using ValveResourceFormat.Renderer.Editor.Selection;
using ValveResourceFormat.Renderer.Editor.ToolRender;
using ValveResourceFormat.Renderer.Input;
using ValveResourceFormat.Renderer.SceneEnvironment;
using ValveResourceFormat.Renderer.SceneNodes;
using ValveResourceFormat.Renderer.Utils;
using ValveResourceFormat.ResourceTypes;
using ValveResourceFormat.UI.Base;
using ValveResourceFormat.UI.Core;
using ValveResourceFormat.Utils;

namespace ValveResourceFormat.App.Viewers;

/// <summary>Viewer that draws a <see cref="ValveResourceFormat.Renderer.Scene"/>.</summary>
[SuppressMessage("Design", "CA1001:Types that own disposable fields should be disposable", Justification = "Disposed in DisposeGraphics")]
internal abstract partial class GLSceneViewer : GLBaseControl
{
    private const string DefaultCubemap = "ValveResourceFormat.App.Viewers.industrial_sunset_puresky.vtex_c";

    /// <summary>Font size in pixels at 100% scale of the texts at the edges.</summary>
    private const float EdgeTextScale = 14f;

    /// <summary>Distance in pixels at 100% scale from the buttons or the upper edge to the first baseline.</summary>
    private const float TopLineDistance = 18f;

    /// <summary>Distance in pixels at 100% scale between the lines at the lower edge.</summary>
    private const float LowerLineHeight = 16f;

    protected TextRenderer TextRenderer { get; }

    /// <summary>Framebuffer that the scenes are drawn into, before the post processing.</summary>
    protected Framebuffer? MainFramebuffer { get; private set; }

    /// <summary>Hammer helpers of the entities.</summary>
    private readonly HammerEntityVisuals EntityVisuals;

    private readonly ToolGeometry OverlayShapes = new();
    private readonly ToolRenderContext OverlayContext;
    private SelectionVisuals? SelectionVisuals;
    private ToolsPass? ToolsPass;

    private readonly FrameRateText FrameRate = new();
    private readonly CrosshairRenderer Crosshair;
    private readonly TextRenderer.TextBuffer SpeedText = new("Speed: 100000.0 u/s");

    /// <summary>Input of the current frame, or empty while the time stands still.</summary>
    private FrameInput FrameInput;

    /// <summary>Whether the mouse turns the camera without a button, with the pointer hidden.</summary>
    private bool IsLooking => FrameInput.HoldsPointer && (Input.WalkMode || Input.MouseLook);

    /// <summary>Turn of the wheel since the last whole notch while walking, in notches.</summary>
    private float WalkWheelRest;

    /// <summary>Whether the scene has the light of <see cref="LoadDefaultLighting"/>, which the user can turn.</summary>
    private bool HasDefaultLighting;

    /// <summary>Pitch and yaw of the sun in degrees, only with <see cref="HasDefaultLighting"/>. A constructor can set others to start with.</summary>
    protected Vector2 SunAngles = ValveResourceFormat.Renderer.Renderer.DefaultSunAngles;

    /// <summary>Player of the sound events, or null while loading and without <see cref="HasSound"/>. The UI thread can only suspend it.</summary>
    private SoundEventPlayer? SoundPlayer
    {
        get => Volatile.Read(ref field);
        set => Volatile.Write(ref field, value);
    }

    /// <summary>Last applied setting. A field of view that a tool has set on the view stays until the setting changes.</summary>
    private float AppliedFieldOfView = Settings.Config.FieldOfView;

    /// <summary>Whether the view plays sounds, also without an audio device.</summary>
    public virtual bool HasSound => false;

    /// <summary>Whether the user has muted the view, apart from the volume and from <see cref="ViewerPictures.IsHeard"/>.</summary>
    public ViewerValue<bool> IsMuted { get; }

    internal ValveResourceFormat.Renderer.Renderer Renderer { get; }
    protected Scene Scene => Renderer.Scene;

    /// <summary>Distance to the point that the camera orbits, or else the speed of flying in units per second. The wheel changes this value.</summary>
    public ViewerValue<(bool IsOrbiting, float Value)> MoveStatus { get; }

    /// <summary>Layers of the scenes that the user shows and hides.</summary>
    public SceneLayers Layers { get; }

    public SceneRenderModes RenderModes { get; }

    public ViewerValue<bool> IsWireframe { get; }

    public SceneDebug SceneDebug { get; }

    public PerformanceTexts PerformanceTexts { get; }

    /// <summary>Objects that the user selects, hides and opens, or null when clicks do nothing.</summary>
    public virtual SceneSelection? Selection => null;

    /// <summary>Nodes with an outline. Without a <see cref="Selection"/>, only the tools of the automation server change them.</summary>
    internal SelectionSet SelectedNodes => field ??= Selection?.Selected ?? new SelectionSet();

    /// <summary>Finds the node of an entity, or null for one that draws nothing, and the bounds to look at. Viewer thread only.</summary>
    internal (SceneNode? Node, AABB Bounds) FindPlace(EntityLump.Entity entity)
    {
        if (Renderer.FindNode(entity) is { } node)
        {
            return (node, CameraPlacement.FocusBounds(node));
        }

        return (null, CameraPlacement.PointBounds(Renderer.EntitySystem.GetViewerOrigin(entity)));
    }

    /// <summary>Camera and state from the view that the file was opened from, or null. Set before <see cref="GLThread.Start"/>.</summary>
    public ViewerStart? ViewerStart { get; init; }

    /// <summary>Direction in which the camera looks at the objects after the load, or null when <see cref="LoadScene"/> places the camera.</summary>
    protected virtual Vector3? StartDirection => new(-1f, 0f, -1f);

    protected virtual bool ShowsGrid => false;

    /// <summary>Text at the upper edge that names the mode of the view, or null.</summary>
    protected virtual string? ModeLabel => null;

    /// <summary>Whether to show the speed of the player, for maps to practice movement.</summary>
    protected bool ShowsSpeed { get; set; }

    public override ViewerInput ViewportInput { get; }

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
        Crosshair = new CrosshairRenderer(RendererContext);
        OverlayContext = new ToolRenderContext(OverlayShapes);

        var isWalking = Value(() => Input.WalkMode, Input.SetWalkMode);
        var hasMouseLook = Value(() => Input.MouseLook, isOn => Input.MouseLook = isOn);
        ViewportInput = new ViewerInput(Pictures, isWalking, hasMouseLook);
        ViewportInput.PausedWheelTurned += notches => Values.Send(() => TurnWheel(notches));

        MoveStatus = Value(() => (Input.OrbitMode, Input.OrbitMode ? Input.OrbitDistance : Input.MoveSpeed));
        IsMuted = Value(() => SoundPlayer?.Mute ?? false, isMuted => SoundPlayer?.Mute = isMuted);
        Layers = new SceneLayers(Values, Renderer, Tools);
        RenderModes = new SceneRenderModes(Values, Renderer);
        IsWireframe = Value(() => Renderer.IsWireframe, isOn => Renderer.IsWireframe = isOn);
        SceneDebug = new SceneDebug(Values, Renderer, RenderModes);
        PerformanceTexts = new PerformanceTexts(Values, ViewportInput, Renderer);
    }

    protected override void SuspendSound() => SoundPlayer?.Suspended = true;

    protected override void StopSound()
    {
        SoundPlayer?.Dispose();
        SoundPlayer = null;
    }

    protected override void DisposeGraphics()
    {
        OverlayShapes.Delete();
        SelectionVisuals?.Delete();
        ToolsPass?.Dispose();
        Selection?.Delete();
        RenderModes.DeleteBuffer();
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

        FrameRate.Load();
        TextRenderer.Load();
        Renderer.Postprocess.Load(NumSamples);

        SelectionVisuals = new(SelectedNodes, EntityVisuals, Tools, RendererContext);
        ToolsPass = new(RendererContext, MainFramebuffer);
        Selection?.Load();
        RenderModes.Load(SelectionVisuals);

        var shadowQuality = Settings.Config.ShadowResolution;
        Renderer.ShadowTextureSize = Math.Min(shadowQuality, 2048);
        Renderer.SunCascadeCount = shadowQuality >= 4096 ? 3 : 2;
        Renderer.Settings.StaticSunShadows = shadowQuality >= 1024; // All but Low
        Renderer.Initialize();

        Renderer.MainFramebuffer = MainFramebuffer;

        MainFramebuffer.Bind(FramebufferTarget.Framebuffer);

        var started = Stopwatch.GetTimestamp();
        PreSceneLoad();

        if (HasSound)
        {
            // Before the nodes and entities that play sounds
            InitializeSoundPlayer();
        }

        LoadScene();
        RendererContext.CancellationToken.ThrowIfCancellationRequested();
        Log.Debug(GetType().Name, $"Loading scene time: {Stopwatch.GetElapsedTime(started)}, shader variants: {RendererContext.ShaderLoader.ShaderCount}, materials: {RendererContext.MaterialLoader.MaterialCount}");

        ReportLoadingStatus("Initializing scene…");

        PostSceneLoad();
        RenderModes.UpdateList();

        IsEmpty = !HasContent();

        ReportLoadingStatus("Compiling shaders…");
        PrewarmDrawCalls();
        SceneDebug.FindContent();
        OnLoaded();
    }

    /// <summary>Opens the audio device, and starts to load the sound events of the game.</summary>
    private void InitializeSoundPlayer()
    {
#pragma warning disable CA2000 // The player disposes the output
        var output = Platform.OpenAudio(sampleRate: 48000, channels: 2);
#pragma warning restore CA2000

        if (output.DeviceError != null)
        {
            Log.Warn(nameof(GLSceneViewer), $"No audio device available, sound playback disabled: {output.DeviceError}");
        }

        SoundPlayer = new SoundEventPlayer(RendererContext, output)
        {
            Suspended = true,
            Mute = Automation.IsEnabled,
            DefaultMixGroupVolume = 0.1f,
            MixGroupVolume =
            {
                ["Weapons"] = 0.7f,
                ["Foley"] = 0.5f,
                ["Footsteps"] = 0.4f,
                ["PlayerDamage"] = 0.4f,
            },
        };

        // TODO: load soundevents once per game not per sub context
        _ = SoundPlayer.LoadAsync();
    }

    protected override void UpdateSound()
    {
        // Sounds go on silently, so that they are at the right position later
        SoundPlayer?.Suspended = !Pictures.IsHeard;
        SoundPlayer?.Volume = Settings.Config.Volume;
    }

    /// <summary>Called at the end of the load, after the hidden frame of <see cref="PrewarmDrawCalls"/>.</summary>
    protected virtual void OnLoaded()
    {
    }

    /// <summary>Loads the textures of the renderer, and the light of files without their own.</summary>
    protected virtual void PreSceneLoad() => Renderer.LoadRendererResources();

    /// <summary>Loads the nodes of the scene.</summary>
    protected abstract void LoadScene();

    /// <summary>Whether there is anything to draw. Called at the end of the load.</summary>
    protected virtual bool HasContent()
    {
        var hasSky = Scene.Skybox2D != null || Renderer.Skybox2D != Renderer.BaseBackground;
        return hasSky || Scene.AllNodes.Any() || Scene.ProjectedDecals.Count > 0;
    }

    private void PostSceneLoad()
    {
        Renderer.InitializeScenes();

        Input.PhysicsWorld = Renderer.EntitySystem.PhysicsWorld;

        var bounds = GetSceneBounds();
        Input.SetMoveSpeedRange(bounds.Size.MaxComponent());

        if (StartDirection is { } direction && Scene.AllNodes.Any())
        {
            // With a quarter to spare. The view has no size yet, so this counts for 16 to 9
            Input.Camera.SetFromQAngle(EntityTransformHelper.ForwardDirectionToEulerAngles(direction));
            Input.Camera.FrameObject(bounds.Center, bounds.Size * 1.25f);
        }

        if (ViewerStart is { } start)
        {
            Input.Camera.SetLocation(start.Position);
            Input.Camera.SetFromQAngle(start.Angles);
        }
    }

    /// <summary>Gets the bounds of the scene, which decide the speed of flying and where the camera starts.</summary>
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
        Scene.LightingInfo.SetSunDirectionFromAngles(SunAngles.AsVector3());
        HasDefaultLighting = true;
    }

    /// <summary>Adds the bloom of files without post processing of their own.</summary>
    protected void AddBloom()
    {
        var post = new ScenePostProcessVolume(Scene)
        {
            HasBloom = true,
            IsMaster = true,
        };

        Scene.PostProcessInfo.AddPostProcessVolume(post);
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
        Selection?.Resize(w, h);
        Renderer.Camera.SetViewportSize(w, h);

        // Input.Camera needs the aspect ratio to frame objects
        Input.Camera.SetViewportSize(w, h);
    }

    protected override void TrimRenderTargets()
    {
        MainFramebuffer!.Resize(1, 1);
        Selection?.Resize(1, 1);
        Renderer.TrimRenderTargets();
        ToolsPass!.ReleaseOutput();
        RenderModes.DeleteBuffer();
    }

    protected override void OnUpdate(float frameTime)
    {
        ApplySettings();
        FrameRate.Count(frameTime);
        Layers.HideInNewScenes();
        SceneDebug.UpdateLighting();
        FrameInput = ViewportInput.Take();

        if (StandsStill)
        {
            FrameInput = default;
        }

        if (HasDefaultLighting && Input.NoClip && (FrameInput.Keys & TrackedKeys.Control) != 0)
        {
            TurnSun(FrameInput.Distance);
            FrameInput.Distance = Vector2.Zero;
        }

        TurnWheel(FrameInput.WheelNotches);
        Input.Tick(frameTime, FrameInput.Keys, FrameInput.Distance, Renderer.Camera);
    }

    /// <summary>Turns the sun of the default light by one degree for each pixel. The reflections only follow sideways, and a bit less.</summary>
    private void TurnSun(Vector2 distance)
    {
        if (distance == Vector2.Zero)
        {
            return;
        }

        SunAngles.X = Math.Clamp(SunAngles.X + distance.Y, 0f, 89f);
        SunAngles.Y = MathUtils.Wrap(SunAngles.Y + distance.X, 0f, 360f);

        Scene.AdjustEnvMapSunAngle(Matrix4x4.CreateRotationZ(-distance.X / 80f));
        Scene.LightingInfo.SetSunDirectionFromAngles(SunAngles.AsVector3());
        Scene.UpdateBuffers();
    }

    /// <summary>Changes the speed of flying or the distance to the orbited point. While walking, the wheel is a key that jumps, or does nothing while paused.</summary>
    private void TurnWheel(float notches)
    {
        if (Input.WalkMode)
        {
            if (UserInput.CountWheelNotches(ref WalkWheelRest, notches) != 0)
            {
                FrameInput.Keys |= TrackedKeys.MouseWheelUp;
            }

            return;
        }

        // One notch after the other, because each one changes the distance by a part of the last one
        while (notches != 0)
        {
            var notch = Math.Clamp(notches, -1f, 1f);
            Input.OnMouseWheel(notch);
            notches -= notch;
        }
    }

    /// <summary>Applies the settings that open views follow.</summary>
    private void ApplySettings()
    {
        var config = Settings.Config;

        Input.SmoothCameraEnabled = config.SmoothCameraEnabled;
        Input.MouseSensitivity = config.MouseSensitivity;
        RendererContext.ViewmodelFieldOfView = config.ViewmodelFieldOfView;

        if (config.FieldOfView != AppliedFieldOfView)
        {
            AppliedFieldOfView = config.FieldOfView;
            SetFieldOfView(config.FieldOfView);
        }
    }

    protected override void OnPaint(float frameTime, Framebuffer target)
    {
        Debug.Assert(MainFramebuffer != null);
        Debug.Assert(SelectionVisuals != null);
        Debug.Assert(ToolsPass != null);

        Renderer.PerfStats.MarkFrameBegin();
        FrameRate.BeginFrame();
        TextRenderer.DisplayScale = DisplayScale;
#if DEBUG
        // Otherwise the noise differs between two pictures of the same moment
        Renderer.Postprocess.AnimateDither = !Clock.IsHeld;
#endif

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

            // Before the visuals, so that this frame already shows the new selection
            Selection?.Pick(renderContext);

            // Before the names and sizes of selected objects, which are drawn over these texts
            AddTexts();
            SelectionVisuals.Update(renderContext, updateContext);

            OverlayShapes.Clear();
            OverlayContext.Reset();
            AddShapes(OverlayContext, GetPointer());
            SceneDebug.DrawShapes(OverlayContext, Input);
        }

        ToolsPass.ShowGrid = ShowsGrid;

        // The outline is paler where the scene hides a selected node, and the scene hides the names of the axes
        Renderer.ForceResolveSceneDepth = ShowsGrid || !SelectedNodes.IsEmpty;

        if (!StandsStill && SoundPlayer is { } soundPlayer)
        {
            using (new ProfilerScope("Update Sounds"))
            {
                // After the camera has moved
                soundPlayer.Update(Renderer.Camera);
            }
        }

        using (new GLDebugGroup("Scenes Render"))
        {
            RenderModes.Render(renderContext);
        }

        if (StandsStill)
        {
            AddLowerCornerText("Paused", new(255, 100, 0));
        }
        else if (Settings.Config.DisplayFps != 0)
        {
            AddLowerCornerText(FrameRate.Update(), Color32.White);
        }

        if (ModeLabel is { } modeLabel)
        {
            DrawModeLabel(modeLabel);
        }

        if (ShowsSpeed && IsLooking)
        {
            TextRenderer.AddTextRelative(new TextRenderer.TextRenderRequest
            {
                X = 0.5f,
                Y = 0.85f,
                Scale = 12f,
                Color = Color32.Yellow,
                Text = SpeedText.Format($"Speed: {Input.Velocity.AsVector2().Length():0.0} u/s"),
                CenterHorizontal = true,
            }, Renderer.Camera);
        }

        // The tools and overlays are drawn over the final image, so they keep their colors whatever the exposure
        ToolsPass.Render(Renderer, SelectionVisuals, OverlayShapes, TextRenderer);
        ToolsPass.Present(target);
        FrameRateText.EndFrame();
    }

    protected override void OnPaintTexts(Framebuffer target)
    {
        if (Input.ShowCrosshair)
        {
            Crosshair.Render(Renderer.Camera);
        }

        SceneDebug.DrawTexts(TextRenderer, GetTopLine());

        // At the end, so that the timings have all steps of the frame
        PerformanceTexts.Draw(TextRenderer, GetTopLine(0.05f) / Renderer.Camera.WindowSize.Y);

        TextRenderer.Render(Renderer.Camera, Renderer.ResolvedSceneDepth);
        Renderer.PerfStats.MarkFrameEnd();
    }

    protected override void OnWaited(TimeSpan wait, TimeSpan period)
        => Renderer.PerfStats.Timings.SetBufferSwapTime(wait.TotalMilliseconds, period.TotalMilliseconds);

#if DEBUG
    protected override void OnShadersReloaded()
    {
        RenderModes.UpdateList();

        foreach (var node in Renderer.Scenes.SelectMany(static scene => scene.AllNodes))
        {
            node.UpdateVertexArrayObjects();
        }
    }
#endif

    /// <summary>Gets the baseline in pixels of a text at the upper edge, below the buttons.</summary>
    /// <param name="share">Part of the height of the picture above the baseline, when the buttons end higher.</param>
    protected float GetTopLine(float share = 0f)
        => Math.Max(share * Renderer.Camera.WindowSize.Y, CoveredHeight + TopLineDistance * DisplayScale);

    /// <summary>Gets the pixel under the pointer. A hidden pointer is in the middle while walking and with mouse look.</summary>
    /// <returns>Null while the pointer is elsewhere, and while a button turns the camera.</returns>
    private Point? GetPointer()
    {
        if (FrameInput.Pointer != null && IsLooking)
        {
            return new Point(MainFramebuffer!.Width / 2, MainFramebuffer.Height / 2);
        }

        return FrameInput.Pointer;
    }

    /// <summary>Adds lines and shapes over the picture. Called in each frame, after the update of the scene and the selection.</summary>
    /// <param name="context">Receiver of the shapes.</param>
    /// <param name="pointer">Pixel of the picture under the pointer, or null while it is elsewhere or turns the camera.</param>
    protected virtual void AddShapes(ToolRenderContext context, Point? pointer)
    {
    }

    /// <summary>Adds texts over the picture. Called in each frame, after the update of the scene and the selection.</summary>
    protected virtual void AddTexts()
    {
    }

    /// <summary>Adds a text with any number of lines at the upper left corner.</summary>
    protected void AddUpperCornerText(TextRenderer.TextMemory text) => TextRenderer.AddText(new TextRenderer.TextRenderRequest
    {
        X = 4f * DisplayScale,
        Y = GetTopLine(0.03f),
        Scale = EdgeTextScale,
        Text = text,
    });

    /// <summary>Adds a line at the lower left corner.</summary>
    /// <param name="text">Text of the line.</param>
    /// <param name="color">Color of the text.</param>
    /// <param name="line">Number of the line from below. Line 0 has the frame rate.</param>
    protected void AddLowerCornerText(TextRenderer.TextMemory text, Color32 color, int line = 0) => TextRenderer.AddText(new TextRenderer.TextRenderRequest
    {
        X = 2f * DisplayScale,
        Y = MainFramebuffer!.Height - (4f + line * LowerLineHeight) * DisplayScale,
        Scale = EdgeTextScale,
        Color = color,
        Text = text,
    });

    private void DrawModeLabel(string text) => TextRenderer.AddText(new TextRenderer.TextRenderRequest
    {
        X = MainFramebuffer!.Width * 0.5f,
        Y = GetTopLine(0.03f),
        Scale = EdgeTextScale,
        Color = new Color32(90, 220, 90),
        Text = text,
        CenterHorizontal = true,
    });
}
