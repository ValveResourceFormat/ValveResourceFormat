using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using ValvePak;
using ValveResourceFormat.App.Files;
using ValveResourceFormat.IO;
using ValveResourceFormat.UI.Base;

namespace Tests.Viewer
{
    public sealed class VrfGuiContextTest : IDisposable
    {
        private sealed class FailingPackage : Package
        {
            protected override void Dispose(bool disposing)
            {
                base.Dispose(disposing);
                throw new TimeZoneNotFoundException();
            }
        }

        private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(10);

        private readonly QueueThread UiThread = new();
        private readonly string Folder = Directory.CreateTempSubdirectory(nameof(VrfGuiContextTest)).FullName;

        public void Dispose()
        {
            UiThread.Dispose();
            Directory.Delete(Folder, recursive: true);
        }

        /// <summary>Runs an action on the UI thread, with all work that the action posts.</summary>
        private async Task Do(Action action)
        {
            await UiThread.Queue.Run(() =>
            {
                action();
                return true;
            });
            await UiThread.Queue.Run(static () => true);
        }

        private Task<VrfGuiContext> Open(string fileName, VrfGuiContext? parent = null)
            => UiThread.Queue.Run(() => new VrfGuiContext(fileName, parent));

        /// <summary>Waits long enough for any package that closes too early to be closed.</summary>
        private async Task WaitForEarlyClosing()
        {
            // Closing takes these two through the same queue and thread pool, one after the other
            var package = await Open("unrelated.vpk");
            var file = await Open("unrelated.txt", package);

            await Do(package.Dispose);
            await Do(file.Dispose);
            await package.DisposalCompleted.WaitAsync(Timeout);
        }

        /// <summary>Opens a new package on disk, with the inner package maps/inner.vpk that holds a.txt.</summary>
        private async Task<VrfGuiContext> OpenPackage()
        {
            var path = Path.Combine(Folder, "outer.vpk");
            await File.WriteAllBytesAsync(path, CreatePackage("maps/inner.vpk", CreatePackage("a.txt", "text"u8.ToArray())));

            var context = await Open(path);
            context.CurrentPackage = Package.Open(path);
            return context;
        }

        private async Task<VrfGuiContext> OpenInnerPackage(VrfGuiContext outer)
        {
            const string InnerPath = "maps/inner.vpk";

            var context = await Open(InnerPath, outer);
            context.CurrentPackage = NestedPackage.Open(outer.CurrentPackage!, outer.CurrentPackage!.FindEntry(InnerPath)!);
            return context;
        }

        private static byte[] CreatePackage(string filePath, byte[] fileData)
        {
            using var package = new Package();
            package.AddFile(filePath, fileData);

            using var stream = new MemoryStream();
            package.Write(stream);

            return stream.ToArray();
        }

        /// <summary>Whether anything reads the file, so that other programs can't replace it.</summary>
        private static bool IsOpen(string path)
        {
            try
            {
                File.Open(path, FileMode.Open, FileAccess.Read, FileShare.None).Dispose();
                return false;
            }
            catch (IOException)
            {
                return true;
            }
        }

        [Test]
        public async Task PackageClosesWithTheLastFileOpenedFromIt()
        {
            var package = await OpenPackage();
            var text = await Open("a.txt", package);
            var model = await Open("b.vmdl_c", package);
            var texture = await Open("c.vtex_c", model);

            await Assert.That(texture.CurrentPackage).IsSameReferenceAs(package.CurrentPackage);

            // The tab of a package may close twice, and files from the package still open other files
            await Do(package.Dispose);
            await Do(package.Dispose);
            var reference = await Open("d.vmat_c", package);

            foreach (var closed in new[] { text, model, reference })
            {
                await Do(closed.Dispose);
                await WaitForEarlyClosing();
                await Assert.That(IsOpen(package.FileName)).IsTrue();
            }

            await Do(texture.Dispose);
            await package.DisposalCompleted.WaitAsync(Timeout);

            await Assert.That(IsOpen(package.FileName)).IsFalse();
        }

        [Test]
        public async Task InnerPackageKeepsTheOuterOneOpen()
        {
            var outer = await OpenPackage();
            var inner = await OpenInnerPackage(outer);
            var file = await Open("a.txt", inner);

            await Do(outer.Dispose);
            await Do(inner.Dispose);
            await WaitForEarlyClosing();

            file.CurrentPackage!.ReadEntry(file.CurrentPackage.FindEntry("a.txt")!, out var data);
            await Assert.That(data.SequenceEqual("text"u8.ToArray())).IsTrue();

            await Do(file.Dispose);
            await outer.DisposalCompleted.WaitAsync(Timeout);

            await Assert.That(inner.DisposalCompleted.IsCompleted).IsTrue();
            await Assert.That(IsOpen(outer.FileName)).IsFalse();
        }

