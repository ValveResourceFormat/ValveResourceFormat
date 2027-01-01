using System.Drawing;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using SDL;
using ValvePak;
using ValveResourceFormat.App.Configuration;
using ValveResourceFormat.App.Files;
using ValveResourceFormat.App.Main;
using ValveResourceFormat.App.PackageBrowser;
using ValveResourceFormat.UI.Core;

namespace Tests.Viewer
{
    /// <summary>Tests of the context menu in the list of a package, which shows the folder "a".</summary>
    [NotInParallel([nameof(Settings), nameof(Automation)])]
    public sealed class PackageMenuTest : IDisposable
    {
        // Not a temporary folder. The search for the game looks into all folders beside, and there can be many.
        private readonly string Folder = Directory.CreateDirectory(Path.Combine(AppContext.BaseDirectory, $"{nameof(PackageMenuTest)}-{Guid.NewGuid()}")).FullName;

        /// <summary>Name of the package, which is also in the names of temporary files.</summary>
        private readonly string PackageName = Guid.NewGuid().ToString();

        private readonly TestPlatform Platform = new();
        private readonly TestApp TestApp;

        private Application App => TestApp.App;

        /// <summary>Link of a bookmark to the package.</summary>
        private string PackageLink => $"vpk:{Folder.Replace('\\', '/')}/{PackageName}.vpk";

        /// <summary>Paths of the opened files, in the order of the calls.</summary>
        private string[] OpenedFiles => [.. Platform.Calls
            .Where(static call => call.StartsWith("OpenWithDefaultApp", StringComparison.Ordinal))
            .Select(static call => call["OpenWithDefaultApp ".Length..])];

        public PackageMenuTest()
        {
            // Ends the search for the game in this folder, or a file would mount an installed one
            File.WriteAllText(Path.Combine(Folder, "gameinfo.gi"), "\"GameInfo\" { }");

            TestApp = new TestApp(Platform, new Size(870, 600));
            TestApp.ShowMainPage();
        }

        public void Dispose()
        {
            Settings.Change(static _ => new AppConfig());
            TestApp.CloseTabs();
            TestApp.Dispose();
            Directory.Delete(Folder, recursive: true);

            foreach (var path in OpenedFiles)
            {
                File.Delete(path);
                Directory.Delete(Path.GetDirectoryName(path)!);
            }
        }

        /// <summary>Opens a package whose files have their paths as text, and shows the folder "a".</summary>
        private Package OpenPackage(params string[] files)
        {
            var path = Path.Combine(Folder, $"{PackageName}.vpk");

            using (var package = new Package())
            {
                foreach (var file in files)
                {
                    package.AddFile(file, Encoding.UTF8.GetBytes(file));
                }

                package.Write(path);
            }

            TestApp.OpenFile(path);
            ActOnRow("a", ControlAction.Open);
            return App.ActiveTab.Context!.CurrentPackage!;
        }

        private void ActOnRow(string text, ControlAction action)
        {
            var files = TestApp.FindEntry("Files", Role.Table);
            var row = files.GetRows(0, files.Total).Single(row => row.Text == text);
            TestApp.Run(() => TestApp.Content.Act(files, action, row: row.Index));
            TestApp.WaitForJobs();
        }

        /// <summary>Selects rows, and opens the menu of one.</summary>
        private void OpenMenu(string clicked, params string[] selected)
        {
            foreach (var row in selected)
            {
                ActOnRow(row, ControlAction.Toggle);
            }

            ActOnRow(clicked, ControlAction.Menu);
        }

        private void Choose(string item)
        {
            TestApp.Click(item);
            TestApp.WaitForJobs();
        }

        [Test]
        [Arguments("1.txt", ".. 1.txt 2.txt", "Copy name, Open with default app")]
        [Arguments("1.txt", "b 1.txt", "Copy name")]
        [Arguments("b", "b 1.txt", "Copy name")]
        [Arguments("b", ".. b", "Copy name, Search in folder")]
        [Arguments("..", "", "")]
        public async Task ItemsFollowFromTheRows(string clicked, string selected, string expected)
        {
            OpenPackage("a/1.txt", "a/2.txt", "a/b/3.txt");
            OpenMenu(clicked, selected.Split(' ', StringSplitOptions.RemoveEmptyEntries));

            string[] dependent = ["Copy name", "Search in folder", "Open with default app"];
            var items = TestApp.Content.Describe().Where(static entry => entry.Control is { IsInPopup: true, Role: Role.MenuItem }).Select(static entry => entry.Name);
            await Assert.That(string.Join(", ", items.Where(dependent.Contains))).IsEqualTo(expected);
        }

        [Test]
        public async Task CommandsUseTheRowsOfTheMoment()
        {
            OpenPackage("a/1%.txt", "a/2.txt", "a/b/3.txt", "c.txt");
            OpenMenu("1%.txt", "..", "1%.txt", "b");

            // Another folder shows before the user chooses an item
            TestApp.Run(() => TestApp.Content.Act(TestApp.FindEntry("Folders", Role.Tree), ControlAction.Select, row: 0));
            TestApp.WaitForJobs();
            Choose("Copy name");
            await Assert.That(Platform.CopiedText).IsEqualTo($"a/b/{Environment.NewLine}a/1%.txt");

            ActOnRow("a", ControlAction.Open);
            OpenMenu("1%.txt", "..", "1%.txt", "b");
            Choose("Copy URL");
            await Assert.That(Platform.CopiedText).IsEqualTo($"{PackageLink}:a/b/{Environment.NewLine}{PackageLink}:a/1%25.txt");

            for (var i = 0; i < 2; i++)
            {
                OpenMenu("1%.txt");
                Choose("Add to bookmarks");
            }

            await Assert.That(string.Join(' ', Settings.Config.BookmarkedFiles)).IsEqualTo($"{PackageLink}:a/1%25.txt");
        }

