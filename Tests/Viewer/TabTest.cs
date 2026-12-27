using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using SDL;
using ValvePak;
using ValveResourceFormat.App.Files;
using ValveResourceFormat.App.Main;
using ValveResourceFormat.UI.Base;
using ValveResourceFormat.UI.Controls;
using ValveResourceFormat.UI.Core;
using ValveResourceFormat.UI.Drawing;

namespace Tests.Viewer
{
    /// <summary>Tests of loading, failing and closing tabs, and of the files of a command line.</summary>
    public sealed class TabTest : IDisposable
    {
        /// <summary>Control that fails in one of the methods that the window calls.</summary>
        private sealed class FailingControl : Control
        {
            public string FailsIn { get; set; } = "";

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

            public void Dispose()
            {
                IsDisposed = true;
                disposing?.Invoke();
            }
        }

        private sealed class TestLoader
        {
            public Func<VrfGuiContext, IViewer> Load { get; set; } = static _ => new TestFile();
        }

        private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(10);

        private readonly string Folder = Directory.CreateTempSubdirectory(nameof(TabTest)).FullName;
        private readonly TestPlatform Platform = new();
        private readonly TestApp TestApp;

        private Application App => TestApp.App;

        private TabList Tabs => App.ActiveTabs;

        private UiWindow Content => App.Windows[0].Content;

        /// <summary>Loads files on the thread pool.</summary>
        private readonly TestLoader Loader = new();

        public TabTest()
        {
            TestApp = new TestApp(Platform, new Size(800, 600), (context, _) => Task.FromResult(Loader.Load(context)));
            TestApp.ShowMainPage();
        }

        public void Dispose()
        {
            TestApp.Dispose();
            Directory.Delete(Folder, recursive: true);
        }

        private bool Shows(string text) => Content.Describe().Exists(entry => entry.Role == Role.Label && entry.Name == text);

        private static string JoinTitles(TabList tabs) => string.Join(' ', tabs.Tabs.Select(tab => tab == tabs.Selected ? $"[{tab.Title}]" : tab.Title));

        private static List<Log.Line> FindLines(string text) => [.. Log.ReadFrom(0).Where(line => line.Message.Contains(text, StringComparison.Ordinal))];

        private void Post(Action action) => App.UiQueue.Post(_ => action(), null);

        private string CreateFile(string name)
        {
            var path = Path.Combine(Folder, name);
            File.WriteAllText(path, name);
            return path;
        }

        private void OpenFiles(int count, params string[] args)
        {
            Post(() => App.OpenCommandLineArgFiles(args));
            TestApp.RunUntil(() => Tabs.Tabs.Count == count && Tabs.Tabs.All(static tab => tab.State != TabState.Loading));
            TestApp.RunFrame();
        }

        /// <summary>Opens a new package on disk with one file.</summary>
        private VrfGuiContext OpenPackage(string entryPath)
        {
            var path = Path.Combine(Folder, "outer.vpk");

            using (var package = new Package())
            {
                package.AddFile(entryPath, "text"u8.ToArray());
                package.Write(path);
            }

            return new VrfGuiContext(path, null) { CurrentPackage = Package.Open(path) };
        }

        [Test]
        public async Task CodeBehindALoadRunsBeforeTheFirstBuild()
        {
            var steps = new List<string>();
            var loads = 0;
            var tab = TestApp.CreateTab("a", async (tab, job) =>
            {
                loads++;
                await job.Run(static () => Thread.Sleep(20));
                return new TestView(tab, _ => steps.Add("build"));
            });

            async Task AwaitLoad()
            {
                await tab.Load();
                steps.Add($"loaded {tab.State}");
            }

            Post(() =>
            {
                Tabs.Add(tab);
                App.Jobs.Start("Wait", job => job.Wait(AwaitLoad()));
            });
            TestApp.RunFrame();
            var early = tab.State;
            TestApp.RunUntil(() => steps.Contains("build"));

            // Showing the tab and calling Load again doesn't load again
            Post(() => tab.Load());
            TestApp.RunFrame();

            await Assert.That(early).IsEqualTo(TabState.Loading);
            await Assert.That(steps[0]).IsEqualTo("loaded Ready");
            await Assert.That(steps[1]).IsEqualTo("build");
            await Assert.That(loads).IsEqualTo(1);
        }

