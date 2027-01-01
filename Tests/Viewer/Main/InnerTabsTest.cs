using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using SDL;
using ValveResourceFormat.App.Main;
using ValveResourceFormat.UI.Controls;
using ValveResourceFormat.UI.Core;
using static SDL.SDL_Keycode;

namespace Tests.Viewer
{
    /// <summary>Tests of the tabs inside of a file.</summary>
    public sealed class InnerTabsTest : IDisposable
    {
        private readonly TestPlatform Platform = new();
        private readonly TestApp TestApp;

        private Application App => TestApp.App;

        public InnerTabsTest()
        {
            TestApp = new TestApp(Platform, new Size(400, 600));
            TestApp.ShowMainPage();
        }

        public void Dispose() => TestApp.Dispose();

        /// <summary>Opens a file whose inner tabs each have two fields.</summary>
        private InnerTabsView OpenFile(params string[] titles)
        {
            InnerTabsView? view = null;

            var tab = TestApp.CreateTab("File", (tab, _) =>
            {
                view = new InnerTabsView(tab);

                foreach (var title in titles)
                {
                    view.Add(title, _ => Task.FromResult<View>(new TestView(tab, CreateFields(title))));
                }

                return Task.FromResult<View>(view);
            });

            TestApp.Post(() => App.ActiveTabs.Add(tab));
            TestApp.Load(tab);
            TestApp.RunFrames();
            return view!;
        }

        private static Action<Ui> CreateFields(string title)
        {
            var main = "";
            var other = "";

            return ui =>
            {
                ui.NextIsMain();
                ui.TextField($"{title} main", ref main);
                ui.TextField($"{title} other", ref other);
            };
        }

        private void ClickTab(string title)
        {
            TestApp.Input.Click(TestApp.Find(title));
            TestApp.RunFrames();
        }

        [Test]
        public async Task FullscreenShowsOnlyTheViewUntilAnotherOneShows()
        {
            var view = OpenFile("A", "B");
            TestApp.Run(() => App.Windows[0].FullscreenView = view.Selected!.View);

            await Assert.That(Platform.IsFullscreen).IsTrue();
            await Assert.That(TestApp.FocusedName).IsEqualTo("A main");
            await Assert.That(TestApp.Content.Describe().Where(static entry => entry.Role is Role.Tab or Role.Button)).IsEmpty();

            TestApp.Run(() => view.Select(view.Tabs[1]));
            await Assert.That((Platform.IsFullscreen, App.Windows[0].FullscreenView)).IsEqualTo((false, null));
        }

        /// <summary>A build of everything in the size of the display would cut the scroll positions.</summary>
        [Test]
        public async Task BarsComeBackTogetherWithTheSizeOfTheWindow()
        {
            var view = OpenFile("A", "B");
            TestApp.Run(() => App.Windows[0].FullscreenView = view.Selected!.View);
            TestApp.Window.WantsFullscreen = true;
            TestApp.Window.RequestFrame(new Size(2000, 1000), 1);
            TestApp.RunFrame();

            TestApp.Run(() => App.Windows[0].FullscreenView = null);
            TestApp.Window.WantsFullscreen = false;
            TestApp.RunFrame();
            await Assert.That(Platform.IsFullscreen).IsFalse();
            await Assert.That(ShowsTabs()).IsFalse();

            TestApp.Window.RequestFrame(new Size(400, 600), 1);
            TestApp.RunFrame();
            await Assert.That(ShowsTabs()).IsTrue();
            await Assert.That(TestApp.FocusedName).IsEqualTo("A main");

            bool ShowsTabs() => TestApp.Content.Describe().Exists(static entry => entry.Role == Role.Tab);
        }

        [Test]
        public async Task ClosedTabStopsTheSoundAtOnce()
        {
            var isStopped = false;
            var wasStoppedByClose = false;

            var tab = TestApp.CreateTab("File", (tab, _) =>
            {
                var view = new InnerTabsView(tab);
                view.Add("Sound", _ => Task.FromResult<View>(new TestView(tab) { Stopping = () => isStopped = true }));
                return Task.FromResult<View>(view);
            });

            TestApp.Post(() => App.ActiveTabs.Add(tab));
            TestApp.Load(tab);
            TestApp.Run(() =>
            {
                App.ActiveTabs.Close(tab);
                wasStoppedByClose = isStopped;
            });

            await Assert.That(wasStoppedByClose).IsTrue();
        }

