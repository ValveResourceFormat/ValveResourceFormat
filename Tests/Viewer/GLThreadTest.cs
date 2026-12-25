using System.Globalization;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;
using Source2Viewer.Configuration;
using Source2Viewer.Platform;
using Source2Viewer.UI.Base;
using ValveResourceFormat.Renderer;

namespace Tests.Viewer
{
    public class GLThreadTest
    {
        /// <summary>Time after which a thread counts as stuck.</summary>
        private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(10);

        private const string AllCalls = "CreateContextWindow MakeCurrent ReleaseContext DestroyWindow";

        private readonly TestPlatform platform = new();

        private string Calls => string.Join(' ', platform.Calls);

        [Test]
        public async Task LoadsDrawsAndRunsItsQueueOnOneThread()
        {
            var steps = new List<(string Name, Thread Thread)>();
            var priority = ThreadPriority.Normal;
            var isBackground = false;

            var viewer = TestViewer.Create(
                platform,
                load: () =>
                {
                    steps.Add(("load", Thread.CurrentThread));
                    priority = Thread.CurrentThread.Priority;
                    isBackground = Thread.CurrentThread.IsBackground;
                },
                draw: () => steps.Add(("draw", Thread.CurrentThread)),
                disposeGraphics: () => steps.Add(("dispose", Thread.CurrentThread)));

            viewer.Start();
            viewer.Queue.Post(_ => steps.Add(("run", Thread.CurrentThread)), null);
            await viewer.Queue.Run(static () => true).WaitAsync(Timeout);
            await viewer.CloseAsync().WaitAsync(Timeout);

            var thread = steps[0].Thread;
            var names = string.Join(' ', steps.Select(step => step.Name));

            await Assert.That(names).StartsWith("load draw run");
            await Assert.That(names).EndsWith("dispose");
            await Assert.That(steps.All(step => step.Thread == thread)).IsTrue();
            await Assert.That(Calls).IsEqualTo(AllCalls);

            await Assert.That(thread.Name).IsEqualTo("RenderLoop");
            await Assert.That(priority).IsEqualTo(ThreadPriority.AboveNormal);
            await Assert.That(isBackground).IsTrue();
        }

        [Test]
        public async Task TwoViewersDrawAtTheSameTime()
        {
            using var both = new Barrier(2);
            var met = 0;

            void Meet()
            {
                if (both.SignalAndWait(Timeout))
                {
                    Interlocked.Increment(ref met);
                }
            }

            var first = TestViewer.Create(platform, load: Meet);
            var second = TestViewer.Create(platform, load: Meet);

            first.Start();
            second.Start();
            await Task.WhenAll(first.Queue.Run(static () => true), second.Queue.Run(static () => true)).WaitAsync(Timeout);
            await Task.WhenAll(first.CloseAsync(), second.CloseAsync()).WaitAsync(Timeout);

            await Assert.That(met).IsEqualTo(2);
            await Assert.That(first.Thread).IsNotEqualTo(second.Thread);
        }

        [Test]
        public async Task ClosingNeverWaitsForALoad()
        {
            using var loading = new ManualResetEventSlim();
            using var free = new ManualResetEventSlim();
            var hasDrawn = false;

            var viewer = TestViewer.Create(
                platform,
                load: () =>
                {
                    loading.Set();
                    free.Wait(Timeout);
                },
                draw: () => hasDrawn = true);

            viewer.Start();
            loading.Wait(Timeout);

            var question = viewer.Queue.Run(static () => true);
            var ended = viewer.CloseAsync();
            var isWaiting = !ended.IsCompleted;

            // The question ends although the thread still loads
            await ((Task)question).WaitAsync(Timeout).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
            var isQuestionCancelled = question.IsCanceled && !ended.IsCompleted;

            free.Set();
            await ended.WaitAsync(Timeout);

            await Assert.That(isWaiting).IsTrue();
            await Assert.That(isQuestionCancelled).IsTrue();
            await Assert.That(hasDrawn).IsFalse();
            await Assert.That(viewer.Error).IsNull();
            await Assert.That(Calls).IsEqualTo(AllCalls);
        }

