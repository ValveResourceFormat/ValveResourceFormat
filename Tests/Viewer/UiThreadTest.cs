using System.Diagnostics;
using System.Drawing;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Source2Viewer.Drawing;
using Source2Viewer.Main;
using Source2Viewer.Platform;
using Source2Viewer.Shell;
using Source2Viewer.UI.Controls;
using Source2Viewer.UI.Core;

namespace Tests.Viewer
{
    public sealed class UiThreadTest : IDisposable
    {
        /// <summary>Time after which a thread counts as stuck.</summary>
        private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(10);

        private readonly TestPlatform platform = new();
        private readonly PlatformWindow window = new(1, 1);
        private readonly App app;
        private readonly UiThread uiThread;

        public UiThreadTest()
        {
            window.RequestFrame(new Size(765, 464), 1);
            app = new App(platform);
            app.Windows.Add(new AppWindow(app, window));
            uiThread = new UiThread(app);
        }

        public void Dispose() => window.Dispose();

        /// <summary>Closes the window like a user, and waits until the thread has ended.</summary>
        private void CloseAndJoin()
        {
            window.CloseRequested!();
            uiThread.Join();
        }

        private bool WaitForFrames(int count)
            => SpinWait.SpinUntil(() => platform.Calls.Count(call => call == nameof(IPlatform.SwapBuffers)) == count, Timeout);

        [Test]
        public async Task WindowShowsAfterTheFirstFrame()
        {
            using var renderer = new UiRenderer(platform, window, app.Fonts);

            await Assert.That(app.FirstFrame.IsCompleted).IsFalse();
            await Assert.That(string.Join(' ', platform.Calls)).IsEqualTo("MakeCurrent");

            uiThread.RunFrame(renderer, TimeSpan.Zero);

            await Assert.That(app.FirstFrame.IsCompletedSuccessfully).IsTrue();
            await Assert.That(string.Join(' ', platform.Calls)).IsEqualTo("MakeCurrent SwapBuffers ShowWindow");

            uiThread.RunFrame(renderer, TimeSpan.Zero);

            await Assert.That(string.Join(' ', platform.Calls)).IsEqualTo("MakeCurrent SwapBuffers ShowWindow SwapBuffers");
        }

        [Test]
        public async Task ClosingBeforeTheFirstFrameNeverShowsTheWindow()
        {
            var begun = window.CloseRequested!();
            uiThread.RunFrame(null, TimeSpan.Zero);
            await begun.WaitAsync(Timeout);

            await Assert.That(string.Join(' ', platform.Calls)).IsEqualTo("HideWindow");
            await Assert.That(app.FirstFrame.IsCompleted).IsFalse();
        }

        [Test]
        public async Task CodeBehindTheFirstFrameRunsOutsideOfIt()
        {
            var threadName = app.FirstFrame.ContinueWith(_ => Thread.CurrentThread.Name, CancellationToken.None, TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);

            uiThread.Start();
            var name = await threadName;
            CloseAndJoin();

            await Assert.That(name).IsNotEqualTo(nameof(UiThread));
        }

        [Test]
        public async Task AwaitReturnsToTheUiThread()
        {
            static async Task<string?> GetThreadNameAfterAwait()
            {
                await Task.Run(() => Thread.Sleep(10));
                return Thread.CurrentThread.Name;
            }

            var started = new TaskCompletionSource<Task<string?>>(TaskCreationOptions.RunContinuationsAsynchronously);

            uiThread.Start();

            // Don't use ThreadQueue.Run, whose scheduler returns to the thread even without a synchronization context
            app.UiQueue.Post(_ => started.SetResult(GetThreadNameAfterAwait()), null);

            var threadName = await await started.Task;
            CloseAndJoin();

            await Assert.That(threadName).IsEqualTo(nameof(UiThread));
        }

        [Test]
        public void RepeatedFrameAllocatesNothing()
        {
            using var renderer = new UiRenderer(platform, window, app.Fonts);

            RepeatedFrame.AllocatesNothing(() => uiThread.RunFrame(renderer, TimeSpan.Zero));
        }

