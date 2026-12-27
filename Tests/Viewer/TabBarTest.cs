using System.Drawing;
using System.Linq;
using System.Threading.Tasks;
using SDL;
using ValveResourceFormat.App.Main;
using ValveResourceFormat.UI.Controls;
using ValveResourceFormat.UI.Core;
using ValveResourceFormat.UI.Drawing;

namespace Tests.Viewer
{
    /// <summary>Tests of selecting and closing tabs with mouse and keys, and of the widths and places in the tab bar.</summary>
    public sealed class TabBarTest : IDisposable
    {
        private const SDL_Keymod Ctrl = SDL_Keymod.SDL_KMOD_LCTRL;

        /// <summary>Width of the window. The logo takes 70, so the tab bar has 800.</summary>
        private const int Width = 870;

        private readonly TestPlatform Platform = new();
        private readonly TestApp TestApp;

        private Application App => TestApp.App;

        private TabList Tabs => App.ActiveTabs;

        private TestInput Input => TestApp.Input;

        private UiWindow Content => App.Windows[0].Content;

        public TabBarTest()
        {
            TestApp = new TestApp(Platform, new Size(Width, 600));
            TestApp.ShowMainPage();
        }

        public void Dispose() => TestApp.Dispose();

        /// <summary>Opens tabs with the names a, b, c and so on, and with a number after z.</summary>
        private void OpenTabs(int count)
        {
            for (var i = 0; i < count; i++)
            {
                var title = ((char)('a' + i % 26)).ToString();

                if (i >= 26)
                {
                    title += i;
                }

                TestApp.OpenTab(title, static ui => ui.Button("Button"));
            }
        }

        private Control Find(string name) => Content.Describe().Single(entry => entry.Name == name).Control;

        private Rectangle GetPlace(string tab) => Find(tab).Place;

        /// <summary>Middle of the close button of a tab, whether or not the tab is wide enough for one.</summary>
        private Point GetCloseButton(string tab) => new(GetPlace(tab).Right - 16, GetPlace(tab).Y + 16);

        private static Point GetMiddle(Rectangle place) => place.Location + place.Size / 2;

        private string GetFocused() => Content.Describe().Find(static entry => entry.IsFocused)?.Name ?? "None";

        /// <summary>Titles of the tabs from left to right, with the selected one in brackets.</summary>
        private string Describe() => Describe(Tabs);

        private static string Describe(TabList tabs) => string.Join(' ', tabs.Tabs.Select(tab => tab == tabs.Selected ? $"[{tab.Title}]" : tab.Title));

        private void Click(Point point, SDLButton button = SDLButton.SDL_BUTTON_LEFT)
        {
            Input.MoveTo(point);
            Input.Press(button);
            Input.Release(button);
            TestApp.RunFrame();
        }

        private void Type(SDL_Keycode key, SDL_Keymod modifiers = SDL_Keymod.SDL_KMOD_NONE)
        {
            Input.Type(key, modifiers);
            TestApp.RunFrame();
        }

        private void Post(Action action)
        {
            App.UiQueue.Post(_ => action(), null);
            TestApp.RunFrame();
        }

        [Test]
        public async Task PressSelectsAndFocusesTheContent()
        {
            OpenTabs(3);
            Input.Click(Find("Tabs"));

            Input.MoveTo(GetPlace("a").Location + new Size(40, 10));
            Input.Press();
            TestApp.RunFrame();

            await Assert.That(Describe()).IsEqualTo("[a] b c");
            await Assert.That(GetFocused()).IsEqualTo("Button");
            await Assert.That(Platform.WindowTitle).IsEqualTo("Source 2 Viewer - a");
        }

        [Test]
        public async Task TabRemembersTheControlWithTheFocus()
        {
            static void Build(Ui ui)
            {
                ui.Button("First");
                ui.Button("Second");
            }

            TestApp.OpenTab("a", Build);
            var first = GetFocused();
            Input.Click(Find("Second"));
            TestApp.RunFrame();
            TestApp.OpenTab("b", Build);
            var ofOther = GetFocused();

            Click(GetMiddle(GetPlace("a")));

            await Assert.That(first).IsEqualTo("First");
            await Assert.That(ofOther).IsEqualTo("First");
            await Assert.That(GetFocused()).IsEqualTo("Second");
        }

