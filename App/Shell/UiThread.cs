using System.Diagnostics;
using System.Threading;
using SkiaSharp;
using ValveResourceFormat.App.Drawing;
using ValveResourceFormat.App.Main;

namespace ValveResourceFormat.App.Shell;

/// <summary>Thread that draws and presents all windows, one frame per wake-up.</summary>
internal sealed class UiThread
{
    /// <summary>Time between two polls of <see cref="Platform.PlatformWindow.FramePresented"/> while pacing.</summary>
    private static readonly TimeSpan PaceStep = TimeSpan.FromMilliseconds(1);

    /// <summary>Longest last wait while pacing. A shorter last wait ends less exactly.</summary>
    private static readonly TimeSpan LastPaceStep = TimeSpan.FromMilliseconds(4);

    /// <summary>Part of a refresh after which a frame begins. The compositor takes a picture at the start of each refresh, and a present close to that can miss it.</summary>
    private const double FrameStart = 0.25;

    /// <summary>Longest wait for the tabs and viewers of a closing app after the last save. A slow load may not stop.</summary>
    private static readonly TimeSpan ClosingTimeout = TimeSpan.FromSeconds(2);

    private readonly Application App;
    private readonly Thread Thread;

    /// <summary>Start time of the last frame.</summary>
    private TimeSpan LastFrame;

    /// <summary>Whether all tabs and viewers closed within <see cref="ClosingTimeout"/>.</summary>
    private bool HaveViewsClosed;

    /// <summary>Monotonic time since an arbitrary fixed point.</summary>
    private static TimeSpan Now => Stopwatch.GetElapsedTime(0);

    /// <summary>Renderer of all windows, or null until the thread runs and in tests that draw nothing.</summary>
    public UiRenderer? Renderer { get; set; }

    /// <summary>Event at the end of each frame, on the UI thread. A handler may change the content for the next frame.</summary>
    public event Action? FrameEnded;

    public UiThread(Application app)
    {
        App = app;
#pragma warning disable RS0030 // The UI thread starts here
        Thread = new Thread(Run)
        {
            Name = nameof(UiThread),
            IsBackground = true,
            Priority = ThreadPriority.AboveNormal,
        };
#pragma warning restore RS0030
    }

    public void Start() => Thread.Start();

    /// <summary>Waits until the app was closed and the UI thread has ended.</summary>
    /// <returns>False when a stuck viewer may still use a window and OpenGL context.</returns>
    public bool Join()
    {
        Thread.Join();
        return HaveViewsClosed;
    }

    private void Run()
    {
        Renderer = new UiRenderer(App.Platform, App.Windows[0].PlatformWindow, App.Fonts);
        SynchronizationContext.SetSynchronizationContext(App.UiQueue);

        RunFrame(Now);

        while (!App.Closing.IsClosed)
        {
            App.UiQueue.Sleep(GetTimeToSleep());
            Pace();
            RunFrame(Now);
        }

        HaveViewsClosed = CloseViews();
        App.UiQueue.Close();

        // Dispose would delete the pictures too, and a stuck viewer may still fill one
        if (HaveViewsClosed)
        {
            Renderer.Dispose();
        }

        App.Platform.Quit();
    }

    /// <summary>Closes all tabs and viewers, and deletes the pictures once every viewer has ended.</summary>
    /// <returns>False when something did not close in time.</returns>
    private bool CloseViews()
    {
        var closing = App.Closing.CloseViewsAsync();

        // The end of the session closes the app without waiting for saves, which must not stop halfway
        while (App.SavingJobs.GetRunningJobs().Length > 0)
        {
            App.UiQueue.Sleep();
            App.RunPosted();
        }

        var started = Now;

        while (!closing.IsCompleted)
        {
            var rest = ClosingTimeout - (Now - started);

            if (rest <= TimeSpan.Zero)
            {
                return false;
            }

            // Run the code behind the awaits of the closing tabs
            App.UiQueue.Sleep(TimeSpan.FromMilliseconds(Math.Ceiling(rest.TotalMilliseconds)));
            App.RunPosted();
        }

        foreach (var window in App.Windows)
        {
            foreach (var pictures in window.Pictures)
            {
                pictures.Delete();
            }
        }

        return true;
    }

    /// <summary>Takes a screenshot of the main window. UI thread only.</summary>
    public SKBitmap ReadWindowPixels()
    {
        var window = App.Windows[0];

        foreach (var pictures in window.Pictures)
        {
            pictures.TakeNewest();
        }

        // Use the time of the current frame, which builds the window again afterwards
        window.Build(LastFrame);
        return Renderer!.ReadPixels(window.Content.DrawList);
    }

    /// <summary>Gets the time until the next <see cref="UI.Core.UiWindow.WakeTime"/> of a window in sight, or null to sleep without a limit.</summary>
    private TimeSpan? GetTimeToSleep()
    {
        TimeSpan? wakeTime = null;

        foreach (var window in App.Windows)
        {
            if (window.PlatformWindow.IsMinimized)
            {
                continue;
            }

            if (wakeTime == null || window.Content.WakeTime < wakeTime)
            {
                wakeTime = window.Content.WakeTime;
            }
        }

        if (wakeTime is not { } time)
        {
            return null;
        }

        // Round up to whole milliseconds for the queue, because an early frame would show nothing new
        var milliseconds = Math.Ceiling((time - Now).TotalMilliseconds);
        return TimeSpan.FromMilliseconds(Math.Max(milliseconds, 0));
    }

    /// <summary>Waits until the display can show another frame, or until the main thread waits for a frame.</summary>
    private void Pace()
    {
        var window = App.Windows[0].PlatformWindow;
        var due = LastFrame + window.RefreshInterval;
        var offset = window.RefreshInterval * FrameStart;

        if (App.Platform.FindRefresh(window, due - offset) is { } refresh)
        {
            due = refresh + offset;
        }

        // A minimized window presents nothing, and the main thread waits for no frame
        while (window.IsMinimized || window.FramePresented.WaitOne(0))
        {
            var rest = due - Now;

            if (rest <= TimeSpan.Zero)
            {
                return;
            }

            var step = rest > LastPaceStep ? PaceStep : rest;
            App.Platform.Delay(step);
        }
    }

    /// <summary>Runs the posted work, then handles the input of all windows, and updates, draws and presents them.</summary>
    /// <param name="time">Start time of the frame.</param>
    public void RunFrame(TimeSpan time)
    {
        LastFrame = time;

        var hasRunCode = App.RunPosted();

        if (App.Closing.IsClosed)
        {
            return;
        }

        foreach (var window in App.Windows)
        {
            var isMinimized = window.PlatformWindow.IsMinimized;
            window.Update(time, hasRunCode, isMinimized);

            if (App.Closing.IsClosed)
            {
                return;
            }

            if (isMinimized)
            {
                continue;
            }

            var isPresented = Renderer?.Present(window.PlatformWindow, window.Content.DrawList) ?? true;

            if (isPresented && window == App.Windows[0] && !App.FirstFrame.IsCompleted && !window.Content.LacksIcons)
            {
                App.OnFirstFrame();
            }
        }

        App.Closing.OnFrameEnded();
        FrameEnded?.Invoke();
    }
}
