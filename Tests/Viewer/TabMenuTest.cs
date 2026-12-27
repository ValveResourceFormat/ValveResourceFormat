using System.Drawing;
using System.Linq;
using System.Threading.Tasks;
using SDL;
using ValveResourceFormat.App.Main;
using ValveResourceFormat.UI.Controls;
using ValveResourceFormat.UI.Core;
using ValveResourceFormat.UI.Drawing;
using static SDL.SDL_Keycode;
using static SDL.SDL_Keymod;

namespace Tests.Viewer
{
    /// <summary>Tests of the context menu of a tab, and of the menu bar in the main window.</summary>
    public sealed class TabMenuTest : IDisposable
    {
        private readonly TestPlatform Platform = new();
        private readonly TestApp TestApp;

        private TabList Tabs => TestApp.App.ActiveTabs;

        private TestInput Input => TestApp.Input;

        private UiWindow Content => TestApp.App.Windows[0].Content;

        /// <summary>Names of the items in the open menu.</summary>
        private string OpenItems => string.Join(", ", Content.Describe().Where(static entry => entry.Control is { IsInPopup: true, Role: Role.MenuItem }).Select(static entry => entry.Name));

        public TabMenuTest()
        {
            TestApp = new TestApp(Platform, new Size(870, 600));
            TestApp.ShowMainPage();
        }

        public void Dispose() => TestApp.Dispose();

        /// <summary>Opens tabs with the names a, b, c and so on.</summary>
        private void OpenTabs(int count)
        {
            for (var i = 0; i < count; i++)
            {
                TestApp.OpenTab(((char)('a' + i)).ToString(), static ui => ui.Button("Button"));
            }
        }

        private Control Find(string name) => Content.Describe().Single(entry => entry.Name == name && entry.Role != Role.Menu).Control;

        private Rectangle GetMenuPlace() => Content.Describe().Single(static entry => entry.Role == Role.Menu).Bounds;

        private string GetFocused() => Content.Describe().Find(static entry => entry.IsFocused)?.Name ?? "None";

        /// <summary>Titles of the tabs from left to right, with the selected one in brackets.</summary>
        private string Describe() => string.Join(' ', Tabs.Tabs.Select(tab => tab == Tabs.Selected ? $"[{tab.Title}]" : tab.Title));

        private string GetHighlighted()
            => string.Join(' ', Content.Describe().Where(entry => entry.Role == Role.Tab && HasHighlight(entry.Bounds)).Select(static entry => entry.Name));

        private bool HasHighlight(Rectangle tab)
        {
            var edges = new Vector4(tab.Left, tab.Top, tab.Right, tab.Bottom - 2);
            return Content.DrawList.Rects.ToArray().Any(rect => rect.Place == edges);
        }

        private void Click(string name, SDLButton button = SDLButton.SDL_BUTTON_LEFT)
        {
            Input.MoveTo(Find(name));
            Input.Press(button);
            Input.Release(button);
            TestApp.RunFrame();
        }

        private void RightClick(string name) => Click(name, SDLButton.SDL_BUTTON_RIGHT);

        private void Type(SDL_Keycode key, SDL_Keymod modifiers = SDL_KMOD_NONE)
        {
            Input.Type(key, modifiers);
            TestApp.RunFrame();
        }

        private void Post(Action action)
        {
            TestApp.App.UiQueue.Post(_ => action(), null);
            TestApp.RunFrame();
        }

        [Test]
        public async Task MenuOpensAtThePointerOnRelease()
        {
            OpenTabs(3);
            Input.MoveTo(Find("a"));
            Input.Press(SDLButton.SDL_BUTTON_RIGHT);
            TestApp.RunFrame();
            var pressed = OpenItems;
            Input.Release(SDLButton.SDL_BUTTON_RIGHT);
            TestApp.RunFrame();

            var tab = Find("a").Place;
            await Assert.That(pressed).IsEmpty();
            await Assert.That(Describe()).IsEqualTo("a b [c]");
            await Assert.That(GetMenuPlace().Location).IsEqualTo(tab.Location + tab.Size / 2);

            // A second release at the same place chooses nothing
            Input.Release(SDLButton.SDL_BUTTON_RIGHT);
            Input.Release();
            TestApp.RunFrame();
            await Assert.That(OpenItems).IsNotEmpty();
            await Assert.That(Describe()).IsEqualTo("a b [c]");
        }