        [Test]
        public async Task HiddenTabLoadsAndLeavesTheFocus()
        {
            using var reading = new ManualResetEventSlim();
            var hidden = TestApp.CreateTab("hidden", async (tab, job) =>
            {
                await job.Run(() => reading.Wait(Timeout));
                return new TestView(tab, static ui => ui.Button("Hidden"));
            });

            Post(() =>
            {
                Tabs.Add(hidden);
                hidden.Load();
            });
            TestApp.RunFrame();
            TestApp.OpenTab("shown", static ui => ui.Button("Shown"));
            reading.Set();
            TestApp.RunUntil(() => hidden.State == TabState.Ready);
            TestApp.RunFrame();

            await Assert.That(JoinTitles(Tabs)).IsEqualTo("hidden [shown]");
            await Assert.That(Content.Describe().Single(static entry => entry.IsFocused).Name).IsEqualTo("Shown");
        }

        [Test]
        public async Task ContentTakesTheFocusOnlyUntilTheUserMovesIt()
        {
            using var reading = new ManualResetEventSlim();
            var slow = TestApp.CreateTab("slow", async (tab, job) =>
            {
                await job.Run(() => reading.Wait(Timeout));
                return new TestView(tab, static ui => ui.Button("Late"));
            });

            Post(() => Tabs.Add(slow));
            TestApp.RunFrame();
            TestApp.Input.Type(SDL_Keycode.SDLK_TAB);
            TestApp.RunFrame();
            reading.Set();
            TestApp.RunUntil(() => slow.State == TabState.Ready);
            TestApp.RunFrame();

            await Assert.That(Content.Describe().Single(static entry => entry.IsFocused).Name).IsEqualTo("Menu bar");
        }

        [Test]
        public async Task FailedLoadStaysInItsTab()
        {
            const string Message = "This file is broken";
            var failed = TestApp.CreateTab("failed", (_, job) => job.Run(static View () => throw new InvalidDataException(Message)));

            Post(() => Tabs.Add(failed));
            TestApp.Load(failed);
            var shown = Shows(Message);
            TestApp.OpenTab("other", static ui => ui.Label("Content"));

            await Assert.That(shown).IsTrue();
            await Assert.That(failed.State).IsEqualTo(TabState.Failed);
            await Assert.That(failed.Error is InvalidDataException).IsTrue();
            await Assert.That(JoinTitles(Tabs)).IsEqualTo("failed [other]");
            await Assert.That(Shows("Content")).IsTrue();
            await Assert.That(Platform.BoxText).IsNull();

            Post(() => Tabs.Close(failed));
            TestApp.RunFrame();
            await Assert.That(JoinTitles(Tabs)).IsEqualTo("[other]");
        }

        [Test]
        [Arguments("build")]
        [Arguments("layout")]
        [Arguments("painting")]
        [Arguments("input")]
        public async Task ErrorOfAViewStaysInItsTab(string place)
        {
            var tab = TestApp.OpenTab("failing", ui =>
            {
                if (place == "build")
                {
                    // Neither of these may reach the next controls
                    ui.Column();
                    ui.Disable(true);
                    ui.NextMaxWidth(1);
                    throw new TimeZoneNotFoundException("Failed in build");
                }

                ui.Add<FailingControl>(Role.Button, "Failing", "", 1).FailsIn = place;
            });

            if (place == "input")
            {
                TestApp.Input.Click(Content.Describe().Single(static entry => entry.Name == "Failing").Control);
                TestApp.RunFrame();
            }

            await Assert.That(tab.State).IsEqualTo(TabState.Failed);
            await Assert.That(tab.Error is TimeZoneNotFoundException).IsTrue();
            await Assert.That(Shows($"Failed in {place}")).IsTrue();
            await Assert.That(Content.Describe().Exists(static entry => entry.Name == "Discord")).IsTrue();
        }

