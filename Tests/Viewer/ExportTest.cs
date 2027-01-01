using System.Drawing;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using ValvePak;
using ValveResourceFormat.App.Configuration;
using ValveResourceFormat.App.Export;
using ValveResourceFormat.App.Main;
using ValveResourceFormat.App.Platform;
using ValveResourceFormat.UI.Core;

namespace Tests.Viewer
{
    /// <summary>Tests of the export of one file, and of several files into a folder.</summary>
    [NotInParallel([nameof(Settings), nameof(Automation)])]
    public sealed class ExportTest : IDisposable
    {
        // Not a temporary folder. The search for the game looks into all folders beside, and there can be many.
        private readonly string Folder = Directory.CreateDirectory(Path.Combine(AppContext.BaseDirectory, $"{nameof(ExportTest)}-{Guid.NewGuid()}")).FullName;

        private readonly TestPlatform Platform = new();
        private readonly TestApp TestApp;

        private Application App => TestApp.App;

        public ExportTest()
        {
            TestApp = new TestApp(Platform, new Size(870, 600));
            TestApp.ShowMainPage();
        }

        public void Dispose()
        {
            TestApp.CloseTabs();
            TestApp.Dispose();
            Directory.Delete(Folder, recursive: true);
        }

        private Tab Open(Action open)
        {
            TestApp.Post(open);
            TestApp.RunUntil(() => App.ActiveTab is { IsPinned: false, IsLoading: false });
            return App.ActiveTab;
        }

        /// <summary>Exports the file of a tab to a name, and waits until the dialogs and the task have ended.</summary>
        private AppTask Export(Tab tab, string path)
        {
            Platform.SavedFile = new ChosenFile(path, TypeIndex: 0);
            TestApp.Post(() => ExportFile.StartTab(tab, decompile: false));
            TestApp.RunUntil(() => App.Tasks is [{ HasEnded: true }]);
            return App.Tasks.Single();
        }

        [Test]
        public async Task TabOfANestedPackageIsReadFromTheOuterOne()
        {
            var inner = TestPackage.Create("a.txt", "Text"u8.ToArray());
            var outerPath = Path.Combine(Folder, "outer.vpk");
            var outputPath = Path.Combine(Folder, "copy.vpk");
            await File.WriteAllBytesAsync(outerPath, TestPackage.Create("folder/inner.vpk", inner));

            var tab = Open(() => App.OpenFiles([$"vpk:{outerPath}:folder/inner.vpk"]));
            var task = Export(tab, outputPath);

            await Assert.That(task.Errors).IsEmpty();
            await Assert.That((await File.ReadAllBytesAsync(outputPath)).AsSpan().SequenceEqual(inner)).IsTrue();
        }

        [Test]
        public async Task FileThatIsWrittenOntoItselfStays()
        {
            var path = Path.Combine(Folder, "a.txt");
            await File.WriteAllTextAsync(path, "Text");

            var task = Export(Open(() => App.OpenFiles([path])), path);

            await Assert.That(task.Errors).Count().IsEqualTo(1);
            await Assert.That(await File.ReadAllTextAsync(path)).IsEqualTo("Text");
        }

        [Test]
        public async Task FileOfARunningExportIsNotWrittenByAnother()
        {
            var path = Path.Combine(Folder, "a.txt");
            var output = Path.Combine(Folder, "copy.txt");
            var ending = new TaskCompletionSource();
            await File.WriteAllTextAsync(path, "Text");
            var tab = Open(() => App.OpenFiles([path]));

            TestApp.Post(() => App.StartTask("Running", output, tab.Context, (_, job) => job.Wait(ending.Task)));
            Platform.SavedFile = new ChosenFile(output, TypeIndex: 0);
            TestApp.Post(() => ExportFile.StartTab(tab, decompile: false));
            TestApp.RunUntil(() => App.Tasks is [_, { HasEnded: true }]);

            await Assert.That(App.Tasks[1].Errors).Count().IsEqualTo(1);
            await Assert.That(File.Exists(output)).IsFalse();
            ending.SetResult();
        }

        [Test]
        [Arguments("dota.vmap_c", "maps/a.vmap_c", "a_d.vmap")]
        [Arguments("world.vwrld_c", "maps/a/world.vwrld_c", "world.vmap")]
        [Arguments("wooden_crate_01.vmdl_c", "wood.txt.vmdl_c", "wood.txt.vmdl")]
        [Arguments("wooden_crate_01.vmdl_c", "X.VMDL_C", "X.VMDL_C")]
        [Arguments("preview_flat.nav", "maps/a.nav", "a.glb")]
        public async Task SuggestedNameFollowsFromTheContent(string file, string path, string expected)
        {
            await using var stream = File.OpenRead(TestFixtures.Path(file));

            await Assert.That(ExportFile.CreateOffer(stream, path, decompile: true)?.Name).IsEqualTo(expected);
        }

