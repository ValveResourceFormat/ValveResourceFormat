using System.Drawing;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging.Abstractions;
using OpenTK.Graphics.OpenGL;
using Source2Viewer.Drawing;
using Source2Viewer.Main;
using Source2Viewer.Platform;
using Source2Viewer.Shell;
using Source2Viewer.UI.Base;
using Source2Viewer.UI.Drawing;
using ValveResourceFormat.CompiledShader;
using ValveResourceFormat.IO;
using ValveResourceFormat.Renderer;

namespace Tests.Viewer
{
    // These tests count the fences of all threads
    [NotInParallel(nameof(ViewerPicturesTest))]
    public sealed class ViewerPicturesTest : IDisposable
    {
        private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(10);
        private static readonly Size ViewSize = new(300, 200);

        private readonly TestPlatform platform = new();
        private readonly GameFileLoader fileLoader = new(null, null);
        private readonly RendererContext rendererContext;
        private int uiWakes;
        private int viewerWakes;
        private readonly ViewerPictures pictures;

        public ViewerPicturesTest()
        {
            rendererContext = new RendererContext(fileLoader, NullLogger.Instance);
            pictures = new ViewerPictures(platform, new ThreadQueue(() => uiWakes++), new ThreadQueue(() => viewerWakes++));
        }

        public void Dispose()
        {
            rendererContext.Dispose();
            fileLoader.Dispose();
        }

        /// <summary>Makes a context current on this thread, which plays both the UI and the viewer. No await may follow before <see cref="GraphicsContext.End"/>.</summary>
        private GraphicsContext Begin()
        {
            GL.LoadBindings(new PlatformBindings(platform));
            var context = rendererContext.Device.CreateContext();
            context.Begin();
            return context;
        }

        /// <summary>Draws a frame as a viewer does.</summary>
        /// <returns>Size of the picture, or an empty one when there was none to fill.</returns>
        private Size DrawFrame() => DrawFrame(pictures);

        private static Size DrawFrame(ViewerPictures viewerPictures)
        {
            if (!viewerPictures.TryBegin(out var size))
            {
                return Size.Empty;
            }

            Finish(viewerPictures, size);
            return size;
        }

        private void Finish(Size size) => Finish(pictures, size);

        private static void Finish(ViewerPictures viewerPictures, Size size)
        {
            var frame = Framebuffer.Prepare("Test", size.Width, size.Height, 0, ImageFormat.RGBA8888, null);
            frame.Initialize();
            viewerPictures.Finish(frame);
            frame.Delete();
        }

        /// <summary>Plays one frame of the UI.</summary>
        /// <returns>The texture that the frame shows, or 0.</returns>
        private int ShowFrame(Size size)
        {
            pictures.TakeNewest();
            var shown = pictures.Shown?.Handle ?? 0;
            pictures.GiveBack(size);
            return shown;
        }

        [Test]
        public async Task WithVerticalSyncTheViewerWaitsUntilTheUiTookItsPicture()
        {
            var context = Begin();

            var beforeTheView = DrawFrame();
            var empty = ShowFrame(ViewSize);
            var wakesForTheFirst = viewerWakes;

            var first = DrawFrame();
            var uiWakesAfterTheFirst = uiWakes;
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

            TestOpenGL.BusyLooks = 3;
            pictures.TryBegin(out var size);
            var delaysOfEmptyPicture = platform.Delays.Count;

            TestOpenGL.BusyLooks = 5;
            Finish(size);
            var delaysOfFrame = platform.Delays.Count - delaysOfEmptyPicture;
            context.End();

            await Assert.That(delaysOfEmptyPicture).IsEqualTo(3);
            await Assert.That(delaysOfFrame).IsEqualTo(5);
        }

