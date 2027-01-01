using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using SDL;
using ValveResourceFormat.App.Configuration;
using ValveResourceFormat.App.Main;
using ValveResourceFormat.UI.Base;
using ValveResourceFormat.UI.Controls;
using ValveResourceFormat.UI.Core;

namespace Tests.Viewer
{
    /// <summary>Tests of background tasks, of the strip that lists the tasks, and of closing the app meanwhile.</summary>
    [NotInParallel([nameof(Settings), nameof(Automation)])]
    public sealed class TaskTest : IDisposable
    {
        // Not a temporary folder. The search for the game looks into all folders beside, and there can be many.
        private readonly string Folder = Directory.CreateDirectory(Path.Combine(AppContext.BaseDirectory, $"{nameof(TaskTest)}-{Guid.NewGuid()}")).FullName;

        private readonly TestApp TestApp = new(new TestPlatform(), new Size(870, 600));

        /// <summary>End of the work of a task, which doesn't look at the token.</summary>
        private readonly TaskCompletionSource Work = new(TaskCreationOptions.RunContinuationsAsynchronously);

        private TimeSpan Time;

        private Application App => TestApp.App;

        private UiWindow Content => TestApp.Content;

        private string? Step => Content.Describe().Find(static entry => entry.Name == "Step")?.Value;

        public TaskTest() => TestApp.ShowMainPage();

        public void Dispose()
        {
            TestApp.Dispose();
            Directory.Delete(Folder, recursive: true);
        }

        /// <summary>Runs frames until after all delays of the strip.</summary>
        private void Wait()
        {
            for (var i = 0; i < 4; i++)
            {
                Time += TimeSpan.FromSeconds(1);
                TestApp.RunFrame(Time);
            }
        }

        private AppTask StartTask(string? path, Func<AppTask, Job, Task> work, Tab? tab = null)
        {
            AppTask? task = null;
            TestApp.Post(() => task = App.StartTask("Title", path, tab?.Context, work));
            Wait();
            return task!;
        }

        /// <summary>Starts a task that runs until the end of <see cref="Work"/>, and waits until a thread runs it.</summary>
        private AppTask StartHeldTask(string? path = "a.vmap", Tab? tab = null)
        {
            using var begun = new ManualResetEventSlim();

            var task = StartTask(path, (_, job) => job.Run(() =>
            {
                begun.Set();
                return Work.Task;
            }), tab);

            begun.Wait(TimeSpan.FromSeconds(30));
            return task;
        }

        private void Press(string name)
        {
            TestApp.Post(() => Content.Act(Content.Describe().Single(entry => entry.Name == name), ControlAction.Press));
            Wait();
        }

        /// <summary>Finds the button "Close" of a task or dialog. The window has one too.</summary>
        private Control FindClose(string group) => Content.Describe().Single(entry => entry.Name == "Close" && entry.Group == group).Control;

        [Test]
        public async Task PackageStaysOpenUntilTheTaskStops()
        {
            var path = Path.Combine(Folder, "test.vpk");
            await File.WriteAllBytesAsync(path, TestPackage.Create("a.txt", "Text"u8.ToArray()));
            TestApp.OpenFile(path);
            var tab = App.ActiveTab;
            var task = StartHeldTask(tab: tab);

            TestApp.Post(() => App.ActiveTabs.Close(tab));
            Wait();
            Press("Cancel");
            var isOpenMeanwhile = FileCheck.IsOpen(path);
            var hasEndedMeanwhile = task.HasEnded;

            Work.SetResult();
            TestApp.RunUntil(() => task.HasEnded && !FileCheck.IsOpen(path));
            Wait();

            await Assert.That(isOpenMeanwhile).IsTrue();
            await Assert.That(hasEndedMeanwhile).IsFalse();
            await Assert.That(Step).StartsWith("Export cancelled after ");
        }

        [Test]
        public async Task CancelledTaskThatHasNotBegunEnds()
        {
            TestApp.Post(() => App.StartTask("Title", path: null, context: null, static (_, _) => Task.CompletedTask).Job.Cancel());
            Wait();

            await Assert.That(Step).StartsWith("Cancelled after ");
        }

