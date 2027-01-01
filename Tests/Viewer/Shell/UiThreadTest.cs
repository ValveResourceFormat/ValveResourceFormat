using System.Drawing;
using System.Threading;
using System.Threading.Tasks;
using ValveResourceFormat.App.Main;
using ValveResourceFormat.App.Platform;
using ValveResourceFormat.App.Shell;

namespace Tests.Viewer
{
    public sealed class UiThreadTest : IDisposable
    {
        /// <summary>Time after which a thread counts as stuck.</summary>
        private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(10);

        private readonly TestPlatform Platform = new();
        private readonly TestApp TestApp;

        private Application App => TestApp.App;
        private PlatformWindow Window => TestApp.Window;
        private UiThread UiThread => TestApp.UiThread;

        public UiThreadTest()
        {
            TestApp = new TestApp(Platform, new Size(765, 464), isActive: false);
        }

        public void Dispose() => TestApp.Dispose();

        /// <summary>Closes the window like a user, and waits until the thread has ended.</summary>
        private void CloseAndJoin()
        {
            Window.CloseRequested!();
            UiThread.Join();
        }

        [Test]
        public async Task ClosingTheWindowWaitsForAStuckThread()
        {
            using var free = new ManualResetEventSlim();

            UiThread.Start();
            await App.FirstFrame;
            App.UiQueue.Post(() => free.Wait());

            var begun = Window.CloseRequested!();
            await Task.Delay(100);
            var isWaiting = !begun.IsCompleted;
            free.Set();

            await begun.WaitAsync(Timeout);
            UiThread.Join();

            await Assert.That(isWaiting).IsTrue();
        }

        [Test]
        public async Task ClosingTheWindowNeedsNoThreadOfThePool()
        {
            var begun = Window.CloseRequested!();

            // Close the queue before the posted request runs
            App.UiQueue.Close();

            await Assert.That(begun.IsCompleted).IsTrue();
        }

        [Test]
        public async Task ThreadWakesByItselfWhenTheContentAsksForIt()
        {
            var interval = TimeSpan.FromMilliseconds(30);
            var times = new List<TimeSpan>();
            using var built = new ManualResetEventSlim();

            App.Windows[0].BuildContent = ui =>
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
        public async Task OnlyAPresentedFrameEndsTheWaitAndShowsTheWindow()
        {
            using var renderer = TestApp.CreateRenderer();
            var newSize = new Size(900, 600);
            var wasWaiting = false;
            Platform.Presenting = () => wasWaiting = !Window.FramePresented.WaitOne(0);

            App.Windows[0].BuildContent = _ =>
            {
                // The window is resized in the middle of the first frame
                if (Window.Size != newSize)
                {
                    Window.RequestFrame(newSize, 1);
                }
            };

            TestApp.RunFrame();
            await Assert.That(Window.FramePresented.WaitOne(0)).IsFalse();
            await Assert.That(App.FirstFrame.IsCompleted).IsFalse();

            TestApp.RunFrame();
            await Assert.That(Platform.PresentedSize).IsEqualTo(newSize);
            await Assert.That(wasWaiting).IsTrue();
            await Assert.That(Window.FramePresented.WaitOne(0)).IsTrue();
            await Assert.That(App.FirstFrame.IsCompleted).IsTrue();
        }
    }
}
