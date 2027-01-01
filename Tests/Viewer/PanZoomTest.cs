using System.Drawing;
using System.Threading.Tasks;
using SDL;
using ValveResourceFormat.App.Drawing;
using ValveResourceFormat.App.Viewers;
using ValveResourceFormat.UI.Base;
using ValveResourceFormat.UI.Controls;
using ValveResourceFormat.UI.Core;
using static SDL.SDL_Keycode;

namespace Tests.Viewer
{
    /// <summary>Tests of the zoom and place of a flat picture, and of the mouse and keyboard that change both.</summary>
    public sealed class PanZoomTest
    {
        private static readonly Vector2 ViewSize = new(1000, 600);

        /// <summary>Creates content that fits into <see cref="ViewSize"/>, with the limits of a texture.</summary>
        private static PanZoom Create(Vector2 contentSize, bool glides = false)
        {
            var longerSide = Math.Max(contentSize.X, contentSize.Y);
            var panZoom = new PanZoom(() => glides);
            panZoom.SetContent(contentSize, 25.6f / longerSide, 12800 / longerSide);
            panZoom.Resize(ViewSize);
            panZoom.Fit();
            return panZoom;
        }

        private static async Task AssertShown(PanZoom panZoom, float zoom, float x, float y)
        {
            var shown = panZoom.Shown;
            await Assert.That(shown.Zoom).IsEqualTo(zoom).Within(0.0001f);
            await Assert.That(Vector2.Distance(shown.Position, new Vector2(x, y))).IsLessThan(1.5f);
        }

        /// <summary>Another scale keeps the zoom and the content in the upper left corner, and the same scale keeps the glide.</summary>
        [Test]
        public async Task ScaleKeepsTheZoom()
        {
            var panZoom = Create(new Vector2(4000), glides: true);
            panZoom.ShowAll(1f);
            panZoom.ZoomBy(1);
            panZoom.Scale(1f);
            await Assert.That(panZoom.IsChanging).IsTrue();

            panZoom.EndGlide();
            var (zoom, position) = panZoom.Shown;
            panZoom.Scale(1.5f);
            await AssertShown(panZoom, zoom, position.X * 1.5f, position.Y * 1.5f);
        }

        [Test]
        public async Task ScaledContentStaysInTheMiddle()
        {
            var panZoom = Create(new Vector2(900, 500));
            await AssertShown(panZoom, 1f, -50, -50);

            panZoom.Scale(1.5f);
            panZoom.Resize(1.5f * ViewSize, centers: false);
            await AssertShown(panZoom, 1f, -75, -75);

            // In fullscreen, the size of the view stays
            panZoom.Scale(2f);
            panZoom.Resize(1.5f * ViewSize, centers: false);
            await AssertShown(panZoom, 1f, 0, 0);

            // In a window, the new size can arrive one frame after the scale
            panZoom.Resize(3f * ViewSize, centers: false);
            await AssertShown(panZoom, 1f, -150, -150);
        }

        [Test]
        public async Task ContentCanStartBelowZero()
        {
            var panZoom = Create(new Vector2(4000));
            panZoom.SetContent(new Vector2(5000, 4000), 0.1f, 10f, new Vector2(-1000, 0));
            panZoom.ShowAll(1.25f);
            panZoom.PanBy(new Vector2(-9000, 0));
            await AssertShown(panZoom, 1.25f, -1250, 0);
        }

        /// <summary>A graph stays in place after another size, and the next turn of the wheel centers it.</summary>
        [Test]
        public async Task SmallContentStaysAfterANewSize()
        {
            var panZoom = Create(new Vector2(300, 120));
            panZoom.Resize(new Vector2(1400, 800), centers: false);
            await AssertShown(panZoom, 1f, -350, -240);

            panZoom.Resize(new Vector2(500, 300), centers: false);
            await AssertShown(panZoom, 1f, -200, -180);

            panZoom.ZoomBy(1, Vector2.Zero);
            await AssertShown(panZoom, 1.25f, -62.5f, -75);
        }