        [Test]
        [Arguments(1, "a", "Close tab, Close all tabs")]
        [Arguments(3, "a", "Close tab, Close all other tabs, Close all tabs, Close all tabs to right")]
        [Arguments(3, "b", "Close tab, Close all other tabs, Close all tabs, Close all tabs to right, Close all tabs to left")]
        [Arguments(3, "c", "Close tab, Close all other tabs, Close all tabs, Close all tabs to left")]
        public async Task ItemsShowWhenTheyApply(int count, string tab, string items)
        {
            OpenTabs(count);
            RightClick(tab);

            await Assert.That(OpenItems).IsEqualTo(items);
        }

        [Test]
        [Arguments("Close tab", SDLK_T, "e", "b", "a [b] c d")]
        [Arguments("Close tab", SDLK_T, "b", "b", "a [c] d e")]
        [Arguments("Close tab", SDLK_T, "e", "e", "a b c [d]")]
        [Arguments("Close all other tabs", SDLK_O, "b", "b", "[b]")]
        [Arguments("Close all other tabs", SDLK_O, "b", "d", "[b]")]
        [Arguments("Close all other tabs", SDLK_O, "d", "b", "[d]")]
        [Arguments("Close all tabs", SDLK_A, "b", "d", "")]
        [Arguments("Close all tabs to right", SDLK_R, "b", "a", "[a] b")]
        [Arguments("Close all tabs to right", SDLK_R, "b", "b", "a [b]")]
        [Arguments("Close all tabs to right", SDLK_R, "b", "d", "a [b]")]
        [Arguments("Close all tabs to left", SDLK_L, "d", "e", "d [e]")]
        [Arguments("Close all tabs to left", SDLK_L, "d", "d", "[d] e")]
        [Arguments("Close all tabs to left", SDLK_L, "d", "a", "[d] e")]
        public async Task CommandClosesAndSelects(string item, SDL_Keycode letter, string tab, string selected, string expected)
        {
            foreach (var byKey in new[] { false, true })
            {
                Post(Tabs.CloseAll);
                OpenTabs(5);
                Post(() => Tabs.Select(Tabs.Tabs.Single(tab => tab.Title == selected)));
                RightClick(tab);

                if (byKey)
                {
                    Type(letter);
                }
                else
                {
                    Click(item);
                }

                await Assert.That(Describe()).IsEqualTo(expected);
                await Assert.That(OpenItems).IsEmpty();
                await Assert.That(GetFocused()).IsEqualTo(expected.Length > 0 ? "Button" : "None");
            }
        }

        [Test]
        [Arguments(SDLK_Q, "")]
        [Arguments(SDLK_E, "a [b]")]
        [Arguments(SDLK_W, "a [c] d")]
        public async Task ShortcutActsOnceOnTheSelectedTab(SDL_Keycode key, string expected)
        {
            OpenTabs(4);
            Type(SDLK_2, SDL_KMOD_LCTRL);
            Input.PressKey(key, SDL_KMOD_LCTRL | SDL_KMOD_LSHIFT);
            Input.PressKey(key, SDL_KMOD_LCTRL | SDL_KMOD_LALT);
            TestApp.RunFrame();
            var withOthers = Describe();

            Input.PressKey(key, SDL_KMOD_LCTRL);
            Input.PressKey(key, SDL_KMOD_LCTRL, isRepeat: true);
            TestApp.RunFrame();

            await Assert.That(withOthers).IsEqualTo("a [b] c d");
            await Assert.That(Describe()).IsEqualTo(expected);
        }

        [Test]
        public async Task ShortcutWithAnOpenMenuActsOnTheSelectedTab()
        {
            OpenTabs(4);
            RightClick("a");
            Type(SDLK_W, SDL_KMOD_LCTRL);

            await Assert.That(Describe()).IsEqualTo("a b [c]");
            await Assert.That(OpenItems).IsEmpty();
        }

        [Test]
        public async Task ClosingSeveralPrefersTheTabOfTheMenuToTheOpener()
        {
            OpenTabs(4);
            Post(() => Tabs.Selected!.OpenedFrom = Tabs.Tabs[0]);
            RightClick("c");
            Click("Close all tabs to right");

            await Assert.That(Describe()).IsEqualTo("a b [c]");
        }