        [Test]
        public async Task CloseButtonNeedsPressAndReleaseAndLeavesTheSelection()
        {
            OpenTabs(3);

            // From the title onto the close button, and from the close button onto another one
            Input.MoveTo(GetPlace("c").Location + new Size(40, 10));
            Input.Press();
            Input.MoveTo(GetCloseButton("c"));
            Input.Release();
            Input.MoveTo(GetCloseButton("a"));
            Input.Press();
            Input.MoveTo(GetCloseButton("b"));
            Input.Release();
            TestApp.RunFrame();
            var before = Describe();

            Click(GetCloseButton("a"));

            await Assert.That(before).IsEqualTo("a b [c]");
            await Assert.That(Describe()).IsEqualTo("b [c]");
        }

        [Test]
        public async Task MiddleButtonClosesTheTabThatWasPressed()
        {
            OpenTabs(4);

            Input.MoveTo(GetMiddle(GetPlace("a")));
            Input.Press(SDLButton.SDL_BUTTON_MIDDLE);
            Input.MoveTo(GetMiddle(GetPlace("b")));
            Input.Release(SDLButton.SDL_BUTTON_MIDDLE);
            TestApp.RunFrame();
            var before = Describe();

            Click(GetMiddle(GetPlace("a")), SDLButton.SDL_BUTTON_MIDDLE);
            Click(GetMiddle(GetPlace("b")), SDLButton.SDL_BUTTON_MIDDLE);
            Click(GetMiddle(GetPlace("c")), SDLButton.SDL_BUTTON_RIGHT);

            await Assert.That(before).IsEqualTo("a b c [d]");
            await Assert.That(Describe()).IsEqualTo("c [d]");
        }

        [Test]
        public async Task MiddleButtonOnTheCloseButtonClosesTheTab()
        {
            OpenTabs(3);
            Click(GetCloseButton("a"), SDLButton.SDL_BUTTON_MIDDLE);

            await Assert.That(Describe()).IsEqualTo("b [c]");
        }

        [Test]
        public async Task CloseButtonIsAControlOfItsTab()
        {
            OpenTabs(3);
            Input.MoveTo(GetCloseButton("a"));
            TestApp.RunFrame();
            var button = Find("a Close");
            var hovered = (button.Look.State, GetBoxes(Theme.Current.HoverAccent).Count);
            var place = button.Place;

            Post(() => Content.Act(Content.Describe().Single(static entry => entry.Name == "a Close"), ControlAction.Press));

            await Assert.That(hovered).IsEqualTo((ControlState.Hovered, 1));
            await Assert.That(GetPlace("b").Contains(place)).IsTrue();
            await Assert.That(Describe()).IsEqualTo("b [c]");
        }

        [Test]
        [Arguments(1f)]
        [Arguments(1.25f)]
        [Arguments(1.5f)]
        [Arguments(2f)]
        public async Task NarrowTabsKeepOnlyTheMostImportantPart(float scale)
        {
            OpenTabs(20);
            TestApp.Window.RequestFrame(new Size((int)(Width * scale), 600), scale);
            TestApp.RunFrame();
            var selected = Tabs.Selected!.Title;
            var place = GetPlace(selected);
            var button = Find($"{selected} Close").Place;

            await Assert.That(Find("a Close").IsHidden).IsTrue();
            await Assert.That(Find($"{selected} Close").IsHidden).IsFalse();
            await Assert.That(place.Contains(button)).IsTrue();
            await Assert.That(button.Top - place.Top - (place.Bottom - button.Bottom)).IsBetween(-1, 1);
        }

        [Test]
        [Arguments(11, true)]
        [Arguments(15, false)]
        public async Task PlainTabLosesTheCloseButtonAndThenTheTitle(int count, bool hasTitle)
        {
            for (var i = 0; i < count; i++)
            {
                TestApp.OpenTab($"Long title {i}");
            }

            TestApp.RunUntilIconsShow();
            var place = GetPlace("Long title 0");
            var letters = Content.DrawList.Rects.ToArray().Count(rect => rect.Texture == TextureKind.Glyph && rect.Place.X >= place.Left && rect.Place.Z <= place.Right && rect.Place.Y >= place.Top && rect.Place.W <= place.Bottom);

            // Icon and close button alone would fit into both
            await Assert.That(place.Width).IsGreaterThan(24 * 2);
            await Assert.That(Find("Long title 0 Close").IsHidden).IsTrue();

            // A title has at least a letter in front of "..."
            await Assert.That(letters > "...".Length).IsEqualTo(hasTitle);
            await Assert.That(letters == 0).IsEqualTo(!hasTitle);
        }

