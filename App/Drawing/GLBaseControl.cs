using System.Diagnostics;
using System.Drawing;
using OpenTK.Graphics.OpenGL;
using ValveResourceFormat.App.Configuration;
using ValveResourceFormat.CompiledShader;
using ValveResourceFormat.Renderer;
using ValveResourceFormat.UI.Base;

namespace ValveResourceFormat.App.Drawing;

/// <summary>
/// Viewer that the UI shows, which draws a new frame whenever the view can take another picture.
/// Public members are for the UI thread, all others for the thread of the viewer.
/// </summary>
internal abstract partial class GLBaseControl : GLThread
{
    private readonly ViewerValues Values;

    private int MaxSamples;

    /// <summary>Number of samples per pixel. At least 1, because the shaders read all render targets as multisampled textures.</summary>
    protected int NumSamples => Math.Max(1, Math.Min(Settings.Config.AntiAliasingSamples, MaxSamples));

    private bool FirstPaint = true;

    /// <summary>Timestamp of the last frame, or of the constructor before the first frame.</summary>
    private long LastUpdate = Stopwatch.GetTimestamp();

    /// <summary>Finished frame with the top row first, which is copied into a picture.</summary>
    private Framebuffer? Backbuffer;

    public ViewerPictures Pictures { get; }

    /// <summary>Receiver of the current step while loading. Set before <see cref="GLThread.Start"/>.</summary>
    public IProgress<string>? LoadingProgress { get; set; }

    /// <summary>Whether there is nothing to draw. Valid once <see cref="GLThread.Loaded"/> has completed.</summary>
    public bool IsEmpty { get; protected set; }

    protected GLBaseControl(ViewerSetup setup) : base(setup.Platform, setup.RendererContext)
    {
        Pictures = new ViewerPictures(setup.Platform, setup.UiQueue, Queue);
        Values = new ViewerValues(setup.UiQueue, Queue);
    }

    /// <summary>Creates a value that the UI shows. Call in the constructor.</summary>
    /// <inheritdoc cref="ViewerValue{T}" path="/param"/>
    protected ViewerValue<T> Value<T>(Func<T> read, Action<T>? change = null, Action<bool>? hold = null) => Values.Add(read, change, hold);

    protected override void Load()
    {
        MaxSamples = GL.GetInteger(GetPName.MaxSamples);

        Backbuffer = Framebuffer.Prepare(nameof(Backbuffer), 4, 4, 0, ImageFormat.RGBA8888, null);
        Backbuffer.Initialize();
    }

    protected override void DisposeGraphics() => Backbuffer?.Delete();

    protected sealed override void Draw()
    {
        Pictures.TryBegin(out var size);
        AddRequestedFrame(ref size);

        if (!size.IsEmpty)
        {
            DrawFrame(size);
            OnFrameDrawn();
        }

        // Also without a free picture, because the user can have changed a value
        Values.Publish();
    }

    /// <summary>Replaces an empty size by the one that a tool asks for, while the view is hidden.</summary>
    partial void AddRequestedFrame(ref Size size);

    /// <summary>Counts a finished frame for the tools that wait.</summary>
    partial void OnFrameDrawn();

    private void DrawFrame(Size size)
    {
        Backbuffer!.Resize(size.Width, size.Height);
        OnResize(size.Width, size.Height);

        var isFirst = FirstPaint;
        var currentTime = Stopwatch.GetTimestamp();
        var elapsed = Stopwatch.GetElapsedTime(LastUpdate, currentTime);
        LastUpdate = currentTime;

        if (isFirst)
        {
            FirstPaint = false;
            Log.Debug(nameof(GLBaseControl), $"First paint: {elapsed}");

            // The load doesn't count as time of the scene
            elapsed = TimeSpan.Zero;
        }

        // Clamp frametime so it does not cause issues in things like particle rendering
        var frameTime = MathF.Min(1f, (float)elapsed.TotalSeconds);

        OnUpdate(frameTime);
        OnPaint(frameTime, Backbuffer);
        Pictures.Finish(Backbuffer);

        if (isFirst)
        {
            // Nor does the first frame, in which the driver prepares the shaders
            LastUpdate = Stopwatch.GetTimestamp();
        }

        // Draw again as soon as a picture is free
        Queue.Wake();
    }

    /// <summary>Resizes the render targets. Called before each frame, also when the size is the same.</summary>
    protected virtual void OnResize(int w, int h)
    {
    }

    /// <summary>Changes the state of the viewer before a frame that shows, such as the camera.</summary>
    /// <param name="frameTime">Time since the last frame in seconds, or 0 for the first one.</param>
    protected virtual void OnUpdate(float frameTime)
    {
    }

    /// <summary>Draws a frame that nobody sees. Call at the end of <see cref="Load"/> or later.</summary>
    /// <param name="frameTime">Time in seconds by which the scene moves on.</param>
    protected void PaintHidden(float frameTime) => OnPaint(frameTime, Backbuffer!);

    /// <summary>Draws a frame.</summary>
    /// <param name="frameTime">Time since the last frame in seconds, or 0 for the first one.</param>
    /// <param name="target">Framebuffer that receives the frame, with the top row first.</param>
    protected abstract void OnPaint(float frameTime, Framebuffer target);

    protected void ReportLoadingStatus(string status) => LoadingProgress?.Report(status);
}
