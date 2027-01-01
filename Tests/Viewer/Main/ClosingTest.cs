using System.Drawing;
using System.Linq;
using System.Threading.Tasks;
using SDL;
using ValveResourceFormat.App.Configuration;
using ValveResourceFormat.App.Main;
using ValveResourceFormat.App.Platform;
using ValveResourceFormat.UI.Base;
using ValveResourceFormat.UI.Controls;
using ValveResourceFormat.UI.Core;

namespace Tests.Viewer
{
    /// <summary>Tests of closing tabs and the app with views that agree, refuse, ask or fail.</summary>
    [NotInParallel(nameof(Automation))]
    public sealed class ClosingTest : IDisposable
    {
        private sealed class Question() : Dialog<string>("Question")
        {
            public override void Build(Ui ui) => ui.Label("Close?");

            public override void BuildButtons(Ui ui)
            {
                if (ui.Button("Agree", isDefault: true))
                {
                    Close("yes");
                }

                if (ui.Button("Cancel"))
                {
                    Cancel();
                }
            }
        }

        private readonly TestPlatform TestPlatform = new();
        private readonly TestApp TestApp;

        /// <summary>Titles of the tabs whose views were asked, in order.</summary>
        private string Asked = "";

        private Application App => TestApp.App;

        private TabList Tabs => App.ActiveTabs;

        private UiWindow Content => TestApp.Content;

        /// <summary>Task that ends each save of the settings, or fails.</summary>
        private Task SettingsWritten = Task.CompletedTask;

        public ClosingTest()
        {
            TestApp = new TestApp(TestPlatform, new Size(870, 600), writeSettings: job => job.Wait(SettingsWritten));
            TestApp.ShowMainPage();
        }

        public void Dispose() => TestApp.Dispose();

        /// <summary>Opens the tabs a, b and so on, and selects the last one.</summary>
        /// <param name="views">One word per tab: agrees, refuses, asks or fails.</param>
        private void OpenTabs(string views)
        {
            foreach (var view in views.Split(' '))
            {
                var title = ((char)('a' + TestApp.OpenedTabs.Length)).ToString();
                var tab = TestApp.CreateTab(title, (tab, _) => Task.FromResult<View>(new TestView(tab, ui => ui.Button($"Button {title}"))
                {
                    Confirming = job => ConfirmAsync(title, view, job),
                }));

                TestApp.Post(() => Tabs.Add(tab));
                TestApp.Load(tab);
            }
        }

        private Task<bool> ConfirmAsync(string title, string view, Job job)
        {
            Asked += title;

            return view switch
            {
                "asks" => AskAsync(job),
                "fails" => throw new InvalidOperationException("Failed to ask"),
                _ => Task.FromResult(view == "agrees"),
            };
        }

        private async Task<bool> AskAsync(Job job) => await new Question().Ask(Content, job) != null;

        /// <summary>Runs frames until nothing closes any more.</summary>
        private void WaitForClosing()
        {
            TestApp.RunUntil(() => App.Closing.IsClosed || (App.Jobs.IsIdle && App.ClosingJobs.IsIdle));
            TestApp.RunFrames();
        }

        private void Request(string way)
        {
            TestApp.Post(() =>
            {
                switch (way)
                {
                    case "app":
                        App.Closing.RequestClose();
                        break;

                    case "restart":
                        App.Closing.RequestRestart("app.exe");
                        break;

                    case "all":
                        Tabs.CloseAll();
                        break;

                    case "others":
                        Tabs.CloseOthers(TestApp.OpenedTabs[0]);
                        break;

                    case "right":
                        TestApp.OpenedTabs[2].OpenedFrom = TestApp.OpenedTabs[0];
                        Tabs.CloseToRight(TestApp.OpenedTabs[1]);
                        break;

                    default:
                        Tabs.RequestClose(Tabs.Tabs.Single(tab => tab.Title == way));
                        break;
                }
            });
            TestApp.RunFrames();
        }

