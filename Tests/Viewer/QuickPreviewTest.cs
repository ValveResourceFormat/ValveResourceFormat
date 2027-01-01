using System.Drawing;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading.Tasks;
using SDL;
using ValvePak;
using ValveResourceFormat.App.Configuration;
using ValveResourceFormat.App.Files;
using ValveResourceFormat.App.Main;
using ValveResourceFormat.App.PackageBrowser;
using ValveResourceFormat.UI.Controls;
using ValveResourceFormat.UI.Core;
using ValveResourceFormat.UI.Text;
using static SDL.SDL_Keycode;

namespace Tests.Viewer
{
    /// <summary>Tests of the files that a package shows in place of the list.</summary>
    [NotInParallel([nameof(Settings), nameof(Automation)])]
    public sealed class QuickPreviewTest : IDisposable
    {
        private const string Slow = "slow.txt";
        private const string Quick = "quick.txt";
        private const string Map = "map.vmap_c";

        /// <summary>File with a button, or with a text for <see cref="Quick"/>. The <see cref="Slow"/> one is not ready until the test says so.</summary>
        private sealed class PreviewedFile(QuickPreviewTest test, string name) : IViewer
        {
            private readonly TextDocument Document = new(new TextBlock("Text".AsMemory()));

            public View CreateView(Tab tab)
            {
                var view = new TestView(tab, Build)
                {
                    IsCovered = name == Slow,
                    Starting = () => test.Calls.Add($"start {name}"),
                    Stopping = () => test.Calls.Add($"stop {name}"),
                };

                test.Views.Add(view);
                return view;
            }

            private void Build(Ui ui)
            {
                test.Built.Add(name);

                if (ui.Button(name))
                {
                    test.Calls.Add($"click {name}");
                }

                if (name == Quick)
                {
                    ui.TextViewer("Text", Document, 10);
                }
            }
        }

        private readonly TestPlatform Platform = new();
        private readonly TestApp TestApp;
        private readonly Tab PackageTab;
        private readonly List<TestView> Views = [];

        /// <summary>Starts, stops and clicks of the files, in order.</summary>
        private readonly List<string> Calls = [];

        /// <summary>Files that were built at least once, also out of sight.</summary>
        private readonly HashSet<string> Built = [];

        private PackageView Package => (PackageView)PackageTab.View!;

        public QuickPreviewTest()
        {
            TestApp = new TestApp(Platform, new Size(900, 600), (context, _) => Task.FromResult<IViewer>(new PreviewedFile(this, context.FileName)));
            TestApp.ShowMainPage();
            Settings.PreviewsFiles.Set(true);

            var root = new PackageFolder("test.vpk", null);

            foreach (var name in new[] { Slow, Quick, Map })
            {
                var parts = name.Split('.');
                root.AddFile(new PackageEntry { DirectoryName = " ", FileName = parts[0], TypeName = parts[1], Length = 1 });
            }

            root.Sort();
            PackageTab = new Tab(TestApp.App, "Package", AppIcons.Icons["File"], (tab, _) => Task.FromResult<View>(new PackageView(tab, root)))
            {
                Context = new VrfGuiContext("test.vpk", null) { CurrentPackage = new Package() },
            };

            TestApp.Post(() => TestApp.App.ActiveTabs.Add(PackageTab));
            TestApp.RunUntil(() => PackageTab.View != null);
            TestApp.RunFrames();
        }

        public void Dispose()
        {
            Settings.Change(static _ => new AppConfig());
            TestApp.Dispose();
        }

        private bool Shows(string name) => TestApp.Content.Describe().Exists(entry => entry.Name == name && entry.Role != Role.Tree);

        private void ClickRow(string name, SDLButton button = SDLButton.SDL_BUTTON_LEFT)
        {
            var tree = TestApp.FindEntry("Folders", Role.Tree);
            var place = tree.GetRows(0, tree.Total).First(row => row.Text == name).Bounds!.Value;
            TestApp.Input.Time += TimeSpan.FromSeconds(2);
            TestApp.Input.Click(place.Location + place.Size / 2, button);
            TestApp.RunFrame();
        }

        private void Preview(string name)
        {
            ClickRow(name);
            TestApp.RunUntil(() => Package.ShownPreview?.Title == name);
            TestApp.RunFrames();
        }

