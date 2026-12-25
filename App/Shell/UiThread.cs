using System.Diagnostics;
using System.Threading;
using SkiaSharp;
using Source2Viewer.Drawing;
using Source2Viewer.Main;

namespace Source2Viewer.Shell;

/// <summary>The thread that draws and presents all windows, one frame each time that something woke it.</summary>
internal sealed class UiThread
{
    /// <summary>Time between two looks at <see cref="Platform.PlatformWindow.FramePresented"/> while pacing.</summary>
    private static readonly TimeSpan PaceStep = TimeSpan.FromMilliseconds(1);

    /// <summary>Longest last wait of the pacing. Shorter ones end less exactly.</summary>
    private static readonly TimeSpan LastPaceStep = TimeSpan.FromMilliseconds(4);

    private readonly App App;
    private readonly Thread Thread;

    private long LastFrame;

    /// <summary>Null until the thread runs, and in tests that don't start it.</summary>
    private UiRenderer? Renderer;

    public UiThread(App app)
    {
        App = app;
        Thread = new Thread(Run)
        {
            Name = nameof(UiThread),
            IsBackground = true,
            Priority = ThreadPriority.AboveNormal,
        };
    }

    public void Start() => Thread.Start();

    /// <summary>Waits until the app was closed and nothing uses its windows any more.</summary>
    public void Join() => Thread.Join();

    private void Run()
    {
        using (var renderer = new UiRenderer(App.Platform, App.Windows[0].PlatformWindow))
        {
            Renderer = renderer;
            SynchronizationContext.SetSynchronizationContext(App.UiQueue);

            RunFrame(renderer);

            while (!App.IsClosed)
            {
                App.UiQueue.Sleep();
                Pace();
                RunFrame(renderer);
            }

            App.UiQueue.Close();
        }

        App.Platform.Quit();
    }

    /// <summary>Takes a picture of the main window. Call on this thread.</summary>
    public SKBitmap ReadWindowPixels() => Renderer!.ReadWindowPixels(App.Windows[0].PlatformWindow);

    /// <summary>Waits until the display can show another frame, or until the main thread waits for one.</summary>
    private void Pace()
    {
        var window = App.Windows[0].PlatformWindow;

        while (window.FramePresented.WaitOne(0))
        {
            var rest = window.RefreshInterval - Stopwatch.GetElapsedTime(LastFrame);

            if (rest <= TimeSpan.Zero)
            {
                return;
            }

            App.Platform.Delay(rest > LastPaceStep ? PaceStep : rest);
        }
    }

    /// <summary>Runs the posted work, then draws and presents the windows.</summary>
    /// <param name="renderer">Null in tests that draw nothing.</param>
    public void RunFrame(UiRenderer? renderer)
    {
        LastFrame = Stopwatch.GetTimestamp();

        App.UiQueue.RunPending();

        if (App.IsClosed)
        {
            return;
        }

        foreach (var window in App.Windows)
        {
            if (!window.PlatformWindow.IsMinimized)
            {
                renderer?.Present(window.PlatformWindow);
            }
        }

        if (!App.FirstFrame.IsCompleted)
        {
            App.OnFirstFrame();
        }
    }
}
