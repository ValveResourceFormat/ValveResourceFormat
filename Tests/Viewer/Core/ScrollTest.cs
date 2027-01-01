using System.Drawing;
using System.Linq;
using System.Threading.Tasks;
using SDL;
using ValveResourceFormat.UI.Controls;
using ValveResourceFormat.UI.Core;
using ValveResourceFormat.UI.Drawing;

namespace Tests.Viewer
{
    /// <summary>Tests of areas that scroll, from the event of SDL to the place of the content.</summary>
    public sealed class ScrollTest : IDisposable
    {
        private const int WindowHeight = 200;

        private readonly TestPlatform Platform = new();
        private readonly TestApp TestApp;

        /// <summary>Builder of the window, set in each build.</summary>
        private Ui? Ui;

        /// <summary>Height of the box in the content, in pixels.</summary>
        private int BoxHeight = 1000;

        private TimeSpan Time = TimeSpan.FromSeconds(100);

        private TestInput Input => TestApp.Input;

        private UiWindow Content => TestApp.Content;

        public ScrollTest()
        {
            TestApp = new TestApp(Platform, new Size(300, WindowHeight));
        }

        public void Dispose() => TestApp.Dispose();

        private void Show(Action<Ui> build)
        {
            TestApp.App.Windows[0].BuildContent = ui =>
            {
                Ui = ui;
                build(ui);
            };

            Content.SetOutdated();
            RunFrame();
        }

        /// <summary>Shows an area over the whole window, with a box inside.</summary>
        private void ShowBox()
        {
            BoxHeight = 1000;

            Show(ui =>
            {
                using (ui.Scroll("Area"))
                {
                    AddBox(ui, "Box", BoxHeight, 1);
                }
            });
        }

        /// <summary>Changes the height of the box in the shown content.</summary>
        private void ResizeBox(int height)
        {
            BoxHeight = height;
            Content.SetOutdated();
            RunFrame();
        }

        [Test]
        public async Task FocusOutlineAtTheEdgeOfAnAreaIsWhole()
        {
            Show(ui =>
            {
                using (ui.Scroll("Area"))
                {
                    ui.NextLooks(new ControlLook(ControlState.Normal, HasFocusRing: true));
                    ui.Button("Button");
                }
            });

            // The outline is the only line wider than a thin one
            var outline = Content.DrawList.Rects.ToArray().Single(static rect => rect.LineWidth > 1);

            await Assert.That(outline.Clip.X).IsLessThanOrEqualTo(outline.Place.X);
            await Assert.That(outline.Clip.Y).IsLessThanOrEqualTo(outline.Place.Y);
            await Assert.That(outline.Clip.Z).IsGreaterThanOrEqualTo(outline.Place.Z);
            await Assert.That(outline.Clip.W).IsGreaterThanOrEqualTo(outline.Place.W);
        }

        [Test]
        public async Task WheelScrollsAtOnceAfterANativeDialog()
        {
            ShowBox();
            Content.HasNativeDialog = true;

            // The first move over the window arrives before the app knows that the dialog has closed
            Input.MoveTo(new Point(10, 10));
            RunFrame();
            Content.HasNativeDialog = false;
            Input.TurnWheel(-1);
            Wait(1);

            await Assert.That(Content.Describe().Single(static entry => entry.Name == "Area").ScrollPosition).IsGreaterThan(0);
        }

        private static void AddBox(Ui ui, string name, int height, int line)
            => ui.Add<TestBox>(Role.Icon, name, nameof(ScrollTest), line).SetSize(50, height);

        private void RunFrame() => TestApp.RunFrame(Time);

        private void Wait(double seconds)
        {
            Time += TimeSpan.FromSeconds(seconds);
            RunFrame();
        }

        private void PressKey(SDL_Keycode key)
        {
            Input.Type(key);
            RunFrame();
        }

        private void Turn(float notches)
        {
            Input.TurnWheel(notches);
            RunFrame();
        }

        private ControlEntry Find(string name) => Content.Describe().Single(entry => entry.Name == name);

        private int GetPosition(string area = "Area") => Find(area).ScrollPosition;

        [Test]
        public async Task SmallStepsAddUpToANotch()
        {
            ShowBox();
            Input.MoveTo(new Point(10, 10));
            Turn(-1);
            var notch = GetPosition();
            Turn(1);

            // Many in one frame and one in each frame
            for (var i = 0; i < 20; i++)
            {
                Input.TurnWheel(-0.025f);
            }

            RunFrame();
            var half = GetPosition();

            for (var i = 0; i < 20; i++)
            {
                Turn(-0.025f);
            }

            await Assert.That(half).IsEqualTo(notch / 2);
            await Assert.That(GetPosition()).IsEqualTo(notch);
        }

        [Test]
        [Arguments(true)]
        [Arguments(false)]
        public async Task KeysScrollAfterTheFocusedControlIsGone(bool isRemoved)
        {
            var isPressed = false;

            Show(ui =>
            {
                using (ui.Scroll("Area"))
                {
                    if (!isPressed || !isRemoved)
                    {
                        using (ui.Disable(isPressed))
                        {
                            isPressed |= ui.Button("Once");
                        }
                    }

                    AddBox(ui, "Box", 1000, 1);
                }
            });

            PressKey(SDL_Keycode.SDLK_TAB);
            PressKey(SDL_Keycode.SDLK_RETURN);
            PressKey(SDL_Keycode.SDLK_PAGEDOWN);

            await Assert.That(isPressed).IsTrue();
            await Assert.That(GetPosition()).IsEqualTo(WindowHeight);
        }

