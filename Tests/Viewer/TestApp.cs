using System.Diagnostics;
using System.Drawing;
using System.Threading;
using Source2Viewer.Drawing;
using Source2Viewer.Main;
using Source2Viewer.Platform;
using Source2Viewer.Shell;

namespace Tests.Viewer
{
    /// <summary>App with a fake window, and a UI thread that is not started.</summary>
    internal sealed class TestApp : IDisposable
    {
        /// <summary>Time after which the background work counts as stuck.</summary>
        private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(30);

        public PlatformWindow Window { get; } = new(1, 1);

        public App App { get; }

        public UiThread UiThread { get; }

        /// <summary>Content of the window after <see cref="ShowMainPage"/>.</summary>
        public MainPage MainPage { get; }

        /// <summary>Mouse and keyboard of <see cref="Window"/>.</summary>
        public TestInput Input { get; }

        /// <param name="platform">Platform that records the calls.</param>
        /// <param name="size">Size of the window in pixels.</param>
        public TestApp(IPlatform platform, Size size)
        {
            Window.RequestFrame(size, 1);
            App = new App(platform);
            App.Windows.Add(new AppWindow(App, Window));
            MainPage = new MainPage(App, App.Windows[0]);
            UiThread = new UiThread(App);
            Input = new TestInput(Window);
        }

        /// <summary>Makes <see cref="UiThread"/> draw the frames that a test runs. The caller disposes the renderer.</summary>
        public UiRenderer CreateRenderer()
        {
            var renderer = new UiRenderer(App.Platform, Window, App.Fonts);
            UiThread.Renderer = renderer;
            return renderer;
        }

        /// <summary>Runs a frame on the calling thread, which gets the queue of the UI thread meanwhile. The jobs of the app need that queue.</summary>
        public void RunFrame(TimeSpan time = default)
        {
            var previous = SynchronizationContext.Current;
            SynchronizationContext.SetSynchronizationContext(App.UiQueue);
            UiThread.RunFrame(time);
            SynchronizationContext.SetSynchronizationContext(previous);

            // A renderer does this after presenting the frame
            if (UiThread.Renderer == null)
            {
                var drawList = App.Windows[0].Content.DrawList;
                Window.OnPresented(drawList.Size, drawList.TitleBar);
            }
        }

        /// <summary>Shows the content of the main window, and waits for the icons.</summary>
        public void ShowMainPage()
        {
            App.Windows[0].BuildContent = MainPage.Build;
            RunFrame();
            RunUntilIconsShow();
        }

        /// <summary>Runs frames until the last one shows all icons.</summary>
        public void RunUntilIconsShow() => RunUntil(() => !App.Windows[0].Content.LacksIcons);

        /// <summary>Runs a frame each time that background work has ended, until the condition is true.</summary>
        public void RunUntil(Func<bool> condition)
        {
            var started = Stopwatch.GetTimestamp();

            while (!condition())
            {
                App.UiQueue.Sleep(Timeout);
                RunFrame();

                if (Stopwatch.GetElapsedTime(started) > Timeout)
                {
                    throw new TimeoutException("The background work has not ended");
                }
            }
        }

        public void Dispose() => Window.Dispose();
    }
}