        [Test]
        public async Task ErrorsShowInTheStripWithoutADialog()
        {
            var first = StartTask("a.vmap", static async (task, job) =>
            {
                await job.Run(() => task.AddError(new InvalidDataException("From the pool"), "a.txt"));
                task.AddError(new AggregateException(new InvalidDataException("From the UI thread"), new InvalidDataException("From the same file")), "b.txt");
            });
            TestApp.RunUntil(() => first.HasEnded);
            Wait();
            var step = Step;

            StartTask("b.vmap", static (_, _) => throw new OperationCanceledException("Nobody cancelled"));
            var texts = Content.Describe().Select(static entry => entry.Name).ToArray();

            await Assert.That(step).StartsWith("Export completed in ").And.EndsWith(", 2 files failed");
            await Assert.That(texts).Contains("From the pool").And.Contains("From the UI thread").And.Contains("From the same file").And.Contains("Nobody cancelled");
            await Assert.That(Content.TopDialog).IsNull();
        }

        [Test]
        [Arguments(true)]
        [Arguments(false)]
        public async Task InputMeantForCancelDoesNotCloseTheResult(bool isClick)
        {
            StartHeldTask();
            var button = TestApp.Find("Cancel");

            if (!isClick)
            {
                TestApp.Focus("Cancel");
            }

            Work.SetResult();

            while (!App.Tasks[0].HasEnded)
            {
                App.UiQueue.Sleep(TimeSpan.FromSeconds(1));
                TestApp.RunFrame(Time);
            }

            if (isClick)
            {
                TestApp.Input.Click(button);
            }
            else
            {
                TestApp.Input.Type(SDL_Keycode.SDLK_RETURN);
            }

            // Posted work makes the late frame build before the input
            TestApp.Post(static () => { });
            Wait();
            var countAfterInput = App.Tasks.Count;
            TestApp.Input.Click(FindClose("a.vmap"));
            Wait();

            await Assert.That(countAfterInput).IsEqualTo(1);
            await Assert.That(App.Tasks).IsEmpty();
        }

        [Test]
        public async Task ClosingAsksAboutExportsAndCancelGivesTheFocusBack()
        {
            TestApp.OpenTab("a", static ui => ui.Button("Page"));
            StartHeldTask(path: null);
            StartHeldTask();
            var focused = TestApp.FocusedName;

            TestApp.Post(App.Closing.RequestClose);
            Wait();
            var message = Content.TopDialog?.Message;
            TestApp.Input.Type(SDL_Keycode.SDLK_ESCAPE);
            TestApp.RunUntil(() => Content.TopDialog == null && App.ClosingJobs.IsIdle);
            Wait();

            await Assert.That(message).IsEqualTo("1 export is still running and will be cancelled.");
            await Assert.That(App.Closing.IsClosed).IsFalse();
            await Assert.That(App.Tasks.Exists(static task => task.Job.IsCancelled)).IsFalse();
            await Assert.That(TestApp.FocusedName).IsEqualTo(focused);
            await Assert.That(focused).IsEqualTo("Page");

            TestApp.Post(App.Closing.RequestClose);
            Wait();
            TestApp.Input.Click(FindClose($"Close {AppInfo.Name}"));
            TestApp.RunUntil(() => App.Closing.IsClosed);

            await Assert.That(App.Tasks.TrueForAll(static task => task.Job.IsCancelled)).IsTrue();
        }

        [Test]
        [Arguments(0, 0, 5, "(0:05 elapsed)")]
        [Arguments(0, 6, 5, "(0:05 elapsed)")]
        [Arguments(2, 3, 754, "66% (12:34 elapsed, ~6:17 left)")]
        [Arguments(3, 3, 3723, "100% (1:02:03 elapsed, ~0:00 left)")]
        [Arguments(1, 200_000, 1, "0% (0:01 elapsed, ~55:33:19 left)")]
        [Arguments(100_000_000, 200_000_000, 1, "50% (0:01 elapsed, ~0:01 left)")]
        public async Task ProgressHasPercentAndTimes(int value, int total, int seconds, string expected)
            => await Assert.That(WorkProgress.FormatProgress(value, total, TimeSpan.FromSeconds(seconds))).IsEqualTo(expected);
    }
}
