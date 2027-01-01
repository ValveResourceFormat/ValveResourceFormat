using System.Drawing;
using System.Threading;
using System.Threading.Tasks;
using SDL;
using ValveResourceFormat.App.Main;
using ValveResourceFormat.UI.Controls;
using ValveResourceFormat.UI.Core;

namespace Tests.Viewer
{
    /// <summary>Tests of work that blocks one tab.</summary>
    public sealed class TabCoverTest : IDisposable
    {
        private readonly TestApp TestApp = new(new TestPlatform(), new Size(800, 600));
        private readonly TaskCompletionSource Stopped = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly Tab Tab;
        private readonly Tab Other;
        private int Clicks;
        private CancellationToken Token;

        /// <summary>Time of the last frame.</summary>
        private TimeSpan Time = TimeSpan.FromSeconds(1);

        public TabCoverTest()
        {
            TestApp.ShowMainPage();
            Other = TestApp.OpenTab("Other", static ui => ui.Button("Other button"));
            Tab = TestApp.OpenTab("Covered", ui =>
            {
                ui.Button("First");
                var isPressed = ui.Button("Second");
                var isKey = ui.Shortcut(new(Key.F, Ctrl: true));

                if (isPressed || isKey)
                {
                    Clicks++;
                }
            });
            TestApp.Focus("Second");
            TestApp.Run(() => Tab.Jobs.Start("Work", async job =>
            {
                using var cover = new TabCover(Tab, "Working…", job);
                Token = cover.Token;
                await Stopped.Task;
            }));
            RunFrame();
        }

        public void Dispose() => TestApp.Dispose();

        private void RunFrame()
        {
            Time += TimeSpan.FromSeconds(1);
            TestApp.RunFrame(Time);
        }

        private void Select(Tab tab)
        {
            TestApp.Run(() => TestApp.App.ActiveTabs.Select(tab));
            RunFrame();
        }

        private void Type(SDL_Keycode key, SDL_Keymod modifiers = SDL_Keymod.SDL_KMOD_NONE)
        {
            TestApp.Input.Type(key, modifiers);
            RunFrame();
            RunFrame();
        }

        private void Stop()
        {
            Stopped.SetResult();
            TestApp.RunUntil(() => Tab.Jobs.IsIdle);
            RunFrame();
        }

        [Test]
        [Arguments(SDL_Keycode.SDLK_ESCAPE)]
        [Arguments(SDL_Keycode.SDLK_RETURN)]
        public async Task ContentIsBlockedAndGetsTheFocusBack(SDL_Keycode cancelKey)
        {
            RunFrame();
            await Assert.That(TestApp.FocusedName).IsEqualTo("Cancel");
            TestApp.Input.Click(TestApp.Find("Second"));
            Type(SDL_Keycode.SDLK_F, SDL_Keymod.SDL_KMOD_LCTRL);
            await Assert.That(Clicks).IsEqualTo(0);
            await Assert.That(TestApp.Find("Second").IsEnabled).IsTrue();

            Type(cancelKey);
            await Assert.That(Token.IsCancellationRequested).IsTrue();
            await Assert.That(TestApp.Find("Cancelling…").IsEnabled).IsFalse();

            Stop();
            await Assert.That(TestApp.FocusedName).IsEqualTo("Second");
            Type(SDL_Keycode.SDLK_RETURN);
            await Assert.That(Clicks).IsEqualTo(1);
        }

        [Test]
        public async Task OtherTabsWorkMeanwhile()
        {
            RunFrame();
            Select(Other);
            await Assert.That(TestApp.FocusedName).IsEqualTo("Other button");

            // Back in the tab, "Cancel" has the focus
            Select(Tab);
            await Assert.That(TestApp.FocusedName).IsEqualTo("Cancel");

            // The end leaves the focus in another tab, and the content gets it with the tab
            Select(Other);
            Stop();
            await Assert.That(TestApp.FocusedName).IsEqualTo("Other button");
            Select(Tab);
            await Assert.That(TestApp.FocusedName).IsEqualTo("Second");
        }
    }
}