        [Test]
        public async Task PackageClosesOnlyAfterItsJobs()
        {
            var package = await OpenPackage();
            var inner = await OpenInnerPackage(package);
            using var reading = new ManualResetEventSlim();
            using var isReading = new ManualResetEventSlim();
            var hasRead = false;
            Job? job = null;

            await Do(() => job = inner.Jobs.Start(nameof(PackageClosesOnlyAfterItsJobs), job => job.Run(() =>
            {
                isReading.Set();
                reading.Wait(Timeout);
                inner.CurrentPackage!.ReadEntry(inner.CurrentPackage.FindEntry("a.txt")!, out _);
                hasRead = true;
            })));
            isReading.Wait(Timeout);

            await Do(package.Dispose);
            await Assert.That(job!.IsCancelled).IsFalse();

            await Do(inner.Dispose);
            await Assert.That(job.IsCancelled).IsTrue();

            await WaitForEarlyClosing();
            await Assert.That(inner.DisposalCompleted.IsCompleted).IsFalse();
            await Assert.That(IsOpen(package.FileName)).IsTrue();

            reading.Set();
            await package.DisposalCompleted.WaitAsync(Timeout);

            await Assert.That(hasRead).IsTrue();
            await Assert.That(IsOpen(package.FileName)).IsFalse();
        }

        [Test]
        public async Task ClosedContextOpensNoFiles()
        {
            var package = await OpenPackage();
            await Do(package.Dispose);

            await Assert.That(async () => await Open("a.txt", package)).Throws<ObjectDisposedException>();
            await package.DisposalCompleted.WaitAsync(Timeout);
        }

        [Test]
        public async Task ErrorWhileClosingIsLoggedAndTheOuterPackageCloses()
        {
            var fileName = $"{nameof(ErrorWhileClosingIsLoggedAndTheOuterPackageCloses)}.vpk";
            var outer = await OpenPackage();
            var inner = await Open(fileName, outer);
            inner.CurrentPackage = new FailingPackage();
            var mountedPath = Path.Combine(Folder, "mounted.vpk");
            File.Copy(outer.FileName, mountedPath);
            inner.AddPackageToSearch(mountedPath);

            await Do(outer.Dispose);
            await Do(inner.Dispose);
            await outer.DisposalCompleted.WaitAsync(Timeout);
            await Do(static () => { });

            var errors = Log.ReadFrom(0).Where(line => line.Category == Log.Category.ERROR && line.Message.StartsWith($"Failed on \"Close {fileName}\": ", StringComparison.Ordinal));
            await Assert.That(errors.Single().Message).Contains(nameof(TimeZoneNotFoundException));
            await Assert.That(IsOpen(mountedPath)).IsFalse();
            await Assert.That(IsOpen(outer.FileName)).IsFalse();
        }

        [Test]
        public async Task GameIsOnlyFoundByMountGame()
        {
            var modFolder = Path.Combine(Folder, "game", "mod");
            var gameInfoPath = Path.Combine(modFolder, "gameinfo.gi");
            var packagePath = Path.Combine(modFolder, "pak01_dir.vpk");
            Directory.CreateDirectory(modFolder);
            await File.WriteAllTextAsync(gameInfoPath, """
                "GameInfo" { game "Test game" FileSystem { SearchPaths { Game mod } } }
                """);
            await File.WriteAllBytesAsync(packagePath, CreatePackage("a.txt", []));

            // For a source file, even finding the game folder needs the disk
            var context = await Open(Path.Combine(Folder, "content", "mod", "maps", "a.vmap"));
            await Assert.That(context.GameInfo).IsSameReferenceAs(GameInfo.Empty);
            await Assert.That(GetMountedLines()).IsEmpty();

            context.MountGame();
            await Assert.That(context.FindFile("a.txt").PackageEntry).IsNotNull();
            await Assert.That(GetMountedLines()).IsEqualTo($"Found \"Test game\" from \"{gameInfoPath}\"\nPreloading vpk \"{packagePath}\"\nAdded folder \"{modFolder}\" to game search paths");

            await Do(context.Dispose);
            await context.DisposalCompleted.WaitAsync(Timeout);
            await Assert.That(IsOpen(packagePath)).IsFalse();

            string GetMountedLines()
            {
                var lines = Log.ReadFrom(0).Where(line => line.Component == nameof(GameFileLoader) && line.Category == Log.Category.INFO && line.Message.Contains(Folder, StringComparison.Ordinal));
                return string.Join('\n', lines.Select(line => line.Message));
            }
        }
    }
}
