using System.Drawing;
using System.Linq;
using System.Threading.Tasks;
using SDL;
using ValveResourceFormat.App.Drawing;
using ValveResourceFormat.App.Viewers;
using ValveResourceFormat.Renderer.Input;
using ValveResourceFormat.UI.Base;
using ValveResourceFormat.UI.Controls;
using ValveResourceFormat.UI.Core;
using static SDL.SDL_Keycode;

namespace Tests.Viewer
{
    /// <summary>Tests of the way from the mouse and keyboard to the frames of a 3D view.</summary>
    public sealed class ViewerInputTest : IDisposable
    {
        private const SDL_Keymod Ctrl = SDL_Keymod.SDL_KMOD_LCTRL;

        private readonly TestPlatform Platform = new();
        private readonly TestApp TestApp;
        private readonly ThreadQueue ViewerQueue = new();
        private readonly ViewerValues Values;
        private readonly ViewerValue<bool> IsWalking;
        private readonly ViewerValue<bool> HasMouseLook;
        private readonly ViewerInput ViewerInput;

        private bool Walks;
        private bool LooksAround;
        private int ShortcutCount;

        /// <summary>Whether something is selected. H selects, and Escape clears the selection.</summary>
        private bool HasSelection;

        private bool IsFullscreen;

        private readonly List<ViewerClick> Clicks = [];

        private TestInput Input => TestApp.Input;

        public ViewerInputTest()
        {
            TestApp = new TestApp(Platform, new Size(600, 300));
            var pictures = new ViewerPictures(Platform, TestApp.App.UiQueue, ViewerQueue);
            pictures.SetRunning(isRunning: true, isHeard: false);

            Values = new ViewerValues(TestApp.App.UiQueue, ViewerQueue);
            IsWalking = Values.Add(() => Walks, walks => Walks = walks, hold: null);
            HasMouseLook = Values.Add(() => LooksAround, looks => LooksAround = looks, hold: null);
            ViewerInput = new ViewerInput(pictures, IsWalking, HasMouseLook) { PressSelectionKey = PressSelectionKey };
            ViewerInput.Clicked += Clicks.Add;
            Platform.InputSettings = Platform.InputSettings with { DragDistance = 4 };

            TestApp.App.Windows[0].BuildContent = ui =>
            {
                using (ui.Column())
                {
                    ui.Button("Before");

                    if (ui.Viewport("View", pictures, ViewerInput, IsFullscreen) == ViewportCommand.ToggleFullscreen)
                    {
                        IsFullscreen = !IsFullscreen;
                    }
                }

                if (ui.Shortcut(new(Key.W, Ctrl: true)))
                {
                    ShortcutCount++;
                }
            };
            TestApp.RunFrame();
            TestApp.Click("View");
            Take();
        }

        public void Dispose() => TestApp.Dispose();

        private bool PressSelectionKey(Key key)
        {
            var hadSelection = HasSelection;
            HasSelection = key == Key.H;
            return HasSelection || hadSelection;
        }

        /// <summary>Runs a frame of the UI, and then one of the viewer, which applies the changes first.</summary>
        private FrameInput Take()
        {
            TestApp.RunFrame();
            ViewerQueue.RunPending();
            Values.Publish();
            TestApp.RunFrame();
            return ViewerInput.Take();
        }

        [Test]
        public async Task EverythingBetweenTwoFramesReachesTheNextOne()
        {
            Input.Type(SDLK_SPACE);
            Input.Press();
            Input.MoveTo(new Point(310, 150));
            Input.MoveTo(new Point(320, 160));
            Input.Release();
            var first = Take();
            var after = Take();

            await Assert.That(first.Keys).IsEqualTo(TrackedKeys.Space | TrackedKeys.MouseLeft);
            await Assert.That(first.Distance).IsNotEqualTo(Vector2.Zero);
            await Assert.That((after.Keys, after.Distance)).IsEqualTo((TrackedKeys.None, Vector2.Zero));
        }

