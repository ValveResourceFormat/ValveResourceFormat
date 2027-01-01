using System.Drawing;
using System.Threading.Tasks;
using SDL;
using ValveResourceFormat.App.Configuration;
using ValveResourceFormat.App.Shell;
using ValveResourceFormat.UI.Core;

namespace Tests.Viewer
{
    /// <summary>Tests of "Open" in the main window, with a fake file dialog.</summary>
    [NotInParallel(nameof(Settings))]
    public sealed class OpenFilesTest : IDisposable
    {
        private readonly TestPlatform Platform = new();
        private readonly TestApp TestApp;

        private UiWindow Content => TestApp.Content;

        public OpenFilesTest()
        {
            TestApp = new TestApp(Platform, new Size(765, 464));
            TestApp.ShowMainPage();
        }

        public void Dispose()
        {
            Settings.Change(static _ => new AppConfig());
            TestApp.Dispose();
        }

        private void PressShortcut() => TestApp.Input.Type(SDL_Keycode.SDLK_O, SDL_Keymod.SDL_KMOD_LCTRL);

        [Test]
        public async Task WindowTakesNoInputButDrawsWhileTheDialogIsOpen()
        {
            var closing = new TaskCompletionSource<IReadOnlyList<string>>();
            Platform.ChooseFiles = () => closing.Task;
            TestApp.OpenTab("Tab");

            PressShortcut();
            PressShortcut();
            TestApp.RunFrame();
            TestApp.RunUntil(() => Content.HasNativeDialog);

            PressShortcut();
            TestApp.Input.Type(SDL_Keycode.SDLK_W, SDL_Keymod.SDL_KMOD_LCTRL);
            TestApp.Window.RequestFrame(new Size(900, 700), 1);
            TestApp.RunFrame();
            var drawn = Content.DrawList.Size;
            var finder = new ControlFinder(TestApp.App, TestApp.UiThread);

            var used = finder.Use(static control => control, "Tab", ControlAction.Close);
            TestApp.RunUntilEnded(used);
            await Assert.That(async () => await used).Throws<ArgumentException>();

            closing.SetResult([]);
            TestApp.RunUntil(() => !Content.HasNativeDialog);

            await Assert.That(drawn).IsEqualTo(new Size(900, 700));
            await Assert.That(TestApp.Titles).IsEqualTo("[Tab]");
            await Assert.That(Platform.FileDialogCount).IsEqualTo(1);
        }

        [Test]
        [NotInParallel([nameof(Settings), nameof(Automation)])]
        public async Task FailedDialogGivesTheInputBack()
        {
            Platform.ChooseFiles = static () => Task.FromException<IReadOnlyList<string>>(new InvalidOperationException("No dialog"));

            PressShortcut();
            TestApp.RunFrame();
            TestApp.RunUntil(() => Content.TopDialog != null);
            Content.TopDialog!.Cancel();
            TestApp.RunUntil(() => Content.TopDialog == null);

            PressShortcut();
            TestApp.RunFrame();
            TestApp.RunUntil(() => Platform.FileDialogCount == 2);
        }
    }
}