        [Test]
        public async Task MenuKeepsItsTabWhileOthersOpenAndClose()
        {
            OpenTabs(3);
            RightClick("b");
            var items = OpenItems;
            var place = GetMenuPlace();

            // The new tab goes before b, and a and c close
            Post(() => Tabs.Select(Tabs.Tabs[0]));
            TestApp.OpenTab("new");
            Post(() => Tabs.Close(Tabs.Tabs.Single(static tab => tab.Title == "a")));
            Post(() => Tabs.Close(Tabs.Tabs.Single(static tab => tab.Title == "c")));

            await Assert.That(Describe()).IsEqualTo("[new] b");
            await Assert.That(OpenItems).IsEqualTo(items);
            await Assert.That(GetMenuPlace()).IsEqualTo(place);
            await Assert.That(GetHighlighted()).IsEqualTo("b");

            Click("Close tab");
            await Assert.That(Describe()).IsEqualTo("[new]");
        }

        [Test]
        [Arguments("Close tab", "[a] c")]
        [Arguments("Close all other tabs", "[a] c")]
        [Arguments("Close all tabs to left", "[a] c")]
        [Arguments("Close all tabs to right", "[a] c")]
        [Arguments("Close all tabs", "")]
        public async Task CommandForAClosedTabDoesNothing(string item, string expected)
        {
            OpenTabs(3);
            Post(() => Tabs.Select(Tabs.Tabs[0]));
            RightClick("b");
            Post(() => Tabs.Close(Tabs.Tabs[1]));
            Click(item);

            await Assert.That(Describe()).IsEqualTo(expected);
        }

        [Test]
        public async Task TabOfTheMenuKeepsTheHighlight()
        {
            OpenTabs(4);
            RightClick("b");
            var opened = GetHighlighted();
            Input.MoveTo(Find("a"));
            TestApp.RunFrame();
            var other = GetHighlighted();
            Type(SDLK_ESCAPE);

            await Assert.That(opened).IsEqualTo("b");
            await Assert.That(other).IsEqualTo("b");
            await Assert.That(GetHighlighted()).IsEqualTo("a");
        }

        [Test]
        public async Task ClickBesideTheMenuOnlyClosesAndARightClickOpensTheNext()
        {
            OpenTabs(4);
            RightClick("a");
            Click("d");
            Click("a");
            RightClick("a");
            Click("d", SDLButton.SDL_BUTTON_MIDDLE);
            var closed = (OpenItems, Describe());

            RightClick("a");
            RightClick("d");
            var next = (GetHighlighted(), OpenItems);
            Click("Close tab");

            await Assert.That(closed).IsEqualTo(("", "[a] b c d"));
            await Assert.That(next.Item1).IsEmpty().Or.IsEqualTo("d");
            await Assert.That(next.Item2).DoesNotContain("right");
            await Assert.That(Describe()).IsEqualTo("[a] b c");
        }

        [Test]
        public async Task ItemNeedsPressAndReleaseOfTheLeftButton()
        {
            OpenTabs(3);
            RightClick("a");
            Input.MoveTo(Find("Close tab"));
            Input.Press();
            TestApp.RunFrame();
            Input.MoveTo(Find("Close all tabs"));
            TestApp.RunFrame();
            var dragged = Find("Close all tabs").Look.State;
            Input.Release();
            TestApp.RunFrame();
            RightClick("Close all tabs");
            Click("Close all tabs", SDLButton.SDL_BUTTON_MIDDLE);

            await Assert.That(dragged).IsEqualTo(ControlState.Normal);
            await Assert.That(Describe()).IsEqualTo("a b [c]");
            await Assert.That(OpenItems).IsNotEmpty();
        }

        [Test]
        [Arguments(SDLK_APPLICATION, SDL_KMOD_NONE)]
        [Arguments(SDLK_F10, SDL_KMOD_LSHIFT)]
        public async Task KeyOpensTheMenuOfTheFocusedTab(SDL_Keycode key, SDL_Keymod modifiers)
        {
            OpenTabs(3);
            Post(() => Content.Act(Content.Describe().Single(static entry => entry.Role == Role.TabList), ControlAction.Focus));
            Input.PressKey(key, modifiers);
            Input.PressKey(key, modifiers, isRepeat: true);
            Input.ReleaseKey(key);
            TestApp.RunFrame();

            var tab = Find("c").Place;
            await Assert.That(GetMenuPlace().Location).IsEqualTo(new Point(tab.Left, tab.Bottom));
            await Assert.That(Find("Close tab").IsChosenItem).IsTrue();
            await Assert.That(GetHighlighted()).IsEmpty();

            Type(SDLK_ESCAPE);
            await Assert.That(GetFocused()).IsEqualTo("Tabs");

            Type(key, modifiers);
            Type(SDLK_RETURN);
            await Assert.That(Describe()).IsEqualTo("a [b]");
        }