        [Test]
        public async Task TabStaysHighlightedWhileThePointerLeavesThePressedCloseButton()
        {
            OpenTabs(3);
            Input.MoveTo(GetCloseButton("a"));
            Input.Press();
            Input.MoveTo(GetMiddle(GetPlace("a")));
            TestApp.RunFrame();
            var onTitle = (GetBoxes(Theme.Current.HoverAccent).Count, GetBoxes(Theme.Current.HoveredTabCloseButton).Count);

            Input.MoveTo(GetMiddle(GetPlace("b")));
            TestApp.RunFrame();
            var onOther = GetBoxes(Theme.Current.HoverAccent).Count;

            Input.MoveTo(GetMiddle(GetPlace("a")));
            Input.Release();
            TestApp.RunFrame();

            await Assert.That(onTitle).IsEqualTo((1, 0));
            await Assert.That(onOther).IsEqualTo(0);
            await Assert.That(Describe()).IsEqualTo("a b [c]");
        }

        [Test]
        public async Task QuickClicksOnOneSpotCloseOneTabEach()
        {
            OpenTabs(10);
            var width = GetPlace("c").Width;
            Input.MoveTo(GetCloseButton("c"));

            // Without a move of the pointer in between
            for (var i = 0; i < 4; i++)
            {
                Input.Press();
                Input.Release();
                TestApp.RunFrame();
            }

            var closed = Describe();
            var heldWidth = GetPlace("a").Width;
            Input.MoveTo(new Point(400, 400));
            TestApp.RunFrame();

            await Assert.That(width).IsLessThan(80);
            await Assert.That(closed).IsEqualTo("a b g h i [j]");
            await Assert.That(heldWidth).IsBetween(width - 1, width + 1);
            await Assert.That(GetPlace("a").Width).IsGreaterThan(120);
        }

        [Test]
        public async Task HighlightFollowsAPointerThatRests()
        {
            OpenTabs(3);
            var place = GetPlace("b");
            Input.MoveTo(GetMiddle(place));
            TestApp.RunFrame();
            var before = Find("b").Look.State;

            Post(() => Tabs.Close(Tabs.Tabs[0]));

            await Assert.That(before).IsEqualTo(ControlState.Hovered);
            await Assert.That(GetPlace("c")).IsEqualTo(place);
            await Assert.That(Find("c").Look.State).IsEqualTo(ControlState.Hovered);
            await Assert.That(Find("b").Look.State).IsEqualTo(ControlState.Normal);
        }

        [Test]
        public async Task TabsShareTheWidthUpToALimit()
        {
            OpenTabs(3);
            var wide = GetPlace("a");
            OpenTabs(7);
            var places = Content.Describe().Where(static entry => entry.Role == Role.Tab).Select(static entry => entry.Bounds).ToArray();

            TestApp.Window.RequestFrame(new Size(2400, 600), 1);
            TestApp.RunFrame();
            var widened = Content.Describe().First(static entry => entry.Role == Role.Tab).Bounds;

            await Assert.That(wide).IsEqualTo(new Rectangle(72, 38, 200, 32));
            await Assert.That(places[^1].Right).IsEqualTo(Width - 2);
            await Assert.That(places.All(static place => place.Width is 76 or 77)).IsTrue();
            await Assert.That(places[1].X - places[0].Right).IsEqualTo(3);
            await Assert.That(widened.Width).IsEqualTo(200);
        }

        [Test]
        public async Task NarrowTabIsSelectedAndNotClosedByADoubleClick()
        {
            OpenTabs(20);

            Click(GetCloseButton("e"));
            Click(GetCloseButton("e"));

            await Assert.That(GetPlace("e").Width).IsLessThan(40);
            await Assert.That(Tabs.Selected!.Title).IsEqualTo("e");
            await Assert.That(Tabs.Tabs.Count).IsEqualTo(20);

            // The selected one keeps the close button
            Input.Time += TimeSpan.FromSeconds(1);
            Click(GetCloseButton("e"));
            await Assert.That(Tabs.Tabs.Count).IsEqualTo(19);
        }

