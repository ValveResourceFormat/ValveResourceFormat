using System.Drawing;
using Source2Viewer.Drawing;
using Source2Viewer.Main;
using Source2Viewer.Platform;
using Source2Viewer.Shell;

namespace Tests.Viewer
{
    /// <summary>App with a fake window, and a UI thread that is not started.</summary>
    internal sealed class TestApp : IDisposable
    {
        public PlatformWindow Window { get; } = new(1, 1);

        public App App { get; }

        public UiThread UiThread { get; }

        /// <summary>Mouse and keyboard of <see cref="Window"/>.</summary>
        public TestInput Input { get; }

        /// <param name="platform">Platform that records the calls.</param>
        /// <param name="size">Size of the window in pixels.</param>
        public TestApp(IPlatform platform, Size size)
        {
            Window.RequestFrame(size, 1);
            App = new App(platform);
            App.Windows.Add(new AppWindow(App, Window));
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

        public void Dispose() => Window.Dispose();
    }
}
