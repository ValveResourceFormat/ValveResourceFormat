using System.Drawing;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading.Tasks;
using SDL;
using ValveResourceFormat.App.Main;
using ValveResourceFormat.UI.Core;

namespace Tests.Viewer
{
    /// <summary>Tests of tabs that are dragged, and of input while the picture of the tabs still moves.</summary>
    public sealed class TabMotionTest : IDisposable
    {
        private static readonly Size WindowSize = new(870, 600);

        private readonly TestPlatform Platform = new();
        private readonly TestApp TestApp;

        /// <summary>Time of the last frame.</summary>
        private TimeSpan Time;

        private TabList Tabs => TestApp.App.ActiveTabs;

        private TestInput Input => TestApp.Input;

        private UiWindow Content => TestApp.Content;

        public TabMotionTest()
        {
            Platform.InputSettings = Platform.InputSettings with { RunsTransitions = true, DragDistance = 4 };
            TestApp = new TestApp(Platform, WindowSize);
            TestApp.ShowMainPage();
        }

        public void Dispose() => TestApp.Dispose();

        private void OpenTabs(int count)
        {
            TestApp.OpenTabs(count);
            Wait(1000);
        }

        private void Wait(int milliseconds)
        {
            Time += TimeSpan.FromMilliseconds(milliseconds);
            Input.Time = Time;
            TestApp.RunFrame(Time);
        }

        private string Titles => string.Join(' ', Tabs.Tabs.Select(static tab => tab.Title));

        /// <summary>Titles of the tabs in the order of their places.</summary>
        private string TitlesOnScreen => string.Join(' ', Content.Describe().Where(static entry => entry.Role == Role.Tab).OrderBy(static entry => entry.Bounds.X).Select(static entry => entry.Name));

        private Rectangle[] Places => [.. Content.Describe().Where(static entry => entry.Role == Role.Tab).Select(static entry => entry.Bounds)];

        /// <summary>Presses a tab, and moves the pointer without a release.</summary>
        private void Drag(string tab, int distance)
        {
            var place = TestApp.Find(tab).Place;
            var start = place.Location + place.Size / 2;
            Input.MoveTo(start);
            Input.Press();
            Wait(10);
            Input.MoveTo(start + new Size(distance, 0));
            Wait(10);
        }

        [Test]
        public async Task InputGoesByTheFinalPlacesWhileTabsMove()
        {
            OpenTabs(9);
            Input.Click(TestApp.Find("c Close"));
            Wait(10);

            var whileMoving = Places;
            var isMoving = Content.WakeTime == Time;
            Wait(1000);
            var afterwards = Places;

            // The new tab is there at once, although the picture has no width yet
            TestApp.Post(() =>
            {
                Tabs.Add(TestApp.CreateTab("x", static (tab, _) => Task.FromResult<View>(new TestView(tab))));
                Tabs.Select(TestApp.OpenedTabs[0]);
            });
            Wait(10);
            Input.Click(TestApp.Find("x"));
            Wait(10);

            await Assert.That(isMoving).IsTrue();
            await Assert.That(whileMoving.SequenceEqual(afterwards)).IsTrue();
            await Assert.That(Tabs.Selected.Title).IsEqualTo("x");

            // Nothing is drawn any more after the end
            Input.MoveTo(new Point(400, 400));
            Wait(10);
            Wait(1000);
            Wait(1000);
            await Assert.That(Content.WakeTime).IsNull();
        }

        /// <summary>No frame ends the motion of the tab bar after that.</summary>
        [Test]
        public async Task TabThatClosesBeforeTheWindowIsMinimizedIsFreed()
        {
            OpenTabs(3);
            var closed = CloseAndMinimize();
            GC.Collect();
            await Assert.That(closed.IsAlive).IsFalse();

            [MethodImpl(MethodImplOptions.NoInlining)]
            WeakReference CloseAndMinimize()
            {
                var tab = new WeakReference(TestApp.OpenedTabs[1]);
                Input.Click(TestApp.Find("b Close"));
                Wait(10);
                TestApp.Window.IsMinimized = true;
                Wait(10);
                return tab;
            }
        }

        [Test]
        [Arguments("Console", 9999, "Console a b c d e")]
        [Arguments("b", 1, "Console a b c d e")]
        [Arguments("b", 110, "Console a c b d e")]
        [Arguments("b", 9999, "Console a c d e b")]
        [Arguments("d", -110, "Console a b d c e")]
        [Arguments("d", -9999, "Console d a b c e")]
        public async Task DroppedTabChangesTheOrder(string tab, int distance, string expected)
        {
            OpenTabs(5);
            Drag(tab, distance);
            var before = (Titles, TitlesOnScreen);
            Input.Release();
            Wait(10);

            await Assert.That(before).IsEqualTo(("Console a b c d e", expected));
            await Assert.That((Titles, TitlesOnScreen)).IsEqualTo((expected, expected));
            await Assert.That(Tabs.Selected.Title).IsEqualTo(tab);
        }

        [Test]
        [Arguments(1, "Console")]
        [Arguments(3, "Console a b")]
        public async Task DragEndsWhenTheTabCloses(int count, string expected)
        {
            OpenTabs(count);
            Drag(TestApp.OpenedTabs[^1].Title, -9999);
            Input.Type(SDL_Keycode.SDLK_W, SDL_Keymod.SDL_KMOD_LCTRL);
            Wait(10);
            Input.MoveTo(new Point(20, 50));
            Wait(10);
            Input.Release();
            Wait(1000);

            await Assert.That((Titles, TitlesOnScreen)).IsEqualTo((expected, expected));
        }

        [Test]
        [Arguments(true)]
        [Arguments(false)]
        public async Task CancelledDragPutsTheTabBack(bool byKey)
        {
            OpenTabs(5);
            Drag("b", 9999);

            if (byKey)
            {
                Input.Type(SDL_Keycode.SDLK_ESCAPE);
            }
            else
            {
                Input.Send(SDL_EventType.SDL_EVENT_WINDOW_FOCUS_LOST);
            }

            Wait(10);

            // The button is still held
            Input.MoveTo(new Point(20, 50));
            Wait(10);
            Input.Release();
            Wait(10);

            await Assert.That((Titles, TitlesOnScreen)).IsEqualTo(("Console a b c d e", "Console a b c d e"));
        }
    }
}