        [Test]
        public async Task NewGlyphsAreUploadedWithTheFrameThatShowsThem()
        {
            using var renderer = new UiRenderer(platform, window, app.Fonts);
            var atlas = app.Fonts.CoverageAtlas;
            var letters = string.Join(' ', "ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz".ToCharArray());
            var firstSize = atlas.Size;
            app.Windows[0].BuildPage = ui => ui.Label(letters, wraps: true);

            // The second scale fills the atlas, so all glyphs move to a larger texture
            foreach (var scale in new[] { 1, 20 })
            {
                window.RequestFrame(new Size(2000, 2000), scale);

                // Without a renderer, the glyphs wait for the next frame
                uiThread.RunFrame(null, TimeSpan.Zero);
                var waiting = atlas.Uploads.ToArray().Select(upload => upload.Place);

                var uploads = new List<TestOpenGL.TextureUpload>();
                TestOpenGL.TextureUploads = uploads;
                uiThread.RunFrame(renderer, TimeSpan.Zero);
                TestOpenGL.TextureUploads = null;

                await Assert.That(uploads.Count).IsGreaterThanOrEqualTo(letters.Replace(" ", "", StringComparison.Ordinal).Length);
                await Assert.That(uploads.Select(upload => upload.Place).SequenceEqual(waiting)).IsTrue();
                await Assert.That(uploads.All(upload => upload.TextureSize == new Size(atlas.Size, atlas.Size))).IsTrue();
                await Assert.That(atlas.Uploads.Length).IsEqualTo(0);
            }

            await Assert.That(atlas.Size).IsGreaterThan(firstSize);
        }

        [Test]
        public async Task MinimizedWindowIsNotDrawn()
        {
            using var renderer = new UiRenderer(platform, window, app.Fonts);

            window.IsMinimized = true;
            uiThread.RunFrame(renderer, TimeSpan.Zero);
            await Assert.That(platform.PresentedSize).IsEqualTo(Size.Empty);

            window.IsMinimized = false;
            uiThread.RunFrame(renderer, TimeSpan.Zero);
            await Assert.That(platform.PresentedSize).IsEqualTo(new Size(765, 464));
        }

        [Test]
        public async Task ClosingTheWindowEndsTheThread()
        {
            uiThread.Start();
            await app.FirstFrame;

            CloseAndJoin();

            await Assert.That(string.Join(' ', platform.Calls)).IsEqualTo("MakeCurrent SwapBuffers ShowWindow HideWindow ReleaseContext Quit");
        }

        [Test]
        public async Task ClosingTheWindowWaitsForAStuckThread()
        {
            using var free = new ManualResetEventSlim();

            uiThread.Start();
            await app.FirstFrame;
            app.UiQueue.Post(_ => free.Wait(), null);

            var begun = window.CloseRequested!();
            await Task.Delay(100);
            var isWaiting = !begun.IsCompleted;
            free.Set();

            // The task is cancelled if the thread ends first
            await begun.WaitAsync(Timeout).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
            uiThread.Join();

            await Assert.That(isWaiting).IsTrue();
            await Assert.That(begun.IsCompleted).IsTrue();
        }

        [Test]
        public async Task ClosingTheWindowAgainDoesNotWaitForTheEndedThread()
        {
            uiThread.Start();
            await app.FirstFrame;
            CloseAndJoin();

            var begun = window.CloseRequested!();

            await Assert.That(async () => await begun.WaitAsync(Timeout)).Throws<OperationCanceledException>();
        }

        [Test]
        public async Task FramesWaitForTheRestOfTheRefresh()
        {
            window.RefreshInterval = TimeSpan.FromMilliseconds(200);
            uiThread.Start();
            await app.FirstFrame;

            // Wait well past the refresh of the first frame, because a timer can end early
            await Task.Delay(window.RefreshInterval * 2);
            var started = Stopwatch.GetTimestamp();
            app.UiQueue.Wake();
            var isLateFramePresented = WaitForFrames(2);
            var delaysOfLateFrame = platform.Delays.Count;

            app.UiQueue.Wake();
            var isNextFramePresented = WaitForFrames(3);
            var elapsed = Stopwatch.GetElapsedTime(started);
            var delayed = TimeSpan.FromTicks(platform.Delays.Sum(delay => delay.Ticks));

            CloseAndJoin();

            await Assert.That(isLateFramePresented).IsTrue();
            await Assert.That(delaysOfLateFrame).IsEqualTo(0);
            await Assert.That(isNextFramePresented).IsTrue();
            await Assert.That(elapsed).IsGreaterThanOrEqualTo(window.RefreshInterval);
            await Assert.That(delayed).IsLessThanOrEqualTo(window.RefreshInterval);
        }