        /// <summary>Shows an area that is 100 pixels high, with a box, inside of an area that fills the window.</summary>
        private void ShowNestedAreas(int innerHeight) => Show(ui =>
        {
            using (ui.Scroll("Outer"))
            {
                using (ui.OpenContainer(new LayoutStyle { Width = Sizing.Grow, Height = Sizing.Fixed(100) }, nameof(ScrollTest), 1))
                using (ui.Scroll("Inner"))
                {
                    AddBox(ui, "Box", innerHeight, 1);
                    ui.Button("Last");
                }

                AddBox(ui, "Below", 1000, 2);
            }
        });

        [Test]
        [Arguments(0, 50, "Outer")]
        [Arguments(1, 50, "Inner")]
        [Arguments(0, 60, "Inner")]
        public async Task AreaThatSlidesUnderThePointerScrollsOnlyInANewTurn(double pause, int pointerY, string expected)
        {
            Platform.InputSettings = Platform.InputSettings with { DragDistance = 4 };
            ShowNestedAreas(innerHeight: 200);
            Input.MoveTo(new Point(10, 150));
            Turn(-1);

            // The wheel moves the inner area below the pointer
            Input.MoveTo(new Point(10, 50));
            Turn(1);
            var isBack = GetPosition("Outer") == 0;

            Input.Time += TimeSpan.FromSeconds(pause);
            Input.MoveTo(new Point(10, pointerY));
            Turn(-1);

            var other = expected == "Outer" ? "Inner" : "Outer";
            await Assert.That(isBack).IsTrue();
            await Assert.That(GetPosition(expected)).IsGreaterThan(0);
            await Assert.That(GetPosition(other)).IsEqualTo(0);
        }

        [Test]
        public async Task WheelStaysInTheInnermostAreaThatCanScroll()
        {
            ShowNestedAreas(innerHeight: 200);
            Input.MoveTo(new Point(10, 10));
            Turn(-20);
            var inside = (GetPosition("Inner") == Find("Inner").ScrollRange, GetPosition("Outer"));
            Input.MoveTo(new Point(10, 150));
            Turn(-1);
            var below = GetPosition("Outer");

            ShowNestedAreas(innerHeight: 10);
            Input.MoveTo(new Point(10, 10));
            Turn(1);

            await Assert.That(inside).IsEqualTo((true, 0));
            await Assert.That(below).IsGreaterThan(0);
            await Assert.That(Find("Inner").ScrollRange).IsEqualTo(0);
            await Assert.That(GetPosition("Outer")).IsEqualTo(0);
        }

        [Test]
        public async Task PositionFollowsTheSizeOfWindowAndContent()
        {
            ShowBox();
            Input.MoveTo(new Point(10, 10));
            Turn(-100);
            var end = GetPosition();

            TestApp.Window.RequestFrame(new Size(300, 400), 1);
            RunFrame();
            var higher = (GetPosition(), Find("Box").Bounds.Bottom);

            ResizeBox(500);
            var shorter = (GetPosition(), Find("Box").Bounds.Bottom);

            ResizeBox(1000);
            var longer = GetPosition();

            TestApp.Window.RequestFrame(new Size(600, 800), 2);
            ResizeBox(2000);

            await Assert.That(end).IsEqualTo(800);
            await Assert.That(higher).IsEqualTo((600, 400));
            await Assert.That(shorter).IsEqualTo((100, 400));
            await Assert.That(longer).IsEqualTo(100);

            // The same content at twice the scale
            await Assert.That(GetPosition()).IsEqualTo(200);
        }

        [Test]
        public async Task ScrollbarTakesSpaceOnlyOnceAndWrapsTheTextAgain()
        {
            Show(static ui =>
            {
                using (ui.Scroll("Area"))
                {
                    ui.Label(string.Join(' ', Enumerable.Repeat("word", 200)), wraps: true);
                }
            });

            var first = Find("Area").ScrollRange;
            var width = ((ScrollArea)Find("Area").Control).ContentPlace.Width;

            for (var i = 0; i < 3; i++)
            {
                Content.SetOutdated();
                RunFrame();
            }

            await Assert.That(width).IsEqualTo(300 - Theme.ScrollbarWidth);
            await Assert.That(Find("Area").ScrollRange).IsEqualTo(first);
            await Assert.That(Content.WakeTime).IsNull();
        }

        [Test]
        public async Task MotionEndsAtThePositionThatToolsReportAtOnce()
        {
            Platform.InputSettings = Platform.InputSettings with { RunsTransitions = true };
            ShowBox();
            Input.MoveTo(new Point(10, 10));
            Turn(-1);
            var reported = (GetPosition(), Find("Box").Bounds.Y);
            var painted = Find("Box").Control.Place.Y;

            Wait(0.05);
            var middle = Find("Box").Control.Place.Y;

            // The next notch goes on from there
            Turn(-1);
            var next = Find("Box").Control.Place.Y;
            Wait(1);
            var end = Find("Box").Control.Place.Y;

            // A small step of a touchpad scrolls at once
            Turn(-0.5f);
            var small = Find("Box").Control.Place.Y;

            var notch = reported.Item1;
            await Assert.That(reported.Item2).IsEqualTo(-notch);
            await Assert.That(painted).IsEqualTo(0);
            await Assert.That(middle).IsLessThan(0).And.IsGreaterThan(-notch);
            await Assert.That(next).IsEqualTo(middle);
            await Assert.That(end).IsEqualTo(-2 * notch);
            await Assert.That(small).IsEqualTo(-2 * notch - notch / 2);
            await Assert.That(Content.WakeTime).IsNull();
        }
    }
}
