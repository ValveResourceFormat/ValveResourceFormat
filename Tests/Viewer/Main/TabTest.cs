using System.Drawing;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;
using SDL;
using ValveResourceFormat.App.Configuration;
using ValveResourceFormat.App.Files;
using ValveResourceFormat.App.Main;
using ValveResourceFormat.UI.Base;
using ValveResourceFormat.UI.Controls;
using ValveResourceFormat.UI.Core;
using ValveResourceFormat.UI.Drawing;

namespace Tests.Viewer
{
    /// <summary>Tests of loading, failing and closing tabs, and of the files of a command line.</summary>
    [NotInParallel(nameof(Settings))]
    public sealed class TabTest : IDisposable
    {
        /// <summary>Control that fails in one of the methods that the window calls.</summary>
        private sealed class FailingControl : Control
        {
            public string FailsIn { get; set; } = "";

            public override bool IsInteractive => true;

            private void FailIn(string place)
            {
                if (FailsIn == place)
                {
                    throw new TimeZoneNotFoundException($"Failed in {place}");
                }
            }

            public override Measurement Measure(int width)
            {
                FailIn("layout");
                return new Measurement(50, 20);
            }

            public override void BeforeBuild() => FailIn("next build");

            public override int ScrollContent(int contentHeight)
            {
                FailIn("scrolling");
                return 0;
            }

            public override Rectangle PlaceToShow
            {
                get
                {
                    FailIn("scrolling into view");
                    return Place;
                }
            }

            public override void Animate(Ui ui) => FailIn("animation");

            public override void Draw(Painter painter) => FailIn("painting");

            public override bool OnInput(Ui ui, in InputEvent input)
            {
                // The second error comes from the control that the tab has already replaced
                if (input.Kind is InputKind.ButtonPressed or InputKind.FocusLost)
                {
                    FailIn("input");
                }

                return false;
            }
        }

        private sealed class TestFile(Action? disposing = null) : IViewer
        {
            public bool IsDisposed { get; private set; }

            public View CreateView(Tab tab) => new TestView(tab, static ui => ui.Label("Content"));

            public ValueTask DisposeAsync()
            {
                IsDisposed = true;
                disposing?.Invoke();
                return ValueTask.CompletedTask;
            }
        }

        private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(10);

        // Not a temporary folder. The search for the game looks into all folders beside, and there can be many.
        private readonly string Folder = Directory.CreateDirectory(Path.Combine(AppContext.BaseDirectory, $"{nameof(TabTest)}-{Guid.NewGuid()}")).FullName;
        private readonly TestPlatform Platform = new();
        private readonly TestApp TestApp;

        private Application App => TestApp.App;

        private TabList Tabs => App.ActiveTabs;

        private UiWindow Content => TestApp.Content;

        /// <summary>Loads a file on the thread pool.</summary>
        private Func<VrfGuiContext, IViewer> LoadFile = static _ => new TestFile();

        public TabTest()
        {
            TestApp = new TestApp(Platform, new Size(800, 600), (context, _) => Task.FromResult(LoadFile(context)));
            TestApp.ShowMainPage();
        }

        public void Dispose()
        {
            TestApp.Dispose();
            Directory.Delete(Folder, recursive: true);
        }

        private void LoadWith(Func<VrfGuiContext, IViewer> loadFile) => LoadFile = loadFile;

        private static List<Log.Line> FindLines(string text) => [.. Log.ReadFrom(0).Where(line => line.Message.Contains(text, StringComparison.Ordinal))];

        private string CreateFile(string name)
        {
            var path = Path.Combine(Folder, name);
            File.WriteAllText(path, name);
            return path;
        }

        private void OpenFiles(int count, params string[] args)
        {
            TestApp.Post(() => App.OpenFiles(args));
            TestApp.RunUntil(() => TestApp.OpenedTabs.Length == count && TestApp.OpenedTabs.All(static tab => tab.View != null || tab.Error != null));
            TestApp.RunFrame();
        }

