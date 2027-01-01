using System.Drawing;
using System.IO;
using System.Threading.Tasks;
using ValvePak;
using ValveResourceFormat.App.Configuration;
using ValveResourceFormat.App.Platform;

namespace Tests.Viewer
{
    /// <summary>Tests of files and text that are dragged over the window and dropped there.</summary>
    [NotInParallel(nameof(Settings))]
    public sealed class DroppedFilesTest : IDisposable
    {
        // Not a temporary folder. The search for the game looks into all folders beside, and there can be many.
        private readonly string Folder = Directory.CreateDirectory(Path.Combine(AppContext.BaseDirectory, $"{nameof(DroppedFilesTest)}-{Guid.NewGuid()}")).FullName;
        private readonly string FilePath;
        private readonly string PackagePath;
        private readonly TestPlatform Platform = new();
        private readonly TestApp TestApp;

        public DroppedFilesTest()
        {
            FilePath = Path.Combine(Folder, "disk.txt");
            PackagePath = Path.Combine(Folder, "test.vpk");
            File.WriteAllText(FilePath, "Text");

            using (var package = new Package())
            {
                package.AddFile("a/compiled.txt_c", "Text"u8.ToArray());
                package.AddFile("a/plain.txt", "Text"u8.ToArray());
                package.Write(PackagePath);
            }

            TestApp = new TestApp(Platform, new Size(800, 600));
        }

        public void Dispose()
        {
            TestApp.CloseTabs();
            TestApp.Dispose();
            Directory.Delete(Folder, recursive: true);
        }

        /// <summary>Drags something over the window, and drops it there.</summary>
        /// <returns>Whether the pointer promised that a file opens.</returns>
        private bool Drop(bool isText, params string[] paths)
        {
            var dragged = new DraggedPaths(paths, isText);
            var answer = TestApp.Window.DragEntered!(dragged);
            TestApp.RunUntilEnded(answer);

            TestApp.Window.Dropped!(dragged);
            TestApp.RunFrame();
            TestApp.RunUntil(() => TestApp.App.Jobs.IsIdle);
            return answer.Result;
        }

        [Test]
        public async Task OnlyFilesOpen()
        {
            var missing = Path.Combine(Folder, "missing.txt");

            await Assert.That(Drop(isText: false, Folder, missing)).IsFalse();
            await Assert.That(TestApp.Titles).IsEmpty();

            await Assert.That(Drop(isText: false, Folder, FilePath, missing, PackagePath)).IsTrue();
            await Assert.That(TestApp.Titles).IsEqualTo("disk.txt [test.vpk]");
            await Assert.That(Platform.Calls).Contains(nameof(IPlatform.RaiseWindow));
        }

        [Test]
        public async Task LinesOfATextOpenFromTheDiskAndThePackage()
        {
            string[] inPackage = ["a/compiled.txt", "a\\plain.txt"];
            await Assert.That(Drop(isText: true, inPackage)).IsFalse();

            TestApp.OpenFile(PackagePath);
            await Assert.That(Drop(isText: true, " ", "a", "missing.txt", $"\"{FilePath}\"", $"vpk:{PackagePath}:a/plain.txt", "//server/share/a.txt")).IsFalse();
            await Assert.That(Drop(isText: true, [.. inPackage, "missing.txt", FilePath])).IsTrue();
            await Assert.That(TestApp.Titles).IsEqualTo("test.vpk disk.txt compiled.txt_c [plain.txt]");

            // The tab of a file in the package
            await Assert.That(Drop(isText: true, inPackage)).IsFalse();
        }

        [Test]
        public async Task NothingCanBeDroppedBehindADialog()
        {
            TestApp.OpenDialog();
            TestApp.RunFrames();

            var dragged = new DraggedPaths([FilePath], IsText: false);
            var answer = TestApp.Window.DragEntered!(dragged);
            TestApp.Window.Dropped!(dragged);
            TestApp.RunUntilEnded(answer);
            TestApp.RunFrames();

            await Assert.That(await answer).IsFalse();
            await Assert.That(TestApp.Titles).IsEmpty();
        }
    }
}