        [Test]
        public async Task OldFileStaysUntilTheNextOneIsReady()
        {
            Preview(Quick);
            await Assert.That(Shows("Files")).IsFalse();
            await Assert.That(TestApp.FocusedName).IsEqualTo("Folders");

            ClickRow(Slow);
            TestApp.RunUntil(() => Built.Contains(Slow));
            TestApp.RunFrames();

            // Both buttons have the same place
            TestApp.Click(Quick);
            await Assert.That(TestApp.App.ActiveTab.PanelTitle).Contains(Slow);
            await Assert.That(Shows(Slow)).IsFalse();
            await Assert.That(TestApp.FocusedName).IsEqualTo(Quick);

            TestApp.Run(() => Views[1].IsCovered = false);
            TestApp.RunUntil(() => Package.ShownPreview?.Title == Slow);
            TestApp.RunFrames();
            await Assert.That(Shows(Slow) && !Shows(Quick)).IsTrue();
            await Assert.That(TestApp.FocusedName).IsEqualTo("Folders");
            await Assert.That(string.Join(", ", Calls)).IsEqualTo($"start {Quick}, click {Quick}, stop {Quick}, start {Slow}");

            ClickRow(Map);
            TestApp.RunFrames();
            await Assert.That(Shows("Files")).IsTrue();
            await Assert.That(TestApp.App.ActiveTab.PanelTitle).DoesNotContain(Slow);
            await Assert.That(Views.TrueForAll(static view => view.IsDisposed)).IsTrue();
        }

        /// <summary>Another file gets ready while a dialog of the system asks for a path for the shown one.</summary>
        [Test]
        public async Task ShownFileStaysUntilItsDialogIsAnswered()
        {
            var answer = new TaskCompletionSource<IReadOnlyList<string>>();
            IReadOnlyList<string>? chosen = null;
            Platform.ChooseFiles = () => answer.Task;
            Preview(Quick);
            ClickRow(Slow);
            TestApp.RunUntil(() => Built.Contains(Slow));

            TestApp.Run(() => Package.ShownPreview!.Jobs.Start("Export", async job => chosen = await AppFileDialogs.OpenFiles(TestApp.App, job, "Export", types: [])));
            TestApp.Run(() => Views[1].IsCovered = false);
            TestApp.RunFrames();
            await Assert.That(Package.ShownPreview?.Title).IsEqualTo(Quick);

            answer.SetResult(["path"]);
            TestApp.RunUntil(() => Package.ShownPreview?.Title == Slow);
            await Assert.That(chosen?.Single()).IsEqualTo("path");
        }

        [Test]
        public async Task ShownFileStaysUntilItsErrorIsClosed()
        {
            var answer = new TaskCompletionSource();
            Preview(Quick);
            ClickRow(Slow);
            TestApp.RunUntil(() => Built.Contains(Slow));

            TestApp.Run(() => Package.ShownPreview!.Jobs.Start("Export", async job =>
            {
                job.IsAsking = true;
                await job.Wait(answer.Task);
                throw new InvalidOperationException("Reason");
            }));
            TestApp.Run(() => Views[1].IsCovered = false);
            TestApp.RunFrames();
            answer.SetResult();
            TestApp.RunUntil(() => TestApp.Content.TopDialog is ErrorDialog);
            await Assert.That(Package.ShownPreview?.Title).IsEqualTo(Quick);

            TestApp.Type(SDLK_ESCAPE);
            TestApp.RunUntil(() => Package.ShownPreview?.Title == Slow);
        }

        [Test]
        public async Task FileThatHadTheFocusIsNotKeptInMemory()
        {
            var first = PreviewWithFocus();
            ClickRow(Slow);
            TestApp.RunUntil(() => Built.Contains(Slow));
            TestApp.Run(() => Views[0].IsCovered = false);
            TestApp.RunUntil(() => Package.ShownPreview?.Title == Slow);
            TestApp.RunFrames();
            GC.Collect();

            await Assert.That(first.IsAlive).IsFalse();

            [MethodImpl(MethodImplOptions.NoInlining)]
            WeakReference PreviewWithFocus()
            {
                Preview(Quick);
                TestApp.Click(Quick);
                Views.Clear();
                return new WeakReference(Package.ShownPreview);
            }
        }

        /// <summary>A preview replaces the list while the search has the focus, and the results bring the list back.</summary>
        [Test]
        public async Task EscapeGoesBackToTheListThatAPreviewHadReplaced()
        {
            ClickRow(Slow);
            TestApp.RunUntil(() => Built.Contains(Slow));
            TestApp.Run(() => TestApp.Content.Act(TestApp.FindEntry("Files", Role.ListBox), ControlAction.Focus));
            TestApp.Type(SDLK_F, SDL_Keymod.SDL_KMOD_LCTRL);
            TestApp.RunFrames();

            TestApp.Run(() => Views[0].IsCovered = false);
            TestApp.RunUntil(() => Package.ShownPreview != null);
            TestApp.Input.TypeText("quick");
            TestApp.Type(SDLK_RETURN);
            TestApp.RunUntil(() => Package.ShownPreview == null);
            TestApp.RunFrames();
            await Assert.That(TestApp.FocusedName).IsEqualTo("Search text");

            TestApp.Type(SDLK_ESCAPE);
            TestApp.RunFrames();
            await Assert.That(TestApp.FocusedName).IsEqualTo("Files");
        }