        [Test]
        public async Task TabsThatDoNotFitCanBeScrolled()
        {
            OpenTabs(40);
            var last = GetPlace(Tabs.Selected!.Title);
            var leftArrow = new Point(Width - 34, 54);

            Click(leftArrow);
            var moved = GetPlace(Tabs.Selected.Title).X - last.X;

            for (var i = 0; i < 40; i++)
            {
                Click(leftArrow);
            }

            var first = GetPlace("a");
            Click(GetMiddle(first));

            // The arrows take 48, and the lower corner of the selected tab 8
            await Assert.That(last).IsEqualTo(new Rectangle(Width - 48 - 8 - 32, 38, 32, 32));
            await Assert.That(moved).IsEqualTo(35);
            await Assert.That(first.X).IsEqualTo(72);
            await Assert.That(Tabs.Selected.Title).IsEqualTo("a");

            // Selecting scrolls to the tab, on the left of the arrows
            Post(() => Tabs.Select(Tabs.Tabs[30]));
            await Assert.That(GetPlace(Tabs.Selected.Title)).IsEqualTo(last);
            Type(SDL_Keycode.SDLK_9, Ctrl);
            await Assert.That(GetPlace(Tabs.Selected.Title)).IsEqualTo(last);

            // A place under an arrow belongs to no tab
            Click(new Point(Width - 12, 54));
            await Assert.That(GetPlace(Tabs.Selected.Title)).IsEqualTo(last);
        }

        [Test]
        public async Task ArrowsStopAtTheEndsAfterAClose()
        {
            OpenTabs(40);
            var last = GetPlace(Tabs.Selected!.Title);
            var leftArrow = new Point(Width - 34, 54);
            var rightArrow = new Point(Width - 12, 54);

            Type(SDL_Keycode.SDLK_1, Ctrl);
            Click(GetCloseButton("a"));

            for (var i = 0; i < 3; i++)
            {
                Click(leftArrow);
            }

            var first = GetPlace("b");

            for (var i = 0; i < 45; i++)
            {
                Click(rightArrow);
            }

            await Assert.That(Tabs.Tabs.Count).IsEqualTo(39);
            await Assert.That(first.X).IsEqualTo(72);
            await Assert.That(GetPlace(Tabs.Tabs[^1].Title)).IsEqualTo(last);
        }

        [Test]
        [Arguments(false)]
        [Arguments(true)]
        public async Task ScrolledTabsCanBeReachedWhenTheRestFits(bool byKey)
        {
            // One more than fits
            OpenTabs(23);
            var place = GetPlace("m");
            Click(GetMiddle(place));
            Input.Time += TimeSpan.FromSeconds(1);
            Click(GetCloseButton("m"));
            var next = GetPlace("n");
            var hidden = GetPlace("a").X;

            if (byKey)
            {
                Type(SDL_Keycode.SDLK_1, Ctrl);
            }
            else
            {
                Click(new Point(Width - 34, 54));
            }

            await Assert.That(next).IsEqualTo(place);
            await Assert.That(hidden).IsLessThan(70);
            await Assert.That(GetPlace("a").X).IsEqualTo(72);
        }

        [Test]
        public async Task NewTabEndsTheHeldWidths()
        {
            OpenTabs(10);

            Click(GetCloseButton("c"));
            Click(GetCloseButton("d"));
            var held = GetPlace("a").Width;
            TestApp.OpenTab("new");

            await Assert.That(held).IsBetween(76, 77);
            await Assert.That(GetPlace("a").Width).IsGreaterThan(80);
        }

        /// <summary>Gets the rectangles of one color in the tab bar, without glyphs and icons.</summary>
        private List<DrawRect> GetBoxes(Color color)
        {
            var packed = color.R | (uint)color.G << 8 | (uint)color.B << 16 | (uint)color.A << 24;
            var boxes = new List<DrawRect>();

            foreach (var rect in Content.DrawList.Rects)
            {
                if (rect.Texture == TextureKind.None && rect.TopLeftColor == packed && rect.Place.Y >= 38 && rect.Place.W <= 70)
                {
                    boxes.Add(rect);
                }
            }

            return boxes;
        }

        [Test]
        public async Task SeparatorsAreOnlyBetweenPlainTabs()
        {
            OpenTabs(5);
            Type(SDL_Keycode.SDLK_3, Ctrl);
            Input.MoveTo(new Point(400, 400));
            TestApp.RunFrame();
            var separators = GetBoxes(Theme.Current.Border).ConvertAll(static box => box.Place);

            Input.MoveTo(GetMiddle(GetPlace("a")));
            TestApp.RunFrame();
            var besideHovered = GetBoxes(Theme.Current.Border).ConvertAll(static box => box.Place);

            var first = new Vector4(GetPlace("a").Right + 1, 46, GetPlace("a").Right + 2, 62);
            var last = new Vector4(GetPlace("d").Right + 1, 46, GetPlace("d").Right + 2, 62);
            await Assert.That(separators.SequenceEqual([first, last])).IsTrue();
            await Assert.That(besideHovered.SequenceEqual([last])).IsTrue();
        }