        [Test]
        public async Task SearchInFolderIsLimitedToTheRow()
        {
            OpenPackage("a/1.txt", "a/b/1.txt");
            OpenMenu("b");
            Choose("Search in folder");
            TestApp.RunFrame();

            await Assert.That(TestApp.FocusedName).IsEqualTo("Search text");
            await Assert.That(TestApp.Find("Search only in: a/b/").Value).IsEqualTo("true");
        }

        /// <param name="fixture">Test file.</param>
        /// <param name="expected">Inner tab that is selected without the viewer.</param>
        /// <param name="expectedAfterReload">Inner tab that is selected after F5.</param>
        [Test]
        [Arguments("default_ents.vents_c", "REDI", "Entity List")]
        [Arguments("deadlock_tracked_stats_player_staging_kv3_v5.vdata_c", "DATA", "DATA")]
        public async Task ViewerComesBackWithAReload(string fixture, string expected, string expectedAfterReload)
        {
            var packagePath = Path.Combine(Folder, "test.vpk");
            await File.WriteAllBytesAsync(packagePath, TestPackage.Create(fixture, await File.ReadAllBytesAsync(TestFixtures.Path(fixture))));
            TestApp.OpenFile(packagePath);

            OpenMenu(fixture);
            Choose("Open without viewer");
            TestApp.RunUntil(() => App.ActiveTab.View != null);
            var view = (InnerTabsView)App.ActiveTab.View!;
            await Assert.That(TestApp.Titles).IsEqualTo($"test.vpk [{fixture}]");
            await Assert.That(view.Selected!.Title).IsEqualTo(expected);
            await Assert.That(view.MainTab).IsNull();

            TestApp.Type(SDL_Keycode.SDLK_F5);
            TestApp.RunUntil(() => App.ActiveTab.View is InnerTabsView reloaded && reloaded != view);
            await Assert.That(TestApp.Titles).IsEqualTo($"test.vpk [{fixture}]");
            await Assert.That(((InnerTabsView)App.ActiveTab.View!).Selected!.Title).IsEqualTo(expectedAfterReload);
        }

        [Test]
        [Arguments(@"..\..\x.exe")]
        [Arguments("../../x.exe")]
        [Arguments(@"../a\x.exe")]
        [Arguments("a/..")]
        [Arguments("a.txt:b.exe")]
        [Arguments("a.exe. .")]
        [Arguments("a?|\u0001.txt")]
        public async Task TemporaryFileIsWrittenUnderItsNameWithoutFolders(string packedName)
        {
            var name = DefaultApp.GetTemporaryFileName(packedName, packedName);
            await Assert.That(name.IndexOfAny(['/', '\\'])).IsEqualTo(-1);

            var folder = Directory.CreateDirectory(Path.Combine(Folder, "output")).FullName;
            var path = Path.Combine(folder, name);
            await File.WriteAllTextAsync(path, "Text");
            await Assert.That(Directory.GetFiles(folder)).IsEquivalentTo([path], StringComparer.Ordinal);
        }

        [Test]
        public async Task ManyFilesOpenAfterAQuestionAndADamagedOneStopsNothing()
        {
            var package = OpenPackage("a/1.txt", "a/2.txt", "a/3.txt", "a/4.txt", "a/5.txt", "a/6.txt");
            package.FindEntry("a/2.txt")!.CRC32++;
            TestApp.Run(() => TestApp.Content.Act(TestApp.FindEntry("Files", Role.Table), ControlAction.Focus));
            TestApp.Type(SDL_Keycode.SDLK_A, SDL_Keymod.SDL_KMOD_LCTRL);

            foreach (var answer in new[] { "Cancel", "Open" })
            {
                await Assert.That(OpenedFiles).IsEmpty();
                TestApp.Run(() => TestApp.Content.Act(TestApp.FindEntry("Files", Role.Table), ControlAction.Menu, row: 1));
                TestApp.RunFrame();
                TestApp.Click("Open with default app");
                TestApp.RunUntil(() => TestApp.Content.TopDialog is ConfirmDialog);
                TestApp.RunFrame();
                TestApp.Click(answer);
            }

            TestApp.RunUntil(() => TestApp.Content.TopDialog is ErrorDialog && App.ActiveTab.Jobs.GetRunningJobs().Length == 1);
            var names = OpenedFiles.Select(path => Path.GetFileName(path).Replace($"Source 2 Viewer - {PackageName} - ", "", StringComparison.Ordinal));
            await Assert.That(string.Join(' ', names)).IsEqualTo("1.txt 3.txt 4.txt 5.txt 6.txt");
            await Assert.That(OpenedFiles.Select(Path.GetDirectoryName).Distinct().Count()).IsEqualTo(5);
            TestApp.RunFrame();
            TestApp.Type(SDL_Keycode.SDLK_ESCAPE);
        }
    }
}
