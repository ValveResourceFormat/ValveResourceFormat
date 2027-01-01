using System.Collections.Concurrent;
using System.Drawing;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging.Abstractions;
using OpenTK.Graphics.OpenGL;
using SDL;
using ValveResourceFormat.App.Drawing;
using ValveResourceFormat.IO;
using ValveResourceFormat.Renderer;
using ValveResourceFormat.UI.Base;

namespace Tests.Viewer
{
    /// <summary>Test of when a viewer draws, and of the time that counts for a frame.</summary>
    public sealed class ViewerTimeTest : IDisposable
    {
        private readonly TestApp TestApp = new(new TestPlatform(), new Size(765, 464));

        public void Dispose() => TestApp.Dispose();

        /// <summary>Viewer that records the frames.</summary>
        private sealed class FrameViewer(ViewerSetup setup) : GLBaseControl(setup)
        {
            /// <summary>Time of each frame in seconds, and whether the frame was paused.</summary>
            public ConcurrentQueue<(float Time, bool IsPaused)> Frames { get; } = [];

            /// <summary>Value of <see cref="TimeUntilChange"/> in milliseconds, or negative for null. The viewer thread reads it.</summary>
            public int Interval { get; set; }

            protected override TimeSpan? TimeUntilChange => Interval < 0 ? null : TimeSpan.FromMilliseconds(Interval);

            protected override void OnPaint(float frameTime, Framebuffer target) => Frames.Enqueue((frameTime, StandsStill));
        }

        private FrameViewer CreateViewer(GameFileLoader files)
        {
            GL.LoadBindings(new PlatformBindings(TestApp.App.Platform));

#pragma warning disable CA2000 // The viewer disposes the context
            return new(new ViewerSetup(TestApp.App.Platform, TestApp.App.UiQueue, new RendererContext(files, NullLogger.Instance)));
#pragma warning restore CA2000
        }

        /// <summary>Makes a change, and runs frames of the UI until the viewer has drawn again.</summary>
        /// <returns>First frame after the change.</returns>
        private (float Time, bool IsPaused) GetNextFrame(FrameViewer viewer, Action change)
        {
            var count = viewer.Frames.Count;
            change();
            TestApp.RunFrame();
            TestApp.RunUntil(() => viewer.Frames.Count > count);
            return viewer.Frames.ElementAt(count);
        }

        /// <summary>Lets time pass that must not count, because the viewer sleeps.</summary>
        private void Wait()
        {
            TestApp.RunFrames();
            Thread.Sleep(50);
            TestApp.RunFrames();
        }

        [Test]
        public async Task TimeCountsOnlyWhileTheViewRuns()
        {
            using var files = new GameFileLoader(null, null);
            var viewer = CreateViewer(files);

            (float Time, bool IsPaused)[] running;
            (float Time, bool IsPaused) changed, active, restored;
            int pausedCount, laterCount;

            using (TestApp.CreateRenderer())
            {
                TestApp.Post(() => TestApp.App.Windows[0].RunViewerAsync(viewer));
                TestApp.ShowPictures();
                TestApp.RunUntil(() => viewer.Frames.Count >= 3);
                running = [.. viewer.Frames.Take(3)];

                TestApp.Input.Send(SDL_EventType.SDL_EVENT_WINDOW_FOCUS_LOST);
                TestApp.RunFrame();
                TestApp.RunUntil(() => viewer.Frames.Last().IsPaused);
                pausedCount = viewer.Frames.Count;
                Wait();
                laterCount = viewer.Frames.Count;

                changed = GetNextFrame(viewer, () => viewer.Queue.Post(static () => { }));
                active = GetNextFrame(viewer, () => TestApp.Input.Send(SDL_EventType.SDL_EVENT_WINDOW_FOCUS_GAINED));

                TestApp.Window.IsMinimized = true;
                Wait();
                restored = GetNextFrame(viewer, () => TestApp.Window.IsMinimized = false);

                TestApp.RunUntilEnded(viewer.CloseAsync());
                TestApp.RunFrame();
            }

            await Assert.That(viewer.Error).IsNull();
            await Assert.That(running[0].Time).IsEqualTo(0);
            await Assert.That(running[2].Time).IsGreaterThan(0);
            await Assert.That(running.Any(static frame => frame.IsPaused)).IsFalse();
            await Assert.That(laterCount).IsEqualTo(pausedCount);
            await Assert.That(changed).IsEqualTo((0f, true));
            await Assert.That(active).IsEqualTo((0f, false));
            await Assert.That(restored).IsEqualTo((0f, false));
        }

        [Test]
        public async Task ViewerWithoutAChangeRests()
        {
            using var files = new GameFileLoader(null, null);
            var viewer = CreateViewer(files);
            viewer.Interval = -1;

            (float Time, bool IsPaused) changed, resized;
            int firstCount, laterCount;

            using (TestApp.CreateRenderer())
            {
                TestApp.Post(() => TestApp.App.Windows[0].RunViewerAsync(viewer));
                TestApp.ShowPictures();
                TestApp.RunUntil(() => viewer.Pictures.Shown != null);
                TestApp.RunFrames();
                firstCount = viewer.Frames.Count;
                Wait();
                laterCount = viewer.Frames.Count;

                changed = GetNextFrame(viewer, () => viewer.Queue.Post(static () => { }));
                resized = GetNextFrame(viewer, () => TestApp.Window.RequestFrame(new Size(700, 400), 1));

                TestApp.RunUntilEnded(viewer.CloseAsync());
                TestApp.RunFrame();
            }

            await Assert.That(laterCount).IsEqualTo(firstCount);
            await Assert.That(changed).IsEqualTo((0f, false));
            await Assert.That(resized).IsEqualTo((0f, false));
        }

