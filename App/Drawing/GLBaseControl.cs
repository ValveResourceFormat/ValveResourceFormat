using System.Diagnostics;
using System.Drawing;
using System.Threading;
using System.Threading.Tasks;
using OpenTK.Graphics.OpenGL;
using SkiaSharp;
using ValveResourceFormat.App.Configuration;
using ValveResourceFormat.CompiledShader;
using ValveResourceFormat.Renderer;
using ValveResourceFormat.UI.Base;
using ValveResourceFormat.UI.Core;
using ValveResourceFormat.UI.Drawing;

namespace ValveResourceFormat.App.Drawing;

/// <summary>
/// Viewer that the UI shows. Draws a new frame for each free picture while the picture changes.
/// Time only passes while the view shows in the active window. A hidden view gives memory back.
/// Public members are for the UI thread, all others for the thread of the viewer.
/// </summary>
internal abstract partial class GLBaseControl : GLThread
{
    /// <summary>Largest time that counts for a frame, which keeps particles from jumping.</summary>
    private static readonly TimeSpan LongestFrameTime = TimeSpan.FromSeconds(1);

    /// <summary>Number of started viewers that have not ended yet.</summary>
    private static int Instances;

    private static int NextNumber;

    /// <summary>Number of the viewer in the log. A thread can run several viewers, one after another.</summary>
    private readonly int Number = Interlocked.Increment(ref NextNumber) - 1;

    /// <summary>All values that the UI shows, for parts of the viewer that add their own.</summary>
    protected ViewerValues Values { get; }

    private int MaxSamples;

    /// <summary>Number of samples per pixel. At least 1, because the shaders read all render targets as multisampled textures.</summary>
    protected int NumSamples => Math.Max(1, Math.Min(Settings.Config.AntiAliasingSamples, MaxSamples));

    /// <summary>Timestamp of the start of the last frame, or of the constructor before the first frame.</summary>
    private long LastUpdate = Stopwatch.GetTimestamp();

    /// <summary>Timestamp since when no picture is free for the next frame, or 0.</summary>
    private long WaitStart;

    /// <summary>Whether the time stands still, because the view is hidden or no window of the app is active. Set before each frame.
    /// Between frames also true for a picture at rest.</summary>
    protected bool StandsStill { get; private set; } = true;

    /// <summary>Whether to draw a frame also without the time, after posted work or for a tool.</summary>
    private bool IsOutdated;

    /// <summary>
    /// Time from the last frame until the picture changes while the view runs, or zero when each frame differs.
    /// Null for a picture at rest, whose thread sleeps until work is posted or the size changes.
    /// </summary>
    protected virtual TimeSpan? TimeUntilChange => TimeSpan.Zero;

    /// <summary>Whether a change of the picture may glide, because the view runs and the user wants transitions. Any thread can read the value.</summary>
    protected bool RunsTransitions => Pictures.RunningSince != 0 && (Settings.Config.SmoothTransitions ?? Platform.InputSettings.RunsTransitions);

    /// <summary>Theme for the colors of the picture.</summary>
    protected Theme Theme { get; private set; } = Theme.Current;

    /// <summary>Size of the last frame in pixels, or empty before the first one. Viewer thread only.</summary>
    internal Size DrawnSize { get; private set; }

    /// <summary>Finished frame with the top row first, which is copied into a picture.</summary>
    protected Framebuffer? Backbuffer { get; private set; }

    public ViewerPictures Pictures { get; }

    /// <summary>Receiver of the mouse and keyboard over the picture, or null for a viewer without one.</summary>
    public virtual IViewportInput? ViewportInput => null;

    /// <summary>Parts of the picture for automation and screen readers, or null for a picture without parts.</summary>
    public virtual IViewportRows? ViewportRows => null;

    /// <summary>Height in pixels that buttons cover at the upper edge of the picture. Any thread can read the value.</summary>
    public int CoveredHeight
    {
        get => Volatile.Read(ref field);
        set
        {
            if (field != value)
            {
                Volatile.Write(ref field, value);
                Redraw();
            }
        }
    }

    /// <summary>Scale of the display for the last frame, 1 for 100%. Viewer thread only.</summary>
    protected float DisplayScale => Pictures.Scale;