        [Test]
        public async Task WithoutVerticalSyncTheNewestPictureShows()
        {
            var context = Begin();
            pictures.HasVerticalSync = false;
            ShowFrame(ViewSize);

            var handles = new HashSet<int>();
            var frames = 0;
            var framesWhilePresenting = 0;
            var isNewest = true;

            for (var frame = 0; frame < 10; frame++)
            {
                frames += CountFrames();
                var newest = TestOpenGL.LastCopyTarget;

                pictures.TakeNewest();
                var shown = pictures.Shown!.Handle;
                isNewest &= shown == newest;
                handles.Add(shown);

                framesWhilePresenting += CountFrames();
                pictures.GiveBack(ViewSize);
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

            pictures.HasVerticalSync = false;
            ShowFrame(ViewSize);
            var framesWithout = CountFrames();

            pictures.HasVerticalSync = true;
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

            // A frame of the old size is being drawn while the size changes
            pictures.TryBegin(out var oldSize);
            var whileChanging = ShowFrame(newSize);
            Finish(oldSize);
            var lastOfOldSize = ShowFrame(newSize);
            var isFirstOldDeleted = !TestOpenGL.Exists(old);

            var drawn = DrawFrame();
            var shown = ShowFrame(newSize);
            var shownSize = new Size(pictures.Shown!.Width, pictures.Shown.Height);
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
            pictures.TryBegin(out _);
            var countWhileShown = TestOpenGL.CountTextures(size);

            pictures.Hide();
            var countWhileFilling = TestOpenGL.CountTextures(size);
            var shownWhileHidden = pictures.Shown;

            Finish(size);
            pictures.Hide();
            var countWhileHidden = TestOpenGL.CountTextures(size);
            var hiddenFrame = DrawFrame();

            ShowFrame(size);
            var frameAfterwards = DrawFrame();
            var shownAfterwards = ShowFrame(size);

            pictures.Delete();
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

            pictures.HasVerticalSync = false;
            ShowFrame(size);
            pictures.TryBegin(out _);
            var countBefore = TestOpenGL.CountTextures(size);

            pictures.Delete();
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
            using var window = new PlatformWindow(1, 1);
            window.RequestFrame(new Size(765, 464), 1);

            var app = new App(platform);
            app.Windows.Add(new AppWindow(app, window));
            app.Windows[0].Pictures.Add(pictures);

            Size shown, minimized, restored;
            bool hasPicture, hasPictureWhileMinimized;

            using (var renderer = new UiRenderer(platform, window))
            {
                var uiThread = new UiThread(app);
                uiThread.RunFrame(renderer, TimeSpan.Zero);
                shown = DrawFrame();
                uiThread.RunFrame(renderer, TimeSpan.Zero);
                hasPicture = pictures.Shown != null;

                window.IsMinimized = true;
                uiThread.RunFrame(renderer, TimeSpan.Zero);
                hasPictureWhileMinimized = pictures.Shown != null;
                minimized = DrawFrame();

                window.IsMinimized = false;
                uiThread.RunFrame(renderer, TimeSpan.Zero);
                restored = DrawFrame();

                pictures.Delete();
            }

            // The view is below the title bar
            await Assert.That(shown).IsEqualTo(new Size(765, 416));
            await Assert.That(hasPicture).IsTrue();
            await Assert.That(hasPictureWhileMinimized).IsFalse();
            await Assert.That(minimized).IsEqualTo(Size.Empty);
            await Assert.That(restored).IsEqualTo(new Size(765, 416));
        }

        [Test]
        public async Task PicturesAreBesideEachOtherAndNeverStretched()
        {
            var firstSize = new Size(765, 464);
            using var window = new PlatformWindow(1, 1);
            window.RequestFrame(firstSize, 1);

            var second = new ViewerPictures(platform, new ThreadQueue(), new ThreadQueue());
            var app = new App(platform);
            var appWindow = new AppWindow(app, window);
            app.Windows.Add(appWindow);
            appWindow.Pictures.AddRange([pictures, second]);

            var places = new List<string>();

            using (var renderer = new UiRenderer(platform, window))
            {
                var uiThread = new UiThread(app);

                void RunFrame(Size size)
                {
                    window.RequestFrame(size, 1);
                    uiThread.RunFrame(renderer, TimeSpan.Zero);

                    var shown = appWindow.Content.DrawList.Rects.ToArray().Where(rect => rect.Texture == TextureKind.Picture);
                    places.Add(string.Join(' ', shown.Select(rect => $"{rect.Place.X},{rect.Place.Y},{rect.Place.Z - rect.Place.X}x{rect.Place.W - rect.Place.Y}")));
                }

                RunFrame(firstSize);
                DrawFrame(pictures);
                DrawFrame(second);

                // The pictures fit into the first size, are smaller than the views of the second one, and larger than those of the last one
                RunFrame(firstSize);
                RunFrame(new Size(1000, 600));
                RunFrame(new Size(401, 300));

                pictures.Delete();
                second.Delete();
            }

            await Assert.That(places[0]).IsEmpty();
            await Assert.That(places[1]).IsEqualTo("0,48,382x416 382,48,383x416");
            await Assert.That(places[2]).IsEqualTo("0,48,382x416 500,48,383x416");
            await Assert.That(places[3]).IsEqualTo("0,48,200x252 200,48,201x252");
        }

        [Test]
        public async Task NewPictureOfTheSameSizeIsDrawnWithoutABuild()
        {
            using var window = new PlatformWindow(1, 1);
            window.RequestFrame(new Size(765, 464), 1);

            var app = new App(platform);
            var appWindow = new AppWindow(app, window);
            app.Windows.Add(appWindow);
            appWindow.Pictures.Add(pictures);

            var drawList = appWindow.Content.DrawList;
            var draws = new List<TestOpenGL.RectDraw>();
            var drawn = new List<int>();
            var shown = new List<int>();
            var rectCounts = new List<int>();

            using (var renderer = new UiRenderer(platform, window))
            {
                var uiThread = new UiThread(app);

                for (var frame = 0; frame < 4; frame++)
                {
                    draws.Clear();
                    TestOpenGL.RectDraws = draws;
                    uiThread.RunFrame(renderer, TimeSpan.Zero);
                    TestOpenGL.RectDraws = null;

                    drawn.Add(draws[^1].Texture);
                    shown.Add(pictures.Shown?.Handle ?? 0);
                    rectCounts.Add(drawList.Rects.Length);

                    // The next build forgets this one
                    drawList.Add(drawList.Rects[0]);
                    DrawFrame();
                }

                pictures.Delete();
            }

            await Assert.That(shown[0]).IsEqualTo(0);
            await Assert.That(shown[1]).IsNotEqualTo(0);
            await Assert.That(shown[2]).IsNotEqualTo(shown[1]);
            await Assert.That(shown[3]).IsEqualTo(shown[1]);
            await Assert.That(string.Join(' ', drawn.Skip(1))).IsEqualTo(string.Join(' ', shown.Skip(1)));

            // Only the size of the window and the first picture need a build. The window has a background, a bar and three buttons
            await Assert.That(string.Join(' ', rectCounts)).IsEqualTo("5 6 7 8");
        }

        [Test]
        public async Task FrameWithPicturesAllocatesNothing()
        {
            using var window = new PlatformWindow(1, 1);
            window.RequestFrame(new Size(765, 464), 1);

            var app = new App(platform);
            app.Windows.Add(new AppWindow(app, window));
            app.Windows[0].Pictures.Add(pictures);

            long allocated;

            using (var renderer = new UiRenderer(platform, window))
            {
                var uiThread = new UiThread(app);
                var frame = Framebuffer.Prepare("Test", 765, 416, 0, ImageFormat.RGBA8888, null);
                frame.Initialize();

                void RunFrame()
                {
                    uiThread.RunFrame(renderer, TimeSpan.Zero);

                    if (pictures.TryBegin(out _))
                    {
                        pictures.Finish(frame);
                    }
                }

                // The first frames start the app, make the pictures and compile their methods
                for (var i = 0; i < 5; i++)
                {
                    RunFrame();
                }

                var before = GC.GetAllocatedBytesForCurrentThread();
                RunFrame();
                RunFrame();
                allocated = GC.GetAllocatedBytesForCurrentThread() - before;

                frame.Delete();
                pictures.Delete();
            }

            await Assert.That(allocated).IsEqualTo(0);
        }

        /// <summary>A viewer with a thread of its own, in a window of the running app.</summary>
        private TestViewer AddViewer(App app, Action<int> drawn)
        {
            ViewerPictures? viewerPictures = null;
            Framebuffer? frame = null;
            var count = 0;

            var viewer = TestViewer.Create(
                platform,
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

            viewerPictures = new ViewerPictures(platform, app.UiQueue, viewer.Queue);
            app.Viewers.Add(viewer);
            app.Windows[0].Pictures.Add(viewerPictures);
            return viewer;
        }

        [Test]
        public async Task ViewersDrawWhileTheAppRunsAndEndWithIt()
        {
            const int FrameCount = 20;

            using var window = new PlatformWindow(1, 1);
            window.RequestFrame(new Size(765, 464), 1);

            var app = new App(platform);
            app.Windows.Add(new AppWindow(app, window));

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

            var first = AddViewer(app, OnDrawn);
            var second = AddViewer(app, OnDrawn);
            var uiThread = new UiThread(app);
            uiThread.Start();
            await app.FirstFrame.WaitAsync(Timeout);
            first.Start();
            second.Start();

            var hasDrawn = drawn.Wait(Timeout);
            await window.CloseRequested!().WaitAsync(Timeout).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
            var haveViewersEnded = uiThread.Join();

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
            using var window = new PlatformWindow(1, 1);
            window.RequestFrame(new Size(765, 464), 1);

            var app = new App(platform);
            app.Windows.Add(new AppWindow(app, window));
            var viewer = TestViewer.Create(platform);

            var uiThread = new UiThread(app);
            uiThread.Start();
            await app.FirstFrame.WaitAsync(Timeout);

            // The close and the new viewer both come before the UI thread sees that the app is closed
            app.UiQueue.Post(_ =>
            {
                app.Close();
                app.Viewers.Add(viewer);
                viewer.Start();
            }, null);

            var haveViewersEnded = uiThread.Join();

            await Assert.That(haveViewersEnded).IsTrue();
            await Assert.That(viewer.Ended.IsCompleted).IsTrue();
        }

        [Test]
        public async Task StuckViewerHoldsTheAppOnlyForAMoment()
        {
            // No other test has textures of this size, which is that of the view below the title bar
            var pictureSize = new Size(777, 416);

            using var drawing = new ManualResetEventSlim();
            using var free = new ManualResetEventSlim();
            using var window = new PlatformWindow(1, 1);
            window.RequestFrame(new Size(777, 464), 1);

            var app = new App(platform);
            app.Windows.Add(new AppWindow(app, window));

            ViewerPictures? viewerPictures = null;
            var viewer = TestViewer.Create(platform, draw: () =>
            {
                if (viewerPictures!.TryBegin(out _))
                {
                    drawing.Set();
                    free.Wait(Timeout * 2);
                }
            });
            viewerPictures = new ViewerPictures(platform, app.UiQueue, viewer.Queue);
            app.Viewers.Add(viewer);
            app.Windows[0].Pictures.Add(viewerPictures);

            var uiThread = new UiThread(app);
            uiThread.Start();
            await app.FirstFrame.WaitAsync(Timeout);
            viewer.Start();
            drawing.Wait(Timeout);

            await window.CloseRequested!().WaitAsync(Timeout).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
            var join = Task.Run(uiThread.Join);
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
