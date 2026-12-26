using System.Diagnostics;
using System.Drawing;
using System.Linq;
using System.Runtime.Versioning;
using System.Threading;
using System.Threading.Tasks;
using Source2Viewer.Main;
using Source2Viewer.Platform;
using Source2Viewer.Shell;
using Source2Viewer.UI.Controls;
using TUnit.Core.Enums;

namespace Tests.Viewer
{
    public sealed class UiThreadTest : IDisposable
    {
        /// <summary>Time after which a thread counts as stuck.</summary>
        private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(10);

        private readonly TestPlatform Platform = new();
        private readonly TestApp TestApp;

        private App App => TestApp.App;
        private PlatformWindow Window => TestApp.Window;
        private UiThread UiThread => TestApp.UiThread;

        public UiThreadTest()
        {
            TestApp = new TestApp(Platform, new Size(765, 464));
        }

        public void Dispose() => TestApp.Dispose();

        /// <summary>Closes the window like a user, and waits until the thread has ended.</summary>
        private void CloseAndJoin()
        {
            Window.CloseRequested!();
            UiThread.Join();
        }

        private bool WaitForFrames(int count)
            => SpinWait.SpinUntil(() => Platform.Calls.Count(call => call == nameof(IPlatform.SwapBuffers)) == count, Timeout);

        [Test]
        public async Task WindowShowsAfterTheFirstFrame()
        {
            using var renderer = TestApp.CreateRenderer();

            await Assert.That(App.FirstFrame.IsCompleted).IsFalse();
            await Assert.That(string.Join(' ', Platform.Calls)).IsEqualTo("MakeCurrent");

            UiThread.RunFrame(TimeSpan.Zero);

            await Assert.That(App.FirstFrame.IsCompletedSuccessfully).IsTrue();
            await Assert.That(string.Join(' ', Platform.Calls)).IsEqualTo("MakeCurrent SwapBuffers ShowWindow");

            UiThread.RunFrame(TimeSpan.Zero);

            await Assert.That(string.Join(' ', Platform.Calls)).IsEqualTo("MakeCurrent SwapBuffers ShowWindow SwapBuffers");
        }

        [Test]
        public async Task ClosingBeforeTheFirstFrameNeverShowsTheWindow()
        {
            var begun = Window.CloseRequested!();
            UiThread.RunFrame(TimeSpan.Zero);
            await begun.WaitAsync(Timeout);

            await Assert.That(string.Join(' ', Platform.Calls)).IsEqualTo("HideWindow");
            await Assert.That(App.FirstFrame.IsCompleted).IsFalse();
        }

        [Test]
        public async Task CodeBehindTheFirstFrameRunsOutsideOfIt()
        {
            var threadName = App.FirstFrame.ContinueWith(_ => Thread.CurrentThread.Name, CancellationToken.None, TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);

            UiThread.Start();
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

            UiThread.Start();

            // Don't use ThreadQueue.Run, whose scheduler returns to the thread even without a synchronization context
            App.UiQueue.Post(_ => started.SetResult(GetThreadNameAfterAwait()), null);

            var threadName = await await started.Task;
            CloseAndJoin();

            await Assert.That(threadName).IsEqualTo(nameof(UiThread));
        }

        [Test]
        public void RepeatedFrameAllocatesNothing()
        {
            using var renderer = TestApp.CreateRenderer();

            RepeatedFrame.AllocatesNothing(() => UiThread.RunFrame(TimeSpan.Zero));
        }