        /// <summary>Presses a button of the question, and waits until the closing goes on or ends.</summary>
        private void Answer(string button)
        {
            TestApp.Input.Click(TestApp.Find(button));
            TestApp.RunFrame();
            WaitForClosing();
        }

        [Test]
        [Arguments("app", "agrees agrees agrees", "", "abc", "closed")]
        [Arguments("app", "agrees asks agrees", "Agree", "abc", "closed")]
        [Arguments("app", "agrees asks agrees", "Cancel", "ab", "a [b] c")]
        [Arguments("app", "agrees refuses agrees", "", "ab", "a b [c]")]
        [Arguments("app", "agrees fails agrees", "", "ab", "a [b] c")]
        [Arguments("all", "agrees asks agrees", "Agree", "cba", "")]
        [Arguments("all", "agrees asks agrees", "Cancel", "cb", "a [b]")]
        [Arguments("all", "agrees refuses agrees", "", "cb", "a [b]")]
        [Arguments("all", "agrees fails agrees", "", "cb", "a [b]")]
        [Arguments("others", "agrees asks agrees", "Agree", "cb", "[a]")]
        [Arguments("right", "agrees agrees asks", "Agree", "c", "a [b]")]
        [Arguments("right", "agrees agrees refuses", "", "c", "a b [c]")]
        [Arguments("b", "agrees asks agrees", "Agree", "b", "a [c]")]
        [Arguments("b", "agrees asks agrees", "Cancel", "b", "a [b] c")]
        [Arguments("b", "agrees refuses agrees", "", "b", "a b [c]")]
        public async Task ViewsDecideWhatCloses(string way, string views, string answer, string asked, string expected)
        {
            OpenTabs(views);
            Request(way);
            var selected = Tabs.Selected.Title;

            if (answer.Length > 0)
            {
                Answer(answer);
                var askingTab = way == "right" ? "c" : "b";
                await Assert.That(selected).IsEqualTo(askingTab);
            }

            var result = App.Closing.IsClosed ? "closed" : TestApp.Titles;
            await Assert.That(Asked).IsEqualTo(asked);
            await Assert.That(result).IsEqualTo(expected);

            // A closed app builds no frame that removes the answered question
            if (!App.Closing.IsClosed)
            {
                await Assert.That(Content.TopDialog != null).IsEqualTo(views.Contains("fails", StringComparison.Ordinal));
            }

            if (answer == "Cancel")
            {
                await Assert.That(TestApp.FocusedName).IsEqualTo("Button b");
            }
        }

        [Test]
        [Arguments("Cancel app Agree", null)]
        [Arguments("Cancel restart Agree", "app.exe")]
        [Arguments("Agree", "app.exe")]
        public async Task RestartBelongsToOneRequest(string steps, string? restartPath)
        {
            OpenTabs("asks");
            Request("restart");

            foreach (var step in steps.Split(' '))
            {
                if (step is "Cancel" or "Agree")
                {
                    Answer(step);
                }
                else
                {
                    Request(step);
                }
            }

            await Assert.That(App.Closing.IsClosed).IsTrue();
            await Assert.That(App.Closing.RestartPath).IsEqualTo(restartPath);
        }

        [Test]
        [Arguments("app")]
        [Arguments("a")]
        public async Task RequestMeanwhileWaitsForTheSameAnswer(string way)
        {
            OpenTabs("asks");
            Request(way);
            Request(way);
            var askedMeanwhile = Asked;
            Answer("Cancel");
            var isClosedAfterCancel = App.Closing.IsClosed || Tabs.Selected.IsPinned;
            Request(way);
            Answer("Agree");

            await Assert.That(askedMeanwhile).IsEqualTo("a");
            await Assert.That(isClosedAfterCancel).IsFalse();
            await Assert.That(Asked).IsEqualTo("aa");
            await Assert.That(App.Closing.IsClosed || Tabs.Selected.IsPinned).IsTrue();
        }