        [Test]
        public async Task NewSizeIsNotPaced()
        {
            window.RefreshInterval = Timeout * 3;
            uiThread.Start();
            await app.FirstFrame;

            window.RequestFrame(new Size(900, 600), 1);
            var isPresentedAtOnce = window.FramePresented.WaitOne(Timeout);
            var delaysOfFirstSize = platform.Delays.Count;

            // Request the next size in the middle of a wait
            app.UiQueue.Wake();
            var isPaced = SpinWait.SpinUntil(() => !platform.Delays.IsEmpty, Timeout);
            window.RequestFrame(new Size(500, 400), 1);
            var isPresentedDuringTheWait = window.FramePresented.WaitOne(Timeout);
            var presentedSize = platform.PresentedSize;

            window.RefreshInterval = TimeSpan.Zero;
            CloseAndJoin();

            await Assert.That(isPresentedAtOnce).IsTrue();
            await Assert.That(delaysOfFirstSize).IsEqualTo(0);
            await Assert.That(isPaced).IsTrue();
            await Assert.That(isPresentedDuringTheWait).IsTrue();
            await Assert.That(presentedSize).IsEqualTo(new Size(500, 400));
        }

        [Test]
        public async Task ThreadWakesByItselfWhenTheContentAsksForIt()
        {
            var interval = TimeSpan.FromMilliseconds(30);
            var times = new List<TimeSpan>();
            using var built = new ManualResetEventSlim();

            app.Windows[0] = new AppWindow(app, window)
            {
                Content = new UiWindow(app.Fonts, ui =>
                {
                    times.Add(ui.Time);

                    if (times.Count < 4)
                    {
                        ui.WakeAt(ui.Time + interval);
                    }
                    else
                    {
                        built.Set();
                    }
                }),
            };

            uiThread.Start();
            var isBuilt = built.Wait(Timeout);

            // The last build requested no other frame
            await Task.Delay(interval * 3);
            var count = times.Count;
            CloseAndJoin();

            await Assert.That(isBuilt).IsTrue();
            await Assert.That(count).IsEqualTo(4);

            for (var i = 1; i < count; i++)
            {
                await Assert.That(times[i] - times[i - 1]).IsGreaterThanOrEqualTo(interval);
            }
        }

        [Test]
        public async Task ContentIsBuiltAgainAfterPostedWork()
        {
            var text = "Before";
            var shown = "";

            app.Windows[0] = new AppWindow(app, window) { Content = new UiWindow(app.Fonts, ui => shown = text) };

            // The first frames start the app
            for (var i = 0; i < 3; i++)
            {
                uiThread.RunFrame(null, TimeSpan.Zero);
            }

            app.UiQueue.Post(_ => text = "After", null);
            uiThread.RunFrame(null, TimeSpan.Zero);

            await Assert.That(shown).IsEqualTo("After");
        }

        [Test]
        public async Task PictureOfTheWindowHasTheTimeOfItsFrame()
        {
            TimeSpan? pictureTime = null;
            TimeSpan? frameTime = null;
            var lastTime = TimeSpan.Zero;
            using var built = new ManualResetEventSlim();

            app.Windows[0] = new AppWindow(app, window)
            {
                Content = new UiWindow(app.Fonts, ui =>
                {
                    lastTime = ui.Time;

                    if (pictureTime != null && frameTime == null)
                    {
                        frameTime = ui.Time;
                        built.Set();
                    }
                }),
            };

            uiThread.Start();
            await app.FirstFrame;

            app.UiQueue.Post(_ =>
            {
                Thread.Sleep(5);
                uiThread.ReadWindowPixels().Dispose();
                pictureTime = lastTime;
            }, null);

            var isBuilt = built.Wait(Timeout);
            CloseAndJoin();

            await Assert.That(isBuilt).IsTrue();
            await Assert.That(pictureTime).IsEqualTo(frameTime);
        }

        [Test]
        public async Task FrameOfAnOldSizeDoesNotEndTheWait()
        {
            window.RequestFrame(new Size(900, 600), 1);
            window.OnPresented(new Size(765, 464), default);
            await Assert.That(window.FramePresented.WaitOne(0)).IsFalse();

            window.OnPresented(new Size(900, 600), default);
            await Assert.That(window.FramePresented.WaitOne(0)).IsTrue();
        }

        [Test]
        public async Task StuckThreadHoldsTheMainThreadOnlyForAMoment()
        {
            if (!OperatingSystem.IsWindowsVersionAtLeast(10, 0, 19041))
            {
                Skip.Test("Only the main thread of Windows waits");
                return;
            }

            window.RequestFrame(new Size(900, 600), 1);

            var started = Stopwatch.GetTimestamp();
            WindowsPlatform.WaitForFrame(window);
            var elapsed = Stopwatch.GetElapsedTime(started);

            await Assert.That(window.FramePresented.WaitOne(0)).IsFalse();
            await Assert.That(elapsed).IsBetween(TimeSpan.FromMilliseconds(30), TimeSpan.FromSeconds(1));
        }
    }
}
