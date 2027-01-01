using System.Drawing;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using SkiaSharp;
using ValveResourceFormat.App.Platform;
using ValveResourceFormat.UI.Core;

namespace Tests.Viewer
{
    public class ClipboardTest
    {
        /// <summary>Platform with a fake system clipboard. The creating thread is the main thread.</summary>
        private sealed class ClipboardPlatform() : SdlPlatform(static _ => false)
        {
            /// <summary>Copied texts in order, with "picture" for each picture.</summary>
            public List<string> Copied { get; } = [];

            public override InputSettings InputSettings => default;

            public override bool DrawsTitleBar => throw new NotSupportedException();

            public override PlatformWindow CreateMainWindow(string title, Size size, int smallestHeight, bool isAutomated, WindowPlacement? placement) => throw new NotSupportedException();

            protected override void SelectInFileManager(string path) => throw new NotSupportedException();

            public override void UpdateFrameTheme(PlatformWindow window) => throw new NotSupportedException();

            public override void OpenSystemMenu(PlatformWindow window, Point position) => throw new NotSupportedException();

            public override void SetFullscreen(PlatformWindow window, bool isFullscreen) => throw new NotSupportedException();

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

            protected override Func<string?> PrepareClipboardPicture(SKBitmap picture) => () => TrySetClipboardText("picture");

            protected override (string Text, string? Error) TryGetClipboardText() => throw new NotSupportedException();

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

        [Test]
        public async Task PictureHasTheTopRowLastAndNoAlpha()
        {
            using var picture = new SKBitmap(1, 2, SKColorType.Bgra8888, SKAlphaType.Premul);
            picture.SetPixel(0, 0, new SKColor(1, 2, 3));
            var data = DeviceIndependentBitmap.Encode(picture);

            await Assert.That(Convert.ToHexString(data[^8..])).IsEqualTo("D3D3D3FF030201FF");
        }

        /// <summary>Creates the platform on a new main thread, and runs the action there.</summary>
        private static async Task<ClipboardPlatform> RunOnMain(Action<ClipboardPlatform> action)
        {
            var done = new TaskCompletionSource<ClipboardPlatform>(TaskCreationOptions.RunContinuationsAsynchronously);

            void Run()
            {
#pragma warning disable CA2000 // The caller reads the platform, which holds nothing of SDL without StartVideo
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

        [Test]
        public async Task PictureThatIsReadyLateDoesNotReplaceANewerCopy()
        {
            var platform = await RunOnMain(static platform =>
            {
                var read = new TaskCompletionSource<SKBitmap>();
                var late = platform.SetClipboardPicture(() => read.Task);
                platform.SetClipboardText("newer");
                read.SetResult(new SKBitmap(1, 1));
                platform.RunUntil(late);

                platform.RunUntil(platform.SetClipboardPicture(static () => Task.FromResult(new SKBitmap(1, 1))));
            });

            await Assert.That(string.Join(' ', platform.Copied)).IsEqualTo("newer picture");
        }
    }
}