        /// <summary>Opens a package whose files have their paths as text.</summary>
        private Tab OpenPackage(params string[] files)
        {
            var path = Path.Combine(Folder, "test.vpk");

            using (var package = new Package())
            {
                foreach (var file in files)
                {
                    package.AddFile(file, Encoding.UTF8.GetBytes(file));
                }

                package.Write(path);
            }

            return Open(() => App.OpenFiles([path]));
        }

        /// <summary>Acts on a row of the tree or list of a package, and waits until the list shows the result.</summary>
        private void ActOnRow(string list, Role role, string text, ControlAction action)
        {
            var entry = TestApp.FindEntry(list, role);
            var row = entry.GetRows(0, entry.Total).Single(row => row.Text == text);
            TestApp.Run(() => TestApp.Content.Act(entry, action, row: row.Index));
            TestApp.RunUntil(() => App.ActiveTab.Jobs.IsIdle);
            TestApp.RunFrame();
        }

        /// <summary>Lists the written files, sorted and with their paths below the folder.</summary>
        private static string ListFiles(string folder)
        {
            var files = Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories);
            var names = files.Select(file => Path.GetRelativePath(folder, file).Replace('\\', '/'));
            return string.Join(' ', names.Order(StringComparer.Ordinal));
        }

        [Test]
        public async Task SelectedRowsAreExportedWithoutTheParentFolder()
        {
            var output = Path.Combine(Folder, "output");
            Platform.ChooseFiles = () => Task.FromResult<IReadOnlyList<string>>([output]);
            OpenPackage("a/1.txt", "a/2.txt", "a/b/3.txt", "c.txt");

            ActOnRow("Files", Role.ListBox, "a", ControlAction.Open);
            ActOnRow("Files", Role.ListBox, "..", ControlAction.Select);
            ActOnRow("Files", Role.ListBox, "b", ControlAction.Toggle);
            ActOnRow("Files", Role.ListBox, "1.txt", ControlAction.Toggle);
            ActOnRow("Files", Role.ListBox, "1.txt", ControlAction.Menu);
            TestApp.Click("Export as is");
            TestApp.RunUntil(() => App.Tasks is [{ HasEnded: true }]);

            await Assert.That(ListFiles(output)).IsEqualTo("a/1.txt a/b/3.txt");
            await Assert.That(Settings.Config.SaveDirectory).IsEqualTo(output);
        }

        [Test]
        public async Task FailedFilesDoNotStopTheOthersAndNothingIsWrittenOutside()
        {
            var output = Path.Combine(Folder, "output");
            var tab = OpenPackage("a.txt", "outside.txt", "b/damaged.vmdl_c", "b/readme", "b/source.vtex");
            var entries = tab.Context!.CurrentPackage!.Entries!.Values.SelectMany(static entries => entries).ToArray();
            var types = ExportFolder.FindOutputTypes(entries);
            entries.Single(static entry => entry.FileName == "outside").DirectoryName = "..";

            // An editor can rename a file after the user has chosen the types
            entries.Single(static entry => entry.FileName == "readme").TypeName = "other";

            TestApp.Post(() => ExportFolder.StartTask(App, tab.Context, entries, types, output));
            TestApp.RunUntil(() => App.Tasks is [{ HasEnded: true }]);

            var failedFiles = App.Tasks[0].Errors.Select(static error => error.File).Order(StringComparer.Ordinal);

            await Assert.That(string.Join(' ', failedFiles)).IsEqualTo("../outside.txt b/damaged.vmdl_c");
            await Assert.That(ListFiles(output)).IsEqualTo("a.txt b/readme.other b/source.image");
            await Assert.That(File.Exists(Path.Combine(Folder, "outside.txt"))).IsFalse();
        }

        [Test]
        [Arguments("vwrld_c vwrld vmdl_c vmdl_c", "vmdl_c=vmdl vwrld_c=vmap vwrld=vwrld")]
        [Arguments("vwrld_c vmap_c vmap vmdl_c txt", "vwrld_c= vmap_c=vmap vmap=vmap vmdl_c= txt=")]
        public async Task TypesStartWithTheFormatOfTheirSource(string files, string expected)
        {
            var entries = files.Split(' ').Select(static type => new PackageEntry { DirectoryName = "a", FileName = "b", TypeName = type });
            var types = ExportFolder.FindOutputTypes(entries).Select(static type => $"{type.Extension}={type.Output}");

            await Assert.That(string.Join(' ', types)).IsEqualTo(expected);
        }
    }
}
