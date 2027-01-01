using System.Drawing;
using System.Linq;
using System.Threading.Tasks;
using SDL;
using ValveResourceFormat.App.Main;
using ValveResourceFormat.UI.Controls;
using ValveResourceFormat.UI.Core;
using static SDL.SDL_Keycode;

namespace Tests.Viewer
{
    /// <summary>Tests of pages that ask for the focus, and of posted work between two inputs of a frame.</summary>
    public sealed class FocusRequestTest : IDisposable
    {
        private readonly TestPlatform Platform = new();
        private readonly TestApp TestApp;

        /// <summary>Number of builds since the last <see cref="CountBuilds"/>.</summary>
        private int Builds;

        private TestInput Input => TestApp.Input;

        private UiWindow Content => TestApp.Content;

        public FocusRequestTest()
        {
            TestApp = new TestApp(Platform, new Size(800, 600));

            // The window gets active, which is an input that would build
            TestApp.RunFrame();
        }

        public void Dispose() => TestApp.Dispose();

        private void Show(Action<Ui> build)
        {
            TestApp.App.Windows[0].BuildContent = ui =>
            {
                if (++Builds > 100)
                {
                    throw new InvalidOperationException("The builds never end");
                }

                build(ui);
            };

            Content.SetOutdated();
        }

        /// <summary>Runs many frames at the same time, of which each one builds only when something needs that.</summary>
        private int CountBuilds()
        {
            Builds = 0;

            for (var i = 0; i < 20; i++)
            {
                TestApp.RunFrame();
            }

            return Builds;
        }

        [Test]
        [Arguments(true)]
        [Arguments(false)]
        public async Task CompetingPagesDoNotBuildForEver(bool asksInEachBuild)
        {
            Page[] pages = [new(), new(), new()];
            var controls = new Control?[pages.Length];
            var text = "";

            Show(ui =>
            {
                for (var i = 0; i < pages.Length; i++)
                {
                    using (ui.Item(pages[i]))
                    using (ui.Page(pages[i]))
                    {
                        if (asksInEachBuild || controls[i] is not { IsFocused: true })
                        {
                            pages[i].FocusMain();
                        }

                        ui.NextIsMain();
                        ui.TextField("Field", ref text);
                        controls[i] = (Control)ui.Nodes[^1];
                    }
                }
            });

            var first = CountBuilds();
            var focused = TestApp.FocusedName;
            Content.SetOutdated();
            var second = CountBuilds();

            // A build that gives the focus to a page needs no other one
            await Assert.That(first).IsEqualTo(1);
            await Assert.That(second).IsEqualTo(1);
            await Assert.That(focused).IsNotNull();
        }

        [Test]
        [Arguments("List", true, "List")]
        [Arguments("Preview", true, "Preview")]
        [Arguments("Window", true, "List")]
        [Arguments("Preview", false, "Preview")]
        [Arguments("Window", false, "Window")]
        public async Task ClosestPageAroundTheFocusGetsTheShortcutAndLastTheWindow(string focused, bool hasCtrl, string expected)
        {
            var modifiers = hasCtrl ? SDL_Keymod.SDL_KMOD_LCTRL : SDL_Keymod.SDL_KMOD_NONE;
            Page[] pages = [new(), new()];
            string[] names = ["List", "Preview"];
            var results = new List<string>();

            void AddControl(Ui ui, string name)
            {
                ui.Button(name);

                if (ui.Shortcut(new(Key.F, Ctrl: hasCtrl)))
                {
                    results.Add(name);
                }
            }

            Show(ui =>
            {
                AddControl(ui, "Window");

                for (var i = 0; i < pages.Length; i++)
                {
                    using (ui.Item(pages[i]))
                    using (ui.Page(pages[i]))
                    {
                        AddControl(ui, names[i]);
                    }
                }
            });
            TestApp.RunFrame();

            Input.Click(TestApp.Find(focused));
            TestApp.Type(SDLK_F, modifiers);

            await Assert.That(string.Join(", ", results)).IsEqualTo(expected);
        }

        [Test]
        [Arguments("late", null, "Late")]
        [Arguments("area", null, "Late")]
        [Arguments("late last", "Other", "Late")]
        [Arguments("late first", "Other", "Other")]
        public async Task RequestWaitsForItsControl(string asks, string? before, string after)
        {
            var expectedBuilds = asks == "area" ? 2 : 1;
            var late = new Page();
            var other = new Page();
            var isReady = false;
            var text = "";

            Show(ui =>
            {
                using (ui.Page(other))
                {
                    ui.NextIsMain();
                    ui.TextField("Other", ref text);
                }

                using (ui.Page(late))
                {
                    if (!isReady)
                    {
                        return;
                    }

                    ui.NextIsMain();

                    if (asks != "area")
                    {
                        ui.TextField("Late", ref text);
                        return;
                    }

                    // Takes the focus only after the layout, which finds that the content doesn't fit
                    using (ui.Scroll("Late"))
                    {
                        ui.Add<TestBox>(Role.Icon, "Box", nameof(FocusRequestTest), 1).SetSize(50, 1000);
                    }
                }
            });
            CountBuilds();

            TestApp.Post(() =>
            {
                if (asks == "late first")
                {
                    late.FocusMain();
                }

                if (asks is "late first" or "late last")
                {
                    other.FocusMain();
                }

                if (asks != "late first")
                {
                    late.FocusMain();
                }
            });
            CountBuilds();
            var focusedBefore = TestApp.FocusedName;

            TestApp.Post(() => isReady = true);
            var builds = CountBuilds();

            await Assert.That(focusedBefore).IsEqualTo(before);
            await Assert.That(TestApp.FocusedName).IsEqualTo(after);
            await Assert.That(builds).IsEqualTo(expectedBuilds);
        }