        [Test]
        public async Task ItemsShowTheirShortcutsAndIcons()
        {
            OpenTabs(3);
            RightClick("b");
            TestApp.RunUntilIconsShow();
            var items = Content.Describe().Where(static entry => entry.Control is { IsInPopup: true, Role: Role.MenuItem }).ToArray();
            var icons = Content.DrawList.Rects.ToArray().Where(static rect => rect.Texture == TextureKind.ColorGlyph).ToArray();

            await Assert.That(string.Join(", ", items.Select(static item => item.Shortcut ?? "-"))).IsEqualTo("Ctrl+W, -, Ctrl+Q, Ctrl+E, -");
            await Assert.That(items.All(static item => item.Bounds.Height == Theme.IconSize + Theme.SmallSpacing * 2)).IsTrue();
            await Assert.That(items.All(item => icons.Count(icon => item.Bounds.Contains((int)icon.Place.X, (int)icon.Place.Y)) == 1)).IsTrue();
        }

        [Test]
        public async Task IconsAreReadyWhenTheMenuOpens()
        {
            OpenTabs(3);
            RightClick("b");
            var first = Content.LacksIcons;
            Type(SDLK_ESCAPE);

            TestApp.Window.RequestFrame(new Size(1740, 1200), 2);
            TestApp.RunFrame();
            TestApp.RunUntilIconsShow();
            RightClick("b");

            await Assert.That(OpenItems).IsNotEmpty();
            await Assert.That(first).IsFalse();
            await Assert.That(Content.LacksIcons).IsFalse();
        }

        [Test]
        public async Task CloseButtonBehindTheMenuDoesNotLightUp()
        {
            OpenTabs(3);
            var tab = Find("c").Place;
            Input.MoveTo(new Point(tab.Right - 16, tab.Y + tab.Height / 2));
            TestApp.RunFrame();
            var hovered = HasCircle();

            Input.Press(SDLButton.SDL_BUTTON_RIGHT);
            Input.Release(SDLButton.SDL_BUTTON_RIGHT);
            TestApp.RunFrame();
            var isOpen = OpenItems.Length > 0;

            await Assert.That(hovered).IsTrue();
            await Assert.That(isOpen).IsTrue();
            await Assert.That(HasCircle()).IsFalse();

            // The button leaves this click to the tab
            await Assert.That(OpenItems).Contains("Close all tabs to left");

            bool HasCircle() => Content.DrawList.Rects.ToArray().Any(static rect => rect.Place.Z - rect.Place.X == 18 && rect.Radii == new Vector4(9));
        }

        [Test]
        [Arguments("a", 12)]
        [Arguments("z", 34)]
        public async Task MenuOfATabThatIsScrolledOutOpensInsideOfTheWindow(string selected, int arrowFromRight)
        {
            var size = new Size(500, 400);
            TestApp.Window.RequestFrame(size, 1);
            OpenTabs(26);
            Post(() => Tabs.Select(Tabs.Tabs.Single(tab => tab.Title == selected)));
            var bar = Content.Describe().Single(static entry => entry.Role == Role.TabList).Bounds;

            for (var i = 0; i < 26; i++)
            {
                Input.MoveTo(new Point(bar.Right - arrowFromRight, bar.Y + bar.Height / 2));
                Input.Press();
                Input.Release();
                TestApp.RunFrame();
            }

            Post(() => Content.Act(Content.Describe().Single(static entry => entry.Role == Role.TabList), ControlAction.Focus));
            Type(SDLK_APPLICATION);
            var isTabVisible = Find(selected).Clip.IntersectsWith(Find(selected).Place);

            await Assert.That(isTabVisible).IsFalse();
            await Assert.That(new Rectangle(Point.Empty, size).Contains(GetMenuPlace())).IsTrue();
        }

        [Test]
        public async Task OpenMenuStaysInsideWhenTheWindowGetsSmaller()
        {
            OpenTabs(4);
            RightClick("d");
            var size = new Size(390, 376);
            TestApp.Window.RequestFrame(size, 1);
            TestApp.RunFrame();

            await Assert.That(new Rectangle(Point.Empty, size).Contains(GetMenuPlace())).IsTrue();
        }