        [Test]
        public async Task CtrlIsPartOfAShortcutOnlyWhileNobodyMoves()
        {
            Input.PressKey(SDLK_LCTRL, Ctrl);
            Input.PressKey(SDLK_W, Ctrl);
            await Assert.That(Take().Keys).IsEqualTo(TrackedKeys.Control);
            await Assert.That(ShortcutCount).IsEqualTo(1);

            // The key of the shortcut is still held
            Input.ReleaseKey(SDLK_LCTRL);
            Input.PressKey(SDLK_W, isRepeat: true);
            Take();
            await Assert.That(Take().Keys).IsEqualTo(TrackedKeys.None);
            Input.ReleaseKey(SDLK_W);

            Input.PressKey(SDLK_D);
            Input.PressKey(SDLK_LCTRL, Ctrl);
            Input.PressKey(SDLK_W, Ctrl);
            await Assert.That(Take().Keys).IsEqualTo(TrackedKeys.D | TrackedKeys.Control | TrackedKeys.W);
            await Assert.That(ShortcutCount).IsEqualTo(1);

            // No release arrives while the user drags the title bar
            TestApp.Window.AddInput(new InputEvent { Kind = InputKind.ReleasesLost });
            Take();
            await Assert.That(Take().Keys).IsEqualTo(TrackedKeys.None);
            Input.PressKey(SDLK_W, Ctrl);
            TestApp.RunFrame();
            await Assert.That(ShortcutCount).IsEqualTo(2);

            // No shortcuts of the app
            Input.PressKey(SDLK_D, Ctrl);
            await Assert.That(Take().Keys).IsEqualTo(TrackedKeys.Control | TrackedKeys.D);
            Input.ReleaseKey(SDLK_D);
            Input.PressKey(SDLK_X, Ctrl);
            Take();
            await Assert.That(Walks).IsTrue();
        }

        [Test]
        public async Task CtrlMovesDownWithEachKeyInFullscreen()
        {
            TestApp.Type(SDLK_F11);
            TestApp.RunFrame();
            Input.PressKey(SDLK_LCTRL, Ctrl);
            Input.PressKey(SDLK_W, Ctrl);
            await Assert.That(Take().Keys).IsEqualTo(TrackedKeys.Control | TrackedKeys.W);
        }

        [Test]
        public async Task EscapeInFullscreenOnlyEndsFullscreen()
        {
            TestApp.Type(SDLK_H);
            TestApp.Type(SDLK_F11);
            await Assert.That((IsFullscreen, HasSelection)).IsEqualTo((true, true));

            TestApp.Type(SDLK_ESCAPE);
            await Assert.That((IsFullscreen, HasSelection)).IsEqualTo((false, true));

            TestApp.Type(SDLK_ESCAPE);
            await Assert.That((IsFullscreen, HasSelection)).IsEqualTo((false, false));
        }

        [Test]
        public async Task FullscreenEndsADragAndReleasesAllKeys()
        {
            Clicks.Clear();
            Input.PressKey(SDLK_W);
            Input.MoveTo(new Point(100, 100));
            Input.Press();
            Input.MoveTo(new Point(150, 100));
            Take();
            await Assert.That(Platform.HeldPointer).IsNotNull();

            Input.PressKey(SDLK_F11);
            Input.PressKey(SDLK_F11, isRepeat: true);
            Take();
            await Assert.That((IsFullscreen, Platform.HeldPointer)).IsEqualTo((true, null));

            Input.MoveTo(new Point(350, 150));
            Input.Release();
            Take();
            var after = Take();
            await Assert.That((after.Keys, after.Distance, Clicks.Count)).IsEqualTo((TrackedKeys.None, Vector2.Zero, 0));
        }

        [Test]
        public async Task EscapeEndsOneThingAfterTheOther()
        {
            TestApp.Type(SDLK_Z);
            TestApp.Type(SDLK_X);
            Take();
            await Assert.That((Walks, LooksAround, Platform.HeldPointer != null)).IsEqualTo((true, true, true));

            TestApp.Type(SDLK_ESCAPE);
            Take();
            await Assert.That((Walks, LooksAround, Platform.HeldPointer != null)).IsEqualTo((true, false, false));

            // A press in the view takes the pointer again
            TestApp.Click("View");
            await Assert.That(Platform.HeldPointer).IsNotNull();
            TestApp.Type(SDLK_ESCAPE);

            TestApp.Type(SDLK_H);
            TestApp.Type(SDLK_ESCAPE);
            Take();
            await Assert.That((Walks, HasSelection)).IsEqualTo((false, true));

            TestApp.Type(SDLK_ESCAPE);
            await Assert.That(HasSelection).IsFalse();
            await Assert.That(TestApp.FocusedName).IsEqualTo("View");

            TestApp.Type(SDLK_ESCAPE);
            await Assert.That(TestApp.FocusedName).IsEqualTo("Before");
        }