        /// <summary>Opens a tab with a field that has the focus.</summary>
        /// <param name="title">Title of the tab, and name of the field.</param>
        /// <param name="results">List that gets each text of the field, with the title in front.</param>
        /// <param name="onChange">Callback for each new text.</param>
        private TestView OpenField(string title, List<string> results, Action? onChange = null)
        {
            TestView? view = null;
            var text = "";

            var tab = TestApp.CreateTab(title, (tab, _) =>
            {
                view = new TestView(tab, Build);
                return Task.FromResult<View>(view);
            });

            TestApp.Post(() => TestApp.App.ActiveTabs.Add(tab));
            TestApp.Load(tab);
            return view!;

            void Build(Ui ui)
            {
                if (view!.IsDisposed)
                {
                    results.Add($"{title} is disposed");
                }

                if (ui.TextField(title, ref text))
                {
                    results.Add($"{title}={text}");
                    onChange?.Invoke();
                }
            }
        }

        [Test]
        [Arguments(true)]
        [Arguments(false)]
        public async Task InputBehindPostedWorkThatClosesTheTabGoesToWhatIsThere(bool hasOtherTab)
        {
            var results = new List<string>();
            var tabs = TestApp.App.ActiveTabs;
            TestApp.ShowMainPage();

            if (hasOtherTab)
            {
                OpenField("Other", results);
            }

            var closed = OpenField("Closed", results, () => TestApp.Post(() =>
            {
                if (tabs.Selected is { Title: "Closed" } tab)
                {
                    tabs.Close(tab);
                }
            }));

            // The pointer is held in the field while the tab closes
            Input.MoveTo(Content.Describe().Single(static entry => entry is { Name: "Closed", Role: Role.TextField }).Control);
            Input.Press();
            Input.TypeText("a");
            Input.TypeText("b");
            Input.MoveTo(new Point(400, 400));
            Input.TurnWheel(-1);
            Input.Release();
            Input.Type(SDLK_RETURN);
            Input.TypeText("c");
            TestApp.RunFrame();
            TestApp.RunUntil(() => closed.IsDisposed);
            TestApp.RunFrame();

            var expected = hasOtherTab ? "Closed=a, Other=b, Other=bc" : "Closed=a";
            await Assert.That(string.Join(", ", results)).IsEqualTo(expected);
            await Assert.That(tabs.Tabs.Any(static tab => tab.Title == "Closed")).IsFalse();
        }

        /// <summary>A page inside of a tab goes away while the focus is inside, or was before something else took it.</summary>
        [Test]
        [Arguments("nothing", false, "List")]
        [Arguments("menu", false, "List")]
        [Arguments("dialog", false, "List")]
        [Arguments("blocked", false, "List")]
        [Arguments("blocked and dialog", false, "List")]
        [Arguments("nothing", true, "Next")]
        [Arguments("dialog", true, "Next")]
        [Arguments("blocked and dialog", true, "Next")]
        public async Task FocusGoesToTheMainControlWhenAPageInsideIsGone(string meanwhile, bool asksForNext, string expected)
        {
            var preview = "";
            var next = "";
            var list = "";
            var previewPage = new Page(ui => ui.TextField("Preview", ref preview));
            var nextPage = new Page(ui => ui.TextField("Next", ref next));
            var shown = previewPage;
            var isBlocked = meanwhile is "blocked" or "blocked and dialog";

            TestApp.ShowMainPage();

            TestApp.OpenTab("Package", ui =>
            {
                ui.NextIsMain();
                ui.TextField("List", ref list);
                ui.BuildPage(shown);
            });

            Input.Click(TestApp.Find("Preview"));
            TestApp.RunFrames();

            if (meanwhile == "menu")
            {
                Input.Type(SDLK_F10);
            }

            if (isBlocked)
            {
                TestApp.Post(Content.BlockContent);
            }

            if (meanwhile == "dialog")
            {
                TestApp.OpenDialog();
            }

            TestApp.RunFrames();

            TestApp.Post(() =>
            {
                shown = nextPage;

                if (asksForNext)
                {
                    nextPage.FocusLast();
                }
            });
            TestApp.RunFrames();

            if (meanwhile == "blocked and dialog")
            {
                TestApp.OpenDialog();
                TestApp.RunFrames();
                Input.Type(SDLK_ESCAPE);
                TestApp.RunFrames();
            }

            if (isBlocked)
            {
                TestApp.Post(Content.UnblockContent);
            }
            else if (meanwhile != "nothing")
            {
                Input.Type(SDLK_ESCAPE);
            }

            TestApp.RunFrames();

            await Assert.That(TestApp.FocusedName).IsEqualTo(expected);
        }

        [Test]
        [Arguments("Sidebar", false, true)]
        [Arguments("Tree", false, false)]
        [Arguments("Sidebar", true, true)]
        [Arguments("Tree", true, false)]
        public async Task PageAroundAViewportHasTheFocusThatReturnsThere(string focused, bool opensDialog, bool expected)
        {
            var viewport = new TestViewport();
            var page = new Page(ui =>
            {
                ui.Button("Sidebar");
                ui.Viewport("View", viewport);
            });

            TestApp.ShowMainPage();
            TestApp.OpenTab("Tab", ui =>
            {
                ui.Button("Tree");
                ui.BuildPage(page);
            });
            TestApp.Focus(focused);

            if (opensDialog)
            {
                TestApp.OpenDialog();
            }
            else
            {
                Input.Type(SDLK_F10);
                Input.Type(SDLK_DOWN);
            }

            TestApp.RunFrames();

            await Assert.That(Content.HasFocusAround(viewport)).IsEqualTo(expected);
        }
    }
}