        /// <summary>A point of the content gets to the middle of the view, also outside of the limits. Content that isn't moved goes back to the middle afterwards.</summary>
        [Test]
        public async Task GlideToShowsAPointInTheMiddle()
        {
            var panZoom = Create(new Vector2(300, 120));
            panZoom.GlideTo(2f, new Vector2(300, 0));
            await AssertShown(panZoom, 2f, 100, -300);

            panZoom.ZoomBy(-1, Vector2.Zero);
            await AssertShown(panZoom, 1.6f, -260, -204);
        }

        /// <summary>Other content glides to the middle from any place, and stays there after another size of the view.</summary>
        [Test]
        public async Task OtherContentFitsAgain()
        {
            var panZoom = Create(new Vector2(300, 120), glides: true);
            panZoom.ShowAll(1f);
            panZoom.Drag(new Vector2(50, 50));
            panZoom.SetContent(new Vector2(4000, 1200), 0.01f, 3f);
            panZoom.GlideToFit();
            await AssertShown(panZoom, 1f, -400, -290);

            panZoom.EndGlide();
            await AssertShown(panZoom, 0.25f, 0, -150);

            panZoom.Resize(new Vector2(1000, 800));
            await AssertShown(panZoom, 0.25f, 0, -250);
        }

        /// <summary>The picture fits at first, grows beyond the view in one direction and then in both, and fits again.</summary>
        [Test]
        public async Task StepsKeepThePointAndTheEdges()
        {
            var panZoom = Create(new Vector2(2048));
            await AssertShown(panZoom, 0.29296875f, -200, 0);

            panZoom.ZoomBy(3, new Vector2(250, 100));
            await AssertShown(panZoom, 0.5722046f, 0, 95);
            panZoom.ZoomBy(1, new Vector2(900, 500));
            panZoom.ZoomBy(1, new Vector2(900, 500));
            await AssertShown(panZoom, 0.8940697f, 506, 430);
            panZoom.PanBy(new Vector2(50, 0));
            await AssertShown(panZoom, 0.8940697f, 556, 430);

            panZoom.ZoomBy(-1, new Vector2(10, 590));
            await AssertShown(panZoom, 0.71525574f, 443, 226);
            panZoom.ZoomBy(-1, new Vector2(10, 590));
            panZoom.ZoomBy(-1, new Vector2(10, 590));
            await AssertShown(panZoom, 0.45776367f, 0, 0);

            // In the middle again, because the picture was larger than the view meanwhile
            panZoom.ZoomBy(-2, new Vector2(10, 590));
            await AssertShown(panZoom, 0.29296875f, -200, 0);

            panZoom.ZoomBy(60);
            await AssertShown(panZoom, 6.25f, 5900, 6100);
            panZoom.ZoomBy(-90);
            await AssertShown(panZoom, 0.0125f, -487, -287);

            panZoom.Fit();
            panZoom.ZoomBy(4, new Vector2(900, 500));
            await AssertShown(panZoom, 0.71525574f, 465, 721);
            panZoom.Reset();
            await AssertShown(panZoom, 1f, 849, 1127);
        }

        [Test]
        public async Task MovedContentThatFitsStaysWhereItIs()
        {
            var panZoom = Create(new Vector2(300, 120));
            panZoom.PanBy(new Vector2(50, 0));
            panZoom.ZoomBy(1, new Vector2(200, 200));
            await AssertShown(panZoom, 1.25f, -325, -250);

            panZoom.PanBy(new Vector2(-9000, 9000));
            await AssertShown(panZoom, 1.25f, -625, 0);

            // The smaller view pushes the content inwards
            panZoom.Resize(new Vector2(500, 300));
            panZoom.Resize(ViewSize);
            await AssertShown(panZoom, 1.25f, -125, 0);

            panZoom.Reset();
            await AssertShown(panZoom, 1f, -350, -240);
        }

        /// <summary>Content that grows and gets its old size back shows the same place again, also at another zoom.</summary>
        [Test]
        public async Task OldPlaceShowsAgainAfterLargerContent()
        {
            var size = new Vector2(4000);
            var larger = size * new Vector2(2, 1);
            var shift = (larger - size) / 2;
            var panZoom = Create(size);
            panZoom.ZoomBy(6);
            panZoom.PanBy(new Vector2(-300, 200));
            var (zoom, position) = panZoom.Shown;
            var point = (position + ViewSize / 2) / zoom;

            panZoom.SetContent(larger, 0.01f, 10);
            panZoom.Shift(shift);
            await AssertShown(panZoom, zoom, position.X + 2000 * zoom, position.Y);

            panZoom.ZoomBy(1);
            panZoom.SetContent(size, 0.01f, 10);
            panZoom.Shift(-shift);
            (zoom, position) = panZoom.Shown;
            await Assert.That(Vector2.Distance((position + ViewSize / 2) / zoom, point)).IsLessThan(2);
        }