        [Test]
        public async Task ContentTakesNoInputWhileAViewWaits()
        {
            var saving = new TaskCompletionSource<bool>();
            var text = "";
            var textWhenAsked = "";

            var tab = TestApp.CreateTab("a", (tab, _) => Task.FromResult<View>(new TestView(tab, ui => ui.TextField("Field", ref text))
            {
                Confirming = job =>
                {
                    textWhenAsked = text;
                    return job.Wait(saving.Task);
                },
            }));
            TestApp.Post(() => Tabs.Add(tab));
            TestApp.Load(tab);
            TestApp.Input.Compose("か");
            TestApp.RunFrame();

            Request("app");
            TestApp.Input.TypeText("x");
            TestApp.Input.Type(SDL_Keycode.SDLK_W, SDL_Keymod.SDL_KMOD_LCTRL);
            TestApp.Input.Click(TestApp.Find("a Close"));
            TestApp.RunFrames();
            var meanwhile = $"{text} {TestApp.Titles}";

            saving.SetResult(false);
            WaitForClosing();
            TestApp.Input.TypeText("y");
            TestApp.RunFrames();

            await Assert.That(textWhenAsked).IsEqualTo("か");
            await Assert.That(meanwhile).IsEqualTo("か [a]");
            await Assert.That(App.Closing.IsClosed).IsFalse();
            await Assert.That(text).IsEqualTo("かy");
        }

        [Test]
        [Arguments("user")]
        [Arguments("session")]
        public async Task InputBeforeTheCloseCountsFirst(string way)
        {
            var text = "";
            string? textWhenAsked = null;

            var tab = TestApp.CreateTab("a", (tab, _) => Task.FromResult<View>(new TestView(tab, ui => ui.TextField("Field", ref text))
            {
                Confirming = _ =>
                {
                    textWhenAsked = text;
                    return Task.FromResult(true);
                },
            }));
            TestApp.Post(() => Tabs.Add(tab));
            TestApp.Load(tab);
            TestApp.Input.TypeText("x");

            Task closing = way == "user" ? TestApp.Window.CloseRequested!() : TestApp.Window.SessionEnding!();
            TestApp.RunUntil(() => closing.IsCompleted && textWhenAsked != null);

            await Assert.That(textWhenAsked).IsEqualTo("x");
        }

        [Test]
        [Arguments("agrees", true)]
        [Arguments("refuses", false)]
        public async Task WorkGoesOnUntilTheSessionReallyEnds(string view, bool expected)
        {
            OpenTabs(view);
            var loading = TestApp.CreateTab("loading", static async (tab, job) =>
            {
                await job.Wait(new TaskCompletionSource().Task);
                return new TestView(tab);
            });
            var never = new TaskCompletionSource();
            Job? work = null;

            TestApp.Post(() =>
            {
                Tabs.Add(loading);
                work = App.Jobs.Start("Export", job => job.Wait(never.Task));
            });
            TestApp.RunFrames();

            var answer = TestApp.Window.SessionEnding!();
            TestApp.RunUntilEnded(answer);

            await Assert.That(await answer).IsEqualTo(expected);
            await Assert.That(work!.IsCancelled).IsFalse();
            await Assert.That(App.Closing.Stopping.IsCancellationRequested).IsFalse();
            await Assert.That(loading.Loads.GetRunningJobs().Single().IsCancelled).IsFalse();

            // Another program can still refuse
            await Assert.That(App.Closing.IsClosed).IsFalse();

            TestApp.Window.SessionEnded!();
            TestApp.RunFrame();
            await Assert.That(App.Closing.IsClosed && work.IsCancelled).IsTrue();
        }

