using System.Diagnostics;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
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

    /// <summary>Longest wait for the viewers when the app closes, because a slow load may not stop.</summary>
    private static readonly TimeSpan ViewerTimeout = TimeSpan.FromSeconds(2);

    private readonly App App;
    private readonly Thread Thread;

    /// <summary>Time at which the last frame began.</summary>
    private long LastFrame;

    /// <summary>Whether all viewers have ended with the app.</summary>
    private bool HaveViewersEnded;

    /// <summary>The renderer of all windows, null until the thread runs and in tests that don't start it.</summary>
    private UiRenderer? Renderer;

    public UiThread(App app)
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

    /// <summary>Waits until the app was closed and this thread has ended.</summary>
    /// <returns>Whether all viewers have ended too. Otherwise a thread still uses its window and context.</returns>
    public bool Join()
    {
        Thread.Join();
        return HaveViewersEnded;
    }

    private void Run()
    {
        var renderer = new UiRenderer(App.Platform, App.Windows[0].PlatformWindow);
        Renderer = renderer;
        SynchronizationContext.SetSynchronizationContext(App.UiQueue);

        RunFrame(renderer);

        while (!App.IsClosed)
        {
            App.UiQueue.Sleep();
            Pace();
            RunFrame(renderer);
        }

        HaveViewersEnded = EndViewers();
        App.UiQueue.Close();

        // The renderer would delete the pictures too, and a stuck viewer may still fill one
        if (HaveViewersEnded)
        {
            renderer.Dispose();
        }

        App.Platform.Quit();
    }

    /// <summary>Closes all viewers, waits for them, and then deletes the pictures.</summary>
    /// <returns>Whether all viewers have ended. Otherwise the pictures stay.</returns>
    private bool EndViewers()
    {
        if (!Task.WaitAll([.. App.Viewers.Select(static viewer => viewer.CloseAsync())], ViewerTimeout))
        {
            return false;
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

    /// <summary>Takes a picture of the main window. Call on this thread.</summary>
    public SKBitmap ReadWindowPixels() => Renderer!.ReadWindowPixels(App.Windows[0].PlatformWindow, App.Windows[0].Pictures);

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
    /// <param name="renderer">The renderer of all windows, null in tests that draw nothing.</param>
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
            if (window.PlatformWindow.IsMinimized)
            {
                foreach (var pictures in window.Pictures)
                {
                    pictures.Hide();
                }
            }
            else
            {
                renderer?.Present(window.PlatformWindow, window.Pictures);
            }
        }

        if (!App.FirstFrame.IsCompleted)
        {
            App.OnFirstFrame();
        }
    }
}
