using System.Drawing;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging.Abstractions;
using OpenTK.Graphics.OpenGL;
using ValveResourceFormat.App.Drawing;
using ValveResourceFormat.CompiledShader;
using ValveResourceFormat.IO;
using ValveResourceFormat.Renderer;
using ValveResourceFormat.UI.Base;

namespace Tests.Viewer
{
    public sealed class ViewerPicturesTest : IDisposable
    {
        private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(10);
        private static readonly Size ViewSize = new(300, 200);

        private readonly TestPlatform Platform = new();
        private readonly GameFileLoader FileLoader = new(null, null);
        private readonly RendererContext RendererContext;
        private int UiWakes;
        private int ViewerWakes;
        private readonly ViewerPictures Pictures;

        public ViewerPicturesTest()
        {
            RendererContext = new RendererContext(FileLoader, NullLogger.Instance);
            Pictures = new ViewerPictures(Platform, new ThreadQueue(() => UiWakes++), new ThreadQueue(() => ViewerWakes++));
        }

        public void Dispose()
        {
            RendererContext.Dispose();
            FileLoader.Dispose();
        }

        /// <summary>Makes a context current on the calling thread, for both the UI and the viewer. Don't await before <see cref="GraphicsContext.End"/>.</summary>
        private GraphicsContext Begin()
        {
            GL.LoadBindings(new PlatformBindings(Platform));
            var context = RendererContext.Device.CreateContext();
            context.Begin();
            return context;
        }

        /// <summary>Draws a frame like a viewer.</summary>
        /// <returns>Size of the picture, or empty without a picture to fill.</returns>
        private Size DrawFrame() => DrawFrame(Pictures);

        private static Size DrawFrame(ViewerPictures viewerPictures)
        {
            if (!viewerPictures.TryBegin(out var size))
            {
                return Size.Empty;
            }

            Finish(viewerPictures, size);
            return size;
        }

        private void Finish(Size size) => Finish(Pictures, size);

        private static void Finish(ViewerPictures viewerPictures, Size size)
        {
            var frame = Framebuffer.Prepare("Test", size.Width, size.Height, 0, ImageFormat.RGBA8888, null);
            frame.Initialize();
            viewerPictures.Finish(frame);
            frame.Delete();
        }

        /// <summary>Takes and gives back pictures like one frame of the UI.</summary>
        /// <returns>Texture that the frame shows, or 0.</returns>
        private int ShowFrame(Size size)
        {
            Pictures.TakeNewest();
            var shown = Pictures.Shown?.Handle ?? 0;
            Pictures.GiveBack(size);
            return shown;
        }

        [Test]
        public async Task WithVerticalSyncTheViewerWaitsUntilTheUiTookItsPicture()
        {
            var context = Begin();

            var beforeTheView = DrawFrame();
            var empty = ShowFrame(ViewSize);
            var wakesForTheFirst = ViewerWakes;

            var first = DrawFrame();
            var uiWakesAfterTheFirst = UiWakes;
            var tooEarly = DrawFrame();

            var firstShown = ShowFrame(ViewSize);
            var second = DrawFrame();
            var tooEarlyAgain = DrawFrame();
            var secondShown = ShowFrame(ViewSize);

            DrawFrame();
            var thirdShown = ShowFrame(ViewSize);
            context.End();

            await Assert.That(beforeTheView).IsEqualTo(Size.Empty);
            await Assert.That(empty).IsEqualTo(0);
            await Assert.That(wakesForTheFirst).IsEqualTo(1);
            await Assert.That(first).IsEqualTo(ViewSize);
            await Assert.That(uiWakesAfterTheFirst).IsEqualTo(1);
            await Assert.That(tooEarly).IsEqualTo(Size.Empty);
            await Assert.That(firstShown).IsNotEqualTo(0);
            await Assert.That(second).IsEqualTo(ViewSize);
            await Assert.That(tooEarlyAgain).IsEqualTo(Size.Empty);
            await Assert.That(secondShown).IsNotEqualTo(firstShown);

            // There are only two pictures
            await Assert.That(thirdShown).IsEqualTo(firstShown);
        }