        [Test]
        public async Task CloseButtonUnderThePointerHasACircle()
        {
            OpenTabs(2);

            Input.MoveTo(GetCloseButton("a"));
            TestApp.RunFrame();
            var hovered = GetBoxes(Theme.Current.HoveredTabCloseButton).Single();

            Input.MoveTo(GetCloseButton("b"));
            TestApp.RunFrame();
            var selected = GetBoxes(Theme.Current.SelectedTabCloseButton).Single();

            Input.MoveTo(GetMiddle(GetPlace("b")));
            TestApp.RunFrame();
            var besideCount = GetBoxes(Theme.Current.SelectedTabCloseButton).Count;

            await Assert.That(hovered.Place).IsEqualTo(GetCircle("a"));
            await Assert.That(selected.Place).IsEqualTo(GetCircle("b"));
            await Assert.That(selected.Radii).IsEqualTo(new Vector4(9));
            await Assert.That(besideCount).IsEqualTo(0);

            Vector4 GetCircle(string tab)
            {
                var middle = GetCloseButton(tab);
                return new Vector4(middle.X - 9, middle.Y - 9, middle.X + 9, middle.Y + 9);
            }
        }

        [Test]
        public async Task FocusOfTheBarShowsAroundTheSelectedTab()
        {
            OpenTabs(2);
            Input.MoveTo(GetPlace("a").Location + new Size(40, 10));
            Input.Press();
            Input.Release();
            TestApp.RunFrame();
            var before = GetBoxes(Theme.Current.Contrast).Count;

            Type(SDL_Keycode.SDLK_TAB, SDL_Keymod.SDL_KMOD_LSHIFT);
            var lines = GetBoxes(Theme.Current.Contrast);
            var place = GetPlace("a");

            await Assert.That(GetFocused()).IsEqualTo("Tabs");
            await Assert.That(before).IsEqualTo(0);
            await Assert.That(lines[0].LineWidth).IsEqualTo(1);
            await Assert.That(lines[0].Place).IsEqualTo(new Vector4(place.Left, place.Top, place.Right, place.Bottom));
        }

        [Test]
        public async Task NarrowSelectedTabShowsNoIcon()
        {
            OpenTabs(20);
            TestApp.RunUntilIconsShow();

            await Assert.That(CountIcons("a")).IsEqualTo(1);
            await Assert.That(CountIcons(Tabs.Selected!.Title)).IsEqualTo(0);

            int CountIcons(string tab)
            {
                var place = GetPlace(tab);
                return Content.DrawList.Rects.ToArray().Count(rect => rect.Texture == TextureKind.ColorGlyph && rect.Place.X >= place.Left && rect.Place.X < place.Right && rect.Place.Y >= place.Top);
            }
        }

        [Test]
        public async Task ShortcutsWorkInTheContent()
        {
            var text = "";
            TestApp.OpenTab("a", ui => ui.TextField("Text", ref text));
            TestApp.OpenTab("b");
            TestApp.OpenTab("c");
            var steps = new List<string>();

            void Add(SDL_Keycode key, SDL_Keymod modifiers = Ctrl)
            {
                Type(key, modifiers);
                steps.Add(Tabs.Selected!.Title);
            }

            Add(SDL_Keycode.SDLK_1);
            Add(SDL_Keycode.SDLK_9);
            Add(SDL_Keycode.SDLK_TAB);
            Add(SDL_Keycode.SDLK_TAB, Ctrl | SDL_Keymod.SDL_KMOD_LSHIFT);
            Add(SDL_Keycode.SDLK_PAGEDOWN);
            Add(SDL_Keycode.SDLK_PAGEUP);
            Add(SDL_Keycode.SDLK_2);
            Add(SDL_Keycode.SDLK_8);
            Add(SDL_Keycode.SDLK_1, Ctrl | SDL_Keymod.SDL_KMOD_LALT);

            await Assert.That(string.Join(' ', steps)).IsEqualTo("a c a c a c b b b");

            Type(SDL_Keycode.SDLK_F4, Ctrl);
            Type(SDL_Keycode.SDLK_1, Ctrl);
            Type(SDL_Keycode.SDLK_W, Ctrl | SDL_Keymod.SDL_KMOD_LSHIFT);
            await Assert.That(Describe()).IsEqualTo("[a] c");
            await Assert.That(text).IsEmpty();
        }

