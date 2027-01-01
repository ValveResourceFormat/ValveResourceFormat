using System.Drawing;
using System.Linq;
using System.Threading.Tasks;
using SDL;
using ValveResourceFormat.App.Configuration;
using ValveResourceFormat.App.Main;
using ValveResourceFormat.UI.Base;
using ValveResourceFormat.UI.Controls;
using ValveResourceFormat.UI.Core;

namespace Tests.Viewer
{
    /// <summary>Tests of dialogs: the answer, the order of several ones, and who gets the keys.</summary>
    [NotInParallel(nameof(Automation))]
    public sealed class DialogTest : IDisposable
    {
        /// <summary>Dialog with a field, "OK" and "Cancel".</summary>
        private sealed class Question(string title) : Dialog<string>(title)
        {
            private string Text = "Text";

            public bool FitsContent { get; set; } = true;

            public override bool CanOpen => FitsContent;

            public override void Build(Ui ui) => ui.TextField("Field", ref Text);

            public override void BuildButtons(Ui ui)
            {
                if (ui.Button("OK", isDefault: true))
                {
                    Close(Text);
                }

                if (ui.Button("Cancel"))
                {
                    Cancel();
                }
            }
        }

        private readonly TestApp TestApp = new(new TestPlatform(), new Size(870, 600));

        /// <summary>Answers in the order in which they came.</summary>
        private readonly List<string> Answers = [];

        private TestInput Input => TestApp.Input;

        private Application App => TestApp.App;

        private UiWindow Content => TestApp.Content;

        /// <summary>Titles of the open dialogs, from the lowest to the topmost one.</summary>
        private string OpenDialogs => string.Join(' ', Content.Describe().Where(static entry => entry.Role == Role.Dialog).Select(static entry => entry.Name));

        private string? Focused => TestApp.FocusedName;

        public DialogTest() => TestApp.ShowMainPage();

        public void Dispose() => TestApp.Dispose();

        private async Task AskAsync(Job job, Dialog<string> dialog)
        {
            try
            {
                Answers.Add(await dialog.Ask(Content, job) ?? "cancelled");
            }
            catch (OperationCanceledException)
            {
                Answers.Add("ended");
                throw;
            }
        }

        private void Ask(JobOwner owner, Dialog<string> dialog) => Post(() => owner.Start("Ask", job => AskAsync(job, dialog)));

        private void Post(Action action)
        {
            TestApp.Post(action);
            TestApp.RunFrames();
        }

        /// <summary>Waits for the code behind the answers, which goes through the thread pool.</summary>
        private void WaitForAnswers(int count)
        {
            TestApp.RunUntil(() => Answers.Count == count);
            TestApp.RunFrames();
        }

        private void Type(SDL_Keycode key, SDL_Keymod modifiers = SDL_Keymod.SDL_KMOD_NONE)
        {
            Input.Type(key, modifiers);
            TestApp.RunFrames();
        }

        private void Click(string name)
        {
            Input.Click(Content.Describe().Last(entry => entry.Name == name).Control);
            TestApp.RunFrames();
        }

        [Test]
        [Arguments("Enter", "Text!")]
        [Arguments("OK", "Text!")]
        [Arguments("Escape", "cancelled")]
        [Arguments("Cancel", "cancelled")]
        [Arguments("Question Close", "cancelled")]
        [Arguments("window", "cancelled")]
        public async Task DialogReturnsTheAnswer(string way, string expected)
        {
            TestApp.OpenTab("a", static ui => ui.Button("Behind"));
            var before = Focused;
            Ask(App.Jobs, new Question("Question"));
            Input.Type(SDL_Keycode.SDLK_END);
            Input.TypeText("!");
            TestApp.RunFrame();

            switch (way)
            {
                case "Enter":
                    Type(SDL_Keycode.SDLK_RETURN);
                    break;

                case "Escape":
                    Type(SDL_Keycode.SDLK_ESCAPE);
                    break;

                case "window":
                    var closing = TestApp.Window.CloseRequested!();
                    TestApp.RunFrames();
                    await closing;
                    break;

                default:
                    Click(way);
                    break;
            }

            WaitForAnswers(1);

            await Assert.That(string.Join(' ', Answers)).IsEqualTo(expected);
            await Assert.That(OpenDialogs).IsEmpty();
            await Assert.That(App.Closing.IsClosed).IsFalse();
            await Assert.That(before).IsEqualTo("Behind");
            await Assert.That(Focused).IsEqualTo(before);
        }

        [Test]
        public async Task SecondQuestionWaitsUnlessItComesFromTheOpenDialog()
        {
            var first = new Question("first");
            Ask(App.Jobs, first);
            Ask(App.Jobs, new Question("second"));
            Ask(first.Jobs!, new Question("over"));
            var atFirst = OpenDialogs;

            Type(SDL_Keycode.SDLK_ESCAPE);
            WaitForAnswers(1);
            var afterOver = OpenDialogs;

            Ask(first.Jobs!, new Question("again"));
            Post(first.Cancel);
            WaitForAnswers(3);
            var afterFirst = OpenDialogs;

            await Assert.That(atFirst).IsEqualTo("first over");
            await Assert.That(afterOver).IsEqualTo("first");
            await Assert.That(afterFirst).IsEqualTo("second");
            await Assert.That(string.Join(' ', Answers)).IsEqualTo("cancelled ended cancelled");
        }