        [Test]
        public async Task EachTabRemembersTheFocus()
        {
            OpenFile("A", "B");
            var first = TestApp.FocusedName;

            TestApp.Input.Click(TestApp.Find("A other"));
            ClickTab("B");
            var second = TestApp.FocusedName;

            ClickTab("A");
            var again = TestApp.FocusedName;

            // Another main tab and back
            TestApp.OpenTabs(1);
            TestApp.Input.Type(SDLK_TAB, SDL_Keymod.SDL_KMOD_LCTRL | SDL_Keymod.SDL_KMOD_LSHIFT);
            TestApp.RunFrames();

            await Assert.That(first).IsEqualTo("A main");
            await Assert.That(second).IsEqualTo("B main");
            await Assert.That(again).IsEqualTo("A other");
            await Assert.That(TestApp.FocusedName).IsEqualTo("A other");
        }

        [Test]
        public async Task LoadedFileTakesNoFocusFromTheUser()
        {
            var loaded = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

            var tab = TestApp.CreateTab("File", async (tab, job) =>
            {
                await job.Wait(loaded.Task);
                var view = new InnerTabsView(tab);
                view.Add("A", _ => Task.FromResult<View>(new TestView(tab, CreateFields("A"))));
                view.Select(view.Add("B", _ => Task.FromResult<View>(new TestView(tab, CreateFields("B")))), movesFocus: false);
                return view;
            });

            TestApp.Post(() => App.ActiveTabs.Add(tab));
            TestApp.RunFrames();
            TestApp.Focus("Tabs");
            loaded.SetResult();
            TestApp.Load(tab);
            TestApp.RunFrames();

            await Assert.That(TestApp.FocusedName).IsEqualTo("Tabs");
            await Assert.That(TestApp.Find("B main").IsHidden).IsFalse();
        }

        [Test]
        public async Task KeysGoThroughTheTabsAndStayOnTheBar()
        {
            var view = OpenFile("A", "B", "C");
            var visited = new List<string>();
            TestApp.Focus("Inner tabs");

            for (var i = 0; i < 3; i++)
            {
                TestApp.Input.Type(SDLK_RIGHT);
                TestApp.RunFrames();
                visited.Add(view.Selected!.Title);
            }

            await Assert.That(string.Join(", ", visited)).IsEqualTo("B, C, A");
            await Assert.That(TestApp.FocusedName).IsEqualTo("Inner tabs");
        }

        [Test]
        [Arguments(false)]
        [Arguments(true)]
        public async Task HiddenFileLoadsItsViewer(bool fails)
        {
            var loading = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            TestView? viewer = null;

            var tab = TestApp.CreateTab("File", (tab, _) =>
            {
                var view = new InnerTabsView(tab);
                view.AddViewer("Viewer", () => viewer = new TestView(tab, CreateFields("Viewer")) { Loading = () => loading.Task, IsCovered = true });
                view.Add("Text", _ => Task.FromResult<View>(new TestView(tab, CreateFields("Text"))));
                return Task.FromResult<View>(view);
            });

            TestApp.OpenTabs(1);
            TestApp.Post(() => tab.Load());
            TestApp.RunUntil(() => viewer != null);
            var isLoading = tab.IsLoading;

            if (fails)
            {
                loading.SetException(new InvalidDataException("broken"));
            }
            else
            {
                loading.SetResult();
            }

            TestApp.RunUntil(() => !tab.IsLoading);
            TestApp.Post(() => App.ActiveTabs.Add(tab));
            TestApp.RunFrames();

            var names = TestApp.Content.Describe().ConvertAll(static entry => entry.Name);
            var error = tab.Error;
            var viewerError = tab.ViewerError;

            TestApp.Post(() => App.ActiveTabs.Close(tab));
            TestApp.RunUntil(() => viewer!.IsDisposed);

            await Assert.That(isLoading).IsTrue();
            await Assert.That(error).IsNull();
            await Assert.That(viewerError is InvalidDataException).IsEqualTo(fails);
            await Assert.That(names).Contains("Text");
            await Assert.That(names.Contains("Viewer Error")).IsEqualTo(fails);

            // One panel for the bar and the viewer
            await Assert.That(names.FindAll(static name => name == "Loading").Count).IsEqualTo(fails ? 0 : 1);
        }
    }
}