        /// <summary>The thread sleeps between two changes, and that time counts for the next frame.</summary>
        [Test]
        public async Task ViewerWaitsForTheNextChange()
        {
            using var files = new GameFileLoader(null, null);
            var viewer = CreateViewer(files);
            viewer.Interval = 60;

            (float Time, bool IsPaused)[] frames;

            using (TestApp.CreateRenderer())
            {
                TestApp.Post(() => TestApp.App.Windows[0].RunViewerAsync(viewer));
                TestApp.ShowPictures();
                TestApp.RunUntil(() => viewer.Frames.Count >= 3);
                frames = [.. viewer.Frames.Take(3)];

                TestApp.RunUntilEnded(viewer.CloseAsync());
                TestApp.RunFrame();
            }

            await Assert.That(frames[0].Time).IsEqualTo(0);
            await Assert.That(frames[1].Time).IsGreaterThanOrEqualTo(0.06f);
            await Assert.That(frames[2].Time).IsGreaterThanOrEqualTo(0.06f);
            await Assert.That(frames.Any(static frame => frame.IsPaused)).IsFalse();
        }

        /// <summary>A window that opens behind others gets no input about it.</summary>
        [Test]
        public async Task ViewStandsStillUntilTheWindowGetsActive()
        {
            using var testApp = new TestApp(new TestPlatform(), new Size(765, 464), isActive: false);
            var pictures = new ViewerPictures(testApp.App.Platform, testApp.App.UiQueue, new ThreadQueue());
            testApp.App.Windows[0].Pictures.Add(pictures);
            testApp.ShowPictures();
            var isRunningAtStart = pictures.RunningSince != 0;

            testApp.Input.Send(SDL_EventType.SDL_EVENT_WINDOW_FOCUS_GAINED);
            testApp.RunFrame();

            await Assert.That(isRunningAtStart).IsFalse();
            await Assert.That(pictures.RunningSince).IsNotEqualTo(0);
        }

#if DEBUG
        /// <summary>Draws frames of a hidden view for a tool, and waits for the end.</summary>
        private Task<bool> DrawFrames(FrameViewer viewer, int count, Action? beforeFrame = null)
        {
            var drawn = viewer.Queue.Run(() => viewer.DrawFrames(count, new Size(8, 8), CancellationToken.None, isFast: true, beforeFrame)).Unwrap();
            TestApp.RunUntilEnded(drawn);
            return drawn;
        }

        /// <summary>Draws frames of a hidden view for a tool.</summary>
        /// <returns>Time of each frame in seconds, rounded to milliseconds.</returns>
        private float[] GetFrameTimes(FrameViewer viewer, int count)
        {
            viewer.Frames.Clear();
            DrawFrames(viewer, count);
            return [.. viewer.Frames.Select(static frame => MathF.Round(frame.Time, 3))];
        }

        [Test]
        public async Task StepAdvancesOnlyItsViewer()
        {
            using var files = new GameFileLoader(null, null);
            var clock = TestApp.App.Clock;
            var viewer = CreateViewer(files);
            var other = CreateViewer(files);
            TestApp.Post(() => TestApp.App.Windows[0].RunViewerAsync(viewer));
            TestApp.Post(() => TestApp.App.Windows[0].RunViewerAsync(other));
            TestApp.RunFrame();

            clock.Step(viewer, seconds: 0.25f, interval: 0.1f);
            var otherTimes = GetFrameTimes(other, 2);
            var times = GetFrameTimes(viewer, 4);

            // The sum of ten steps is a bit less than a second
            clock.Step(viewer, seconds: 1f, interval: 0.1f);
            var manyTimes = GetFrameTimes(viewer, 12);

            clock.Step(viewer, seconds: 1f, interval: 0.1f);
            clock.Hold(true);
            var endedTimes = GetFrameTimes(viewer, 1);

            TestApp.RunUntilEnded(Task.WhenAll(viewer.CloseAsync(), other.CloseAsync()));

            await Assert.That(otherTimes).IsEquivalentTo([0f, 0f]);
            await Assert.That(times.SequenceEqual([0.1f, 0.1f, 0.05f, 0f])).IsTrue();
            await Assert.That(manyTimes.Count(static time => time > 0)).IsEqualTo(10);
            await Assert.That(endedTimes).IsEquivalentTo([0f]);
        }

        [Test]
        public async Task ErrorOfACallbackEndsOnlyTheRequest()
        {
            using var files = new GameFileLoader(null, null);
            var viewer = CreateViewer(files);
            TestApp.Post(() => TestApp.App.Windows[0].RunViewerAsync(viewer));
            TestApp.RunFrame();

            var failed = DrawFrames(viewer, 2, static () => throw new InvalidOperationException("Test"));
            var timesAfterError = GetFrameTimes(viewer, 1);

            TestApp.RunUntilEnded(viewer.CloseAsync());

            await Assert.That(failed.IsFaulted).IsTrue();
            await Assert.That(timesAfterError).Count().IsEqualTo(1);
            await Assert.That(viewer.Error).IsNull();
        }
#endif
    }
}
