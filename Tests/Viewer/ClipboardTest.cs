using System.Diagnostics;
using System.Drawing;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using SDL;
using ValveResourceFormat.App.Platform;
using ValveResourceFormat.UI.Base;
using ValveResourceFormat.UI.Core;

namespace Tests.Viewer
{
    public class ClipboardTest
    {
        /// <summary>Platform with a fake system clipboard. The creating thread is the main thread.</summary>
        private sealed class ClipboardPlatform(Func<string, bool> skipOutsideChange) : SdlPlatform(skipOutsideChange)
        {
            /// <summary>Number of attempts that fail, as if another program held the clipboard.</summary>
            public int FailingAttempts { get; init; }

            /// <summary>Thread and text of each attempt to copy.</summary>
            public List<(int Thread, string Text)> Attempts { get; } = [];

            public string? SystemText { get; private set; }

            public override InputSettings InputSettings => default;

            public override void OpenSystemMenu(PlatformWindow window, Point position) => throw new NotSupportedException();

            protected override bool HasSystemClipboardText => SystemText != null || HasForeignText;

            /// <summary>Whether another program has copied a text.</summary>
            public bool HasForeignText { get; set; }

            protected override string? TrySetClipboardText(string text)
            {
                Attempts.Add((Environment.CurrentManagedThreadId, text));

                if (Attempts.Count <= FailingAttempts)
                {
                    return "held by the test";
                }

                SystemText = text;
                return null;
            }

            /// <summary>Runs the queue of the main thread until the task has ended.</summary>
            public void RunUntil(Task task) => RunUntil(() => task.IsCompleted);

            public void RunUntil(Func<bool> condition)
            {
                while (!condition())
                {
                    Queue.RunPending();
                    Thread.Sleep(1);
                }
            }

            public void RunQueue() => Queue.RunPending();

            protected override void WakeMain()
            {
            }

            protected override void WaitWithoutMessages(Task task) => throw new NotSupportedException();
        }

        /// <summary>Creates the platform on a new main thread, and runs the action there.</summary>
        private static async Task<(ClipboardPlatform Platform, int MainThread, TimeSpan Elapsed)> RunOnMain(Action<ClipboardPlatform> action, int failingAttempts = 0, Func<string, bool>? skip = null, bool keepsCopiedText = false)
        {
            var done = new TaskCompletionSource<(ClipboardPlatform, int, TimeSpan)>(TaskCreationOptions.RunContinuationsAsynchronously);

            void Run()
            {
#pragma warning disable CA2000 // Dispose shuts down the SDL video subsystem, which was never started
                var platform = new ClipboardPlatform(skip ?? (_ => false)) { FailingAttempts = failingAttempts, KeepsCopiedText = keepsCopiedText };
#pragma warning restore CA2000
                var started = Stopwatch.GetTimestamp();

                try
                {
                    action(platform);
                    done.SetResult((platform, Environment.CurrentManagedThreadId, Stopwatch.GetElapsedTime(started)));
                }
                catch (Exception e)
                {
                    done.SetException(e);
                }
            }

            new Thread(Run) { IsBackground = true }.Start();
            return await done.Task.WaitAsync(TimeSpan.FromSeconds(30));
        }

        /// <summary>Copies a text from the main thread or another thread.</summary>
        private static Task<(ClipboardPlatform Platform, int MainThread, TimeSpan Elapsed)> Copy(string text, bool fromMain, int failingAttempts = 0, Func<string, bool>? skip = null)
        {
            return RunOnMain(platform =>
            {
                if (fromMain)
                {
                    // Nothing runs the queue of the main thread during the wait
                    platform.SetClipboardText(text).Wait();
                }
                else
                {
                    platform.RunUntil(Task.Run(() => platform.SetClipboardText(text)));
                }
            }, failingAttempts, skip);
        }

        [Test]
        [Arguments(true)]
        [Arguments(false)]
        public async Task MainThreadCopiesUntilItWorks(bool fromMain)
        {
            var (platform, mainThread, _) = await Copy("a text", fromMain, failingAttempts: 3);

            await Assert.That(platform.SystemText).IsEqualTo("a text");
            await Assert.That(platform.Attempts.SequenceEqual(Enumerable.Repeat((mainThread, "a text"), 4))).IsTrue();
        }

        [Test]
        public async Task CopiesBeginInTheOrderOfTheirCalls()
        {
            var texts = Enumerable.Range(0, 100).Select(i => $"text {i}").ToList();

            var (platform, _, _) = await RunOnMain(platform =>
            {
                platform.RunUntil(Task.Run(() => Task.WhenAll(texts.Select(platform.SetClipboardText).ToList())));
            });

            await Assert.That(platform.Attempts.Select(attempt => attempt.Text).SequenceEqual(texts)).IsTrue();
        }