    /// <summary>Receiver of the current step while loading. Set before <see cref="GLThread.Start"/>.</summary>
    public IProgress<string>? LoadingProgress { get; set; }

    /// <summary>Whether there is nothing to draw. Valid once <see cref="GLThread.Loaded"/> has completed.</summary>
    public bool IsEmpty { get; protected set; }

    protected GLBaseControl(ViewerSetup setup) : base(setup.Platform, setup.RendererContext)
    {
        Pictures = new ViewerPictures(setup.Platform, setup.UiQueue, Queue) { Silenced = SuspendSound };
        Values = new ViewerValues(setup.UiQueue, Queue);
    }

    /// <summary>Creates a value that the UI shows. Call in the constructor.</summary>
    /// <inheritdoc cref="ViewerValue{T}" path="/param"/>
    protected ViewerValue<T> Value<T>(Func<T> read, Action<T>? change = null, Action<bool>? hold = null) => Values.Add(read, change, hold);

    /// <summary>Asks for another frame, also of a paused view, which draws after any posted work.</summary>
    private void Redraw() => Queue.Post(static () => { });

    protected sealed override void LogStart()
    {
        var instances = Interlocked.Increment(ref Instances);
        LogDebug($"Registered GL instance, current count: {instances}");
        LogDebug($"Thread started (#{Number})");
    }

    protected sealed override void LogEnd()
    {
        var instances = Interlocked.Decrement(ref Instances);
        LogDebug($"Unregistered GL instance, current count: {instances}");
        LogDebug($"Thread quit (#{Number})");
    }

    [Conditional("DEBUG")]
    private static void LogDebug(string message) => Log.Debug(ThreadName, message);

    protected override void Load()
    {
        MaxSamples = GL.GetInteger(GetPName.MaxSamples);

        Backbuffer = Framebuffer.Prepare(nameof(Backbuffer), 4, 4, 0, ImageFormat.RGBA8888, null);
        Backbuffer.Initialize();
    }

    protected override void DisposeGraphics() => Backbuffer?.Delete();

    protected sealed override void Draw(bool hasRunWork)
    {
        UpdateSound();
        IsOutdated |= FollowPointer();
        IsOutdated |= hasRunWork;

        var isRunning = Pictures.RunningSince != 0;
        var size = Size.Empty;
        AddRequestedFrame(ref isRunning, ref size);

        if (size.IsEmpty && !NeedsFrame(isRunning))
        {
            // GetTimeToSleep has no limit while a frame waits for a free picture
            WaitStart = 0;
        }
        else if (size.IsEmpty)
        {
            if (!Pictures.TryBegin(out size) && WaitStart == 0)
            {
                WaitStart = Stopwatch.GetTimestamp();
            }

            // The view can have started to run just before it gave the picture
            isRunning |= Pictures.RunningSince != 0;
        }

        if (!size.IsEmpty)
        {
            DrawFrame(size, isPaused: !isRunning);
        }
        else if (Pictures.IsHidden)
        {
            StandsStill = true;
            TrimMemory();

            // TrimRenderTargets can change the picture
            IsOutdated = true;
        }

        // Also without a free picture, because the user can have changed a value
        Values.Publish();
    }

    /// <summary>Whether to draw a frame after a change, for a new size, or because of the time. A paused view draws one that stands still.</summary>
    private bool NeedsFrame(bool isRunning)
    {
        if (IsOutdated || Pictures.NeedsPicture)
        {
            return true;
        }

        return isRunning ? GetTimeUntilFrame() <= TimeSpan.Zero : !StandsStill;
    }

    /// <summary>Gets the time from now until <see cref="TimeUntilChange"/> has passed, or null for a picture at rest. A long time is waited for in several frames.</summary>
    private TimeSpan? GetTimeUntilFrame()
    {
        if (TimeUntilChange is not { } time)
        {
            return null;
        }

        var wait = time < LongestFrameTime ? time : LongestFrameTime;
        return wait - Stopwatch.GetElapsedTime(LastUpdate);
    }

    protected sealed override TimeSpan? GetTimeToSleep()
    {
        // The UI thread wakes the queue when a picture is free
        var isWaiting = WaitStart != 0;

        if (isWaiting || Pictures.RunningSince == 0 || GetTimeUntilFrame() is not { } time)
        {
            return null;
        }

        // The time can have passed since the check in NeedsFrame
        return TimeSpan.FromMilliseconds(Math.Max(0, Math.Ceiling(time.TotalMilliseconds)));
    }