        [Test]
        public async Task TabClosesInTheMiddleOfItsLoad()
        {
            using var reading = new ManualResetEventSlim();
            using var isReading = new ManualResetEventSlim();
            using var file = new TestFile();
            var path = CreateFile($"{nameof(TabClosesInTheMiddleOfItsLoad)}.txt");
            VrfGuiContext? context = null;

            Loader.Load = loaded =>
            {
                context = loaded;
                isReading.Set();
                reading.Wait(Timeout);
                return file;
            };

            Task? loading = null;
            Post(() => App.OpenCommandLineArgFiles([path]));
            TestApp.RunUntil(() => Tabs.Tabs.Count == 1);
            TestApp.RunFrame();
            isReading.Wait(Timeout);

            var tab = Tabs.Selected!;
            Post(() =>
            {
                loading = tab.Load();
                Tabs.Close(tab);
            });
            TestApp.RunFrame();

            // The tab is gone at once, and the file stays open until the read has ended
            await Assert.That(Tabs.Tabs.Count).IsEqualTo(0);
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
        public async Task EachStepOfClosingRunsAfterAFailedOne()
        {
            var name = nameof(EachStepOfClosingRunsAfterAFailedOne);
            var file = new TestFile(static () => throw new TimeZoneNotFoundException("viewer"));
            var context = new VrfGuiContext(name, null);
            var tab = new Tab(App, name, name, AppIcons.ForExtension(""), (tab, _) => Task.FromResult<View>(new TestView(tab)
            {
                Closing = static () => throw new TimeZoneNotFoundException("view"),
            }))
            {
                Context = context,
                Viewer = file,
            };

            Post(() => Tabs.Add(tab));
            TestApp.Load(tab);
            Post(() => Tabs.Close(tab));
            TestApp.RunFrame();
            TestApp.RunUntil(() => context.DisposalCompleted.IsCompleted);

            var lines = FindLines(name);
            await Assert.That(file.IsDisposed).IsTrue();
            await Assert.That(lines[0].Message).IsEqualTo($"Closing {name}");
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

            Post(() => Tabs.Add(tab));
            TestApp.Load(tab);
            TestApp.Input.Compose("typed");
            TestApp.RunFrame();
            Post(() => Tabs.Close(tab));
            TestApp.RunFrame();
            TestApp.RunUntil(() => view!.IsDisposed);

            await Assert.That(text).IsEqualTo("typed");
            await Assert.That(wasDisposed).IsFalse();
            await Assert.That(Tabs.Tabs.Count).IsEqualTo(0);
        }

        [Test]
        public async Task AppClosesItsTabsWithTheirFiles()
        {
            using var file = new TestFile();
            Loader.Load = _ => file;
            OpenFiles(1, CreateFile("a.txt"));
            var context = Tabs.Selected!.Context!;

            TestApp.UiThread.Start();
            _ = TestApp.Window.CloseRequested!();
            var haveViewsClosed = TestApp.UiThread.Join();

            await Assert.That(haveViewsClosed).IsTrue();
            await Assert.That(file.IsDisposed).IsTrue();
            await Assert.That(context.DisposalCompleted.IsCompleted).IsTrue();
        }

        [Test]
        public async Task CommandLineOpensEachFileThatExists()
        {
            var missing = Path.Combine(Folder, "missing.txt");
            var second = CreateFile("second.vmdl_c");
            var relative = Path.GetRelativePath(Environment.CurrentDirectory, second);
            Loader.Load = static context => context.FileName.EndsWith("first.txt", StringComparison.Ordinal) ? throw new InvalidDataException("broken") : new TestFile();

            OpenFiles(3, CreateFile("first.txt"), missing, relative, CreateFile("third"));

            await Assert.That(JoinTitles(Tabs)).IsEqualTo("first.txt second.vmdl_c [third]");
            await Assert.That(Tabs.Tabs[0].State).IsEqualTo(TabState.Failed);
            await Assert.That(Tabs.Tabs[1].Context!.FileName).IsEqualTo(second);
            await Assert.That(Tabs.Tabs[1].Icon).IsSameReferenceAs(AppIcons.ForExtension("mdl"));
            await Assert.That(Platform.WindowTitle).IsEqualTo($"Source 2 Viewer - {Path.Combine(Folder, "third")}");

            await Assert.That(FindLines(missing).Single().Message).IsEqualTo($"File '{missing}' does not exist.");
            await Assert.That(FindLines(missing).Single().Category).IsEqualTo(Log.Category.ERROR);
            await Assert.That(FindLines(second)[0].Message).IsEqualTo($"Opening {second}");
        }

        [Test]
        public async Task PartOfAPackageOpensThePackage()
        {
            var package = CreateFile("pak01_dir.vpk");

            OpenFiles(1, CreateFile("pak01_003.vpk"));

            await Assert.That(Tabs.Selected!.Context!.FileName).IsEqualTo(package);
            await Assert.That(FindLines("You opened \"pak01_003.vpk\" but there is \"pak01_dir.vpk\"").Count).IsEqualTo(1);
        }

        [Test]
        public async Task FileOfAPackageKeepsThePackageOpen()
        {
            using var outer = OpenPackage("maps/a.txt");
            var entry = outer.CurrentPackage!.FindEntry("maps/a.txt")!;
            var opener = TestApp.OpenTab("opener");
            Tab? tab = null;

            Post(() =>
            {
                tab = App.Open(new VrfGuiContext(entry.GetFullPath(), outer), entry, opener);
                outer.Dispose();
            });
            TestApp.RunUntil(() => tab?.State == TabState.Ready);

            await Assert.That(tab!.Title).IsEqualTo("a.txt");
            await Assert.That(tab.Entry).IsSameReferenceAs(entry);
            await Assert.That(outer.DisposalCompleted.IsCompleted).IsFalse();

            Post(() => Tabs.Close(tab));
            TestApp.RunFrame();
            TestApp.RunUntil(() => outer.DisposalCompleted.IsCompleted);
            await Assert.That(Tabs.Selected).IsSameReferenceAs(opener);
        }
    }
}