        [Test]
        [Arguments("build")]
        [Arguments("inner page")]
        [Arguments("next build")]
        [Arguments("layout")]
        [Arguments("scrolling")]
        [Arguments("scrolling into view")]
        [Arguments("animation")]
        [Arguments("painting")]
        [Arguments("input")]
        public async Task ErrorOfAViewStaysInItsTab(string place)
        {
            var innerPage = new Page(static _ => throw new TimeZoneNotFoundException("Failed in inner page"));
            var tab = TestApp.OpenTab("failing", ui =>
            {
                if (place == "inner page")
                {
                    ui.BuildPage(innerPage);
                    return;
                }

                if (place == "build")
                {
                    // Leave scopes and a width limit open, which must not affect the next controls
                    ui.Column();
                    ui.Disable(true);
                    ui.NextMaxWidth(1);
                    throw new TimeZoneNotFoundException("Failed in build");
                }

                var control = ui.Add<FailingControl>(Role.Button, "Failing", "", 1, new LayoutStyle { ScrollsY = true });
                control.FailsIn = place;
                ui.ScrollIntoView(control, isSmooth: false);
            });

            if (place == "input")
            {
                TestApp.Click("Failing");
            }

            await Assert.That(tab.Error!.Message).IsEqualTo($"Failed in {place}");
            await Assert.That(Content.Describe().Exists(static entry => entry.Name == "Error report")).IsTrue();
            await Assert.That(Content.Describe().Exists(static entry => entry.Name == "Discord")).IsTrue();
        }

        [Test]
        public async Task TabClosesInTheMiddleOfItsLoad()
        {
            using var reading = new ManualResetEventSlim();
            await using var file = new TestFile();
            var path = CreateFile($"{nameof(TabClosesInTheMiddleOfItsLoad)}.txt");
            VrfGuiContext? context = null;

            LoadWith(loaded =>
            {
                TestApp.Post(() => context = loaded);
                reading.Wait(Timeout);
                return file;
            });

            Task? loading = null;
            TestApp.Post(() => App.OpenFiles([path]));
            TestApp.RunUntil(() => context != null);

            var tab = Tabs.Selected;
            TestApp.Post(() =>
            {
                loading = tab.Load();
                Tabs.Close(tab);
            });

            // Enough time to close the file by mistake
            for (var i = 0; i < 10; i++)
            {
                TestApp.RunFrame();
                await Task.Delay(10);
            }

            // The tab is gone at once, and the file stays open until the read has ended
            await Assert.That(TestApp.OpenedTabs.Length).IsEqualTo(0);
            await Assert.That(loading!.IsCompleted).IsFalse();
            await Assert.That(context!.DisposalCompleted.IsCompleted).IsFalse();

            reading.Set();
            TestApp.RunUntil(() => context.DisposalCompleted.IsCompleted);

            await Assert.That(loading.IsCompletedSuccessfully).IsTrue();
            await Assert.That(file.IsDisposed).IsTrue();
            await Assert.That(tab.Error).IsNull();
            await Assert.That(FindLines(path).Exists(static line => line.Category == Log.Category.ERROR)).IsFalse();
        }

        [Test]
        public async Task PageLoadsBehindAnotherTab()
        {
            var page = TestApp.CreateTab("Page", static (tab, _) => Task.FromResult<View>(new TestView(tab)));

            TestApp.Post(() =>
            {
                Tabs.Add(page);
                App.OpenFiles([CreateFile("a.txt")]);
            });
            TestApp.RunUntil(() => Tabs.Selected is { IsPinned: false, IsLoading: false });

            await Assert.That(TestApp.Titles).IsEqualTo("Page [a.txt]");
            await Assert.That(page.IsLoading).IsFalse();
        }

        [Test]
        public async Task UnfinishedViewTakesNoInput()
        {
            var clicks = 0;
            TestView? view = null;

            var tab = TestApp.CreateTab("a", (tab, _) => Task.FromResult<View>(view = new TestView(tab, ui =>
            {
                using (ui.Toolbar())
                using (ui.ToolbarPanel(ToolbarSide.Left))
                {
                    ui.NextIsMain();

                    if (ui.Button("Walk"))
                    {
                        clicks++;
                    }
                }
            })
            {
                IsCovered = true,
            }));
            TestApp.Post(() => Tabs.Add(tab));
            TestApp.Load(tab);

            TestApp.Click("Walk");
            var clicksMeanwhile = clicks;

            // From the end of the window, the button would come after the one in the bottom panel
            TestApp.Type(SDL_Keycode.SDLK_TAB, SDL_Keymod.SDL_KMOD_LSHIFT);
            TestApp.Type(SDL_Keycode.SDLK_TAB, SDL_Keymod.SDL_KMOD_LSHIFT);
            var focused = TestApp.FocusedName;
            var isCovered = TestApp.FindEntry("Walk", Role.Button).IsCovered;

            TestApp.Run(() => view!.IsCovered = false);
            TestApp.Click("Walk");

            await Assert.That(clicksMeanwhile).IsEqualTo(0);
            await Assert.That(focused).IsNotNull().And.IsNotEqualTo("Walk");
            await Assert.That(isCovered).IsTrue();
            await Assert.That(clicks).IsEqualTo(1);
        }