        /// <summary>Starts to close the app, or asks whether the session may end.</summary>
        /// <param name="isSessionEnd">Whether to ask for the end of the session.</param>
        /// <param name="settingsWritten">Task that ends when the settings are saved.</param>
        /// <returns>Function that tells whether the app has closed or agreed.</returns>
        private Func<bool> StartClosing(bool isSessionEnd, Task settingsWritten)
        {
            SettingsWritten = settingsWritten;

            if (!isSessionEnd)
            {
                Request("app");
                return () => App.Closing.IsClosed;
            }

            var answer = TestApp.Window.SessionEnding!();
            answer.GetAwaiter().OnCompleted(App.UiQueue.Wake);
            TestApp.RunFrames();
            return () => answer.IsCompletedSuccessfully && answer.Result;
        }

        [Test]
        [Arguments(false)]
        [Arguments(true)]
        public async Task ClosingWaitsForSaves(bool isSessionEnd)
        {
            OpenTabs("agrees");
            var package = new TaskCompletionSource();
            var settings = new TaskCompletionSource();
            Job? saving = null;
            TestApp.Post(() => saving = App.SavingJobs.Start("Save package", job => job.Run(() => package.Task)));
            TestApp.RunFrames();

            var hasClosed = StartClosing(isSessionEnd, settings.Task);
            settings.SetResult();
            TestApp.RunFrames();
            var closedBeforePackage = hasClosed();
            var isHidden = TestPlatform.Calls.Contains(nameof(IPlatform.HideWindow));
            var takesInput = Content.TakesInput;

            package.SetResult();
            TestApp.RunUntil(hasClosed);

            await Assert.That(closedBeforePackage).IsFalse();
            await Assert.That(isHidden).IsFalse();
            await Assert.That(takesInput).IsFalse();
            await Assert.That(saving!.IsCancelled).IsFalse();
        }

        [Test]
        public async Task ClosingAppTakesFilesUntilAllViewsAgree()
        {
            OpenTabs("asks");
            var settings = new TaskCompletionSource();
            TestApp.Post(App.TakeFiles);
            StartClosing(isSessionEnd: false, settings.Task);
            TestApp.RunUntil(() => Content.TopDialog != null);

            TestPlatform.HandOver!(["missing.txt"]);
            TestApp.RunFrames();
            var titles = TestApp.Titles;
            var hasTakenWhileAsking = TestPlatform.HandOver != null;

            TestApp.Input.Click(TestApp.Find("Agree"));
            TestApp.RunUntil(() => TestPlatform.HandOver == null);
            var closedBeforeSave = App.Closing.IsClosed;
            settings.SetResult();
            TestApp.RunUntil(() => App.Closing.IsClosed);

            await Assert.That(titles).IsEqualTo("a [missing.txt]");
            await Assert.That(TestPlatform.Calls).Contains(nameof(IPlatform.RaiseWindow));
            await Assert.That(hasTakenWhileAsking).IsTrue();
            await Assert.That(closedBeforeSave).IsFalse();
        }

        [Test]
        [Arguments(false)]
        [Arguments(true)]
        public async Task FailedSaveShowsTheErrorBeforeTheAppCloses(bool isSessionEnd)
        {
            OpenTabs("agrees");
            var settings = Task.FromException(new UnauthorizedAccessException("Access denied"));

            // The error has to show over a dialog that takes no input meanwhile
            TestApp.Post(() => App.Jobs.Start("Open", job => new Question().Ask(Content, job)));
            TestApp.RunFrames();
            var hasClosed = StartClosing(isSessionEnd, settings);
            TestApp.RunUntil(() => Content.TopDialog is { Title: not "Question" });
            TestApp.RunFrames();
            var closedBeforeAnswer = hasClosed();
            var error = Content.TopDialog!;
            var isBlocked = error.IsBlocked;
            var isRestored = TestPlatform.Calls.Contains(nameof(IPlatform.RestoreWindow));

            TestApp.Post(error.Cancel);
            TestApp.RunUntil(hasClosed);

            await Assert.That(closedBeforeAnswer).IsFalse();
            await Assert.That(isBlocked).IsFalse();
            await Assert.That(isRestored).IsTrue();
        }
    }
}