        [Test]
        public async Task ClosingCancelsTheLoad()
        {
            using var loading = new ManualResetEventSlim();
            var isCancelledInTime = false;
            TestViewer viewer = null!;

            viewer = TestViewer.Create(platform, load: () =>
            {
                loading.Set();
                isCancelledInTime = viewer.Context.CancellationToken.WaitHandle.WaitOne(Timeout);
                viewer.Context.CancellationToken.ThrowIfCancellationRequested();
            });

            viewer.Start();
            loading.Wait(Timeout);
            await viewer.CloseAsync().WaitAsync(Timeout * 2);

            await Assert.That(isCancelledInTime).IsTrue();
            await Assert.That(viewer.Error).IsNull();
            await Assert.That(Calls).IsEqualTo(AllCalls);
        }

        [Test]
        public async Task WindowThatComesAfterClosingIsDestroyed()
        {
            using var window = new PlatformWindow(1, 1);
            var made = new TaskCompletionSource<PlatformWindow>(TaskCreationOptions.RunContinuationsAsynchronously);
            platform.MakeContextWindow = () => made.Task;

            var viewer = TestViewer.Create(platform);
            viewer.Start();

            var ended = viewer.CloseAsync();
            made.SetResult(window);
            await ended.WaitAsync(Timeout);

            await Assert.That(viewer.Thread).IsNull();
            await Assert.That(viewer.Error).IsNull();
            await Assert.That(Calls).IsEqualTo("CreateContextWindow ReleaseContext DestroyWindow");
        }

        [Test]
        [Arguments("window")]
        [Arguments("load")]
        [Arguments("draw")]
        public async Task ErrorEndsTheViewerAndFreesEverything(string step)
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
                platform.MakeContextWindow = () => Task.FromException<PlatformWindow>(error);
            }

            var viewer = TestViewer.Create(platform, load: () => ThrowIn("load"), draw: () => ThrowIn("draw"), disposeGraphics: () => isDisposed = true);

            var question = viewer.Queue.Run(static () => true);
            viewer.Start();
            await viewer.Ended.WaitAsync(Timeout);

