using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using SDL;
using ValveResourceFormat.App.Configuration;
using ValveResourceFormat.App.Platform;
using ValveResourceFormat.App.Shell;
using ValveResourceFormat.UI.Core;

namespace Tests.Viewer
{
    /// <summary>Tests of "Open" in the main window, with a fake file dialog.</summary>
    [NotInParallel(nameof(Settings))]
    public sealed class OpenFilesTest : IDisposable
    {
        private static readonly string TestFiles = Path.Combine(AppContext.BaseDirectory, "Files");

        private readonly TestPlatform Platform = new();
        private readonly TestApp TestApp;

        private UiWindow Content => TestApp.App.Windows[0].Content;

        private string Titles => string.Join(' ', TestApp.App.ActiveTabs.Tabs.Select(static tab => tab.Title));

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

        /// <summary>Presses Ctrl+O, and waits until the fake dialog was closed.</summary>
        private void OpenFiles(params string[] files)
        {
            var dialogs = Platform.FileDialogs.Count;
            Platform.ChooseFiles = () => Task.FromResult<IReadOnlyList<string>>(files);
            PressShortcut();
            TestApp.RunFrame();
            TestApp.RunUntil(() => Platform.FileDialogs.Count > dialogs && !Content.IsBlocked);
        }

        [Test]
        public async Task ChosenFilesOpenInTheirOrder()
        {
            var first = Path.Combine(TestFiles, "small_map_with_material.vpk");
            var second = Directory.GetFiles(TestFiles, "*.vmat_c")[0];
            TestApp.OpenTab("Before");

            OpenFiles(first, second);
            TestApp.RunUntil(() => TestApp.App.ActiveTabs.Tabs.Count == 3);

            await Assert.That(Titles).IsEqualTo($"Before {Path.GetFileName(first)} {Path.GetFileName(second)}");
            await Assert.That(TestApp.App.ActiveTab!.Title).IsEqualTo(Path.GetFileName(second));
        }

        [Test]
        public async Task CancelChangesNothing()
        {
            Settings.Change(static config => config with { OpenDirectory = "C:\\before" });

            OpenFiles();

            await Assert.That(Titles).IsEmpty();
            await Assert.That(Settings.Config.OpenDirectory).IsEqualTo("C:\\before");
        }

        [Test]
        [Arguments("")]
        [Arguments("C:\\missing\\folder")]
        public async Task DialogGetsTheSavedFolderAsItIs(string folder)
        {
            Settings.Change(config => config with { OpenDirectory = folder });

            OpenFiles();

            await Assert.That(Platform.FileDialogs.Single().Folder).IsEqualTo(folder);
        }

        [Test]
        [Arguments("", null)]
        [Arguments("C:\\some\\folder", "C:\\some\\folder\\")]
        [Arguments("C:/some/folder", "C:\\some\\folder\\")]
        public async Task SdlGetsTheFolderWithASeparatorAtTheEnd(string folder, string? expected)
            => await Assert.That(OpenFilesDialog.GetLocation(folder)).IsEqualTo(expected);

        [Test]
        public async Task NextDialogStartsInTheFolderOfTheFirstFile()
        {
            var first = Path.Combine(TestFiles, "missing.vpk");
            var second = Path.Combine(Path.GetTempPath(), "missing.vpk");

            OpenFiles(first, second);
            OpenFiles();
            OpenFiles();

            await Assert.That(string.Join('|', Platform.FileDialogs.Select(static dialog => dialog.Folder))).IsEqualTo($"|{TestFiles}|{TestFiles}");
        }

        [Test]
        public async Task FirstTypeHasTheExtensionsOfAllResources()
        {
            OpenFiles();

            var types = Platform.FileDialogs.Single().Types;
            var extensions = types[0].Extensions.Split(';');

            await Assert.That(string.Join('|', types.Select(static type => type.Name))).IsEqualTo("Valve Resource Format (*.*_c, *.vpk)|All files (*.*)");
            await Assert.That(types[1].Extensions).IsEqualTo("*");
            await Assert.That(extensions).Contains("vmdl_c");
            await Assert.That(extensions).Contains("vsndevts_c");
            await Assert.That(types[0].Extensions).EndsWith(";vpk;vcs");
            await Assert.That(extensions.Distinct().Count()).IsEqualTo(extensions.Length);
        }