        [Test]
        public async Task HeldShortcutGoesOnAfterClosingTheMenu()
        {
            OpenTabs(5);
            RightClick("a");
            Input.PressKey(SDLK_TAB, SDL_KMOD_LCTRL);
            Input.PressKey(SDLK_TAB, SDL_KMOD_LCTRL, isRepeat: true);
            Input.PressKey(SDLK_TAB, SDL_KMOD_LCTRL, isRepeat: true);
            TestApp.RunFrame();

            await Assert.That(Describe()).IsEqualTo("a b [c] d e");
            await Assert.That(OpenItems).IsEmpty();
        }

        [Test]
        [Arguments(SDLK_F10)]
        [Arguments(SDLK_LALT)]
        public async Task GoingToTheBarLeavesTheFocusOfALoadingTabPending(SDL_Keycode key)
        {
            var loaded = new TaskCompletionSource();
            var tab = TestApp.CreateTab("slow", async (tab, _) =>
            {
                await loaded.Task;
                return new TestView(tab, static ui => ui.Button("Button"));
            });
            Post(() => Tabs.Add(tab));
            Post(() => tab.Load());

            Type(key);
            var duringBar = GetFocused();
            Type(key);
            loaded.SetResult();
            TestApp.Load(tab);

            await Assert.That(duringBar).IsEqualTo("Menu bar");
            await Assert.That(GetFocused()).IsEqualTo("Button");
        }

        [Test]
        [Arguments(870, 600)]
        [Arguments(384, 380)]
        [Arguments(384, 200)]
        public async Task MenuStaysInsideOfTheWindow(int width, int height)
        {
            TestApp.Window.RequestFrame(new Size(width, height), 1);
            OpenTabs(4);

            foreach (var name in new[] { "a", "d" })
            {
                RightClick(name);
                var pointer = Find(name).Place.Location + Find(name).Place.Size / 2;
                var menu = GetMenuPlace();
                var isBeside = menu.Left == pointer.X || menu.Right == pointer.X;

                await Assert.That(new Rectangle(0, 0, width, height).Contains(menu)).IsTrue();
                await Assert.That(menu.Top == pointer.Y || menu.Bottom == height).IsTrue();
                await Assert.That(isBeside || menu.Right == width).IsTrue();

                // Neither the release that opened the menu nor another click at the same place chooses an item
                Input.Release(SDLButton.SDL_BUTTON_RIGHT);
                TestApp.RunFrame();
                await Assert.That(Describe()).IsEqualTo("a b c [d]");
                Type(SDLK_ESCAPE);
            }
        }

        [Test]
        public async Task ToolOpensTheMenuOfATab()
        {
            OpenTabs(3);
            Post(() => Content.Act(Content.Describe().Single(static entry => entry.Name == "a"), ControlAction.Menu));
            var items = OpenItems;
            Post(() => Content.Act(Content.Describe().Single(static entry => entry.Name == "Close tab"), ControlAction.Press));

            await Assert.That(items).StartsWith("Close tab, ");
            await Assert.That(Describe()).IsEqualTo("b [c]");
        }

        [Test]
        public async Task EachItemOfTheBarIsPressedByKeysInTheSmallestWindow()
        {
            TestApp.Window.RequestFrame(new Size(390, 376), 1);
            TestApp.OpenTab("a", static ui => ui.Button("Button"));
            var chosen = new List<string>();

            for (var i = 0; i < 5; i++)
            {
                Type(SDLK_F10);

                for (var step = 0; step < i; step++)
                {
                    Type(SDLK_RIGHT);
                }

                var item = Content.Describe().Single(static entry => entry.Control.IsChosenItem);
                Input.Type(SDLK_RETURN);
                TestApp.RunFrame();
                chosen.Add($"{item.Name} {item.Bounds.Width} {OpenItems.Length > 0} {GetFocused()}");
                Type(SDLK_ESCAPE);
                Type(SDLK_ESCAPE);
            }

            await Assert.That(string.Join(", ", chosen)).IsEqualTo("File 28 True File, Explorer 28 False Button, Find 28 False Button, Settings 28 False Button, About 28 False Button");
        }

        [Test]
        public void RepeatedFrameWithTheMenuAllocatesNothing()
        {
            OpenTabs(3);
            RightClick("b");

            RepeatedFrame.AllocatesNothing(() =>
            {
                Content.Build(new Size(870, 600), 1, TimeSpan.Zero);
                Content.Build(new Size(400, 600), 1, TimeSpan.Zero);
            });
        }
    }
}
