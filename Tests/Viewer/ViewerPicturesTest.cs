using System.Drawing;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging.Abstractions;
using OpenTK.Graphics.OpenGL;
using ValveResourceFormat.App.Drawing;
using ValveResourceFormat.App.Main;
using ValveResourceFormat.CompiledShader;
using ValveResourceFormat.IO;
using ValveResourceFormat.Renderer;
using ValveResourceFormat.UI.Base;
using ValveResourceFormat.UI.Drawing;

namespace Tests.Viewer
{
    // These tests count the fences of all threads
    [NotInParallel(nameof(ViewerPicturesTest))]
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
        public async Task ViewerSleepsWhileTheGpuIsBusy()
        {
            var context = Begin();
            ShowFrame(ViewSize);

            TestOpenGL.BusyPolls = 3;
            Pictures.TryBegin(out var size);
            var delaysOfEmptyPicture = Platform.Delays.Count;

            TestOpenGL.BusyPolls = 5;
            Finish(size);
            var delaysOfFrame = Platform.Delays.Count - delaysOfEmptyPicture;
            context.End();

            await Assert.That(delaysOfEmptyPicture).IsEqualTo(3);
            await Assert.That(delaysOfFrame).IsEqualTo(5);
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

        [Test]
        public async Task ChangingVerticalSyncCountsAtOnce()
        {
            var context = Begin();
            ShowFrame(ViewSize);
            DrawFrame();
            ShowFrame(ViewSize);

            Pictures.HasVerticalSync = false;
            ShowFrame(ViewSize);
            var framesWithout = CountFrames();

            Pictures.HasVerticalSync = true;
            ShowFrame(ViewSize);
            ShowFrame(ViewSize);
            var framesWith = CountFrames();
            context.End();

            await Assert.That(framesWithout).IsEqualTo(5);
            await Assert.That(framesWith).IsEqualTo(1);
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

            // Change the size while the viewer draws a frame of the old size
            Pictures.TryBegin(out var oldSize);
            var whileChanging = ShowFrame(newSize);
            Finish(oldSize);
            var lastOfOldSize = ShowFrame(newSize);
            var isFirstOldDeleted = !TestOpenGL.Exists(old);

            var drawn = DrawFrame();
            var shown = ShowFrame(newSize);
            var shownSize = new Size(Pictures.Shown!.Width, Pictures.Shown.Height);
            var isLastOldDeleted = !TestOpenGL.Exists(lastOfOldSize);
            context.End();

            await Assert.That(oldSize).IsEqualTo(ViewSize);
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
        public async Task DeletingTakesThePictureThatAFailedViewerWasFilling()
        {
            // No other test has textures of this size
            var size = new Size(312, 212);
            var fences = TestOpenGL.FenceCount;
            var context = Begin();

            Pictures.HasVerticalSync = false;
            ShowFrame(size);
            Pictures.TryBegin(out _);
            var countBefore = TestOpenGL.CountTextures(size);

            Pictures.Delete();
            var countAfterwards = TestOpenGL.CountTextures(size);
            var fencesLeft = TestOpenGL.FenceCount - fences;
            context.End();

            await Assert.That(countBefore).IsEqualTo(2);
            await Assert.That(countAfterwards).IsEqualTo(0);
            await Assert.That(fencesLeft).IsEqualTo(0);
        }

        [Test]
        public async Task MinimizedWindowKeepsNoPicture()
        {
            using var app = new TestApp(Platform, new Size(765, 464));
            app.App.Windows[0].Pictures.Add(Pictures);
            app.ShowPictures();

            Size shown, minimized, restored;
            bool hasPicture, hasPictureWhileMinimized;

            using (app.CreateRenderer())
            {
                app.RunFrame();
                shown = DrawFrame();
                app.RunFrame();
                hasPicture = Pictures.Shown != null;

                app.Window.IsMinimized = true;
                app.RunFrame();
                hasPictureWhileMinimized = Pictures.Shown != null;
                minimized = DrawFrame();

                app.Window.IsMinimized = false;
                app.RunFrame();
                restored = DrawFrame();

                Pictures.Delete();
            }

            // The view is below the tab bar
            await Assert.That(shown).IsEqualTo(new Size(765, 394));
            await Assert.That(hasPicture).IsTrue();
            await Assert.That(hasPictureWhileMinimized).IsFalse();
            await Assert.That(minimized).IsEqualTo(Size.Empty);
            await Assert.That(restored).IsEqualTo(new Size(765, 394));
        }

        [Test]
        public async Task ViewWithoutSpaceKeepsNoPicture()
        {
            using var app = new TestApp(Platform, new Size(765, 464));
            app.App.Windows[0].Pictures.Add(Pictures);
            app.ShowPictures();

            Size withoutSpace, shownAgain;
            bool hasPictureWithoutSpace;

            using (app.CreateRenderer())
            {
                // Without vertical sync, only a hidden view stops the viewer
                Pictures.HasVerticalSync = false;
                app.RunFrame();
                DrawFrame();
                app.RunFrame();
                DrawFrame();

                // The title bar and the tab bar take the whole height
                app.Window.RequestFrame(new Size(765, 70), 1);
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
            await Assert.That(shownAgain).IsEqualTo(new Size(765, 394));
        }

        [Test]
        public async Task PicturesAreBesideEachOtherAndNeverStretched()
        {
            var firstSize = new Size(765, 464);
            using var app = new TestApp(Platform, firstSize);
            var appWindow = app.App.Windows[0];
            var second = new ViewerPictures(Platform, new ThreadQueue(), new ThreadQueue());
            appWindow.Pictures.AddRange([Pictures, second]);
            app.ShowPictures();

            var places = new List<string>();

            using (app.CreateRenderer())
            {
                void RunFrame(Size size)
                {
                    app.Window.RequestFrame(size, 1);
                    app.RunFrame();

                    var shown = appWindow.Content.DrawList.Rects.ToArray().Where(rect => rect.Texture == TextureKind.Picture);
                    places.Add(string.Join(' ', shown.Select(rect => Describe(rect.Place))));
                }

                static string Describe(Vector4 edges)
                    => string.Create(CultureInfo.InvariantCulture, $"{edges.X},{edges.Y},{edges.Z - edges.X}x{edges.W - edges.Y}");

                RunFrame(firstSize);
                DrawFrame(Pictures);
                DrawFrame(second);

                // Views with the size of the pictures, then larger views, then smaller views
                RunFrame(firstSize);
                RunFrame(new Size(1000, 600));
                RunFrame(new Size(401, 300));

                Pictures.Delete();
                second.Delete();
            }

            await Assert.That(places[0]).IsEmpty();
            await Assert.That(places[1]).IsEqualTo("0,70,382x394 382,70,383x394");
            await Assert.That(places[2]).IsEqualTo("0,70,382x394 500,70,383x394");
            await Assert.That(places[3]).IsEqualTo("0,70,200x230 200,70,201x230");
        }

        [Test]
        public async Task NewPictureOfTheSameSizeIsDrawnWithoutABuild()
        {
            using var app = new TestApp(Platform, new Size(765, 464));
            app.App.Windows[0].Pictures.Add(Pictures);
            app.ShowPictures();

            var drawList = app.App.Windows[0].Content.DrawList;
            var draws = new List<TestOpenGL.RectDraw>();
            var drawn = new List<int>();
            var shown = new List<int>();
            var rectCounts = new List<int>();

            using (app.CreateRenderer())
            {
                for (var frame = 0; frame < 4; frame++)
                {
                    draws.Clear();
                    TestOpenGL.RectDraws = draws;
                    app.RunFrame();
                    TestOpenGL.RectDraws = null;

                    drawn.Add(draws[^1].Texture);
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

        [Test]
        public void FrameWithPicturesAllocatesNothing()
        {
            using var app = new TestApp(Platform, new Size(765, 464));
            app.App.Windows[0].Pictures.Add(Pictures);
            app.ShowPictures();

            using var renderer = app.CreateRenderer();
            var frame = Framebuffer.Prepare("Test", 765, 412, 0, ImageFormat.RGBA8888, null);
            frame.Initialize();

            RepeatedFrame.AllocatesNothing(() =>
            {
                app.RunFrame();

                if (Pictures.TryBegin(out _))
                {
                    Pictures.Finish(frame);
                }
            });

            frame.Delete();
            Pictures.Delete();
        }

        /// <summary>Adds a viewer with a separate thread to the first window of the app.</summary>
        private TestViewer AddViewer(Application app, Action<int> drawn)
        {
            ViewerPictures? viewerPictures = null;
            Framebuffer? frame = null;
            var count = 0;

            var viewer = TestViewer.Create(
                Platform,
                load: () =>
                {
                    frame = Framebuffer.Prepare("Test", 4, 4, 0, ImageFormat.RGBA8888, null);
                    frame.Initialize();
                },
                draw: () =>
                {
                    if (viewerPictures!.TryBegin(out var size))
                    {
                        frame!.Resize(size.Width, size.Height);
                        viewerPictures.Finish(frame);
                        drawn(++count);
                    }
                },
                disposeGraphics: () => frame?.Delete());

            viewerPictures = new ViewerPictures(Platform, app.UiQueue, viewer.Queue);
            app.Viewers.Add(viewer);
            app.Windows[0].Pictures.Add(viewerPictures);
            return viewer;
        }

        [Test]
        public async Task ViewersDrawWhileTheAppRunsAndEndWithIt()
        {
            const int FrameCount = 20;

            using var app = new TestApp(Platform, new Size(765, 464));

            var fences = TestOpenGL.FenceCount;
            var waits = TestOpenGL.UnflushedWaits;
            using var drawn = new CountdownEvent(2);

            void OnDrawn(int count)
            {
                if (count == FrameCount)
                {
                    drawn.Signal();
                }
            }

            var first = AddViewer(app.App, OnDrawn);
            var second = AddViewer(app.App, OnDrawn);
            app.ShowPictures();
            app.UiThread.Start();
            await app.App.FirstFrame.WaitAsync(Timeout);
            first.Start();
            second.Start();

            var hasDrawn = drawn.Wait(Timeout);
            await app.Window.CloseRequested!().WaitAsync(Timeout).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
            var haveViewersEnded = app.UiThread.Join();

            await Assert.That(hasDrawn).IsTrue();
            await Assert.That(haveViewersEnded).IsTrue();
            await Assert.That(first.Error ?? second.Error).IsNull();
            await Assert.That(first.Ended.IsCompleted && second.Ended.IsCompleted).IsTrue();
            await Assert.That(TestOpenGL.FenceCount - fences).IsEqualTo(0);
            await Assert.That(TestOpenGL.UnflushedWaits - waits).IsEqualTo(0);
        }

        [Test]
        public async Task ViewerThatOpensWhileTheAppClosesEndsWithIt()
        {
            using var app = new TestApp(Platform, new Size(765, 464));
            var viewer = TestViewer.Create(Platform);

            app.UiThread.Start();
            await app.App.FirstFrame.WaitAsync(Timeout);

            // Close the app and add a viewer before the UI thread checks IsClosed
            app.App.UiQueue.Post(_ =>
            {
                app.App.Close();
                app.App.Viewers.Add(viewer);
                viewer.Start();
            }, null);

            var haveViewersEnded = app.UiThread.Join();

            await Assert.That(haveViewersEnded).IsTrue();
            await Assert.That(viewer.Ended.IsCompleted).IsTrue();
        }

        [Test]
        public async Task StuckViewerHoldsTheAppOnlyForAMoment()
        {
            // Size of the view below the tab bar, which no other test uses for textures
            var pictureSize = new Size(777, 394);

            using var drawing = new ManualResetEventSlim();
            using var free = new ManualResetEventSlim();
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