    /// <summary>Lets the time run for the frames of a tool. Sets the size of those that fill no picture.</summary>
    partial void AddRequestedFrame(ref bool isRunning, ref Size size);

    /// <summary>Calls the tool that waits for frames before one of them.</summary>
    partial void OnFrameStarting();

    /// <summary>Replaces the time of a frame while automation holds the time of the scene.</summary>
    partial void HoldTime(ref float frameTime);

    /// <summary>Counts a frame for the tools that wait, which can read the frame before the texts.</summary>
    partial void OnFrameDrawn();

    /// <summary>Frees textures and render targets of a hidden view, unless that has happened since the last frame.</summary>
    private void TrimMemory()
    {
        if (!Backbuffer!.Resize(1, 1))
        {
            return;
        }

        RendererContext.TextureStreaming.Suspend();
        RendererContext.TextureStreaming.TrimStorage();
        TrimRenderTargets();
    }

    private void DrawFrame(Size size, bool isPaused)
    {
        Backbuffer!.Resize(size.Width, size.Height);
        OnResize(size.Width, size.Height);

        var isFirst = DrawnSize.IsEmpty;
        var currentTime = Stopwatch.GetTimestamp();
        var elapsed = Stopwatch.GetElapsedTime(LastUpdate, currentTime);

        if (isFirst)
        {
            Log.Debug(nameof(GLBaseControl), $"First paint: {elapsed}");
        }

        // The view can also have been hidden only during the last frame
        if (isPaused || StandsStill || Pictures.RunningSince > LastUpdate)
        {
            elapsed = TimeSpan.Zero;
        }
        else
        {
            var wait = WaitStart == 0 ? TimeSpan.Zero : Stopwatch.GetElapsedTime(WaitStart, currentTime);
            OnWaited(wait, elapsed);
        }

        LastUpdate = currentTime;
        WaitStart = 0;
        DrawnSize = size;
        StandsStill = isPaused;
        IsOutdated = false;

        var frameTime = (float)Math.Min(elapsed.TotalSeconds, LongestFrameTime.TotalSeconds);

        OnFrameStarting();
        OnUpdate(frameTime);
        HoldTime(ref frameTime);
        OnPaint(frameTime, Backbuffer);
        OnFrameDrawn();
        OnPaintTexts(Backbuffer);
        Pictures.Finish(Backbuffer);

        if (isFirst)
        {
            // The driver prepares the shaders in the first frame, whose duration doesn't count
            LastUpdate = Stopwatch.GetTimestamp();
        }

        // The next frame can come much later
        StandsStill |= TimeUntilChange == null;

        // Draw again as soon as a picture is free
        Queue.Wake();
    }

    /// <summary>Called before a frame with the time waited for a free picture. Not called after a pause.</summary>
    /// <param name="wait">Duration of the wait, or 0 without one.</param>
    /// <param name="period">Time from the start of the last frame to the start of this one.</param>
    protected virtual void OnWaited(TimeSpan wait, TimeSpan period)
    {
    }

    /// <summary>Starts or ends the sound as <see cref="ViewerPictures.IsHeard"/> says. Called each time the thread wakes, also while the view is hidden.</summary>
    protected virtual void UpdateSound()
    {
    }

    /// <summary>
    /// Lets the picture follow the newest place of the pointer, which draws nothing while the picture stays the same.
    /// Called each time the thread wakes, also after each frame.
    /// </summary>
    /// <returns>Whether the picture has changed.</returns>
    protected virtual bool FollowPointer() => false;

    /// <summary>Shrinks the render targets of a hidden view, until the next <see cref="OnResize"/>.</summary>
    protected virtual void TrimRenderTargets()
    {
    }

    /// <summary>Resizes the render targets. Called before each frame, also when the size is the same.</summary>
    protected virtual void OnResize(int w, int h)
    {
    }

    /// <summary>Changes the state of the viewer before a frame that shows, such as the camera.</summary>
    /// <param name="frameTime">Time since the last frame in seconds, or 0 while paused and for the first frame after that.</param>
    protected virtual void OnUpdate(float frameTime)
    {
    }

