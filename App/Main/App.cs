using System.Diagnostics.CodeAnalysis;
using System.Threading;
using System.Threading.Tasks;
using Source2Viewer.Drawing;
using Source2Viewer.Platform;
using Source2Viewer.UI.Base;
using Source2Viewer.UI.Text;

namespace Source2Viewer.Main;

/// <summary>State of the app, owned by the UI thread.</summary>
[SuppressMessage("Design", "CA1001:Types that own disposable fields should be disposable", Justification = "Lives as long as the process")]
internal sealed class App(IPlatform platform)
{
    // Code that awaits the first frame must not run in the middle of that frame
    private readonly TaskCompletionSource FirstFrameDone = new(TaskCreationOptions.RunContinuationsAsynchronously);

    private readonly CancellationTokenSource StoppingSource = new();

    public IPlatform Platform { get; } = platform;

    /// <summary>Work posted to the UI thread, from any thread.</summary>
    public ThreadQueue UiQueue { get; } = new();

    /// <summary>Background work that belongs to no tab.</summary>
    public JobOwner Jobs { get; } = new();

    public Fonts Fonts { get; } = new();

    /// <summary>All windows, with the main window first.</summary>
    public List<AppWindow> Windows { get; } = [];

    /// <summary>Viewers that have not ended yet, including those of closed views.</summary>
    public List<GLThread> Viewers { get; } = [];

    /// <summary>Task that ends when the first frame with all icons was presented. Never ends when the app closes earlier.</summary>
    public Task FirstFrame => FirstFrameDone.Task;

    /// <summary>Token that is cancelled when the app closes, for work outside of the UI thread.</summary>
    public CancellationToken Stopping => StoppingSource.Token;

    /// <summary>Whether the windows are hidden for good. The UI thread draws no more frames and ends.</summary>
    public bool IsClosed { get; private set; }

    /// <summary>Shows the main window, which stays hidden until a frame with all icons was presented.</summary>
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

        // Cancel last, because the token aborts a script that called Close.
        // Cancel() would run registered callbacks before returning.
        // CancelAsync() starts a task that finishes twice when the abort hits the start of the task.
        StoppingSource.CancelAfter(TimeSpan.Zero);
    }
}
