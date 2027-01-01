using System.Runtime.ExceptionServices;
using System.Threading;
using System.Threading.Tasks;
using ValveResourceFormat.App.Platform;
using ValveResourceFormat.Renderer;
using ValveResourceFormat.UI.Base;

namespace ValveResourceFormat.App.Drawing;

/// <summary>
/// Thread with a separate OpenGL context that loads, draws and frees a viewer, or decodes textures.
/// Other threads post their work to <see cref="Queue"/>.
/// </summary>
internal abstract class GLThread
{
    /// <summary>Name of the threads, and of their lines in the log.</summary>
    protected const string ThreadName = "RenderLoop";

    /// <summary>Threads of all viewers. Only one stays idle, because the driver keeps much more memory for a running thread than for an ended one.</summary>
    private static readonly ReusedThreads Threads = new(ThreadName, ThreadPriority.AboveNormal, largestIdleCount: 1);

    /// <summary>Threads that cancel loads. A load can fill the thread pool, and a cancel runs callbacks that the UI thread can't wait for.</summary>
    private static readonly ReusedThreads CancelThreads = new("CancelLoading", ThreadPriority.AboveNormal, largestIdleCount: 1);

    private readonly TaskCompletionSource LoadedSource = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly TaskCompletionSource EndedSource = new(TaskCreationOptions.RunContinuationsAsynchronously);

    private bool IsStarted;

    /// <summary>Work posted to the thread, from any thread.</summary>
    public ThreadQueue Queue { get; } = new();

    /// <summary>Task that ends when the thread has loaded and called <see cref="Draw"/> once, failed or closed. Never fails.</summary>
    public Task Loaded => LoadedSource.Task;

    /// <summary>Task that ends when the thread has freed everything, and never fails.</summary>
    public Task Ended => EndedSource.Task;

    /// <summary>Error that ended the thread, or null. Set before <see cref="Loaded"/> and <see cref="Ended"/> complete.</summary>
    public Exception? Error { get; private set; }

    /// <summary>Whether an error of posted work ends the thread, set while the work leaves the viewer half done.</summary>
    protected bool EndsOnError { get; set; }

    /// <summary>Receiver of the errors of posted work, after which the thread goes on. Set before <see cref="Start"/>.</summary>
    public IProgress<Exception>? FailedWork { get; set; }

    protected IPlatform Platform { get; }

    protected RendererContext RendererContext { get; }

    /// <param name="platform">Platform that creates the hidden window of the OpenGL context.</param>
    /// <param name="rendererContext">Renderer context that the thread owns and disposes.</param>
    protected GLThread(IPlatform platform, RendererContext rendererContext)
    {
        Platform = platform;
        RendererContext = rendererContext;
    }

    /// <summary>Starts the thread, unless that has happened already.</summary>
    public void Start()
    {
        if (IsStarted)
        {
            return;
        }

        IsStarted = true;
        Threads.Run(Run);
    }

    /// <summary>Cancels loading, drops queued work, and ends the thread after the current frame.</summary>
    /// <returns>Task that ends when the thread has freed everything.</returns>
    public Task CloseAsync()
    {
        Queue.Close();
        SuspendSound();
        CancelThreads.Run(() => TryStep(RendererContext.CancelLoading));

        // Only the thread frees the viewer, also one that was never started
        Start();

        return Ended;
    }

    /// <summary>Throws <see cref="Error"/> again, if there is one.</summary>
    public void ThrowIfFailed()
    {
        if (Error != null)
        {
            ExceptionDispatchInfo.Throw(Error);
        }
    }

    /// <summary>Logs the start of the thread, before the OpenGL context exists.</summary>
    protected virtual void LogStart()
    {
    }

    /// <summary>Logs the <see cref="Error"/> that ends the thread.</summary>
    protected virtual void LogFailure() => Log.Error(nameof(GLThread), $"The viewer failed: {Error}");

    /// <summary>Logs the end of the thread, after everything is freed.</summary>
    protected virtual void LogEnd()
    {
    }

    /// <summary>Creates everything that the first frame needs. The OpenGL context is already current.</summary>
    protected virtual void Load()
    {
    }

    /// <summary>Draws a frame if needed. Runs after <see cref="Load"/> and each time the queue was woken.</summary>
    /// <param name="hasRunWork">Whether posted work ran since the last call, which may have changed the picture.</param>
    protected abstract void Draw(bool hasRunWork);

    /// <summary>Gets the longest time until the next <see cref="Draw"/>, or null to wait until the queue is woken.</summary>
    protected virtual TimeSpan? GetTimeToSleep() => null;

    /// <summary>Silences the viewer at once, also while its thread waits for the driver. Called on the UI thread, or on the pool when a load is cancelled.</summary>
    protected virtual void SuspendSound()
    {
    }

    /// <summary>Ends the sound when the thread ends, before the wait for the last loads.</summary>
    protected virtual void StopSound()
    {
    }

    /// <summary>Deletes the resources of <see cref="Load"/>, also when loading failed halfway.</summary>
    protected virtual void DisposeGraphics()
    {
    }

    private void Run()
    {
        LogStart();
        SynchronizationContext.SetSynchronizationContext(Queue);

        PlatformWindow? window = null;
        GraphicsContext? graphicsContext = null;

        try
        {
            // A viewer that closes before the start needs no window
            Queue.ClosingToken.ThrowIfCancellationRequested();

            window = Platform.CreateContextWindow().GetAwaiter().GetResult();
            Queue.ClosingToken.ThrowIfCancellationRequested();

            Platform.MakeCurrent(window);
            graphicsContext = RendererContext.Device.CreateContext();
            graphicsContext.Begin();
            GLContextSetup.Initialize(RendererContext.Logger);

            Load();
            RendererContext.ShaderLoader.LinkLoadedShaders();

            // The first picture already shows the work that was posted during the load
            var hasRunWork = RunQueue();

            while (!Queue.ClosingToken.IsCancellationRequested)
            {
                Draw(hasRunWork);
                LoadedSource.TrySetResult();
                Queue.Sleep(GetTimeToSleep());
                hasRunWork = RunQueue();
            }
        }
        catch (OperationCanceledException) when (Queue.ClosingToken.IsCancellationRequested)
        {
            // The viewer was closed while loading
        }
        catch (Exception e)
        {
            Error = e;

            // Log before Free, which waits for the last load
            LogFailure();

            // Cancel the tasks that wait for queued work
            Queue.Close();
        }

        // Show an error of the load before Free waits for the last read
        LoadedSource.TrySetResult();
        Free(window, graphicsContext);

        LogEnd();
        EndedSource.SetResult();
    }

    /// <summary>Runs the posted work, and reports errors to <see cref="FailedWork"/> without ending the thread, unless <see cref="EndsOnError"/> is set.</summary>
    /// <returns>Whether there was any work.</returns>
    private bool RunQueue()
    {
        try
        {
            return Queue.RunPending();
        }
        catch (Exception e) when (!EndsOnError && !Queue.ClosingToken.IsCancellationRequested)
        {
            FailedWork?.Report(e);
            return true;
        }
    }

    /// <summary>Frees everything. Each step runs even when an earlier one failed, or the rest of the viewer would leak.</summary>
    private void Free(PlatformWindow? window, GraphicsContext? graphicsContext)
    {
        TryStep(StopSound);
        TryStep(RendererContext.CancelLoading);

        // Without a limit, because the owner closes the file after Ended.
        // Each cancelled load ends with the read under way.
        TryStep(() => RendererContext.WaitForLoadingToStop(Timeout.InfiniteTimeSpan));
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
}
