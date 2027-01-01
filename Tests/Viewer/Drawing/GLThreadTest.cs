using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;
using ValveResourceFormat.App.Platform;

namespace Tests.Viewer
{
    public class GLThreadTest
    {
        /// <summary>Time after which a thread counts as stuck.</summary>
        private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(10);

        private const string AllCalls = "CreateContextWindow MakeCurrent ReleaseContext DestroyWindow";

        private readonly TestPlatform Platform = new();

        private string Calls => string.Join(' ', Platform.Calls);

        [Test]
        public async Task LoadsDrawsAndRunsItsQueueOnOneThread()
        {
            var steps = new List<(string Name, Thread Thread)>();

            TestViewer viewer = null!;

            viewer = TestViewer.Create(
                Platform,
                load: () =>
                {
                    steps.Add(("load", Thread.CurrentThread));
                    viewer.Queue.Post(() => steps.Add(("run", Thread.CurrentThread)));
                },
                draw: () => steps.Add(("draw", Thread.CurrentThread)),
                disposeGraphics: () => steps.Add(("dispose", Thread.CurrentThread)));

            // The second answer comes after the first frame
            viewer.Start();
            await viewer.Queue.Run(static () => true).WaitAsync(Timeout);
            await viewer.Queue.Run(static () => true).WaitAsync(Timeout);
            await viewer.CloseAsync().WaitAsync(Timeout);

            var thread = steps[0].Thread;
            var names = string.Join(' ', steps.Select(step => step.Name));

            // The first picture shows what was posted during the load
            await Assert.That(names).StartsWith("load run draw");
            await Assert.That(names).EndsWith("dispose");
            await Assert.That(steps.All(step => step.Thread == thread)).IsTrue();
            await Assert.That(Calls).IsEqualTo(AllCalls);
        }

        [Test]
        public async Task ClosingNeverWaitsForALoad()
        {
            using var loading = new ManualResetEventSlim();
            using var free = new ManualResetEventSlim();
            using var cancelled = new ManualResetEventSlim();
            Thread? cancelThread = null;
            var isCancelledOnPool = false;
            var hasDrawn = false;

            var viewer = TestViewer.Create(
                Platform,
                load: () =>
                {
                    loading.Set();
                    free.Wait(Timeout);
                },
                draw: () => hasDrawn = true);

            viewer.Context.CancellationToken.Register(() =>
            {
                cancelThread = Thread.CurrentThread;
                isCancelledOnPool = cancelThread.IsThreadPoolThread;
                cancelled.Set();
            });

            viewer.Start();
            loading.Wait(Timeout);

            var queuedWork = viewer.Queue.Run(static () => true);
            var closeThread = Thread.CurrentThread;
            var ended = viewer.CloseAsync();
            var isWaiting = !ended.IsCompleted;

            // The queued work is cancelled while the thread still loads
            await ((Task)queuedWork).WaitAsync(Timeout).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
            var isQueuedWorkCancelled = queuedWork.IsCanceled && !ended.IsCompleted;
            var isLoadCancelled = cancelled.Wait(Timeout);

            free.Set();
            await ended.WaitAsync(Timeout);

            // The load can fill the thread pool, and the caller of CloseAsync never waits
            await Assert.That(isLoadCancelled).IsTrue();
            await Assert.That(isCancelledOnPool).IsFalse();
            await Assert.That(cancelThread).IsNotEqualTo(closeThread);

            await Assert.That(isWaiting).IsTrue();
            await Assert.That(isQueuedWorkCancelled).IsTrue();
            await Assert.That(hasDrawn).IsFalse();
            await Assert.That(viewer.Error).IsNull();
            await Assert.That(Calls).IsEqualTo(AllCalls);
        }

        [Test]
        [Arguments(true)]
        [Arguments(false)]
        public async Task GraphicsAreFreedOnlyAfterAllLoads(bool isStarted)
        {
            using var stopping = new ManualResetEventSlim();
            using var freed = new ManualResetEventSlim();
            var viewer = TestViewer.Create(Platform, stopSound: stopping.Set, disposeGraphics: freed.Set);
            var loading = viewer.Context.BeginLoading();

            if (isStarted)
            {
                viewer.Start();
            }

            var ended = viewer.CloseAsync();

            // The wait for the loads follows the end of the sound
            var isStopping = stopping.Wait(Timeout);
            var isFreedEarly = freed.Wait(TimeSpan.FromMilliseconds(100));
            loading.Dispose();
            await ended.WaitAsync(Timeout);

            await Assert.That(isStopping).IsTrue();
            await Assert.That(isFreedEarly).IsFalse();
            await Assert.That(freed.IsSet).IsTrue();
        }

        [Test]
        [Arguments("window", "CreateContextWindow")]
        [Arguments("load", AllCalls)]
        [Arguments("draw", AllCalls)]
        public async Task ErrorEndsTheViewerAndFreesEverything(string step, string expectedCalls)
        {
            var error = new TimeZoneNotFoundException();
            var isDisposed = false;

            void ThrowIn(string name)
            {
                if (name == step)
                {
                    throw error;
                }
            }

            if (step == "window")
            {
                Platform.MakeContextWindow = () => Task.FromException<PlatformWindow>(error);
            }

            var viewer = TestViewer.Create(Platform, load: () => ThrowIn("load"), draw: () => ThrowIn("draw"), disposeGraphics: () => isDisposed = true);

            var queuedWork = viewer.Queue.Run(static () => true);
            viewer.Start();
            await viewer.Ended.WaitAsync(Timeout);
            await ((Task)queuedWork).WaitAsync(Timeout).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);

            await Assert.That(viewer.Error).IsEqualTo(error);
            await Assert.That(isDisposed).IsTrue();

            // The work runs before the first frame
            await Assert.That(queuedWork.IsCanceled).IsEqualTo(step != "draw");
            await Assert.That(Calls).IsEqualTo(expectedCalls);
        }

        // A viewer of another test on the same thread would hide a leak
        [Test]
        [NotInParallel]
        public async Task ClosedViewerDoesNotStayInMemory()
        {
            var viewer = OpenAndClose();

            var isCollected = SpinWait.SpinUntil(() =>
            {
                GC.Collect();
                GC.WaitForPendingFinalizers();
                return !viewer.IsAlive;
            }, Timeout);

            await Assert.That(isCollected).IsTrue();
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private WeakReference OpenAndClose()
        {
            var viewer = TestViewer.Create(Platform);
            viewer.Start();
            viewer.Queue.Run(static () => true).Wait(Timeout);
            viewer.CloseAsync().Wait(Timeout);
            return new WeakReference(viewer);
        }
    }
}