        [Test]
        public async Task WithoutVerticalSyncTheNewestPictureShows()
        {
            var context = Begin();
            Pictures.HasVerticalSync = false;
            ShowFrame(ViewSize);

            var handles = new HashSet<int>();
            var frames = 0;
            var framesWhilePresenting = 0;
            var isNewest = true;

            for (var frame = 0; frame < 10; frame++)
            {
                frames += CountFrames();
                var newest = TestOpenGL.LastCopyTarget;

                Pictures.TakeNewest();
                var shown = Pictures.Shown!.Handle;
                isNewest &= shown == newest;
                handles.Add(shown);

                framesWhilePresenting += CountFrames();
                Pictures.GiveBack(ViewSize);
            }

            context.End();

            await Assert.That(frames).IsEqualTo(50);
            await Assert.That(framesWhilePresenting).IsEqualTo(50);
            await Assert.That(isNewest).IsTrue();
            await Assert.That(handles.Count).IsBetween(2, 3);
        }

        /// <summary>Counts how many of five frames the viewer can draw while the UI does nothing.</summary>
        private int CountFrames()
        {
            var count = 0;

            for (var i = 0; i < 5; i++)
            {
                if (!DrawFrame().IsEmpty)
                {
                    count++;
                }
            }

            return count;
        }

        [Test]
        public async Task OldPictureStaysUntilOneOfTheNewSizeIsThere()
        {
            var newSize = new Size(500, 100);
            var context = Begin();

            ShowFrame(ViewSize);
            DrawFrame();
            var old = ShowFrame(ViewSize);

            // Change the size and the scale while the viewer draws a frame of the old size
            Pictures.WantedScale = 1.5f;
            Pictures.TryBegin(out var oldSize);
            var whileChanging = ShowFrame(newSize);
            var oldScale = Pictures.Scale;
            Finish(oldSize);
            var lastOfOldSize = ShowFrame(newSize);
            var isFirstOldDeleted = !TestOpenGL.Exists(old);

            var drawn = DrawFrame();
            var shown = ShowFrame(newSize);
            var shownSize = new Size(Pictures.Shown!.Width, Pictures.Shown.Height);
            var isLastOldDeleted = !TestOpenGL.Exists(lastOfOldSize);
            context.End();

            await Assert.That(oldSize).IsEqualTo(ViewSize);
            await Assert.That(oldScale).IsEqualTo(1f);
            await Assert.That(Pictures.Scale).IsEqualTo(1.5f);
            await Assert.That(whileChanging).IsEqualTo(old);
            await Assert.That(lastOfOldSize).IsNotEqualTo(0);
            await Assert.That(isFirstOldDeleted).IsTrue();
            await Assert.That(drawn).IsEqualTo(newSize);
            await Assert.That(shown).IsNotEqualTo(0);
            await Assert.That(shownSize).IsEqualTo(newSize);
            await Assert.That(isLastOldDeleted).IsTrue();
        }

        [Test]
        public async Task HiddenViewKeepsNoPicture()
        {
            // No other test has textures of this size
            var size = new Size(311, 211);
            var fences = TestOpenGL.FenceCount;
            var context = Begin();

            ShowFrame(size);
            DrawFrame();
            ShowFrame(size);
            Pictures.TryBegin(out _);
            var countWhileShown = TestOpenGL.CountTextures(size);

            Pictures.Hide();
            var countWhileFilling = TestOpenGL.CountTextures(size);
            var shownWhileHidden = Pictures.Shown;

            Finish(size);
            Pictures.Hide();
            var countWhileHidden = TestOpenGL.CountTextures(size);
            var hiddenFrame = DrawFrame();

            ShowFrame(size);
            var frameAfterwards = DrawFrame();
            var shownAfterwards = ShowFrame(size);

            Pictures.Delete();
            var fencesLeft = TestOpenGL.FenceCount - fences;
            context.End();

            await Assert.That(countWhileShown).IsEqualTo(2);
            await Assert.That(countWhileFilling).IsEqualTo(1);
            await Assert.That(shownWhileHidden).IsNull();
            await Assert.That(countWhileHidden).IsEqualTo(0);
            await Assert.That(hiddenFrame).IsEqualTo(Size.Empty);
            await Assert.That(frameAfterwards).IsEqualTo(size);
            await Assert.That(shownAfterwards).IsNotEqualTo(0);
            await Assert.That(fencesLeft).IsEqualTo(0);
        }

