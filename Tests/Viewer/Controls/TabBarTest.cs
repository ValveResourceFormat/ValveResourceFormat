using System.Drawing;
using System.Linq;
using System.Threading.Tasks;
using SDL;
using ValveResourceFormat.App.Main;
using ValveResourceFormat.UI.Controls;
using ValveResourceFormat.UI.Core;

namespace Tests.Viewer
{
    /// <summary>Tests of selecting and closing tabs with mouse and keys, and of the widths and places in the tab bar.</summary>
    public sealed class TabBarTest : IDisposable
    {
        private const SDL_Keymod Ctrl = SDL_Keymod.SDL_KMOD_LCTRL;

        private readonly TestApp TestApp = new(new TestPlatform(), new Size(870, 600));

        private TabList Tabs => TestApp.App.ActiveTabs;

        private TestInput Input => TestApp.Input;

        public TabBarTest() => TestApp.ShowMainPage();

        public void Dispose() => TestApp.Dispose();

        private int GetWidth(string tab) => TestApp.Find(tab).Place.Width;

        private void Click(Point point)
        {
            Input.Click(point);
            TestApp.RunFrame();
        }

        [Test]
        public async Task QuickClicksOnOneSpotCloseOneTabEach()
        {
            TestApp.OpenTabs(9);
            var width = GetWidth("c");
            Input.MoveTo(TestApp.Find("c Close"));

            // Without a move of the pointer in between
            for (var i = 0; i < 4; i++)
            {
                Input.Press();
                Input.Release();
                TestApp.RunFrame();
            }

            var closed = TestApp.Titles;
            var heldWidth = GetWidth("a");
            Input.MoveTo(new Point(400, 400));
            TestApp.RunFrame();

            await Assert.That(closed).IsEqualTo("a b g h [i]");

            // Tabs that share the width can differ by a pixel
            await Assert.That(heldWidth).IsBetween(width - 1, width + 1);
            await Assert.That(GetWidth("a")).IsGreaterThan(width + 1);
        }

        [Test]
        public async Task NarrowTabIsSelectedAndNotClosedByADoubleClick()
        {
            TestApp.OpenTabs(21);
            var tab = Tabs.Tabs.Single(static tab => tab.Title == "e");
            var last = Tabs.Selected;

            // Only the selected tab is wide enough for the close button
            TestApp.Run(() => Tabs.Select(tab));
            var place = TestApp.Find("e Close").Place;
            var closeButton = place.Location + place.Size / 2;
            TestApp.Run(() => Tabs.Select(last));
            var isHidden = TestApp.Find("e Close").IsHidden;

            Click(closeButton);
            Click(closeButton);

            await Assert.That(isHidden).IsTrue();
            await Assert.That(Tabs.Selected).IsSameReferenceAs(tab);
            await Assert.That(TestApp.OpenedTabs.Length).IsEqualTo(21);

            Input.Time += TimeSpan.FromSeconds(1);
            Click(closeButton);
            await Assert.That(TestApp.OpenedTabs.Length).IsEqualTo(20);
        }

        [Test]
        public async Task PlusButtonIgnoresQuickClicksAfterTheLastTabCloses()
        {
            TestApp.OpenTabs(22);
            var button = TestApp.FindEntry("Explorer", Role.Button).Control;
            var place = TestApp.Find("v Close").Place;
            var closeButton = place.Location + place.Size / 2;

            for (var i = 0; i < 3; i++)
            {
                Click(closeButton);
            }

            await Assert.That(button.Place.Contains(closeButton)).IsTrue();
            await Assert.That(TestApp.OpenedTabs.Length).IsEqualTo(21);
        }

        [Test]
        public async Task HeldKeyClosesOneTabAndGoesOnSelecting()
        {
            TestApp.OpenTabs(4);

            for (var i = 0; i < 3; i++)
            {
                Input.PressKey(SDL_Keycode.SDLK_W, Ctrl, isRepeat: i > 0);
                TestApp.RunFrame();
            }

            var closed = TestApp.Titles;

            for (var i = 0; i < 2; i++)
            {
                Input.PressKey(SDL_Keycode.SDLK_TAB, Ctrl, isRepeat: i > 0);
                TestApp.RunFrame();
            }

            await Assert.That(closed).IsEqualTo("a b [c]");
            await Assert.That(TestApp.Titles).IsEqualTo("[a] b c");
        }

        [Test]
        public async Task KeysOfTheFocusedBarKeepTheFocusWhenATabHasLoaded()
        {
            var reading = new TaskCompletionSource();
            TestApp.OpenTabs(1);
            var slow = TestApp.CreateTab("slow", async (tab, job) =>
            {
                await job.Wait(reading.Task);
                return new TestView(tab, static ui => ui.Button("Slow"));
            });
            TestApp.Post(() => Tabs.Add(slow));
            TestApp.Focus("Tabs");

            // Asks for the focus, which the tab can't take yet
            TestApp.Type(SDL_Keycode.SDLK_9, Ctrl);
            TestApp.Type(SDL_Keycode.SDLK_LEFT);
            reading.SetResult();
            TestApp.RunUntil(() => slow.View != null);
            TestApp.Type(SDL_Keycode.SDLK_RIGHT);

            await Assert.That(TestApp.Titles).IsEqualTo("a [slow]");
            await Assert.That(TestApp.FocusedName).IsEqualTo("Tabs");
        }

        [Test]
        public async Task ClosingGoesBackToTheOpenerOrToTheNeighbour()
        {
            TestApp.OpenTabs(4);
            TestApp.Run(() => Tabs.Select(TestApp.OpenedTabs[0]));
            var opener = Tabs.Selected;

            Tab OpenFrom(string title, Tab? openedFrom)
            {
                var tab = TestApp.CreateTab(title, static (tab, _) => Task.FromResult<View>(new TestView(tab)));
                tab.OpenedFrom = openedFrom;
                TestApp.Run(() => Tabs.Add(tab));
                return tab;
            }

            // One tab opens another, and closing both leads back
            var x = OpenFrom("x", opener);
            OpenFrom("y", x);
            var opened = TestApp.Titles;
            TestApp.Type(SDL_Keycode.SDLK_W, Ctrl);
            var afterFirst = TestApp.Titles;
            TestApp.Type(SDL_Keycode.SDLK_W, Ctrl);
            var afterSecond = TestApp.Titles;

            // The user goes elsewhere and comes back, so the neighbour is next
            OpenFrom("z", TestApp.OpenedTabs[3]);
            TestApp.Type(SDL_Keycode.SDLK_3, Ctrl);
            TestApp.Type(SDL_Keycode.SDLK_2, Ctrl);
            TestApp.Type(SDL_Keycode.SDLK_3, Ctrl);
            TestApp.Type(SDL_Keycode.SDLK_W, Ctrl);
            var afterMoving = TestApp.Titles;
            TestApp.Type(SDL_Keycode.SDLK_9, Ctrl);
            TestApp.Type(SDL_Keycode.SDLK_W, Ctrl);

            await Assert.That(opened).IsEqualTo("a x [y] b c d");
            await Assert.That(afterFirst).IsEqualTo("a [x] b c d");
            await Assert.That(afterSecond).IsEqualTo("[a] b c d");
            await Assert.That(afterMoving).IsEqualTo("a [b] c d");
            await Assert.That(TestApp.Titles).IsEqualTo("a b [c]");
        }
    }
}