        [Test]
        [Arguments(true)]
        [Arguments(false)]
        public async Task ViewThatNeverLoadedIsFreed(bool fails)
        {
            var loading = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var hasBuilt = false;
            TestView? view = null;
            var tab = TestApp.CreateTab("a", (tab, _) => Task.FromResult<View>(view = new TestView(tab, _ => hasBuilt = true) { Loading = () => loading.Task }));

            TestApp.Post(() => Tabs.Add(tab));
            TestApp.RunUntil(() => view != null);

            if (fails)
            {
                loading.SetException(new TimeZoneNotFoundException());
                TestApp.RunUntil(() => tab.Error != null);
            }

            TestApp.Post(() => Tabs.Close(tab));
            TestApp.RunUntil(() => view!.IsDisposed);

            await Assert.That(hasBuilt).IsFalse();
            await Assert.That(tab.Error is TimeZoneNotFoundException).IsEqualTo(fails);
        }

        [Test]
        public async Task EachStepOfClosingRunsAfterAFailedOne()
        {
            var name = nameof(EachStepOfClosingRunsAfterAFailedOne);
            var file = new TestFile(static () => throw new TimeZoneNotFoundException("viewer"));
            var context = new VrfGuiContext(name, null);
            var tab = new Tab(App, name, AppIcons.ForExtension(""), (tab, _) => Task.FromResult<View>(new TestView(tab)
            {
                Closing = static () => throw new TimeZoneNotFoundException("view"),
            }))
            {
                Context = context,
                Viewer = file,
            };

            TestApp.Post(() => Tabs.Add(tab));
            TestApp.Load(tab);
            TestApp.Run(() => Tabs.Close(tab));
            TestApp.RunUntil(() => context.DisposalCompleted.IsCompleted);

            var lines = FindLines(name);
            await Assert.That(file.IsDisposed).IsTrue();
            await Assert.That(lines.Count(static line => line.Category == Log.Category.ERROR)).IsEqualTo(2);
        }

        [Test]
        public async Task ClosingReturnsTheLastTextBeforeTheViewIsFreed()
        {
            var text = "";
            TestView? view = null;
            var wasDisposed = true;
            var tab = TestApp.CreateTab("a", (tab, _) =>
            {
                view = new TestView(tab, ui =>
                {
                    if (ui.TextField("Text", ref text))
                    {
                        wasDisposed = view!.IsDisposed;
                    }
                });
                return Task.FromResult<View>(view);
            });

            TestApp.Post(() => Tabs.Add(tab));
            TestApp.Load(tab);
            TestApp.Input.Compose("typed");
            TestApp.RunFrame();
            TestApp.Run(() => Tabs.Close(tab));
            TestApp.RunUntil(() => view!.IsDisposed);

            await Assert.That(text).IsEqualTo("typed");
            await Assert.That(wasDisposed).IsFalse();
            await Assert.That(TestApp.OpenedTabs.Length).IsEqualTo(0);
        }

        /// <summary>The tab contains a page that outlives it, and closes while the user does something else.</summary>
        [Test]
        [Arguments("dialog")]
        [Arguments("menu bar")]
        [Arguments("held button")]
        [Arguments("focus in a page inside")]
        public async Task ClosedTabIsNotKeptInMemory(string meanwhile)
        {
            var kept = new Page();
            var closed = OpenAndClose();
            TestApp.RunFrame();
            GC.Collect();

            await Assert.That(closed.IsAlive).IsFalse();
            GC.KeepAlive(kept);

            [MethodImpl(MethodImplOptions.NoInlining)]
            WeakReference OpenAndClose()
            {
                var inner = new Page(static ui => ui.Button("Inner button"));

                var tab = TestApp.OpenTab("closed", ui =>
                {
                    ui.BuildPage(inner);
                    ui.Button("Button");

                    using (ui.Scroll("Area"))
                    {
                        ui.BuildPage(kept);
                    }
                });

                switch (meanwhile)
                {
                    case "dialog":
                        TestApp.OpenDialog();
                        break;

                    case "menu bar":
                        TestApp.Input.Type(SDL_Keycode.SDLK_F10);
                        break;

                    case "focus in a page inside":
                        TestApp.Input.Click(TestApp.Find("Inner button"));
                        break;

                    default:
                        TestApp.Input.MoveTo(TestApp.Find("Button"));
                        TestApp.Input.Press();
                        break;
                }

                TestApp.RunFrame();
                TestApp.RunFrame();
                TestApp.Run(() => Tabs.Close(tab));
                return new WeakReference(tab);
            }
        }

