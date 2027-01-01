using System.Drawing;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using SDL;
using ValvePak;
using ValveResourceFormat.App.Configuration;
using ValveResourceFormat.App.Main;
using ValveResourceFormat.App.PackageBrowser;
using ValveResourceFormat.UI.Core;

namespace Tests.Viewer
{
    /// <summary>Tests of deleted files, whose data is still in the chunk file of a package.</summary>
    [NotInParallel([nameof(Settings), nameof(Automation)])]
    public sealed class PackageRecoveryTest : IDisposable
    {
        private const string StylePath = "panorama/styles/tooltips/tooltip_spidergraph.vcss_c";

        // Not a temporary folder. The search for the game looks into all folders beside, and there can be many.
        private readonly string Folder = Directory.CreateDirectory(Path.Combine(AppContext.BaseDirectory, $"{nameof(PackageRecoveryTest)}-{Guid.NewGuid()}")).FullName;
        private readonly string PackagePath;

        /// <summary>Compiled file that names its source file.</summary>
        private readonly byte[] Style = File.ReadAllBytes(TestFixtures.Path("tooltip_spidergraph.vcss_c"));

        private readonly TestPlatform Platform = new();
        private readonly TestApp TestApp;

        private Application App => TestApp.App;

        private ControlEntry Tree => TestApp.FindEntry("Folders", Role.Tree);

        private ControlEntry Files => TestApp.FindEntry("Files", Role.ListBox);

        public PackageRecoveryTest()
        {
            PackagePath = Path.Combine(Folder, "test_dir.vpk");

            // Ends the search for the game in this folder, or a file would mount an installed one
            File.WriteAllText(Path.Combine(Folder, "gameinfo.gi"), "\"GameInfo\" { }");
            TestApp = new TestApp(Platform, new Size(870, 800));
        }

        public void Dispose()
        {
            TestApp.Dispose();
            Directory.Delete(Folder, recursive: true);
        }

        /// <summary>Writes a package with a chunk file, in which each deleted part lies between files that are still there.</summary>
        /// <param name="deleted">Data without a file. Padded to a multiple of 16 bytes, as Valve does.</param>
        private void WritePackage(params byte[][] deleted)
        {
            using var package = new Package();
            package.SetFileName(PackagePath);

            for (var i = 0; i < deleted.Length; i++)
            {
                package.AddFile($"kept/{i}.txt", "Sixteen letters."u8.ToArray(), multiChunk: true);
                package.RemoveFile(package.AddFile("deleted.bin", Pad(deleted[i]), multiChunk: true));
            }

            package.AddFile(StylePath, "Sixteen letters."u8.ToArray(), multiChunk: true);
            package.Write(PackagePath);
        }

        private static byte[] Pad(byte[] data)
        {
            var padded = new byte[(data.Length + 15) / 16 * 16];
            data.CopyTo(padded, 0);
            return padded;
        }

        private List<PackageEntry> Scan(CancellationToken cancellationToken = default)
        {
            using var package = Package.Open(PackagePath);
            return new DeletedFileScan(package, new WorkProgress("Scan"), cancellationToken).Run();
        }

        [Test]
        public async Task NamesComeFromTheData()
        {
            var withoutSource = await File.ReadAllBytesAsync(TestFixtures.Path("world_visibility_kv2_lz4.vvis_c"));

            WritePackage(
                [.. Pad(Style), .. withoutSource],
                Encoding.UTF8.GetBytes("A text of thirty-two characters."),
                "<!-- kv3 encoding:text -->"u8.ToArray(),
                Style[..^64],
                new byte[16]);

            var files = Scan().Select(static file => $"{file.GetFullPath()}: {file.Length}");
            await Assert.That(string.Join('\n', files)).IsEqualTo($"""
                {StylePath}: 583
                Undetected filenames/Unknown/Archive 000 File 2: 808
                Undetected filenames/Archive 000 File 3 (32 bytes).txt: 32
                Undetected filenames/Archive 000 File 4 (32 bytes).kv3: 32
                Undetected filenames/Archive 000 File 5 (528 bytes): 528
                """.ReplaceLineEndings("\n"));

            await Assert.That(() => Scan(new CancellationToken(canceled: true))).Throws<OperationCanceledException>();
        }

        [Test]
        public async Task FilesWithOnePathAreToldApart()
        {
            OpenPackage(Style, Style);
            await Assert.That(ReadMenu("test_dir.vpk")).Contains("Recover deleted files");
            Choose("Recover deleted files");
            TestApp.RunUntil(() => App.Tasks is [{ HasEnded: true }]);
            TestApp.WaitForJobs();
            await Assert.That(App.Tasks[0].Result).IsEqualTo("Found 2 files (1.16 KiB)");
            await Assert.That(Tree.Value).IsEqualTo("Deleted files (2 files found, names are guessed)");
            await Assert.That(ReadMenu("test_dir.vpk")).DoesNotContain("Recover deleted files");
            TestApp.Type(SDL_Keycode.SDLK_ESCAPE);

            // The row has the menu of a folder without a path
            await Assert.That(ReadMenu("Deleted files")).Contains("Copy name").And.DoesNotContain("Verify package contents");
            Choose("Copy name");
            await Assert.That(Platform.CopiedText).IsNull();
            ReadMenu("Deleted files");
            Choose("Search in folder");
            await Assert.That(TestApp.Find("In Deleted files (2 files found, names are guessed)").Role).IsEqualTo(Role.Button);

            // The cross behind the path also leads to the files of the package
            TestApp.Input.TypeText("spidergraph");
            TestApp.Type(SDL_Keycode.SDLK_RETURN);
            TestApp.WaitForJobs();
            await Assert.That(Files.Total).IsEqualTo(2);
            TestApp.Run(() => TestApp.Content.Act(TestApp.FindEntry("Path", Role.TextField), ControlAction.Focus));
            TestApp.Type(SDL_Keycode.SDLK_END);
            TestApp.Type(SDL_Keycode.SDLK_RETURN);
            TestApp.WaitForJobs();
            await Assert.That(Files.Total).IsEqualTo(1);
            await Assert.That(TestApp.FindEntry("Path", Role.TextField).Value).IsEmpty();
            Choose("End search");

            // The package has another file with the path of both
            foreach (var folder in new[] { "panorama", "styles", "tooltips" })
            {
                Act(Files, ControlAction.Open, folder);
            }

            var second = Files.GetRows(0, Files.Total)[^1];
            TestApp.Run(() => TestApp.Content.Act(Files, ControlAction.Menu, row: second.Index));
            TestApp.WaitForJobs();
            TestApp.Type(SDL_Keycode.SDLK_ESCAPE);
            var styles = Tree.GetRows(0, Tree.Total).Where(static row => row.Text == "tooltip_spidergraph.vcss_c");
            await Assert.That(string.Join(' ', styles.Select(static row => row.IsSelected))).IsEqualTo("False True");

            TestApp.CloseTabs();
        }