            await Assert.That(viewer.Error).IsEqualTo(error);
            await Assert.That(isDisposed).IsTrue();
            await Assert.That(async () => await question.WaitAsync(Timeout)).Throws<OperationCanceledException>();
            await Assert.That(Calls).IsEqualTo(step == "window" ? "CreateContextWindow" : AllCalls);
        }

        // The error of this test would count in the others with this key, which also set the port
        [Test]
        [NotInParallel(nameof(Automation))]
        public async Task ViewerGoesOnAfterAnErrorInPostedWork()
        {
            var first = Log.Count;
            var frames = 0;
            var viewer = TestViewer.Create(platform, draw: () => frames++);

            viewer.Queue.Post(_ => throw new TimeZoneNotFoundException("Test of posted work"), null);
            viewer.Start();
            var framesAtTheAnswer = await viewer.Queue.Run(() => frames).WaitAsync(Timeout);
            var framesLater = await viewer.Queue.Run(() => frames).WaitAsync(Timeout);
            await viewer.CloseAsync().WaitAsync(Timeout);

            var errors = Log.ReadFrom(first).Count(line => line.Category == Log.Category.ERROR && line.Message.Contains("Test of posted work", StringComparison.Ordinal));

            await Assert.That(framesLater).IsGreaterThan(framesAtTheAnswer);
            await Assert.That(errors).IsEqualTo(1);
            await Assert.That(viewer.Error).IsNull();
        }

        [Test]
        public async Task ContextOfAViewerIsSetUp()
        {
            const string Message = "Test of the driver";
            var first = Log.Count;
            var isTopRowFirst = false;

            var viewer = TestViewer.Create(platform, load: () =>
            {
                isTopRowFirst = TestOpenGL.IsTopRowFirst;
                TestOpenGL.SendError(Message);
            });

            viewer.Start();
            await viewer.Queue.Run(static () => true).WaitAsync(Timeout);
            await viewer.CloseAsync().WaitAsync(Timeout);

            var lines = Log.ReadFrom(first).Where(line => line.Message.Contains(Message, StringComparison.Ordinal)).Select(line => $"{line.Category} {line.Component} {line.Message}");

            await Assert.That(isTopRowFirst).IsTrue();
            await Assert.That(string.Join('|', lines)).IsEqualTo($"ERROR OpenGL [High Api Error] {Message}");
        }

        [Test]
        public async Task EachViewerHasStatisticsOfItsOwn()
        {
            static async Task<TestViewer> OpenAsync(IPlatform platform, bool isTimed)
            {
                PerfStats? stats = null;
                var viewer = TestViewer.Create(
                    platform,
                    load: () => stats = new PerfStats(),
                    disposeGraphics: () => stats?.Dispose());

                viewer.Start();

                await viewer.Queue.Run(() =>
                {
                    stats!.Timings.Capture = isTimed;
                    stats.MarkFrameBegin();
                    return true;
                }).WaitAsync(Timeout);

                return viewer;
            }

            static int CountTimestamps()
            {
                var before = TestOpenGL.TimestampCount;

                using (new GLDebugGroup("Test"))
                {
                }

                return TestOpenGL.TimestampCount - before;
            }

            var timed = await OpenAsync(platform, isTimed: true);
            var untimed = await OpenAsync(platform, isTimed: false);
            var timestamps = await timed.Queue.Run(CountTimestamps).WaitAsync(Timeout);
            var timestampsOfUntimed = await untimed.Queue.Run(CountTimestamps).WaitAsync(Timeout);
            await Task.WhenAll(timed.CloseAsync(), untimed.CloseAsync()).WaitAsync(Timeout);

            // One timestamp at the start of the group and one at its end
            await Assert.That(timestamps).IsEqualTo(2);
            await Assert.That(timestampsOfUntimed).IsEqualTo(0);
        }

        [Test]
        public async Task ViewerFreesNothingWhileALoadStillRuns()
        {
            using var isFreeing = new ManualResetEventSlim();
            var isFreedTooEarly = true;
            Task? load = null;
            TestViewer viewer = null!;

            viewer = TestViewer.Create(
                platform,
                load: () =>
                {
                    var loading = viewer.Context.BeginLoading();

                    load = Task.Run(() =>
                    {
                        using (loading)
                        {
                            // The load goes on for a moment after the cancel
                            viewer.Context.CancellationToken.WaitHandle.WaitOne(Timeout);
                            isFreedTooEarly = isFreeing.Wait(TimeSpan.FromMilliseconds(200));
                        }
                    });
                },
                disposeGraphics: isFreeing.Set);

            viewer.Start();
            await viewer.Queue.Run(static () => true).WaitAsync(Timeout);
            await viewer.CloseAsync().WaitAsync(Timeout);
            await load!.WaitAsync(Timeout);

            await Assert.That(isFreedTooEarly).IsFalse();
            await Assert.That(isFreeing.IsSet).IsTrue();
        }

        [Test]
        public async Task EachStepOfFreeingRunsWhenAnotherOneFails()
        {
            platform.ReleaseError = new InvalidOperationException("The context can't be released");
            var texture = 0;

            var viewer = TestViewer.Create(
                platform,
                load: () => texture = GraphicsDevice.CreateTexture(OpenTK.Graphics.OpenGL.TextureTarget.Texture2D, "Test"),
                disposeGraphics: () => throw new InvalidOperationException("The graphics can't be disposed"));

            viewer.Start();
            await viewer.Queue.Run(static () => true).WaitAsync(Timeout);
            var existed = TestOpenGL.Exists(texture);
            await viewer.CloseAsync().WaitAsync(Timeout);

            await Assert.That(existed).IsTrue();
            await Assert.That(TestOpenGL.Exists(texture)).IsFalse();
            await Assert.That(viewer.Error).IsNull();
            await Assert.That(Calls).IsEqualTo(AllCalls);
        }

        [Test]
        public async Task OneViewerAfterTheOtherUsesTheSameThreads()
        {
            const int ViewerCount = 50;
            var threads = new HashSet<Thread>();

            for (var i = 0; i < ViewerCount; i++)
            {
                var viewer = TestViewer.Create(platform);
                viewer.Start();
                await viewer.Queue.Run(static () => true).WaitAsync(Timeout);
                await viewer.CloseAsync().WaitAsync(Timeout);
                threads.Add(viewer.Thread!);
            }

            // There can be more than one thread, because the next viewer may start just before the thread waits again, and other tests use them too
            await Assert.That(threads.Count).IsLessThan(ViewerCount / 2);
        }

        // The viewers of other tests would take the thread that waits
        [Test]
        [NotInParallel]
        public async Task OnlyOneThreadStaysAfterManyViewers()
        {
            var viewers = new List<TestViewer>();

            for (var i = 0; i < 8; i++)
            {
                var viewer = TestViewer.Create(platform);
                viewer.Start();
                viewers.Add(viewer);
            }

            foreach (var viewer in viewers)
            {
                await viewer.Queue.Run(static () => true).WaitAsync(Timeout);
            }

            var threads = viewers.Select(viewer => viewer.Thread!).ToList();
            await Task.WhenAll(viewers.Select(viewer => viewer.CloseAsync())).WaitAsync(Timeout);

            SpinWait.SpinUntil(() => threads.Count(thread => thread.IsAlive) <= 1, Timeout);

            await Assert.That(threads.Distinct().Count()).IsEqualTo(viewers.Count);
            await Assert.That(threads.Count(thread => thread.IsAlive)).IsEqualTo(1);
        }