        [Test]
        public async Task FittedContentIsInTheMiddle()
        {
            for (var height = 1201; height < 1300; height++)
            {
                var size = new Vector2(1000, height);
                var panZoom = Create(size);
                var shown = panZoom.Shown;
                var left = -shown.Position.X;
                var right = ViewSize.X - left - size.X * shown.Zoom;
                await Assert.That(Math.Abs(left - right)).IsLessThan(2);
            }
        }

        [Test]
        public async Task GlideStartsAtWhatShows()
        {
            var panZoom = Create(new Vector2(4000), glides: true);
            await Assert.That(panZoom.IsChanging).IsFalse();

            panZoom.ZoomBy(3, new Vector2(700, 100));
            await Assert.That(panZoom.Zoom).IsGreaterThan(panZoom.Shown.Zoom);

            async Task Interrupt(Action step)
            {
                panZoom.Update(0.02f);
                var before = panZoom.Shown;
                step();
                await AssertShown(panZoom, before.Zoom, before.Position.X, before.Position.Y);
            }

            await Interrupt(panZoom.Reset);
            await Interrupt(() => panZoom.ZoomBy(1));
            await Interrupt(() => panZoom.PanBy(new Vector2(0, 50)));
            await Interrupt(() => panZoom.SetVelocity(new Vector2(300, 0)));

            panZoom.SetVelocity(Vector2.Zero);
            panZoom.Update(1f);
            await Assert.That(panZoom.IsChanging).IsFalse();
            await Assert.That(panZoom.Shown.Zoom).IsEqualTo(1.25f);
        }

        [Test]
        public async Task DragEndsAGlideWhereItIs()
        {
            var panZoom = Create(new Vector2(4000), glides: true);
            panZoom.ZoomBy(6, new Vector2(700, 100));
            panZoom.Update(0.1f);
            var before = panZoom.Shown;

            panZoom.Drag(new Vector2(-10, -20));
            await Assert.That(panZoom.IsChanging).IsFalse();
            await Assert.That(panZoom.Zoom).IsEqualTo(before.Zoom);
            await AssertShown(panZoom, before.Zoom, before.Position.X + 10, before.Position.Y + 20);
        }

        [Test]
        public async Task DragOutsideOfTheLimitsOnlyMovesBack()
        {
            var panZoom = Create(new Vector2(2048), glides: true);
            panZoom.ZoomBy(3, new Vector2(250, 100));
            panZoom.Update(0.08f);
            var (zoom, before) = panZoom.Shown;
            await Assert.That(before.X).IsLessThan(-60);

            panZoom.Drag(new Vector2(10, 0));
            await AssertShown(panZoom, zoom, before.X, before.Y);
            panZoom.Drag(new Vector2(-10, 0));
            await AssertShown(panZoom, zoom, before.X + 10, before.Y);
            panZoom.Drag(new Vector2(-70, 0));
            panZoom.Drag(new Vector2(70, 0));
            await AssertShown(panZoom, zoom, 2048 * zoom - 1000, before.Y);
        }

        [Test]
        public async Task EachDirectionTurnsAroundAtItsEdge()
        {
            var panZoom = Create(new Vector2(4000));
            panZoom.Reset();
            panZoom.Drag(new Vector2(-50, -9000));
            await AssertShown(panZoom, 1f, 1550, 3400);
            // Slides along the lower edge
            panZoom.Drag(new Vector2(-50, 10));
            await AssertShown(panZoom, 1f, 1600, 3390);
        }

        [Test]
        public async Task SpeedIsTheSameAtEveryFrameRate()
        {
            foreach (var rate in new[] { 30, 144, 2000 })
            {
                var panZoom = Create(new Vector2(4000));
                panZoom.Reset();
                panZoom.SetVelocity(new Vector2(300, 0));

                for (var i = 0; i < rate; i++)
                {
                    panZoom.Update(1f / rate);
                }

                await AssertShown(panZoom, 1f, 1800, 1700);
            }
        }