        [Test]
        public async Task HeldKeyClosesOneTabAndGoesOnSelecting()
        {
            OpenTabs(4);

            for (var i = 0; i < 3; i++)
            {
                Input.PressKey(SDL_Keycode.SDLK_W, Ctrl, isRepeat: i > 0);
                TestApp.RunFrame();
            }

            var closed = Describe();

            for (var i = 0; i < 2; i++)
            {
                Input.PressKey(SDL_Keycode.SDLK_TAB, Ctrl, isRepeat: i > 0);
                TestApp.RunFrame();
            }

            await Assert.That(closed).IsEqualTo("a b [c]");
            await Assert.That(Describe()).IsEqualTo("a [b] c");
        }

        [Test]
        public async Task KeysOfTheFocusedBarSelectAndKeepTheFocus()
        {
            OpenTabs(3);
            Post(() => Content.Act(Content.Describe().Single(static entry => entry.Role == Role.TabList), ControlAction.Focus));
            var steps = new List<string>();

            foreach (var key in new[] { SDL_Keycode.SDLK_RIGHT, SDL_Keycode.SDLK_LEFT, SDL_Keycode.SDLK_LEFT, SDL_Keycode.SDLK_HOME, SDL_Keycode.SDLK_END, SDL_Keycode.SDLK_DOWN, SDL_Keycode.SDLK_DELETE })
            {
                Type(key);
                steps.Add(Tabs.Selected!.Title);
            }

            await Assert.That(string.Join(' ', steps)).IsEqualTo("a c b a c c c");
            await Assert.That(GetFocused()).IsEqualTo("Tabs");
            await Assert.That(Tabs.Tabs.Count).IsEqualTo(3);

            Type(SDL_Keycode.SDLK_TAB);
            await Assert.That(GetFocused()).IsEqualTo("Button");
        }

        [Test]
        public async Task BarLosesTheFocusWithItsLastTab()
        {
            OpenTabs(1);
            Post(() => Content.Act(Content.Describe().Single(static entry => entry.Role == Role.TabList), ControlAction.Focus));
            var focused = GetFocused();

            Type(SDL_Keycode.SDLK_W, Ctrl);
            Type(SDL_Keycode.SDLK_LEFT);
            Type(SDL_Keycode.SDLK_RIGHT);

            await Assert.That(focused).IsEqualTo("Tabs");
            await Assert.That(GetFocused()).IsEqualTo("None");
            await Assert.That(Platform.WindowTitle).IsEqualTo("Source 2 Viewer");

            Type(SDL_Keycode.SDLK_TAB);
            await Assert.That(GetFocused()).IsEqualTo("Menu bar");
        }

        [Test]
        public async Task KeysOfTheFocusedBarKeepTheFocusWhenATabHasLoaded()
        {
            var reading = new TaskCompletionSource();
            OpenTabs(1);
            var slow = TestApp.CreateTab("slow", async (tab, job) =>
            {
                await job.Wait(reading.Task);
                return new TestView(tab, static ui => ui.Button("Slow"));
            });
            Post(() =>
            {
                Tabs.Add(slow);
                Content.Act(Content.Describe().Single(static entry => entry.Role == Role.TabList), ControlAction.Focus);
            });

            // Asks for the focus, which the tab can't take yet
            Type(SDL_Keycode.SDLK_9, Ctrl);
            Type(SDL_Keycode.SDLK_LEFT);
            reading.SetResult();
            TestApp.RunUntil(() => slow.State == TabState.Ready);
            Type(SDL_Keycode.SDLK_RIGHT);

            await Assert.That(Describe()).IsEqualTo("a [slow]");
            await Assert.That(GetFocused()).IsEqualTo("Tabs");
        }

        [Test]
        public async Task TextFieldKeepsTheCaretWhileTheTabIsHidden()
        {
            var text = "";
            TestApp.OpenTab("a", ui => ui.TextField("Text", ref text));
            TestApp.OpenTab("b");
            Type(SDL_Keycode.SDLK_1, Ctrl);
            Input.TypeText("ac");
            Type(SDL_Keycode.SDLK_LEFT);

            Type(SDL_Keycode.SDLK_TAB, Ctrl);
            Type(SDL_Keycode.SDLK_TAB, Ctrl);
            Input.TypeText("b");
            TestApp.RunFrame();

            await Assert.That(text).IsEqualTo("abc");
        }