        [Test]
        public async Task NewGlyphsAreUploadedWithTheFrameThatShowsThem()
        {
            using var renderer = TestApp.CreateRenderer();
            var atlas = App.Fonts.CoverageAtlas;
            var letters = string.Join(' ', "ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz".ToCharArray());
            var firstSize = atlas.Size;
            App.Windows[0].BuildPage = ui => ui.Label(letters, wraps: true);

            // The second scale fills the atlas, so all glyphs move to a larger texture
            foreach (var scale in new[] { 1, 20 })
            {
                Window.RequestFrame(new Size(2000, 2000), scale);

                // Without a renderer, the glyphs wait for the next frame
                UiThread.Renderer = null;
                UiThread.RunFrame(TimeSpan.Zero);
                var waiting = atlas.Uploads.ToArray().Select(upload => upload.Place);

                var uploads = new List<TestOpenGL.TextureUpload>();
                TestOpenGL.TextureUploads = uploads;
                UiThread.Renderer = renderer;
                UiThread.RunFrame(TimeSpan.Zero);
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
            using var renderer = TestApp.CreateRenderer();

            Window.IsMinimized = true;
            UiThread.RunFrame(TimeSpan.Zero);
            await Assert.That(Platform.PresentedSize).IsEqualTo(Size.Empty);

            Window.IsMinimized = false;
            UiThread.RunFrame(TimeSpan.Zero);
            await Assert.That(Platform.PresentedSize).IsEqualTo(new Size(765, 464));
        }

        [Test]
        public async Task ClosingTheWindowEndsTheThread()
        {
            UiThread.Start();
            await App.FirstFrame;

            CloseAndJoin();

            await Assert.That(string.Join(' ', Platform.Calls)).IsEqualTo("MakeCurrent SwapBuffers ShowWindow HideWindow ReleaseContext Quit");
        }

        [Test]
        public async Task ClosingTheWindowWaitsForAStuckThread()
        {
            using var free = new ManualResetEventSlim();

            UiThread.Start();
            await App.FirstFrame;
            App.UiQueue.Post(_ => free.Wait(), null);

            var begun = Window.CloseRequested!();
            await Task.Delay(100);
            var isWaiting = !begun.IsCompleted;
            free.Set();

            // The task is cancelled if the thread ends first
            await begun.WaitAsync(Timeout).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
            UiThread.Join();

            await Assert.That(isWaiting).IsTrue();
            await Assert.That(begun.IsCompleted).IsTrue();
        }

        [Test]
        public async Task ClosingTheWindowAgainDoesNotWaitForTheEndedThread()
        {
            UiThread.Start();
            await App.FirstFrame;
            CloseAndJoin();

            var begun = Window.CloseRequested!();

            await Assert.That(async () => await begun.WaitAsync(Timeout)).Throws<OperationCanceledException>();
        }

        [Test]
        public async Task FramesWaitForTheRestOfTheRefresh()
        {
            Window.RefreshInterval = TimeSpan.FromMilliseconds(200);
            UiThread.Start();
            await App.FirstFrame;

            // Wait well past the refresh of the first frame, because a timer can end early
            await Task.Delay(Window.RefreshInterval * 2);
            var started = Stopwatch.GetTimestamp();
            App.UiQueue.Wake();
            var isLateFramePresented = WaitForFrames(2);
            var delaysOfLateFrame = Platform.Delays.Count;

            App.UiQueue.Wake();
            var isNextFramePresented = WaitForFrames(3);
            var elapsed = Stopwatch.GetElapsedTime(started);
            var delayed = TimeSpan.FromTicks(Platform.Delays.Sum(delay => delay.Ticks));

            CloseAndJoin();

            await Assert.That(isLateFramePresented).IsTrue();
            await Assert.That(delaysOfLateFrame).IsEqualTo(0);
            await Assert.That(isNextFramePresented).IsTrue();
            await Assert.That(elapsed).IsGreaterThanOrEqualTo(Window.RefreshInterval);
            await Assert.That(delayed).IsLessThanOrEqualTo(Window.RefreshInterval);
        }

        [Test]
        public async Task NewSizeIsNotPaced()
        {
            Window.RefreshInterval = Timeout * 3;
            UiThread.Start();
            await App.FirstFrame;

            Window.RequestFrame(new Size(900, 600), 1);
            var isPresentedAtOnce = Window.FramePresented.WaitOne(Timeout);
            var delaysOfFirstSize = Platform.Delays.Count;

            // Request the next size in the middle of a wait
            App.UiQueue.Wake();
            var isPaced = SpinWait.SpinUntil(() => !Platform.Delays.IsEmpty, Timeout);
            Window.RequestFrame(new Size(500, 400), 1);
            var isPresentedDuringTheWait = Window.FramePresented.WaitOne(Timeout);
            var presentedSize = Platform.PresentedSize;

            Window.RefreshInterval = TimeSpan.Zero;
            CloseAndJoin();

            await Assert.That(isPresentedAtOnce).IsTrue();
            await Assert.That(delaysOfFirstSize).IsEqualTo(0);
            await Assert.That(isPaced).IsTrue();
            await Assert.That(isPresentedDuringTheWait).IsTrue();
            await Assert.That(presentedSize).IsEqualTo(new Size(500, 400));
        }

        [Test]
        public async Task InputWakesTheThread()
        {
            UiThread.Start();
            await App.FirstFrame;

            TestApp.Input.MoveTo(new Point(10, 10));
            var isHandled = WaitForFrames(2);
            CloseAndJoin();

            await Assert.That(isHandled).IsTrue();
        }

        [Test]
        public async Task ThreadWakesByItselfWhenTheContentAsksForIt()
        {
            var interval = TimeSpan.FromMilliseconds(30);
            var times = new List<TimeSpan>();
            using var built = new ManualResetEventSlim();

            App.Windows[0].BuildPage = ui =>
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
            };

            UiThread.Start();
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

            App.Windows[0].BuildPage = _ => shown = text;

            // The first frames start the app
            for (var i = 0; i < 3; i++)
            {
                UiThread.RunFrame(TimeSpan.Zero);
            }

            App.UiQueue.Post(_ => text = "After", null);
            UiThread.RunFrame(TimeSpan.Zero);

            await Assert.That(shown).IsEqualTo("After");
        }

        [Test]
        public async Task PictureOfTheWindowHasTheTimeOfItsFrame()
        {
            TimeSpan? pictureTime = null;
            TimeSpan? frameTime = null;
            var lastTime = TimeSpan.Zero;
            using var built = new ManualResetEventSlim();

            App.Windows[0].BuildPage = ui =>
            {
                lastTime = ui.Time;

                if (pictureTime != null && frameTime == null)
                {
                    frameTime = ui.Time;
                    built.Set();
                }
            };

            UiThread.Start();
            await App.FirstFrame;

            App.UiQueue.Post(_ =>
            {
                Thread.Sleep(5);
                UiThread.ReadWindowPixels().Dispose();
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
            Window.RequestFrame(new Size(900, 600), 1);
            Window.OnPresented(new Size(765, 464), default);
            await Assert.That(Window.FramePresented.WaitOne(0)).IsFalse();

            Window.OnPresented(new Size(900, 600), default);
            await Assert.That(Window.FramePresented.WaitOne(0)).IsTrue();
        }

        [Test]
        [RunOn(OS.Windows)]
        [SupportedOSPlatform("windows10.0.19041")]
        public async Task StuckThreadHoldsTheMainThreadOnlyForAMoment()
        {
            Window.RequestFrame(new Size(900, 600), 1);

            var started = Stopwatch.GetTimestamp();
            WindowsPlatform.WaitForFrame(Window);
            var elapsed = Stopwatch.GetElapsedTime(started);

            await Assert.That(Window.FramePresented.WaitOne(0)).IsFalse();
            await Assert.That(elapsed).IsBetween(TimeSpan.FromMilliseconds(30), TimeSpan.FromSeconds(1));
        }
    }
}