        /// <summary>Presses the left button in the view, moves the pointer there and back, and releases the button.</summary>
        /// <param name="distance">Distance that the pointer moves.</param>
        /// <param name="isLater">Whether the press comes too late for a double click.</param>
        private void ClickAt(Point place, int distance = 0, bool isLater = true)
        {
            Input.Time += isLater ? TimeSpan.FromSeconds(1) : TimeSpan.Zero;
            Input.MoveTo(place);
            Input.Press();
            Input.MoveTo(place + new Size(distance, 0));

            // Two moves in one frame are joined, and end where they began
            TestApp.RunFrame();
            Input.MoveTo(place);
            Input.Release();
            TestApp.RunFrame();
        }

        [Test]
        public async Task OnlyAPressWithoutADragIsAClick()
        {
            var place = TestApp.Find("View").Place.Location + new Size(50, 40);
            var click = new ViewerClick(new Point(50, 40), HasCtrl: false, IsDouble: false);
            Clicks.Clear();

            ClickAt(place, distance: 3);
            await Assert.That(Clicks.SequenceEqual([click])).IsTrue();

            // The press after a drag is the first one of a double click
            ClickAt(place, distance: 4);
            ClickAt(place, isLater: false);
            await Assert.That(Clicks.SequenceEqual([click, click])).IsTrue();

            Input.Time += TimeSpan.FromSeconds(1);
            Input.Press();
            Input.Press(SDLButton.SDL_BUTTON_RIGHT);
            Input.Release();
            Input.Release(SDLButton.SDL_BUTTON_RIGHT);
            TestApp.RunFrame();
            await Assert.That(Clicks.Count).IsEqualTo(2);

            Input.Held = Ctrl;
            ClickAt(place);
            ClickAt(place, isLater: false);
            await Assert.That(Clicks[^2]).IsEqualTo(click with { HasCtrl = true });
            await Assert.That(Clicks[^1]).IsEqualTo(click with { HasCtrl = true, IsDouble = true });
        }

        [Test]
        public async Task ClickWithMouseLookIsInTheMiddleWhileThePointerIsHidden()
        {
            TestApp.Type(SDLK_Z);
            Clicks.Clear();
            ClickAt(new Point(310, 150), distance: 100);
            await Assert.That(Clicks.SequenceEqual([new ViewerClick(null, HasCtrl: false, IsDouble: false)])).IsTrue();

            // The pointer stays visible until the next press
            TestApp.Focus("Before");
            TestApp.Focus("View");
            ClickAt(TestApp.Find("View").Place.Location + new Size(50, 40));
            await Assert.That(Clicks[^1].Position).IsEqualTo(new Point(50, 40));

            TestApp.Type(SDLK_X);
            ClickAt(new Point(310, 150));
            await Assert.That(Clicks.Count).IsEqualTo(2);
        }

        [Test]
        public async Task FocusRingShowsOnlyUntilTheViewUsesAKey()
        {
            var view = TestApp.Find("View");
            TestApp.Type(SDLK_W);
            await Assert.That(view.Look.HasFocusRing).IsFalse();

            TestApp.Type(SDLK_ESCAPE);
            await Assert.That(TestApp.Find("Before").Look.HasFocusRing).IsTrue();

            TestApp.Type(SDLK_TAB);
            await Assert.That(view.Look.HasFocusRing).IsTrue();

            TestApp.Type(SDLK_W);
            await Assert.That(view.Look.HasFocusRing).IsFalse();
        }

        [Test]
        public async Task DragWithTwoButtonsHoldsThePointerUntilTheLastRelease()
        {
            var start = TestApp.Find("View").Place.Location + new Size(50, 50);
            Input.MoveTo(start);
            Input.Press();
            TestApp.RunFrame();
            await Assert.That(Platform.HeldPointer).IsNull();

            Input.MoveTo(start + new Size(30, 0));
            Input.Press(SDLButton.SDL_BUTTON_RIGHT);
            TestApp.RunFrame();
            await Assert.That(Platform.HeldPointer).IsEqualTo(start);

            Input.Release();
            await Assert.That(Take().Keys).IsEqualTo(TrackedKeys.MouseLeftOrRight);
            await Assert.That(Take().Keys).IsEqualTo(TrackedKeys.MouseRight);
            await Assert.That(Platform.HeldPointer).IsEqualTo(start);

            Input.Release(SDLButton.SDL_BUTTON_RIGHT);
            TestApp.RunFrame();
            await Assert.That(Platform.HeldPointer).IsNull();
        }

