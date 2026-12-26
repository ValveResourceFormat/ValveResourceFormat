using System.Diagnostics.CodeAnalysis;
using System.Threading;
using System.Threading.Tasks;
using Source2Viewer.Drawing;
using Source2Viewer.Platform;
using Source2Viewer.UI.Base;

namespace Source2Viewer.Main;

/// <summary>State of the app. Belongs to the UI thread.</summary>
[SuppressMessage("Design", "CA1001:Types that own disposable fields should be disposable", Justification = "Lives as long as the process")]
internal sealed class App(IPlatform platform)
{
    // Code that awaits the first frame must not run in the middle of it
    private readonly TaskCompletionSource FirstFrameDone = new(TaskCreationOptions.RunContinuationsAsynchronously);

    private readonly CancellationTokenSource StoppingSource = new();

    public IPlatform Platform { get; } = platform;

    /// <summary>Work for the UI thread, from any thread.</summary>
    public ThreadQueue UiQueue { get; } = new();

    /// <summary>All windows, with the main window first.</summary>
    public List<AppWindow> Windows { get; } = [];

    /// <summary>Threads of viewers that have not ended yet, also of those whose view was closed.</summary>
    public List<GLThread> Viewers { get; } = [];

    /// <summary>Task that ends when the first frame was presented, and never when the app closes before that.</summary>
    public Task FirstFrame => FirstFrameDone.Task;

    /// <summary>Token that is cancelled when the app closes. It ends what runs beside the UI thread, such as the automation server.</summary>
    public CancellationToken Stopping => StoppingSource.Token;

    /// <summary>Whether the windows are hidden for good. Nothing is drawn from then on, and the UI thread ends.</summary>
    public bool IsClosed { get; private set; }

    /// <summary>Shows the main window, which is hidden until then.</summary>
    public void OnFirstFrame()
    {
        Platform.ShowWindow(Windows[0].PlatformWindow);
        FirstFrameDone.SetResult();
    }

    /// <summary>Hides the windows for good. The UI thread then closes the viewers and ends.</summary>
    public void Close()
    {
        foreach (var window in Windows)
        {
            Platform.HideWindow(window.PlatformWindow);
        }

        IsClosed = true;

        // Cancel the token last, because that aborts a script that called this method.
        // Cancel() would run code of others before it returns.
        // CancelAsync() starts a task that finishes twice when the abort hits its start.
        StoppingSource.CancelAfter(TimeSpan.Zero);
    }
}