        [Test]
        [Arguments(true)]
        [Arguments(false)]
        public async Task NewerCopyEndsTheTriesOfAnOlderOne(bool newerIsFromMain)
        {
            var (platform, _, _) = await RunOnMain(platform =>
            {
                var older = Task.Run(() => platform.SetClipboardText("older"));
                platform.RunUntil(() => platform.Attempts.Count == 1);

                var newer = newerIsFromMain ? platform.SetClipboardText("newer") : Task.Run(() => platform.SetClipboardText("newer"));
                platform.RunUntil(Task.WhenAll(older, newer));
            }, failingAttempts: 1);

            await Assert.That(string.Join(' ', platform.Attempts.Select(attempt => attempt.Text))).IsEqualTo("older newer");
            await Assert.That(platform.SystemText).IsEqualTo("newer");
        }

        [Test]
        public async Task LoopEndsAfterTheCopyThatIsStillTried()
        {
            var (platform, _, _) = await RunOnMain(platform =>
            {
                // SDL events are enough to end the loop, and need no display
                SDL3.SDL_Init(SDL_InitFlags.SDL_INIT_EVENTS);

                _ = Task.Run(() => platform.SetClipboardText("a text"));
                platform.RunUntil(() => platform.Attempts.Count == 1);

                platform.Quit();
                platform.RunQueue();
                platform.RunLoop();
                SDL3.SDL_Quit();
            }, failingAttempts: 3);

            await Assert.That(platform.SystemText).IsEqualTo("a text");
            await Assert.That(platform.Attempts).Count().IsEqualTo(4);
        }

        [Test]
        [NotInParallel(nameof(Log))]
        [Arguments(true)]
        [Arguments(false)]
        public async Task CopyGivesUpAfterASecond(bool fromMain)
        {
            var first = Log.Count;

            var (platform, _, elapsed) = await Copy("a text", fromMain, failingAttempts: int.MaxValue);

            var warnings = Log.ReadFrom(first).Where(line => line.Message.Contains("clipboard", StringComparison.Ordinal)).Select(line => $"{line.Category} {line.Message}");
            await Assert.That(string.Join('\n', warnings)).IsEqualTo("WARN Error after copying to clipboard: held by the test");
            await Assert.That(platform.SystemText).IsNull();
            await Assert.That(elapsed).IsBetween(TimeSpan.FromSeconds(0.8), TimeSpan.FromSeconds(5));
        }

        [Test]
        public async Task SkippedLinkIsNotOpened()
        {
            var changes = new List<string>();

            // Windows shows no box for a missing file, and throws
            const string Missing = "C:/missing-file-of-a-test";

            await RunOnMain(platform => platform.OpenUrl(Missing), skip: change =>
            {
                changes.Add(change);
                return true;
            });

            await Assert.That(changes.Single()).IsEqualTo($"open {Missing}");
        }

        [Test]
        [Arguments(false, "True True")]
        [Arguments(true, "False True")]
        public async Task ClipboardHasATextOfAnotherProgramUnlessCopiesStayInTheApp(bool keepsCopiedText, string expected)
        {
            var results = new List<bool>();

            await RunOnMain(platform =>
            {
                platform.HasForeignText = true;
                results.Add(platform.HasClipboardText);
                platform.SetClipboardText("a text").Wait();
                results.Add(platform.HasClipboardText);
            }, skip: _ => keepsCopiedText, keepsCopiedText: keepsCopiedText);

            await Assert.That(string.Join(' ', results)).IsEqualTo(expected);
        }

        [Test]
        public async Task PastedTextIsAnInputOfTheWindow()
        {
            using var window = new PlatformWindow(1, 1);
            var inputs = new List<InputEvent>();

            await RunOnMain(platform =>
            {
                platform.SetClipboardText("a text").Wait();
                platform.PasteText(window);
                platform.RunQueue();
                window.TakeInputs(inputs);
            }, skip: static _ => true, keepsCopiedText: true);

            await Assert.That(inputs.Single().Kind).IsEqualTo(InputKind.TextPasted);
            await Assert.That(inputs.Single().Text).IsEqualTo("a text");
        }

        [Test]
        public async Task SkippedCopyStaysInTheApp()
        {
            var changes = new List<string>();
            var text = new string('a', 150) + new string('b', 150);

            var (platform, _, _) = await Copy(text, fromMain: false, skip: change =>
            {
                changes.Add(change);
                return true;
            });

            await Assert.That(platform.SkippedText).IsEqualTo(text);
            await Assert.That(platform.Attempts).IsEmpty();
            await Assert.That(changes.Single()).IsEqualTo($"copy 300 characters of text: {text[..200]}");
        }
    }
}