        [Test]
        public async Task ClosingGoesBackToTheOpenerOrToTheNeighbour()
        {
            OpenTabs(4);
            Post(() => Tabs.Select(Tabs.Tabs[0]));
            var opener = Tabs.Selected;

            Tab OpenFrom(string title, Tab? openedFrom)
            {
                var tab = TestApp.CreateTab(title, static (tab, _) => Task.FromResult<View>(new TestView(tab)));
                tab.OpenedFrom = openedFrom;
                Post(() => Tabs.Add(tab));
                return tab;
            }

            // One tab opens another, and closing both leads back
            var x = OpenFrom("x", opener);
            OpenFrom("y", x);
            var opened = Describe();
            Type(SDL_Keycode.SDLK_W, Ctrl);
            var afterFirst = Describe();
            Type(SDL_Keycode.SDLK_W, Ctrl);
            var afterSecond = Describe();

            // The user goes elsewhere and comes back, so the neighbour is next
            OpenFrom("z", Tabs.Tabs[3]);
            Type(SDL_Keycode.SDLK_2, Ctrl);
            Type(SDL_Keycode.SDLK_1, Ctrl);
            Type(SDL_Keycode.SDLK_2, Ctrl);
            Type(SDL_Keycode.SDLK_W, Ctrl);
            var afterMoving = Describe();
            Type(SDL_Keycode.SDLK_9, Ctrl);
            Type(SDL_Keycode.SDLK_W, Ctrl);

            await Assert.That(opened).IsEqualTo("a x [y] b c d");
            await Assert.That(afterFirst).IsEqualTo("a [x] b c d");
            await Assert.That(afterSecond).IsEqualTo("[a] b c d");
            await Assert.That(afterMoving).IsEqualTo("a [b] c d");
            await Assert.That(Describe()).IsEqualTo("a b [c]");
        }

        [Test]
        public async Task TwoPanesKeepTheirTabsApart()
        {
            var left = Tabs;
            var right = new TabList(App);
            var text = "";
            App.Pane = new Pane(new Pane(left), new Pane(right));

            TestApp.OpenTab("a", static ui => ui.Button("In a"), left);
            TestApp.OpenTab("b", ui => ui.TextField("In b", ref text), left);
            TestApp.OpenTab("c", static ui => ui.Button("In c"), right);
            TestApp.OpenTab("d", static ui => ui.Button("In d"), right);

            var bars = Content.Describe().Where(static entry => entry.Role == Role.TabList).Select(static entry => entry.Bounds).ToArray();
            Input.Click(Find("In b"));
            Input.TypeText("x");
            TestApp.RunFrame();
            var used = App.ActiveTab!.Title;
            var windowTitle = Platform.WindowTitle;
            Click(GetMiddle(GetPlace("c")));

            await Assert.That(bars[0]).IsEqualTo(new Rectangle(70, 38, 400, 32));
            await Assert.That(bars[1]).IsEqualTo(new Rectangle(470, 38, 400, 32));
            await Assert.That(text).IsEqualTo("x");
            await Assert.That(used).IsEqualTo("b");
            await Assert.That(windowTitle).IsEqualTo("Source 2 Viewer - b");
            await Assert.That(Describe(left)).IsEqualTo("a [b]");
            await Assert.That(Describe(right)).IsEqualTo("[c] d");
            await Assert.That(GetFocused()).IsEqualTo("In c");
            await Assert.That(App.ActiveTab!.Title).IsEqualTo("c");

            // The shortcut is for the pane that was used last
            Type(SDL_Keycode.SDLK_W, Ctrl);
            await Assert.That(Describe(left)).IsEqualTo("a [b]");
            await Assert.That(Describe(right)).IsEqualTo("[d]");

            // A tab that was opened from the other pane passes the selection to the neighbour
            TestApp.OpenTab("e", tabs: right).OpenedFrom = left.Tabs[0];
            Type(SDL_Keycode.SDLK_W, Ctrl);
            await Assert.That(Describe(left)).IsEqualTo("a [b]");
            await Assert.That(Describe(right)).IsEqualTo("[d]");
        }

        [Test]
        [Arguments(false)]
        [Arguments(true)]
        public async Task ContentNeverMovesTheTabs(bool hasTwoPanes)
        {
            var left = Tabs;
            var right = new TabList(App);

            if (hasTwoPanes)
            {
                App.Pane = new Pane(new Pane(left), new Pane(right));
                TestApp.OpenTab("right", tabs: right);
            }

            TestApp.OpenTab("small", tabs: left);
            TestApp.OpenTab("long title of the third tab", tabs: left);
            TestApp.OpenTab("large", static ui => ui.Add<TestBox>(Role.Label, "Content", nameof(TabBarTest), 1).SetSize(900, 700), left);
            TestApp.Window.RequestFrame(new Size(390, 376), 1);

            var places = new List<string>();

            foreach (var tab in left.Tabs)
            {
                Post(() => left.Select(tab));
                places.Add(string.Join(' ', Content.Describe().Where(static entry => entry.Name != "Content" && !entry.Name.EndsWith(" Close", StringComparison.Ordinal)).Select(static entry => $"{entry.Name} {entry.Bounds}")));
            }

            var content = Find("Content");

            await Assert.That(places.Distinct().Count()).IsEqualTo(1);
            await Assert.That(GetPlace("large").Right).IsLessThanOrEqualTo(390);
            await Assert.That(content.Place).IsEqualTo(new Rectangle(0, 70, 900, 700));
            await Assert.That(content.Clip).IsEqualTo(new Rectangle(0, 70, hasTwoPanes ? 195 : 390, 306));
        }