        [Test]
        public async Task MouseAndKeysMoveThePicture()
        {
            const SDL_Keymod Ctrl = SDL_Keymod.SDL_KMOD_LCTRL;
            const SDLButton Middle = SDLButton.SDL_BUTTON_MIDDLE;

            using var testApp = new TestApp(new TestPlatform(), new Size(1000, 600));
            var viewerQueue = new ThreadQueue();
            var panZoom = Create(new Vector2(4000));
            var pictureInput = new PanZoomInput(new ViewerValues(testApp.App.UiQueue, viewerQueue), panZoom, panZoom.Reset);
            var shortcutCount = 0;
            var input = testApp.Input;

            testApp.App.Windows[0].BuildContent = ui =>
            {
                using (ui.Column())
                {
                    ui.Button("Before");
                    ui.Viewport("View", new TestViewport(), pictureInput);
                }

                if (ui.Shortcut(new(Key.W, Ctrl: true)))
                {
                    shortcutCount++;
                }
            };
            testApp.RunFrame();
            testApp.Focus("Before");

            // Runs a frame, and returns the movement of the view over the picture
            Vector2 Move()
            {
                var before = panZoom.Shown.Position;
                testApp.RunFrame();
                viewerQueue.RunPending();
                panZoom.Update(0.1f);
                return panZoom.Shown.Position - before;
            }

            panZoom.Reset();
            input.MoveTo(new Point(500, 300));
            input.Press(Middle);
            input.MoveTo(new Point(490, 300));
            await Assert.That(Move()).IsEqualTo(new Vector2(10, 0));
            await Assert.That(testApp.FocusedName).IsEqualTo("Before");

            // Another button neither starts a new drag nor ends this one
            input.Press();
            input.Release();
            input.MoveTo(new Point(480, 300));
            await Assert.That(Move()).IsEqualTo(new Vector2(10, 0));

            testApp.Window.AddInput(new InputEvent { Kind = InputKind.ReleasesLost });
            input.MoveTo(new Point(470, 300));
            await Assert.That(Move()).IsEqualTo(Vector2.Zero);
            input.Release(Middle);

            // A third button is ignored, so the release of the second one still ends the drag
            input.Press(Middle);
            input.Press();
            input.Release(Middle);
            input.Press(Middle);
            input.Press(SDLButton.SDL_BUTTON_RIGHT);
            input.Release(Middle);
            input.MoveTo(new Point(500, 300));
            await Assert.That(Move()).IsEqualTo(Vector2.Zero);
            input.Release();
            input.Release(SDLButton.SDL_BUTTON_RIGHT);

            input.TurnWheel(0.5f);
            Move();
            await Assert.That(panZoom.Zoom).IsEqualTo(1f);
            input.Held = SDL_Keymod.SDL_KMOD_LSHIFT;
            input.TurnWheel(0.5f);
            await Assert.That(Move()).IsEqualTo(new Vector2(0, -50));
            input.Held = SDL_Keymod.SDL_KMOD_NONE;

            testApp.Focus("View");
            input.PressKey(SDLK_W);
            input.PressKey(SDLK_LCTRL, Ctrl);
            input.PressKey(SDLK_W, Ctrl, isRepeat: true);
            await Assert.That(Move()).IsEqualTo(new Vector2(0, -60));
            input.ReleaseKey(SDLK_W);
            input.PressKey(SDLK_W, Ctrl);
            await Assert.That(Move()).IsEqualTo(Vector2.Zero);
            await Assert.That(shortcutCount).IsEqualTo(1);

            input.PressKey(SDLK_D, Ctrl);
            await Assert.That(Move()).IsEqualTo(new Vector2(60, 0));
            testApp.Focus("Before");
            viewerQueue.RunPending();
            await Assert.That(panZoom.IsChanging).IsFalse();

            testApp.Focus("View");
            input.PressKey(SDLK_EQUALS, Ctrl | SDL_Keymod.SDL_KMOD_LSHIFT);
            Move();
            await Assert.That(panZoom.Zoom).IsGreaterThan(1f);
        }
    }
}