        [Test]
        [Arguments(true)]
        [Arguments(false)]
        public async Task LosingTheFocusLetsGoOfEverything(bool isWindow)
        {
            TestApp.Type(SDLK_Z);
            Input.PressKey(SDLK_W);
            Input.Press();
            Input.MoveTo(new Point(310, 150));
            TestApp.RunFrame();
            await Assert.That(Platform.HeldPointer).IsNotNull();

            if (isWindow)
            {
                Input.Send(SDL_EventType.SDL_EVENT_WINDOW_FOCUS_LOST);
                TestApp.RunFrame();
                Input.Send(SDL_EventType.SDL_EVENT_WINDOW_FOCUS_GAINED);
            }
            else
            {
                TestApp.Focus("Before");
                TestApp.Focus("View");
            }

            Input.PressKey(SDLK_W, isRepeat: true);
            Input.MoveTo(new Point(330, 150));
            Take();
            var after = Take();
            await Assert.That((after.Keys, after.Distance)).IsEqualTo((TrackedKeys.None, Vector2.Zero));
            await Assert.That(Platform.HeldPointer).IsNull();
            await Assert.That(LooksAround).IsTrue();
        }

        [Test]
        public async Task HandleFollowsThePointerUntilItsRelease()
        {
            var releases = new List<bool>();
            ViewerInput.PressHandle = () => true;
            ViewerInput.HandleReleased += releases.Add;
            Clicks.Clear();

            var start = TestApp.Find("View").Place.Location + new Size(50, 50);
            Input.MoveTo(start);
            Input.Press();
            Input.MoveTo(start + new Size(30, 0));
            var dragged = Take();
            await Assert.That((dragged.Pointer, dragged.Keys, dragged.Distance)).IsEqualTo((new Point(80, 50), TrackedKeys.None, Vector2.Zero));
            await Assert.That(Platform.HeldPointer).IsNull();

            // The right button turns the camera, and the pointer comes back where it was last
            Input.Press(SDLButton.SDL_BUTTON_RIGHT);
            Input.MoveTo(start + new Size(40, 0));
            TestApp.RunFrame();
            await Assert.That(Platform.HeldPointer).IsEqualTo(start + new Size(40, 0));

            Input.MoveTo(start + new Size(90, 0));
            await Assert.That(Take().Pointer).IsEqualTo(new Point(90, 50));

            Input.Release();
            await Assert.That(Take().Pointer).IsNull();
            Input.Release(SDLButton.SDL_BUTTON_RIGHT);
            TestApp.RunFrame();
            await Assert.That(releases.SequenceEqual([false])).IsTrue();

            // Escape does nothing else, and the release after it is no click
            TestApp.Type(SDLK_F11);
            TestApp.Type(SDLK_H);
            Input.Press();
            TestApp.Type(SDLK_ESCAPE);
            Input.Release();
            TestApp.RunFrame();
            await Assert.That(releases.SequenceEqual([false, true])).IsTrue();
            await Assert.That((IsFullscreen, HasSelection, Clicks.Count)).IsEqualTo((true, true, 0));
        }

        [Test]
        [Arguments(false)]
        [Arguments(true)]
        public async Task RightButtonAfterAHandleBeginsAtItsOwnPress(bool isCancelled)
        {
            ViewerInput.PressHandle = () => true;
            Clicks.Clear();

            var end = TestApp.Find("View").Place.Location + new Size(90, 50);
            Input.MoveTo(end - new Size(40, 0));
            Input.Press();
            Input.MoveTo(end);

            if (isCancelled)
            {
                TestApp.Type(SDLK_ESCAPE);
            }

            Input.Press(SDLButton.SDL_BUTTON_RIGHT);
            Input.Release();
            TestApp.RunFrame();
            await Assert.That(Clicks.Count).IsEqualTo(0);

            Input.MoveTo(end + new Size(30, 0));
            TestApp.RunFrame();
            await Assert.That(Platform.HeldPointer).IsEqualTo(end);
        }
    }
}