        [Test]
        public async Task FirstTabHasBothLowerCorners()
        {
            OpenTabs(2);
            Post(() => Tabs.Select(Tabs.Tabs[0]));

            // Each corner is a ring that is cut to 8 beside the tab and 8 inside
            var corners = new List<string>();

            foreach (var rect in Content.DrawList.Rects)
            {
                if (rect.Texture == TextureKind.None && rect.LineWidth == 8)
                {
                    corners.Add($"{rect.Clip.X} {rect.Clip.Z}");
                }
            }

            await Assert.That(string.Join(", ", corners)).IsEqualTo("64 80, 264 280");
        }

        [Test]
        public async Task ScrolledSelectedTabIsCutAtTheEndOfTheBar()
        {
            OpenTabs(40);
            var leftArrow = new Point(Width - 34, 54);
            var rightArrow = new Point(Width - 12, 54);

            // The last tab gives an offset that is no multiple of the distance between two tabs
            for (var i = 0; i < 10; i++)
            {
                Click(leftArrow);
            }

            var selected = Tabs.Tabs.First(tab => GetPlace(tab.Title).X >= 70);
            Post(() => Tabs.Select(selected));

            while (GetPlace(selected.Title).X >= 70)
            {
                Click(rightArrow);
            }

            var place = GetPlace(selected.Title);
            var clips = new List<float>();

            foreach (var rect in Content.DrawList.Rects)
            {
                if (rect.Place.X < 70 && rect.Place.Z >= place.Right && rect.Place.Y >= 38 && rect.Place.W <= 70)
                {
                    clips.Add(rect.Clip.X);
                }
            }

            await Assert.That(place.Right).IsGreaterThan(70);
            await Assert.That(clips).IsNotEmpty();
            await Assert.That(clips.Min()).IsEqualTo(70);
        }

        [Test]
        public async Task ToolsSelectAndCloseTabs()
        {
            OpenTabs(3);
            Post(() => Content.Act(Content.Describe().Single(static entry => entry.Name == "a"), ControlAction.Select));
            var selected = Content.Describe().Single(static entry => entry.IsSelected).Name;
            Post(() => Content.Act(Content.Describe().Single(static entry => entry.Name == "b"), ControlAction.Close));

            await Assert.That(selected).IsEqualTo("a");
            await Assert.That(Describe()).IsEqualTo("[a] c");
        }

        [Test]
        [Arguments(1f, 24)]
        [Arguments(1.5f, 36)]
        public async Task IconsAndTabsFollowTheScale(float scale, int iconSize)
        {
            OpenTabs(1);
            TestApp.Window.RequestFrame(new Size(1600, 900), scale);
            TestApp.RunFrame();
            TestApp.RunUntilIconsShow();

            var tab = GetPlace("a");
            var icon = Content.DrawList.Rects.ToArray().Last(static rect => rect.Texture == TextureKind.ColorGlyph).Place;

            await Assert.That(tab.Size).IsEqualTo(new Size((int)(200 * scale), (int)(32 * scale)));
            await Assert.That(icon).IsEqualTo(new Vector4(tab.X + 4 * scale, tab.Y + 4 * scale, tab.X + 4 * scale + iconSize, tab.Y + 4 * scale + iconSize));
        }

        [Test]
        [Arguments(5)]
        [Arguments(40)]
        public void RepeatedFrameAllocatesNothing(int count)
        {
            OpenTabs(count);
            Input.MoveTo(new Point(100, 54));
            TestApp.RunFrame();

            var wide = new Size(Width, 600);
            var narrow = new Size(Width - 100, 600);

            RepeatedFrame.AllocatesNothing(() =>
            {
                Content.Build(wide, 1, TimeSpan.Zero);
                Content.Build(narrow, 1, TimeSpan.Zero);
            });
        }
    }
}
