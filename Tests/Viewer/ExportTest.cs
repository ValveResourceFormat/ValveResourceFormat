using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using ValvePak;
using ValveResourceFormat.App.Configuration;
using ValveResourceFormat.App.Export;
using ValveResourceFormat.App.Main;
using ValveResourceFormat.App.Platform;

namespace Tests.Viewer
{
    /// <summary>Tests of the export of one file.</summary>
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
            TestApp.Dispose();
            Directory.Delete(Folder, recursive: true);
        }

        private Tab Open(Action open)
        {
            TestApp.Post(open);
            TestApp.RunUntil(() => App.ActiveTab is { IsLoading: false });
            return App.ActiveTab!;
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
    }
}