        [Test]
        public async Task WindowTakesNoInputButDrawsWhileTheDialogIsOpen()
        {
            var closing = new TaskCompletionSource<IReadOnlyList<string>>();
            Platform.ChooseFiles = () => closing.Task;
            TestApp.OpenTab("Tab");

            PressShortcut();
            PressShortcut();
            TestApp.RunFrame();
            TestApp.RunUntil(() => Content.IsBlocked);

            PressShortcut();
            TestApp.Input.Type(SDL_Keycode.SDLK_W, SDL_Keymod.SDL_KMOD_LCTRL);
            TestApp.Window.RequestFrame(new Size(900, 700), 1);
            TestApp.RunFrame();
            var drawn = Content.DrawList.Size;
            var finder = new ControlFinder(TestApp.App, TestApp.UiThread);

            await Assert.That(() => Finish(finder.Use("Tab", ControlAction.Close))).Throws<ArgumentException>().WithMessage("A file dialog is open, so a user cannot reach 'Tab'.", StringComparison.Ordinal);

            closing.SetResult([]);
            TestApp.RunUntil(() => !Content.IsBlocked);

            await Assert.That(drawn).IsEqualTo(new Size(900, 700));
            await Assert.That(Titles).IsEqualTo("Tab");
            await Assert.That(Platform.FileDialogs.Count).IsEqualTo(1);
        }

        [Test]
        public async Task FailedDialogGivesTheInputBack()
        {
            Platform.ChooseFiles = static () => Task.FromException<IReadOnlyList<string>>(new InvalidOperationException("No dialog"));

            PressShortcut();
            TestApp.RunFrame();
            TestApp.RunUntil(() => Platform.FileDialogs.Count == 1 && !Content.IsBlocked);

            OpenFiles();

            await Assert.That(Platform.FileDialogs.Count).IsEqualTo(2);
        }

        [Test]
        public async Task AutomationOpensTheMenuAndChoosesOpen()
        {
            TestApp.OpenTab("Tab");
            var finder = new ControlFinder(TestApp.App, TestApp.UiThread);

            var title = Finish(finder.Use("File", ControlAction.Press));
            var bar = Finish(finder.Find(role: Role.MenuBar));
            var menus = Finish(finder.Find(role: Role.Menu));
            var items = Finish(finder.Find(role: Role.MenuItem));

            await Assert.That(() => Finish(finder.Use("Tab", ControlAction.Close))).Throws<ArgumentException>().WithMessage("'Tab' is behind an open menu, so a user cannot reach it.", StringComparison.Ordinal);

            // The open menu has the name of the title
            Finish(finder.Use("File", ControlAction.Press));
            var menusAfterSecondPress = Finish(finder.Find(role: Role.Menu));

            Finish(finder.Use("File", ControlAction.Press));
            Finish(finder.Use("Open", ControlAction.Press));
            TestApp.RunUntil(() => Platform.FileDialogs.Count == 1);

            await Assert.That(title!.IsFocused).IsTrue();
            await Assert.That(bar.Count).IsEqualTo(1);
            await Assert.That(menus.Single().Name).IsEqualTo("File");
            await Assert.That(menusAfterSecondPress).IsEmpty();
            await Assert.That(string.Join(' ', items.Select(static item => $"{item.Name}{item.Shortcut}"))).IsEqualTo("File OpenCtrl+O Explorer Find Settings About");
            await Assert.That(Finish(finder.Find(role: Role.Menu))).IsEmpty();
        }

        /// <summary>Runs frames until the task has ended.</summary>
        private T Finish<T>(Task<T> task)
        {
            while (!task.IsCompleted)
            {
                TestApp.App.UiQueue.Sleep(TimeSpan.FromMilliseconds(1));
                TestApp.RunFrame();
            }

            return task.GetAwaiter().GetResult();
        }
    }
}
