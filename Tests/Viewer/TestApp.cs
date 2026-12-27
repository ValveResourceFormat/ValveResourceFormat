using System.Diagnostics;
using System.Drawing;
using System.Threading;
using System.Threading.Tasks;
using ValvePak;
using ValveResourceFormat.App.Drawing;
using ValveResourceFormat.App.Files;
using ValveResourceFormat.App.FileTypes;
using ValveResourceFormat.App.Main;
using ValveResourceFormat.App.Platform;
using ValveResourceFormat.App.Shell;
using ValveResourceFormat.UI.Base;
using ValveResourceFormat.UI.Controls;
using ValveResourceFormat.UI.Core;

namespace Tests.Viewer
{
    /// <summary>App with a fake window, and a UI thread that is not started.</summary>
    internal sealed class TestApp : IDisposable
    {
        /// <summary>Time after which the background work counts as stuck.</summary>
        private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(30);

        public PlatformWindow Window { get; } = new(1, 1);

        public Application App { get; }

        public UiThread UiThread { get; }

        /// <summary>Mouse and keyboard of <see cref="Window"/>.</summary>
        public TestInput Input { get; }

        /// <param name="platform">Platform that records the calls.</param>
        /// <param name="size">Size of the window in pixels.</param>
        /// <param name="loadViewer">Method that loads files, or null for the one of the app.</param>
        public TestApp(IPlatform platform, Size size, Func<VrfGuiContext, PackageEntry?, Task<IViewer>>? loadViewer = null)
        {
            Window.RequestFrame(size, 1);
            App = new Application(platform, loadViewer ?? ViewerFactory.CreateAndLoadAsync);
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
            App.Windows[0].BuildContent = new MainPage(App, App.Windows[0]).Build;
            RunFrame();
            RunUntilIconsShow();
        }

        /// <summary>Shows the pictures of all viewers in the window beside each other, below an empty title bar and tab bar.</summary>
        public void ShowPictures()
        {
            App.Windows[0].BuildContent = ui =>
            {
                using (ui.TitleBar())
                using (ui.Column())
                {
                    ui.TitleRow().Dispose();
                    ui.TabBar<Tab>("Tabs", [], null);
                }

                using (ui.Row())
                {
                    foreach (var pictures in App.Windows[0].Pictures)
                    {
                        using (ui.Item(pictures))
                        {
                            ui.Viewport("Viewer", pictures);
                        }
                    }
                }
            };
            RunFrame();
        }

        /// <summary>Opens a tab that is ready at once, and runs a frame.</summary>
        /// <param name="title">Title of the tab.</param>
        /// <param name="build">Callback that builds the content, or null for none.</param>
        /// <param name="tabs">Tabs that get the new one, or null for the active ones.</param>
        public Tab OpenTab(string title, Action<Ui>? build = null, TabList? tabs = null)
        {
            var tab = CreateTab(title, (tab, _) => Task.FromResult<View>(new TestView(tab, build)));
            (tabs ?? App.ActiveTabs).Add(tab);
            Load(tab);
            return tab;
        }

        public Tab CreateTab(string title, Func<Tab, Job, Task<View>> open) => new(App, title, title, AppIcons.ForExtension("txt"), open);

        /// <summary>Loads a tab, and runs frames until the load has ended and the content shows.</summary>
        public void Load(Tab tab)
        {
            Task? loaded = null;
            App.UiQueue.Post(_ => loaded = tab.Load(), null);
            RunUntil(() => loaded is { IsCompleted: true });
            RunFrame();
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
