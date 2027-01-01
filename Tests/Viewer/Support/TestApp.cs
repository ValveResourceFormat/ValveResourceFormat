using System.Diagnostics;
using System.Drawing;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using SDL;
using ValveResourceFormat.App.Drawing;
using ValveResourceFormat.App.Files;
using ValveResourceFormat.App.FileTypes;
using ValveResourceFormat.App.Main;
using ValveResourceFormat.App.Platform;
using ValveResourceFormat.App.Shell;
using ValveResourceFormat.UI.Base;
using ValveResourceFormat.UI.Controls;
using ValveResourceFormat.UI.Core;
using ValveResourceFormat.UI.Text;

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

        public UiWindow Content => App.Windows[0].Content;

        /// <summary>Name of the control with the focus, or null.</summary>
        public string? FocusedName => Content.Describe().Find(static entry => entry.IsFocused)?.Name;

        /// <summary>Tabs from left to right, without the console in front of them.</summary>
        public Tab[] OpenedTabs => [.. App.ActiveTabs.Tabs.Skip(1)];

        /// <summary>Titles of <see cref="OpenedTabs"/>, with the selected one in brackets.</summary>
        public string Titles => string.Join(' ', OpenedTabs.Select(tab => tab == App.ActiveTab ? $"[{tab.Title}]" : tab.Title));

        /// <param name="platform">Platform that records the calls.</param>
        /// <param name="size">Size of the window in pixels.</param>
        /// <param name="loadViewer">Method that loads files, or null for the one of the app.</param>
        /// <param name="writeSettings">Method that saves the settings, or null to save nothing.</param>
        /// <param name="isActive">Whether the window gets active with the first frame, as after a start in front of others.</param>
        public TestApp(IPlatform platform, Size size, Func<VrfGuiContext, CancellationToken, Task<IViewer>>? loadViewer = null, Func<Job, Task>? writeSettings = null, bool isActive = true)
        {
            Window.RequestFrame(size, 1);
            App = new Application(platform, loadViewer ?? ViewerFactory.CreateAndLoadAsync, writeSettings ?? (static _ => Task.CompletedTask), ConsoleView.CreateTab)
            {
                Fonts = new Fonts(),
            };
            App.Windows.Add(new AppWindow(App, Window));
            UiThread = new UiThread(App);
            Input = new TestInput(Window);

            if (isActive)
            {
                Input.Send(SDL_EventType.SDL_EVENT_WINDOW_FOCUS_GAINED);
            }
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
                var drawList = Content.DrawList;
                Window.OnPresented(drawList.Size, drawList.TitleBar);
            }
        }

        /// <summary>Runs four frames. A new job opens a dialog in that time, and the last frame shows it.</summary>
        public void RunFrames()
        {
            for (var i = 0; i < 4; i++)
            {
                RunFrame();
            }
        }

        /// <summary>Runs an action on the UI thread with the next frame, before the inputs.</summary>
        public void Post(Action action) => App.UiQueue.Post(() => action());

        /// <summary>Runs an action on the UI thread, and a frame.</summary>
        public void Run(Action action)
        {
            Post(action);
            RunFrame();
        }

        /// <summary>Clicks the middle of a control, and runs a frame.</summary>
        public void Click(string name, SDLButton button = SDLButton.SDL_BUTTON_LEFT)
        {
            Input.Click(Find(name), button);
            RunFrame();
        }

        /// <summary>Presses and releases a key, and runs a frame.</summary>
        public void Type(SDL_Keycode key, SDL_Keymod modifiers = SDL_Keymod.SDL_KMOD_NONE)
        {
            Input.Type(key, modifiers);
            RunFrame();
        }

        /// <summary>Moves the focus to a control, and runs a frame.</summary>
        public void Focus(string name) => Run(() => Content.Act(Content.Describe().Single(entry => entry.Name == name), ControlAction.Focus));

        /// <summary>Opens a dialog with the next frames.</summary>
        public void OpenDialog() => Post(() => App.Jobs.Start("Ask", job => new ErrorDialog(App, "Heading", "Text", "Report").Ask(Content, job)));

        /// <summary>Finds a control by name. Menus and edges of columns don't count, because their titles have the same name.</summary>
        public Control Find(string name) => Content.Describe().Single(entry => entry.Name == name && entry.Role is not (Role.Menu or Role.Separator)).Control;

        /// <summary>Finds a control by name and kind.</summary>
        public ControlEntry FindEntry(string name, Role role) => Content.Describe().Single(entry => entry.Name == name && entry.Role == role);

        /// <summary>Shows the content of the main window, and waits for the icons.</summary>
        public void ShowMainPage()
        {
            var mainPage = new MainPage(App, App.Windows[0]);
            App.Windows[0].BuildContent = mainPage.Build;
            UiThread.FrameEnded += mainPage.OnFrameEnded;
            RunFrame();
            RunUntilIconsShow();
        }

        /// <summary>Shows the pictures of all viewers beside each other, below an empty title bar and the tab bar.</summary>
        public void ShowPictures()
        {
            App.Windows[0].BuildContent = ui =>
            {
                using (ui.TitleBar())
                using (ui.Column())
                {
                    ui.TitleRow().Dispose();
                    ui.TabBar("Tabs", "Plus", App.ActiveTabs.Tabs, App.ActiveTab, 0);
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
        public Tab OpenTab(string title, Action<Ui>? build = null)
        {
            var tab = CreateTab(title, (tab, _) => Task.FromResult<View>(new TestView(tab, build)));
            Post(() => App.ActiveTabs.Add(tab));
            Load(tab);
            return tab;
        }

        /// <summary>Opens tabs with a button and the names a, b, c and so on, and with a number after z.</summary>
        public void OpenTabs(int count)
        {
            for (var i = 0; i < count; i++)
            {
                var title = ((char)('a' + i % 26)).ToString();

                if (i >= 26)
                {
                    title += i;
                }

                OpenTab(title, static ui => ui.Button("Button"));
            }
        }

        public Tab CreateTab(string title, Func<Tab, Job, Task<View>> open) => new(App, title, AppIcons.ForExtension("txt"), open);

        /// <summary>Loads a tab, and runs frames until the load has ended and the content shows.</summary>
        public void Load(Tab tab)
        {
            Task? loaded = null;
            Post(() => loaded = tab.Load());
            RunUntil(() => loaded is { IsCompleted: true });
            RunFrame();
        }

        /// <summary>Opens a file in a tab, and runs frames until the tab has loaded.</summary>
        public void OpenFile(string path)
        {
            Post(() => App.OpenFiles([path]));
            RunUntil(() => App.ActiveTab is { IsPinned: false, IsLoading: false });
            RunFrames();
        }

        /// <summary>Runs frames until all jobs of the active tab have ended and their result shows.</summary>
        public void WaitForJobs()
        {
            RunFrame();
            RunUntil(() => App.ActiveTab.Jobs.IsIdle);
            RunFrames();
        }

        /// <summary>Runs frames until the last one shows all icons and glyphs.</summary>
        public void RunUntilIconsShow() => RunUntil(() => App.Fonts.IsIdle);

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

        /// <summary>Runs frames until a task has ended, which can end on another thread.</summary>
        public void RunUntilEnded(Task task)
        {
            task.GetAwaiter().OnCompleted(App.UiQueue.Wake);
            RunUntil(() => task.IsCompleted);
        }

        /// <summary>Closes all tabs, and waits until their packages are closed. The file of a package that was read from can't be deleted earlier.</summary>
        public void CloseTabs()
        {
            var contexts = OpenedTabs.Select(static tab => tab.Context).ToArray();
            Run(App.ActiveTabs.CloseAll);

            foreach (var context in contexts)
            {
                for (var outer = context; outer != null; outer = outer.ParentGuiContext)
                {
                    RunUntilEnded(outer.DisposalCompleted);
                }
            }
        }

        public void Dispose() => Window.Dispose();
    }
}