    /// <summary>Draws a frame that nobody sees. Call at the end of <see cref="Load"/> or later.</summary>
    /// <param name="frameTime">Time in seconds by which the scene moves on.</param>
    protected void PaintHidden(float frameTime)
    {
        HoldTime(ref frameTime);
        OnPaint(frameTime, Backbuffer!);
        OnPaintTexts(Backbuffer!);
    }

    /// <summary>Draws a frame, without the texts of <see cref="OnPaintTexts"/>.</summary>
    /// <param name="frameTime">Time since the last frame in seconds, or 0 while paused and for the first frame after that.</param>
    /// <param name="target">Framebuffer that receives the frame, with the top row first.</param>
    protected abstract void OnPaint(float frameTime, Framebuffer target);

    /// <summary>Draws the texts over a frame, which a capture leaves out.</summary>
    /// <param name="target">Framebuffer with the frame, which is bound.</param>
    protected virtual void OnPaintTexts(Framebuffer target)
    {
    }

    /// <summary>Reads the picture for the clipboard, without the texts.</summary>
    /// <returns>Task with a picture that the caller disposes. Cancelled when the viewer closes.</returns>
    public Task<SKBitmap> ReadPictureAsync() => Queue.Run(ReadPicture, RendererContext.CancellationToken);

    /// <summary>Reads the frame between <see cref="OnPaint"/> and <see cref="OnPaintTexts"/>. The <see cref="Backbuffer"/> has to be bound afterwards.</summary>
    protected internal virtual SKBitmap ReadFrame() => Backbuffer!.ReadBitmap();

    /// <summary>Reads the picture for the clipboard at the same place as <see cref="ReadFrame"/>. The <see cref="Backbuffer"/> has to be bound afterwards.</summary>
    protected internal virtual SKBitmap ReadPictureToCopy() => ReadFrame();

    /// <summary>Reads a picture with alpha from a temporary framebuffer, and then binds the <see cref="Backbuffer"/> again.</summary>
    /// <param name="width">Width of the picture in pixels.</param>
    /// <param name="height">Height of the picture in pixels.</param>
    /// <param name="draw">Callback that fills the framebuffer, with the top row first.</param>
    protected SKBitmap ReadTransparent(int width, int height, Action<Framebuffer> draw)
    {
        var target = Framebuffer.Prepare(nameof(ReadTransparent), width, height, 0, ImageFormat.RGBA8888, null);

        try
        {
            target.Initialize();
            draw(target);
            return target.ReadBitmap(SKAlphaType.Unpremul);
        }
        finally
        {
            target.Delete();
            Backbuffer!.Bind(FramebufferTarget.Framebuffer);
        }
    }

    /// <summary>Draws the last frame again with the changes since then, and reads it.</summary>
    private SKBitmap ReadPicture()
    {
        // A hidden view has shrunk the render targets
        Backbuffer!.Resize(DrawnSize.Width, DrawnSize.Height);
        OnResize(DrawnSize.Width, DrawnSize.Height);

        OnPaint(0f, Backbuffer);
        var picture = ReadPictureToCopy();

        // Uses up the texts that OnPaint has collected
        OnPaintTexts(Backbuffer);
        return picture;
    }

    /// <summary>Draws the picture in the colors of another theme. UI thread only.</summary>
    public void SetTheme(Theme theme) => Queue.Post(() => Theme = theme);

    protected void ReportLoadingStatus(string status) => LoadingProgress?.Report(status);

#if DEBUG
    /// <summary>Compiles shaders again on the viewer thread, after all work posted before. The old picture stays meanwhile.</summary>
    /// <param name="changedFiles">Changed shader files relative to the shader directory with forward slashes, or null to reload all shaders.</param>
    /// <returns>Task that fails with the errors of the shaders, and is cancelled when the viewer closes.</returns>
    public Task ReloadShaders(IReadOnlySet<string>? changedFiles) => Queue.Run(() =>
    {
        try
        {
            RendererContext.ShaderLoader.ReloadAllShaders(changedFiles);
        }
        finally
        {
            // Some shaders are new even when others have failed
            OnShadersReloaded();
        }

        return true;
    }, RendererContext.CancellationToken);

    /// <summary>Connects the objects of the viewer to reloaded shaders. Called before the next frame, also after an error.</summary>
    protected virtual void OnShadersReloaded()
    {
    }
#endif
}