        [Test]
        public async Task ScanLeavesAUserWhoHasMovedOn()
        {
            OpenPackage(Style);
            var view = (PackageView)App.ActiveTab.View!;
            var kept = Tree.GetRows(0, Tree.Total).First(static row => row.Text == "kept");

            // The scan begins behind both
            TestApp.Run(() =>
            {
                view.RecoverFiles();
                TestApp.Content.Act(Tree, ControlAction.Select, row: kept.Index);
            });
            TestApp.RunUntil(() => App.Tasks is [{ HasEnded: true }]);
            TestApp.WaitForJobs();

            await Assert.That(Tree.Value).IsEqualTo("kept");
            await Assert.That(TestApp.FindEntry("Path", Role.TextField).Value).IsEqualTo("kept/");
            await Assert.That(Tree.GetRows(0, 1)[0].Text).IsEqualTo("Deleted files (1 file found, names are guessed)");

            TestApp.CloseTabs();
        }

        [Test]
        public async Task ScanLeavesAPathThatTheUserTypes()
        {
            OpenPackage(Style);
            TestApp.Post(((PackageView)App.ActiveTab.View!).RecoverFiles);
            TestApp.Run(() => TestApp.Content.Act(TestApp.FindEntry("Path", Role.TextField), ControlAction.Focus));
            TestApp.Type(SDL_Keycode.SDLK_F4);
            TestApp.Input.TypeText("ke");
            TestApp.RunUntil(() => App.Tasks is [{ HasEnded: true }]);
            TestApp.WaitForJobs();

            await Assert.That(TestApp.FocusedName).IsEqualTo("Edit path");
            await Assert.That(TestApp.FindEntry("Path", Role.TextField).Value).IsEqualTo("ke");

            TestApp.CloseTabs();
        }

        [Test]
        public async Task ScanLeavesASearchThatRunsAgain()
        {
            OpenPackage(Style);
            var view = (PackageView)App.ActiveTab.View!;
            TestApp.Focus("Search text");
            TestApp.Input.TypeText("0.txt");
            TestApp.Type(SDL_Keycode.SDLK_RETURN);
            TestApp.WaitForJobs();

            TestApp.Post(view.RecoverFiles);
            TestApp.Type(SDL_Keycode.SDLK_LEFT, SDL_Keymod.SDL_KMOD_LALT);
            TestApp.Type(SDL_Keycode.SDLK_RIGHT, SDL_Keymod.SDL_KMOD_LALT);
            TestApp.RunUntil(() => App.Tasks is [{ HasEnded: true }]);
            TestApp.WaitForJobs();

            await Assert.That(Tree.Value).EndsWith("/test_dir.vpk");
            await Assert.That(Files.GetRows(0, Files.Total).Single().Text).IsEqualTo("0.txt");

            TestApp.CloseTabs();
        }

        [Test]
        public async Task ScanKeepsSeveralSelectedRows()
        {
            OpenPackage(Style);
            var view = (PackageView)App.ActiveTab.View!;
            Act(Files, ControlAction.Select, "kept");

            TestApp.Run(() =>
            {
                view.RecoverFiles();
                TestApp.Content.Act(Files, ControlAction.Toggle, row: 1);
            });
            TestApp.RunUntil(() => App.Tasks is [{ HasEnded: true }]);
            TestApp.WaitForJobs();

            await Assert.That(Tree.Value).IsEqualTo("kept");
            await Assert.That(Files.GetRows(0, Files.Total).Count(static row => row.IsSelected)).IsEqualTo(2);

            TestApp.CloseTabs();
        }

        private void OpenPackage(params byte[][] deleted)
        {
            WritePackage(deleted);
            TestApp.ShowMainPage();
            TestApp.OpenFile(PackagePath);
            TestApp.WaitForJobs();
        }

        private void Act(ControlEntry list, ControlAction action, string text)
        {
            var row = list.GetRows(0, list.Total).First(row => row.Text.Contains(text, StringComparison.Ordinal));
            TestApp.Run(() => TestApp.Content.Act(list, action, row: row.Index));
            TestApp.WaitForJobs();
        }

        /// <summary>Opens the menu of a row in the tree, and lists the items.</summary>
        private List<string> ReadMenu(string row)
        {
            Act(Tree, ControlAction.Menu, row);
            var items = TestApp.Content.Describe().Where(static entry => entry.Control is { IsInPopup: true, Role: Role.MenuItem });
            return [.. items.Select(static entry => entry.Name)];
        }

        private void Choose(string item)
        {
            TestApp.Click(item);
            TestApp.WaitForJobs();
        }
    }
}