        [Test]
        public async Task PreviewsFollowAChangeOfThePackage()
        {
            Preview(Quick);
            ClickRow(Slow);
            TestApp.RunUntil(() => Built.Contains(Slow));
            var quick = Package.ShownPreview!.Context!.Entry!;
            var slow = Package.Previews.Last().Context!.Entry!;

            // Remove the file that loads, and rename the other one
            quick.FileName = "renamed";
            TestApp.Run(() => Package.ShowChange([], [slow], opened: null));
            TestApp.RunFrames();
            await Assert.That(Package.Previews).Count().IsEqualTo(1);
            await Assert.That(Package.ShownPreview.Title).IsEqualTo("renamed.txt");
            await Assert.That(TestApp.App.ActiveTab.PanelTitle).Contains("renamed.txt");

            TestApp.Run(() => Package.ShowChange([], [quick], opened: null));
            TestApp.RunFrames();
            await Assert.That(Package.Previews).IsEmpty();
            await Assert.That(Shows("Files")).IsTrue();
        }

        [Test]
        public async Task HeldKeyCancelsTheLoadOfTheRowItLeaves()
        {
            ClickRow(Map);
            TestApp.Type(SDLK_DOWN);
            var title = TestApp.App.ActiveTab.PanelTitle;

            TestApp.Input.PressKey(SDLK_DOWN);
            TestApp.RunFrame();
            await Assert.That(title).Contains(Quick);
            await Assert.That(TestApp.App.ActiveTab.PanelTitle).DoesNotContain(Quick);

            TestApp.Input.ReleaseKey(SDLK_DOWN);
            TestApp.RunUntil(() => Built.Contains(Slow));
            await Assert.That(Built).DoesNotContain(Quick);
            await Assert.That(Calls).IsEmpty();
        }

        [Test]
        public async Task RightButtonOnAnotherRowCancelsOnlyTheLoad()
        {
            Preview(Quick);
            ClickRow(Slow);
            await Assert.That(TestApp.App.ActiveTab.PanelTitle).Contains(Slow);

            ClickRow(Map, SDLButton.SDL_BUTTON_RIGHT);
            await Assert.That(TestApp.App.ActiveTab.PanelTitle).Contains(Quick);
            await Assert.That(Package.ShownPreview?.Title).IsEqualTo(Quick);
        }

        [Test]
        public async Task TreeGetsTheFocusOfTheListThatAPreviewReplaces()
        {
            ClickRow(Quick);
            TestApp.Run(() => TestApp.Content.Act(TestApp.FindEntry("Files", Role.ListBox), ControlAction.Focus));
            await Assert.That(TestApp.FocusedName).IsEqualTo("Files");

            TestApp.RunUntil(() => Package.ShownPreview != null);
            TestApp.RunFrames();
            await Assert.That(TestApp.FocusedName).IsEqualTo("Folders");
        }

        [Test]
        public async Task HiddenTabShowsAFileThatIsNotReadyAndClosesWithIt()
        {
            ClickRow(Slow);
            TestApp.Run(() => TestApp.App.ActiveTabs.SelectAt(0));
            TestApp.RunUntil(() => Package.ShownPreview != null);
            await Assert.That(string.Join(", ", Calls)).IsEqualTo($"start {Slow}");
            await Assert.That(TestApp.App.ActiveTab.PanelTitle).DoesNotContain(Slow);

            TestApp.Run(() => TestApp.App.ActiveTabs.SelectAt(1));
            await Assert.That(TestApp.App.ActiveTab.PanelTitle).Contains(Slow);
            TestApp.CloseTabs();
            await Assert.That(Views[0].IsDisposed).IsTrue();
        }

        [Test]
        [Arguments("Folders", Role.Tree, "Search text")]
        [Arguments("Path", Role.TextField, "Find")]
        public async Task FindGoesToTheTextUnlessTheTreeHasTheFocus(string focused, Role role, string expected)
        {
            Preview(Quick);
            TestApp.Run(() => TestApp.Content.Act(TestApp.FindEntry(focused, role), ControlAction.Focus));
            TestApp.Type(SDLK_F, SDL_Keymod.SDL_KMOD_LCTRL);
            TestApp.RunFrames();

            await Assert.That(TestApp.FocusedName).IsEqualTo(expected);
        }
    }
}