        [Test]
        public async Task FilesAndLinksReloadInTheirPlace()
        {
            const string RefusedLink = "vpk://server/share/a.vpk:refused.txt";
            var package = Path.Combine(AppContext.BaseDirectory, "Files", "small_map_with_material.vpk");
            var file = CreateFile("file.txt");
            var gone = CreateFile("gone.txt");

            OpenFiles(4, file, $"vpk:{package}:maps/ui/nametag.vmap", RefusedLink, gone);
            File.Delete(gone);
            var titles = TestApp.Titles;
            var before = TestApp.OpenedTabs;

            for (var i = 0; i < before.Length; i++)
            {
                TestApp.Run(() => Tabs.Select(before[i]));
                TestApp.Type(SDL_Keycode.SDLK_F5);
                TestApp.RunUntil(() => (App.Jobs.IsIdle || TestApp.Content.TopDialog != null) && !Tabs.Selected.IsLoading);
            }

            // The tab of the file that is gone keeps the old content, and a dialog tells about the file
            await Assert.That(TestApp.Content.TopDialog?.Message).Contains(gone);
            await Assert.That(TestApp.Titles).IsEqualTo(titles);
            await Assert.That(TestApp.OpenedTabs.Except(before).Count()).IsEqualTo(3);
            await Assert.That(TestApp.OpenedTabs[3]).IsSameReferenceAs(before[3]);
            await Assert.That(TestApp.OpenedTabs[1].Context!.Entry).IsNotNull().And.IsSameReferenceAs(before[1].Context!.Entry);
            await Assert.That(TestApp.OpenedTabs[2].Error!.Message).StartsWith("Network and device paths");
        }

        [Test]
        public async Task ReloadedFileKeepsTheContextThatItWasOpenedFrom()
        {
            var child = CreateFile("child.txt");
            OpenFiles(1, CreateFile("parent.txt"));
            var parent = App.ActiveTab;

            TestApp.Post(() => App.Open(new VrfGuiContext(child, parent.Context), openedFrom: parent));
            TestApp.RunUntil(() => App.ActiveTab is { View: not null } tab && tab != parent);
            var before = App.ActiveTab;

            TestApp.Type(SDL_Keycode.SDLK_F5);
            TestApp.RunUntil(() => App.ActiveTab is { View: not null } tab && tab != before);

            await Assert.That(App.ActiveTab.Context!.FileName).IsEqualTo(child);
            await Assert.That(App.ActiveTab.Context.ParentGuiContext).IsSameReferenceAs(parent.Context);
        }

        [Test]
        public async Task FilesOpenInTheirOrderAlsoBesideAMissingOne()
        {
            var missing = Path.Combine(Folder, "missing.txt");
            var second = CreateFile("second.vmdl_c");
            var relative = Path.GetRelativePath(Environment.CurrentDirectory, second);
            LoadWith(static context =>
            {
                if (context.FileName.EndsWith("first.txt", StringComparison.Ordinal))
                {
                    throw new InvalidDataException("broken");
                }

                return new TestFile();
            });

            var first = CreateFile("first.txt");
            var third = CreateFile("third");

            OpenFiles(4, first, missing, relative, third);
            TestApp.RunUntil(() => App.SavingJobs.GetRunningJobs().Length == 0);

            await Assert.That(TestApp.Titles).IsEqualTo("first.txt missing.txt second.vmdl_c [third]");
            await Assert.That(TestApp.OpenedTabs[0].Error!.Message).IsEqualTo("broken");
            await Assert.That(TestApp.OpenedTabs[1].Error!.Message).Contains(missing);
            await Assert.That(TestApp.OpenedTabs[2].Context!.FileName).IsEqualTo(second);
            await Assert.That(TestApp.OpenedTabs[2].Icon).IsSameReferenceAs(AppIcons.ForExtension("mdl"));
            await Assert.That(Platform.WindowTitle).EndsWith(third);
            await Assert.That(FindLines(second)).IsNotEmpty();

            // Sorted, because the searches for the files can end in any order
            await Assert.That(string.Join('|', Settings.Config.RecentFiles.TakeLast(3).Order())).IsEqualTo($"{first}|{second}|{third}");
            await Assert.That(Settings.Config.RecentFiles).DoesNotContain(missing);
        }
    }
}
