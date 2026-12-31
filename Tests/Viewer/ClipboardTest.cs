using System.Drawing;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using ValveResourceFormat.App.Platform;
using ValveResourceFormat.UI.Core;

namespace Tests.Viewer
{
    public class ClipboardTest
    {
        /// <summary>Platform with a fake system clipboard. The creating thread is the main thread.</summary>
        private sealed class ClipboardPlatform() : SdlPlatform(static _ => false)
        {
            /// <summary>Copied texts, in order.</summary>
            public List<string> Copied { get; } = [];

            public override InputSettings InputSettings => default;

            public override void UpdateFrameTheme(PlatformWindow window) => throw new NotSupportedException();

            public override void OpenSystemMenu(PlatformWindow window, Point position) => throw new NotSupportedException();

            public override void RaiseWindow(PlatformWindow window) => throw new NotSupportedException();

            public override void TakeFiles(Action<string[]>? open) => throw new NotSupportedException();

            public override void SetTaskbarBadge(PlatformWindow window, TaskbarBadge? badge) => throw new NotSupportedException();

            public override WindowPlacement? GetPlacement(PlatformWindow window) => throw new NotSupportedException();

            public override bool CanPickColor => false;

            protected override Task<Color?> StartPicking(PlatformWindow window, Action<Color> pointed, CancellationToken cancellationToken) => throw new NotSupportedException();

            protected override bool HasSystemClipboardText => throw new NotSupportedException();

            protected override string? TrySetClipboardText(string text)
            {
                Copied.Add(text);
                return null;
            }

            /// <summary>Runs the queue of the main thread until the task has ended.</summary>
            public void RunUntil(Task task)
            {
                while (!task.IsCompleted)
                {
                    Queue.RunPending();
                    Thread.Sleep(1);
                }
            }

            protected override void WakeMain()
            {
            }

            protected override void WaitWithoutMessages(Task task) => throw new NotSupportedException();
        }

        /// <summary>Creates the platform on a new main thread, and runs the action there.</summary>
        private static async Task<ClipboardPlatform> RunOnMain(Action<ClipboardPlatform> action)
        {
            var done = new TaskCompletionSource<ClipboardPlatform>(TaskCreationOptions.RunContinuationsAsynchronously);

            void Run()
            {
#pragma warning disable CA2000 // Dispose shuts down the SDL video subsystem, which was never started
                var platform = new ClipboardPlatform();
#pragma warning restore CA2000

                try
                {
                    action(platform);
                    done.SetResult(platform);
                }
                catch (Exception e)
                {
                    done.SetException(e);
                }
            }

            new Thread(Run) { IsBackground = true }.Start();
            return await done.Task.WaitAsync(TimeSpan.FromSeconds(30));
        }

        [Test]
        public async Task CopiesBeginInTheOrderOfTheirCalls()
        {
            var texts = Enumerable.Range(0, 100).Select(i => $"text {i}").ToList();

            var platform = await RunOnMain(platform =>
            {
                platform.RunUntil(Task.Run(() => Task.WhenAll(texts.Select(platform.SetClipboardText).ToList())));
            });

            await Assert.That(platform.Copied.SequenceEqual(texts)).IsTrue();
        }
    }
}
