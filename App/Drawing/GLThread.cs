using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;
using ValveResourceFormat.App.Configuration;
using ValveResourceFormat.App.Platform;
using ValveResourceFormat.Renderer;
using ValveResourceFormat.UI.Base;

namespace ValveResourceFormat.App.Drawing;

/// <summary>
/// Thread with a separate OpenGL context that loads, draws and frees a viewer.
/// Other threads post their work to <see cref="Queue"/>.
/// </summary>
internal abstract class GLThread
{
    /// <summary>Number of started viewers that have not ended yet.</summary>
    private static int Instances;

    private static int NextNumber;

    private readonly IPlatform Platform;

    /// <summary>Number of the viewer in the log. A thread of <see cref="ReusedThreads"/> can run several viewers.</summary>
    private readonly int Number;

    private readonly TaskCompletionSource EndedSource = new(TaskCreationOptions.RunContinuationsAsynchronously);

    /// <summary>Work posted to the thread, from any thread.</summary>
    public ThreadQueue Queue { get; } = new();

    /// <summary>Task that ends when the thread has freed everything, and never fails.</summary>
    public Task Ended => EndedSource.Task;

    /// <summary>Error in a load or frame that ended the thread. Valid once <see cref="Ended"/> has completed.</summary>
    public Exception? Error { get; private set; }

    protected RendererContext RendererContext { get; }

    /// <param name="platform">Platform that creates the hidden window of the OpenGL context.</param>
    /// <param name="rendererContext">Renderer context that the thread owns and disposes.</param>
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

    /// <summary>Cancels loading, drops queued work, and ends the thread after the current frame.</summary>
    /// <returns>Task that ends when the thread has freed everything.</returns>
    public Task CloseAsync()
    {
        Queue.Close();
        return Ended;
    }

    /// <summary>Creates everything that the first frame needs. The OpenGL context is already current.</summary>
    protected virtual void Load()
    {
    }

    /// <summary>Draws a frame if needed. Runs after <see cref="Load"/> and each time the queue was woken.</summary>
    protected abstract void Draw();

    /// <summary>Deletes the resources of <see cref="Load"/>, also when loading failed halfway.</summary>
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

            window = Platform.CreateContextWindow().GetAwaiter().GetResult();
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
            // The viewer was closed while loading
        }
        catch (Exception e)
        {
            Error = e;

            // Cancel the tasks that wait for queued work
            Queue.Close();
        }

        Free(window, graphicsContext);

        var instances = Interlocked.Decrement(ref Instances);
        LogDebug($"Unregistered GL instance, current count: {instances}");
        LogDebug($"Thread quit (#{Number})");
        EndedSource.SetResult();
    }

    /// <summary>Runs the posted work, and reports errors without ending the thread.</summary>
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

    /// <summary>Frees everything. Each step runs even when an earlier one failed, or the rest of the viewer would leak.</summary>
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