        [Test]
        public async Task ViewWithoutSpaceKeepsNoPicture()
        {
            using var app = new TestApp(Platform, new Size(765, 464));
            app.App.Windows[0].Pictures.Add(Pictures);
            app.ShowPictures();
            var barHeight = app.Find("Tabs").Place.Bottom;

            Size withoutSpace, shownAgain;
            bool hasPictureWithoutSpace;

            using (app.CreateRenderer())
            {
                app.RunFrame();
                DrawFrame();
                app.RunFrame();

                // The title bar and the tab bar take the whole height
                app.Window.RequestFrame(new Size(765, barHeight), 1);
                app.RunFrame();
                hasPictureWithoutSpace = Pictures.Shown != null;
                withoutSpace = DrawFrame();

                app.Window.RequestFrame(new Size(765, 464), 1);
                app.RunFrame();
                shownAgain = DrawFrame();

                Pictures.Delete();
            }

            await Assert.That(hasPictureWithoutSpace).IsFalse();
            await Assert.That(withoutSpace).IsEqualTo(Size.Empty);
            await Assert.That(shownAgain).IsEqualTo(new Size(765, 464 - barHeight));
        }

        [Test]
        public async Task NewPictureOfTheSameSizeIsDrawnWithoutABuild()
        {
            using var app = new TestApp(Platform, new Size(765, 464));
            app.App.Windows[0].Pictures.Add(Pictures);
            app.ShowPictures();

            var drawList = app.Content.DrawList;
            var draws = new List<int>();
            var drawn = new List<int>();
            var shown = new List<int>();
            var rectCounts = new List<int>();

            using (app.CreateRenderer())
            {
                for (var frame = 0; frame < 4; frame++)
                {
                    draws.Clear();
                    TestOpenGL.DrawnTextures = draws;
                    app.RunFrame();
                    TestOpenGL.DrawnTextures = null;

                    drawn.Add(draws[^1]);
                    shown.Add(Pictures.Shown?.Handle ?? 0);
                    rectCounts.Add(drawList.Rects.Length);

                    // Add a rectangle that only the next build removes
                    drawList.Add(drawList.Rects[0]);
                    DrawFrame();
                }

                Pictures.Delete();
            }

            await Assert.That(shown[0]).IsEqualTo(0);
            await Assert.That(shown[1]).IsNotEqualTo(0);
            await Assert.That(shown[2]).IsNotEqualTo(shown[1]);
            await Assert.That(shown[3]).IsEqualTo(shown[1]);
            await Assert.That(string.Join(' ', drawn.Skip(1))).IsEqualTo(string.Join(' ', shown.Skip(1)));

            // Only the first picture needs a build, which removes the rectangle of the first frame
            var first = rectCounts[0];
            await Assert.That(string.Join(' ', rectCounts)).IsEqualTo(string.Join(' ', first, first + 1, first + 2, first + 3));
        }

        // Starts early, because the closing app waits for seconds
        [Test]
        [ExecutionPriority(TUnit.Core.Enums.Priority.High)]
        public async Task StuckViewerHoldsTheAppOnlyForAMoment()
        {
            using var drawing = new ManualResetEventSlim();
            using var free = new ManualResetEventSlim();

            // No other test uses this width for textures
            using var app = new TestApp(Platform, new Size(777, 464));

            ViewerPictures? viewerPictures = null;
            var viewer = TestViewer.Create(Platform, draw: () =>
            {
                if (viewerPictures!.TryBegin(out _))
                {
                    drawing.Set();
                    free.Wait(Timeout * 2);
                }
            });
            viewerPictures = new ViewerPictures(Platform, app.App.UiQueue, viewer.Queue);
            app.App.Viewers.Add(viewer);
            app.App.Windows[0].Pictures.Add(viewerPictures);

            app.ShowPictures();
            var pictureSize = new Size(777, 464 - app.Find("Tabs").Place.Bottom);
            app.UiThread.Start();
            await app.App.FirstFrame.WaitAsync(Timeout);
            viewer.Start();
            drawing.Wait(Timeout);

            await app.Window.CloseRequested!().WaitAsync(Timeout).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
            var join = Task.Run(app.UiThread.Join);
            var hasEnded = SpinWait.SpinUntil(() => join.IsCompleted, Timeout);
            var isStuck = !viewer.Ended.IsCompleted;
            var picturesInUse = TestOpenGL.CountTextures(pictureSize);

            free.Set();
            await viewer.Ended.WaitAsync(Timeout);
            var haveViewersEnded = await join;

            await Assert.That(hasEnded).IsTrue();
            await Assert.That(isStuck).IsTrue();
            await Assert.That(haveViewersEnded).IsFalse();
            await Assert.That(picturesInUse).IsEqualTo(1);
        }
    }
}
