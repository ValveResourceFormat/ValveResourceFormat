using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;
using Source2Viewer.Configuration;
using Source2Viewer.Platform;
using Source2Viewer.UI.Base;
using ValveResourceFormat.Renderer;

namespace Source2Viewer.Drawing;

/// <summary>
/// A thread with an OpenGL context of its own, on which a viewer loads, draws and frees everything.
/// Other threads reach it only through its queue.
/// </summary>
internal abstract class GLThread
{
    /// <summary>How many viewers were started and have not ended yet.</summary>
    private static int Instances;

    /// <summary>Number that the next viewer gets in the log.</summary>
    private static int NextNumber;

    private readonly IPlatform Platform;

    /// <summary>Number of this viewer in the log, a new one also when <see cref="ReusedThreads"/> runs it on an older thread.</summary>
    private readonly int Number;

    private readonly TaskCompletionSource EndedSource = new(TaskCreationOptions.RunContinuationsAsynchronously);

    /// <summary>Work for this thread, from any thread.</summary>
    public ThreadQueue Queue { get; } = new();

    /// <summary>Task that ends when the thread has freed everything. It never fails, whatever ended the thread.</summary>
    public Task Ended => EndedSource.Task;

    /// <summary>The error of a load or frame that ended the thread. Read it after <see cref="Ended"/>.</summary>
    public Exception? Error { get; private set; }

    protected RendererContext RendererContext { get; }

    /// <param name="platform">The platform that makes the hidden window of the context.</param>
    /// <param name="rendererContext">The context that only this thread uses and disposes.</param>
    protected GLThread(IPlatform platform, RendererContext rendererContext)
    {
        Platform = platform;
        RendererContext = rendererContext;
        Number = Interlocked.Increment(ref NextNumber) - 1;
    }

    public void Start()
    {
        var instances = Interlocked.Increment(ref Instances);
        LogDebug($"Registered GL instance, current count: {instances}");

        ReusedThreads.Run(Run);
    }

    /// <summary>Drops the work that has not begun, also a load, and ends the thread after the frame that it draws.</summary>
    /// <returns><see cref="Ended"/>, the task that ends when the thread has freed everything.</returns>
    public Task CloseAsync()
    {
        Queue.Close();
        return Ended;
    }

    /// <summary>Makes everything that the first frame needs. The context is current from here on.</summary>
    protected virtual void Load()
    {
    }

    /// <summary>Draws a frame if there is a reason to. Runs after the load, and then each time that the queue was woken.</summary>
    protected abstract void Draw();

    /// <summary>Deletes what <see cref="Load"/> has made, also when that failed halfway.</summary>
    protected virtual void DisposeGraphics()
    {
    }

    private void Run()
    {
        LogDebug($"Thread started (#{Number})");
        SynchronizationContext.SetSynchronizationContext(Queue);

        PlatformWindow? window = null;
        GraphicsContext? graphicsContext = null;

        try
        {
            using var cancelLoading = Queue.ClosingToken.Register(RendererContext.CancelLoading);

            window = Platform.CreateContextWindow("Source 2 Viewer OpenGL").GetAwaiter().GetResult();
            Queue.ClosingToken.ThrowIfCancellationRequested();

            Platform.MakeCurrent(window);
            graphicsContext = RendererContext.Device.CreateContext();
            graphicsContext.Begin();
            GLContextSetup.Initialize(RendererContext.Logger);

            Load();
            RendererContext.ShaderLoader.LinkLoadedShaders();

            while (!Queue.ClosingToken.IsCancellationRequested)
            {
                Draw();
                Queue.Sleep();
                RunQueue();
            }
        }
        catch (OperationCanceledException) when (Queue.ClosingToken.IsCancellationRequested)
        {
            // The viewer was closed while it loaded
        }
        catch (Exception e)
        {
            Error = e;

            // Ends the tasks of everybody who waits for this thread
            Queue.Close();
        }

        Free(window, graphicsContext);

        var instances = Interlocked.Decrement(ref Instances);
        LogDebug($"Unregistered GL instance, current count: {instances}");
        LogDebug($"Thread quit (#{Number})");
        EndedSource.SetResult();
    }

    /// <summary>Runs the posted work. An error in it is reported, and the thread goes on.</summary>
    private void RunQueue()
    {
        try
        {
            Queue.RunPending();
        }
        catch (Exception e) when (!Queue.ClosingToken.IsCancellationRequested)
        {
            Log.Error(nameof(GLThread), $"Work of a viewer failed: {e}");
            Automation.TryReportError(e.ToString());
        }
    }

    /// <summary>Frees everything. Each step runs even when one before it failed, or the rest of the viewer would stay in memory.</summary>
    private void Free(PlatformWindow? window, GraphicsContext? graphicsContext)
    {
        TryStep(RendererContext.CancelLoading);
        TryStep(() => RendererContext.WaitForLoadingToStop());
        TryStep(DisposeGraphics);
        TryStep(RendererContext.Dispose);

        if (window == null)
        {
            return;
        }

        graphicsContext?.End();
        TryStep(Platform.ReleaseContext);
        Platform.DestroyWindow(window);
    }

    private static void TryStep(Action step)
    {
        try
        {
            step();
        }
        catch (Exception e)
        {
            Log.Error(nameof(GLThread), $"Failed to free a part of a viewer: {e}");
        }
    }

    [Conditional("DEBUG")]
    private static void LogDebug(string message) => Log.Debug(ReusedThreads.Name, message);
}
