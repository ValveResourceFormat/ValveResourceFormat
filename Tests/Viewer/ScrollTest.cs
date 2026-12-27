using System.Drawing;
using System.Linq;
using System.Threading.Tasks;
using SDL;
using ValveResourceFormat.App.Configuration;
using ValveResourceFormat.UI.Controls;
using ValveResourceFormat.UI.Core;
using ValveResourceFormat.UI.Drawing;

namespace Tests.Viewer
{
    /// <summary>Tests of areas that scroll, from the event of SDL to the place of the content.</summary>
    public sealed class ScrollTest : IDisposable
    {
        private const int WindowHeight = 200;

        private static readonly string[] ButtonNames = [.. Enumerable.Range(0, 10).Select(static i => $"Button {i}")];

        private readonly TestPlatform Platform = new();
        private readonly TestApp TestApp;

        /// <summary>Builder of the window, set in each build.</summary>
        private Ui? Ui;

        /// <summary>Height of the box in the content, in pixels.</summary>
        private int BoxHeight = 1000;

        private TimeSpan Time = TimeSpan.FromSeconds(100);

        private TestInput Input => TestApp.Input;

        private UiWindow Content => TestApp.App.Windows[0].Content;

        /// <summary>Height of a line of text, which an arrow key scrolls.</summary>
        private int LineHeight => TestApp.App.Fonts.GetLineHeight(new Scale(1).ToFontPixels(Theme.GetFontSize(TextSize.Normal)));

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
        private void ShowBox(int height = 1000)
        {
            BoxHeight = height;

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

        private static void AddBox(Ui ui, string name, int height, int line)
            => ui.Add<TestBox>(Role.Icon, name, nameof(ScrollTest), line).SetSize(50, height);

        /// <summary>Shows an area with ten buttons and space between them.</summary>
        private void ShowButtons() => Show(static ui =>
        {
            using (ui.Scroll("Area"))
            {
                foreach (var name in ButtonNames)
                {
                    using (ui.Item(name))
                    {
                        ui.Button(name);
                        AddBox(ui, "Space", 50, 1);
                    }
                }
            }
        });

        private void RunFrame() => TestApp.RunFrame(Time);

        private void Wait(double seconds)
        {
            Time += TimeSpan.FromSeconds(seconds);
            RunFrame();
        }

        private void PressKey(SDL_Keycode key, SDL_Keymod modifiers = SDL_Keymod.SDL_KMOD_NONE)
        {
            Input.Type(key, modifiers);
            RunFrame();
        }

        private void Turn(float notches)
        {
            Input.TurnWheel(notches);
            RunFrame();
        }

        private ControlEntry Find(string name) => Content.Describe().Single(entry => entry.Name == name);

        private int GetPosition(string area = "Area") => Find(area).ScrollPosition;

        /// <summary>Finds the thumb of an area in the painted rectangles.</summary>
        private Rectangle GetThumb()
        {
            var color = Theme.Current.ScrollThumb;
            var packed = (uint)(color.R | color.G << 8 | color.B << 16 | 255 << 24);
            var thumb = Content.DrawList.Rects.ToArray().Single(rect => rect.TopLeftColor == packed).Place;
            return Rectangle.FromLTRB((int)thumb.X, (int)thumb.Y, (int)thumb.Z, (int)thumb.W);
        }

        private void Focus(string name)
        {
            TestApp.App.UiQueue.Post(_ => Content.Act(Find(name), ControlAction.Focus), null);
            RunFrame();
            RunFrame();
        }

        [Test]
        public async Task ContentThatFitsHasNoScrollbar()
        {
            ShowBox(WindowHeight);
            Input.MoveTo(new Point(10, 10));
            Turn(-1);
            var track = Theme.Current.ScrollTrack;

            await Assert.That(Find("Area").ScrollRange).IsEqualTo(0);
            await Assert.That(Find("Box").Bounds.Y).IsEqualTo(0);
            await Assert.That(((ScrollArea)Find("Area").Control).ContentPlace.Width).IsEqualTo(300);
            await Assert.That(Content.DrawList.Rects.ToArray().Any(rect => rect.TopLeftColor == (uint)(track.R | track.G << 8 | track.B << 16 | 255 << 24))).IsFalse();
        }

        [Test]
        [Arguments(3, 3)]
        [Arguments(1, 1)]
        [Arguments(null, null)]
        public async Task NotchScrollsTheLinesOfTheSystem(int? lines, int? expectedLines)
        {
            Platform.InputSettings = Platform.InputSettings with { WheelLines = lines };
            ShowBox();
            Input.MoveTo(new Point(10, 10));
            Turn(-1);
            var down = GetPosition();
            Turn(-1);
            Turn(1);
            var back = GetPosition();
            Turn(20);
            var start = GetPosition();
            Turn(-100);

            await Assert.That(down).IsEqualTo(expectedLines * LineHeight ?? WindowHeight);
            await Assert.That(back).IsEqualTo(down);
            await Assert.That(start).IsEqualTo(0);
            await Assert.That(GetPosition()).IsEqualTo(1000 - WindowHeight);
            await Assert.That(Find("Box").Bounds.Bottom).IsEqualTo(WindowHeight);
        }

        [Test]
        public async Task SmallStepsAddUpToANotch()
        {
            ShowBox();
            Input.MoveTo(new Point(10, 10));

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

            await Assert.That(half).IsEqualTo(3 * LineHeight / 2);
            await Assert.That(GetPosition()).IsEqualTo(3 * LineHeight);
        }

        [Test]
        public async Task ShiftAndTheOtherDirectionDoNotScroll()
        {
            ShowBox();
            Input.MoveTo(new Point(10, 10));
            Input.TurnWheel(0, x: 1);
            Input.Held = SDL_Keymod.SDL_KMOD_LSHIFT;
            Turn(-1);
            var sideways = GetPosition();
            Input.Held = SDL_Keymod.SDL_KMOD_LCTRL;
            Turn(-1);

            await Assert.That(sideways).IsEqualTo(0);
            await Assert.That(GetPosition()).IsEqualTo(3 * LineHeight);
        }

        [Test]
        [Arguments(1000, 1f)]
        [Arguments(100_000, 1.5f)]
        [Arguments(2_000_000_000, 1f)]
        public async Task ThumbReachesBothEnds(int height, float scale)
        {
            TestApp.Window.RequestFrame(new Size(300, WindowHeight), scale);
            ShowBox(height);
            var thumb = GetThumb();
            var range = Find("Area").ScrollRange;

            Input.MoveTo(new Point(thumb.X + 1, thumb.Y + 5));
            Input.Press();
            RunFrame();
            var pressed = GetPosition();

            Input.MoveTo(new Point(thumb.X + 1, WindowHeight - thumb.Height + 5));
            RunFrame();
            var end = (GetPosition(), GetThumb().Bottom);

            // Beside the window
            Input.MoveTo(new Point(-50, -50));
            RunFrame();
            var start = (GetPosition(), GetThumb().Top);

            Input.MoveTo(new Point(-50, 1000));
            RunFrame();
            Input.Release();
            Input.MoveTo(new Point(10, 10));
            RunFrame();

            await Assert.That(thumb.Height).IsGreaterThanOrEqualTo((int)(24 * scale));
            await Assert.That(range).IsEqualTo(height - WindowHeight);
            await Assert.That(pressed).IsEqualTo(0);
            await Assert.That(end).IsEqualTo((range, WindowHeight));
            await Assert.That(start).IsEqualTo((0, 0));
            await Assert.That(GetPosition()).IsEqualTo(range);
        }

        [Test]
        public async Task ThumbThatGoesBackEndsAtTheSamePlace()
        {
            ShowBox(1_000_000);
            Input.MoveTo(new Point(10, 10));
            Turn(-100);
            var before = GetPosition();
            var thumb = GetThumb();

            Input.MoveTo(new Point(thumb.X + 1, thumb.Y + 5));
            Input.Press();
            Input.MoveTo(new Point(thumb.X + 1, thumb.Y + 25));
            RunFrame();
            var dragged = GetPosition();

            // The wheel doesn't end the drag
            Turn(-1);
            Input.MoveTo(new Point(thumb.X + 1, thumb.Y + 5));
            RunFrame();

            await Assert.That(dragged).IsGreaterThan(before + 100_000);
            await Assert.That(GetPosition()).IsEqualTo(before);
        }

        [Test]
        public async Task HeldPressOnTheTrackGoesByPagesUntilTheThumb()
        {
            ShowBox();
            Input.MoveTo(new Point(295, 150));
            Input.Press();
            RunFrame();
            var pressed = GetPosition();
            var wakeTime = Content.WakeTime;

            Wait(0.2);
            var beforeDelay = GetPosition();
            Wait(0.05);
            var repeated = GetPosition();

            for (var i = 0; i < 20; i++)
            {
                Wait(0.05);
            }

            var reached = GetPosition();
            var thumb = GetThumb();
            var sleeps = Content.WakeTime == null;
            Input.Release();
            Input.MoveTo(new Point(295, 1));
            Input.Press();
            Input.Release();
            RunFrame();
            Wait(1);

            await Assert.That(pressed).IsEqualTo(WindowHeight);
            await Assert.That(wakeTime).IsEqualTo(TimeSpan.FromSeconds(100.25));
            await Assert.That(beforeDelay).IsEqualTo(WindowHeight);
            await Assert.That(repeated).IsEqualTo(2 * WindowHeight);
            await Assert.That(reached).IsEqualTo(3 * WindowHeight);
            await Assert.That(thumb.Top <= 150 && thumb.Bottom > 150).IsTrue();
            await Assert.That(sleeps).IsTrue();
            await Assert.That(GetPosition()).IsEqualTo(2 * WindowHeight);
        }

        [Test]
        public async Task KeysThatTheFocusedControlDoesNotUseScroll()
        {
            var text = "some text";

            Show(ui =>
            {
                using (ui.Scroll("Area"))
                {
                    ui.TextField("Field", ref text);
                    AddBox(ui, "Box", 1000, 1);
                }
            });

            Input.Type(SDL_Keycode.SDLK_TAB);
            RunFrame();
            var range = Find("Area").ScrollRange;
            var positions = new List<int>();

            foreach (var key in new[] { SDL_Keycode.SDLK_DOWN, SDL_Keycode.SDLK_DOWN, SDL_Keycode.SDLK_UP, SDL_Keycode.SDLK_PAGEDOWN, SDL_Keycode.SDLK_PAGEUP })
            {
                PressKey(key);
                positions.Add(GetPosition());
            }

            // The field uses these, and shortcuts have modifiers
            PressKey(SDL_Keycode.SDLK_END);
            PressKey(SDL_Keycode.SDLK_PAGEDOWN, SDL_Keymod.SDL_KMOD_LCTRL);
            positions.Add(GetPosition());

            await Assert.That(string.Join(' ', positions)).IsEqualTo($"{LineHeight} {2 * LineHeight} {LineHeight} {LineHeight + WindowHeight} {LineHeight} {LineHeight}");
            await Assert.That(range).IsGreaterThan(800);
        }

        [Test]
        public async Task AreaWithoutControlsGetsTheFocusItself()
        {
            Show(ui =>
            {
                using (ui.Scroll("Area"))
                {
                    AddBox(ui, "Box", BoxHeight, 1);
                }

                ui.Button("Below");
            });

            Input.Type(SDL_Keycode.SDLK_TAB);
            PressKey(SDL_Keycode.SDLK_END);
            var end = (GetPosition(), Find("Area").ScrollRange, Find("Area").IsFocused);
            PressKey(SDL_Keycode.SDLK_HOME);
            var start = GetPosition();
            PressKey(SDL_Keycode.SDLK_TAB);
            var next = Find("Below").IsFocused;

            // Without a need to scroll
            ResizeBox(10);
            PressKey(SDL_Keycode.SDLK_TAB);

            await Assert.That(end.Item1).IsEqualTo(end.Item2);
            await Assert.That(end.Item1).IsGreaterThan(0);
            await Assert.That(end.Item3).IsTrue();
            await Assert.That(start).IsEqualTo(0);
            await Assert.That(next).IsTrue();
            await Assert.That(Find("Below").IsFocused).IsTrue();
        }

        [Test]
        public async Task FocusRingLiesOverTheScrollbar()
        {
            ShowBox();
            PressKey(SDL_Keycode.SDLK_TAB);

            var last = Content.DrawList.Rects.ToArray()[^1];
            await Assert.That(last.LineWidth).IsEqualTo(1);
            await Assert.That(last.Place).IsEqualTo(new Vector4(0, 0, 300, WindowHeight));
        }

        [Test]
        public async Task FirstKeyScrollsANewPageWithoutControls()
        {
            var page = new Page(static ui =>
            {
                using (ui.Scroll("Area"))
                {
                    AddBox(ui, "Box", 1000, 1);
                }
            });

            page.FocusLast();
            Show(ui => ui.BuildPage(page));
            PressKey(SDL_Keycode.SDLK_PAGEDOWN);

            await Assert.That(GetPosition()).IsEqualTo(WindowHeight);
            await Assert.That(Find("Area").IsFocused).IsTrue();
            await Assert.That(Content.WakeTime).IsNull();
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

        [Test]
        public async Task KeyThatScrollsNothingLaysOutTheWindowOnce()
        {
            Platform.InputSettings = Platform.InputSettings with { RunsTransitions = true };

            Show(static ui =>
            {
                using (ui.Scroll("Area"))
                {
                    ui.Button("First");
                    ui.Button("Second");
                    AddBox(ui, "Box", 10, 1);
                }
            });

            var box = (TestBox)Find("Box").Control;
            var first = box.MeasureCount;
            Content.SetOutdated();
            RunFrame();
            var second = box.MeasureCount;
            PressKey(SDL_Keycode.SDLK_TAB);

            await Assert.That(Find("First").IsFocused).IsTrue();
            await Assert.That(box.MeasureCount - second).IsEqualTo(second - first);
            await Assert.That(Content.WakeTime).IsNull();
        }

        [Test]
        public async Task ButtonsAreTheStopsOfTheirArea()
        {
            ShowButtons();
            Input.Type(SDL_Keycode.SDLK_TAB);
            RunFrame();

            await Assert.That(Find("Button 0").IsFocused).IsTrue();
        }

        [Test]
        public async Task FocusByKeyScrollsIntoViewAndAClickDoesNot()
        {
            ShowButtons();

            for (var i = 0; i < 6; i++)
            {
                Input.Type(SDL_Keycode.SDLK_TAB);
            }

            RunFrame();
            var focused = Find("Button 5");

            Input.Type(SDL_Keycode.SDLK_TAB);
            Input.Type(SDL_Keycode.SDLK_TAB, SDL_Keymod.SDL_KMOD_LSHIFT);
            RunFrame();
            Input.MoveTo(new Point(200, 100));
            Turn(0.4f);

            // Half of the button shows
            var button = Find("Button 5");
            var visible = Rectangle.Intersect(button.Bounds, new Rectangle(0, 0, 283, WindowHeight));
            var before = GetPosition();
            Input.MoveTo(new Point(5, visible.Top));
            Input.Press();
            Input.Release();
            RunFrame();

            await Assert.That(focused.IsFocused).IsTrue();
            await Assert.That(focused.Bounds.Bottom).IsEqualTo(WindowHeight - Theme.Spacing);
            await Assert.That(visible.Height).IsGreaterThan(0).And.IsLessThan(button.Bounds.Height);
            await Assert.That(GetPosition()).IsEqualTo(before);
        }

        [Test]
        public async Task ComingBackToATabKeepsThePlace()
        {
            TestApp.ShowMainPage();

            TestApp.OpenTab("a", static ui =>
            {
                using (ui.Scroll("Area"))
                {
                    ui.Button("Top");
                    AddBox(ui, "Box", 1000, 1);
                }
            });

            TestApp.RunFrame(Time);
            Input.MoveTo(new Point(10, 150));
            Turn(-5);
            var before = GetPosition();
            var other = TestApp.OpenTab("b");
            TestApp.App.UiQueue.Post(_ => TestApp.App.ActiveTabs.Close(other), null);
            RunFrame();
            RunFrame();

            await Assert.That(before).IsEqualTo(15 * LineHeight);
            await Assert.That(Find("Top").IsFocused).IsTrue();
            await Assert.That(GetPosition()).IsEqualTo(before);
        }

        /// <summary>Shows an area of 100 with a box inside of an area that fills the window.</summary>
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
            await Assert.That(below).IsEqualTo(3 * LineHeight);
            await Assert.That(Find("Inner").ScrollRange).IsEqualTo(0);
            await Assert.That(GetPosition("Outer")).IsEqualTo(0);
        }

        [Test]
        public async Task ControlScrollsIntoViewInAllAreasAround()
        {
            ShowNestedAreas(innerHeight: 200);
            Input.MoveTo(new Point(10, 150));
            Turn(-20);

            Focus("Last");
            var place = Find("Last").Bounds;

            await Assert.That(new Rectangle(0, 0, 300, WindowHeight).Contains(place)).IsTrue();
            await Assert.That(Find("Inner").Bounds.Contains(place)).IsTrue();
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
        public async Task TransitionEndsAtThePositionThatToolsReportAtOnce()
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
            Wait(0.2);
            var end = Find("Box").Control.Place.Y;

            // A small step of a touchpad is no transition
            Turn(-0.5f);
            var small = Find("Box").Control.Place.Y;

            var notch = 3 * LineHeight;
            await Assert.That(reported).IsEqualTo((notch, -notch));
            await Assert.That(painted).IsEqualTo(0);
            await Assert.That(middle).IsLessThan(0).And.IsGreaterThan(-notch);
            await Assert.That(next).IsEqualTo(middle);
            await Assert.That(end).IsEqualTo(-2 * notch);
            await Assert.That(small).IsEqualTo(-2 * notch - notch / 2);
            await Assert.That(Content.WakeTime).IsNull();
        }

        [Test]
        public async Task HoverFollowsTheContentUnderARestingPointer()
        {
            ShowButtons();
            Input.MoveTo(new Point(10, 5));
            RunFrame();
            var before = Find("Button 0").Control.Look.State;
            Turn(-1);

            await Assert.That(before).IsEqualTo(ControlState.Hovered);
            await Assert.That(Find("Button 0").Control.Look.State).IsEqualTo(ControlState.Normal);
        }

        [Test]
        public async Task ToolsScrollByLinePageAndToAControl()
        {
            ShowButtons();
            var positions = new List<int>();

            foreach (var action in new[] { ControlAction.LineDown, ControlAction.PageDown, ControlAction.PageUp, ControlAction.LineUp })
            {
                Act("Area", action);
                positions.Add(GetPosition());
            }

            var isDone = Act("Button 9", ControlAction.ScrollIntoView);

            await Assert.That(string.Join(' ', positions)).IsEqualTo($"{LineHeight} {LineHeight + WindowHeight} {LineHeight} 0");
            await Assert.That(isDone).IsTrue();
            await Assert.That(new Rectangle(0, 0, 300, WindowHeight).Contains(Find("Button 9").Bounds)).IsTrue();
            await Assert.That(Find("Button 9").IsFocused).IsFalse();
        }

        [Test]
        public async Task ToolsReportThatNothingHasScrolled()
        {
            ShowBox();
            var atStart = Act("Area", ControlAction.LineUp);
            var down = Act("Area", ControlAction.PageDown);
            ResizeBox(10);
            var fits = Act("Area", ControlAction.PageDown);

            await Assert.That(atStart).IsFalse();
            await Assert.That(down).IsTrue();
            await Assert.That(fits).IsFalse();
        }

        [Test]
        [NotInParallel]
        [Arguments(null, true, true)]
        [Arguments(null, false, false)]
        [Arguments(true, false, true)]
        [Arguments(false, true, false)]
        public async Task SettingOfTheAppDecidesBeforeTheSystemWhetherTransitionsRun(bool? setting, bool ofSystem, bool expected)
        {
            Platform.InputSettings = Platform.InputSettings with { RunsTransitions = ofSystem };
            Settings.Change(config => config with { SmoothTransitions = setting });

            try
            {
                ShowBox();
                Input.MoveTo(new Point(10, 10));
                Turn(-1);
            }
            finally
            {
                Settings.Change(static config => config with { SmoothTransitions = null });
            }

            // A transition still shows the old position in the first frame
            await Assert.That(Find("Box").Control.Place.Y == 0).IsEqualTo(expected);
            await Assert.That(GetPosition()).IsEqualTo(3 * LineHeight);
        }

        private bool Act(string name, ControlAction action)
        {
            var isDone = false;
            TestApp.App.UiQueue.Post(_ => isDone = Content.Act(Find(name), action), null);
            RunFrame();
            return isDone;
        }

        /// <summary>Shows a field whose menu is higher than the window, and opens the menu.</summary>
        private void OpenHighMenu(int windowHeight, bool byKey)
        {
            var text = "text";
            TestApp.Window.RequestFrame(new Size(300, windowHeight), 1);
            Show(ui => ui.TextField("Field", ref text));

            if (byKey)
            {
                Input.Type(SDL_Keycode.SDLK_TAB);
                Input.Type(SDL_Keycode.SDLK_APPLICATION);
            }
            else
            {
                Input.MoveTo(Find("Field").Control);
                Input.Press(SDLButton.SDL_BUTTON_RIGHT);
                Input.Release(SDLButton.SDL_BUTTON_RIGHT);
            }

            RunFrame();
        }

        private ControlEntry FindMenu() => Content.Describe().Single(static entry => entry.Role == Role.Menu);

        [Test]
        public async Task HighMenuScrollsByWheelAndChoosesTheItemUnderThePointer()
        {
            OpenHighMenu(windowHeight: 100, byKey: false);
            var menu = FindMenu().Bounds;
            var range = FindMenu().ScrollRange;

            Input.MoveTo(new Point(menu.Left + 10, 50));
            RunFrame();
            var before = Ui!.Layers.Chosen?.Name;
            Turn(-10);
            var after = Ui.Layers.Chosen?.Name;
            var atEnd = FindMenu().ScrollPosition;

            // Another menu begins at the first item
            Input.Type(SDL_Keycode.SDLK_ESCAPE);
            RunFrame();
            Input.MoveTo(Find("Field").Control);
            Input.Press(SDLButton.SDL_BUTTON_RIGHT);
            Input.Release(SDLButton.SDL_BUTTON_RIGHT);
            RunFrame();

            await Assert.That((menu.Top, menu.Height)).IsEqualTo((0, 100));
            await Assert.That(range).IsGreaterThan(0);
            await Assert.That(before).IsEqualTo("Copy");
            await Assert.That(after).IsNotNull().And.IsNotEqualTo(before);
            await Assert.That(atEnd).IsEqualTo(range);
            await Assert.That(FindMenu().ScrollPosition).IsEqualTo(0);
        }

        [Test]
        public async Task KeysScrollAHighMenuToTheChosenItem()
        {
            OpenHighMenu(windowHeight: 150, byKey: true);
            var menu = FindMenu().Bounds;

            // At once, also with transitions
            Platform.InputSettings = Platform.InputSettings with { RunsTransitions = true };
            PressKey(SDL_Keycode.SDLK_END);
            var last = Find("Select all").Control.Place;
            PressKey(SDL_Keycode.SDLK_HOME);
            var first = Find("Cut").Control.Place;

            // The menu is below the caret and not over it
            var caret = Content.Describe().Single(static entry => entry.Role == Role.TextField).Control.CaretPlace!.Value;
            await Assert.That(menu.Top).IsEqualTo(caret.Bottom);
            await Assert.That(menu.Bottom).IsLessThanOrEqualTo(150);
            await Assert.That(menu.Contains(last)).IsTrue();
            await Assert.That(menu.Contains(first)).IsTrue();
        }

        [Test]
        public async Task ScrollbarOfAMenuDoesNotCloseIt()
        {
            OpenHighMenu(windowHeight: 100, byKey: false);
            var thumb = GetThumb();

            Input.MoveTo(new Point(thumb.X + 1, thumb.Y + 1));
            Input.Press();
            Input.MoveTo(new Point(thumb.X + 1, 99));
            Input.Release();
            RunFrame();

            await Assert.That(FindMenu().ScrollPosition).IsEqualTo(FindMenu().ScrollRange);
        }

        [Test]
        public async Task PressOnTheEdgeOfAMenuAfterADragScrollsNothing()
        {
            OpenHighMenu(windowHeight: 100, byKey: false);
            var menu = FindMenu().Bounds;
            var thumb = GetThumb();

            Input.MoveTo(new Point(thumb.X + 1, thumb.Y + 1));
            Input.Press();
            Input.MoveTo(new Point(thumb.X + 1, thumb.Y + 11));
            Input.Release();
            RunFrame();
            var dragged = FindMenu().ScrollPosition;

            Input.MoveTo(new Point(menu.Left, 50));
            Input.Press();
            Input.MoveTo(new Point(menu.Left, 90));
            RunFrame();

            await Assert.That(dragged).IsGreaterThan(0).And.IsLessThan(FindMenu().ScrollRange);
            await Assert.That(FindMenu().ScrollPosition).IsEqualTo(dragged);
        }

        [Test]
        public async Task WheelDoesNotScrollThePageBehindAMenu()
        {
            var text = "text";
            TestApp.Window.RequestFrame(new Size(600, 400), 1);

            Show(ui =>
            {
                using (ui.Scroll("Area"))
                {
                    ui.TextField("Field", ref text);
                    AddBox(ui, "Box", 1000, 1);
                }
            });

            Input.Type(SDL_Keycode.SDLK_TAB);
            Input.Type(SDL_Keycode.SDLK_APPLICATION);
            RunFrame();
            var beside = new Point(500, 390);
            var isBeside = !FindMenu().Bounds.Contains(beside);
            Input.MoveTo(beside);
            Turn(-1);
            var behind = GetPosition();
            Input.Type(SDL_Keycode.SDLK_ESCAPE);
            Turn(-1);

            await Assert.That(isBeside).IsTrue();
            await Assert.That(behind).IsEqualTo(0);
            await Assert.That(GetPosition()).IsEqualTo(3 * LineHeight);
        }

        [Test]
        public void ScrolledPageAllocatesNothing()
        {
            ShowButtons();
            Input.MoveTo(new Point(10, 10));
            var direction = -1;

            RepeatedFrame.AllocatesNothing(() =>
            {
                direction = -direction;
                Input.TurnWheel(direction);
                RunFrame();
            });
        }
    }
}