#if DEBUG
        // The log has the viewers of all tests
        [Test]
        [NotInParallel]
        public async Task LogHasTheStartAndEndOfEachViewer()
        {
            var firstLine = Log.Count;
            var first = TestViewer.Create(platform);
            var second = TestViewer.Create(platform);

            foreach (var viewer in new[] { first, second })
            {
                viewer.Start();
                await viewer.Queue.Run(static () => true).WaitAsync(Timeout);
            }

            await first.CloseAsync().WaitAsync(Timeout);
            await second.CloseAsync().WaitAsync(Timeout);

            var lines = Log.ReadFrom(firstLine).Where(line => line.Component == "RenderLoop").ToList();
            var number = int.Parse(lines[1].Message.AsSpan("Thread started (#".Length).TrimEnd(')'), CultureInfo.InvariantCulture);

            await Assert.That(lines.All(line => line.Category == Log.Category.DEBUG)).IsTrue();
            await Assert.That(string.Join('|', lines.Select(line => line.Message))).IsEqualTo(string.Join('|',
                "Registered GL instance, current count: 1",
                $"Thread started (#{number})",
                "Registered GL instance, current count: 2",
                $"Thread started (#{number + 1})",
                "Unregistered GL instance, current count: 1",
                $"Thread quit (#{number})",
                "Unregistered GL instance, current count: 0",
                $"Thread quit (#{number + 1})"));
        }
#endif

        // The viewer of another test on the same thread would take its place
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
            var viewer = TestViewer.Create(platform);
            viewer.Start();
            viewer.Queue.Run(static () => true).Wait(Timeout);
            viewer.CloseAsync().Wait(Timeout);
            return new WeakReference(viewer);
        }
    }
}