        [Test]
        public async Task QuestionThatNoLongerFitsIsCancelledBeforeItOpens()
        {
            var first = new Question("first");
            var second = new Question("second");
            Ask(App.Jobs, first);
            Ask(App.Jobs, second);
            Post(() => second.FitsContent = false);
            Post(first.Cancel);
            WaitForAnswers(2);

            await Assert.That(OpenDialogs).IsEmpty();
            await Assert.That(string.Join(' ', Answers)).IsEqualTo("cancelled cancelled");
        }

        [Test]
        public async Task UrgentQuestionShowsOverOneOfTheSameFrame()
        {
            Post(() =>
            {
                App.Jobs.Start("Ask", job => AskAsync(job, new Question("usual")));
                App.ClosingJobs.Start("Ask", job => AskAsync(job, new Question("urgent")));
            });

            await Assert.That(OpenDialogs).IsEqualTo("usual urgent");
        }

        [Test]
        public async Task DialogEndsWithTheTabAndTheJob()
        {
            var tab = TestApp.OpenTab("a");
            Ask(tab.Jobs, new Question("of tab"));
            var opened = OpenDialogs;
            Post(() => App.ActiveTabs.Close(tab));
            WaitForAnswers(1);
            var afterClose = OpenDialogs;

            Post(() => App.Jobs.Start("Ask", job =>
            {
                job.Cancel();
                return AskAsync(job, new Question("late"));
            }));

            await Assert.That(opened).IsEqualTo("of tab");
            await Assert.That(afterClose).IsEmpty();
            await Assert.That(OpenDialogs).IsEmpty();
            await Assert.That(string.Join(' ', Answers)).IsEqualTo("ended ended");
        }

        [Test]
        public async Task OpenDialogTakesAllKeys()
        {
            var hasRunCommand = false;
            TestApp.OpenTab("a", ui =>
            {
                if (ui.Button("Ask"))
                {
                    App.Jobs.Start("Ask", job => AskAsync(job, new Question("Question")));
                }

                hasRunCommand |= ui.Shortcut(new(Key.K, Ctrl: true));
            });

            // Send all keys in one frame. Return opens the dialog, which gets the next ones.
            Input.Type(SDL_Keycode.SDLK_RETURN);
            Input.Type(SDL_Keycode.SDLK_END);
            Input.TypeText("!");
            Input.Type(SDL_Keycode.SDLK_K, SDL_Keymod.SDL_KMOD_LCTRL);
            Input.Type(SDL_Keycode.SDLK_W, SDL_Keymod.SDL_KMOD_LCTRL);
            TestApp.RunFrames();
            var value = Content.Describe().Single(static entry => entry.Role == Role.TextField).Value;

            var stops = new List<string?>();

            for (var i = 0; i < 4; i++)
            {
                stops.Add(Focused);
                Type(SDL_Keycode.SDLK_TAB);
            }

            // A click behind the dialog
            Input.Click(TestApp.Find("File"));
            TestApp.RunFrames();

            await Assert.That(value).IsEqualTo("Text!");
            await Assert.That(hasRunCommand).IsFalse();
            await Assert.That(TestApp.OpenedTabs.Length).IsEqualTo(1);
            await Assert.That(string.Join(' ', stops)).IsEqualTo("Field OK Cancel Field");
            await Assert.That(Focused).IsEqualTo("OK");
            await Assert.That(Content.Describe().Exists(static entry => entry.Role == Role.Menu)).IsFalse();
        }

        [Test]
        [Arguments("before")]
        [Arguments("meanwhile")]
        public async Task TabThatLoadsBehindADialogGetsTheFocus(string opens)
        {
            var reading = new TaskCompletionSource();
            TestApp.OpenTab("a", static ui => ui.Button("Behind"));
            var slow = TestApp.CreateTab("slow", async (tab, job) =>
            {
                await job.Wait(reading.Task);
                return new TestView(tab, static ui => ui.Button("Slow"));
            });

            if (opens == "before")
            {
                Post(() => App.ActiveTabs.Add(slow));
            }

            Ask(App.Jobs, new Question("Question"));

            if (opens == "meanwhile")
            {
                Post(() => App.ActiveTabs.Add(slow));
            }

            Click("Cancel");
            WaitForAnswers(1);
            var whileLoading = Focused;
            reading.SetResult();
            TestApp.RunUntil(() => slow.View != null);
            TestApp.RunFrames();

            await Assert.That(whileLoading).IsNull();
            await Assert.That(Focused).IsEqualTo("Slow");
        }

        [Test]
        [Arguments("dialog")]
        [Arguments("blocked content")]
        [Arguments("menu bar")]
        public async Task FocusReturnsToAPageThatWasGoneMeanwhile(string interruption)
        {
            var page = new Page(static ui =>
            {
                ui.Button("First");
                ui.Button("Second");
            });
            var isShown = true;

            TestApp.OpenTab("a", ui =>
            {
                if (isShown)
                {
                    ui.BuildPage(page);
                }
            });
            Click("Second");

            switch (interruption)
            {
                case "dialog":
                    Ask(App.Jobs, new Question("Question"));
                    break;

                case "menu bar":
                    Type(SDL_Keycode.SDLK_F10);
                    break;

                default:
                    Post(Content.BlockContent);
                    break;
            }

            var focusedMeanwhile = Focused;
            Post(() => isShown = false);
            Post(() => isShown = true);

            if (interruption == "blocked content")
            {
                Post(Content.UnblockContent);
            }
            else
            {
                Type(SDL_Keycode.SDLK_ESCAPE);
            }

            await Assert.That(focusedMeanwhile).IsNotEqualTo("Second");
            await Assert.That(Focused).IsEqualTo("Second");
        }
    }
}
