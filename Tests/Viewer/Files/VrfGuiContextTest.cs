using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using ValvePak;
using ValveResourceFormat.App.Configuration;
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
            await File.WriteAllBytesAsync(path, TestPackage.Create("maps/inner.vpk", TestPackage.Create("a.txt", "text"u8.ToArray())));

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
                await Assert.That(FileCheck.IsOpen(package.FileName)).IsTrue();
            }

            await Do(texture.Dispose);
            await package.DisposalCompleted.WaitAsync(Timeout);

            await Assert.That(FileCheck.IsOpen(package.FileName)).IsFalse();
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
            await Assert.That(FileCheck.IsOpen(outer.FileName)).IsFalse();
        }

        [Test]
        public async Task FoundFileKeepsOnlyThePackageOpenThatHasIt()
        {
            var mountedPath = Path.Combine(Folder, "mounted.vpk");
            await File.WriteAllBytesAsync(mountedPath, TestPackage.Create("b.txt", "mounted"u8.ToArray()));
            var package = await OpenPackage();
            package.AddPackageToSearch(mountedPath);
            var inner = await OpenInnerPackage(package);
            var model = await Open("model.vmdl_c", inner);

            var own = await UiThread.Queue.Run(() => VrfGuiContext.Create(model.FindFileWithContext("a.txt")!));
            var mounted = await UiThread.Queue.Run(() => VrfGuiContext.Create(model.FindFileWithContext("b.txt")!));
            await Assert.That(own.ParentGuiContext).IsSameReferenceAs(inner);
            await Assert.That(mounted.ParentGuiContext!.FileName).IsEqualTo(mountedPath);
            await Assert.That(mounted.ParentGuiContext.ParentGuiContext).IsSameReferenceAs(package);

            await Do(model.Dispose);
            await Do(inner.Dispose);
            await Do(own.Dispose);
            await inner.DisposalCompleted.WaitAsync(Timeout);
            await Do(package.Dispose);
            await WaitForEarlyClosing();

            await using (var stream = mounted.OpenFile())
            {
                using var reader = new StreamReader(stream);
                await Assert.That(await reader.ReadToEndAsync()).IsEqualTo("mounted");
            }

            await Do(mounted.Dispose);
            await package.DisposalCompleted.WaitAsync(Timeout);
            await Assert.That(FileCheck.IsOpen(mountedPath)).IsFalse();
        }

        [Test]
        [Arguments(@"\\server\share\a.vmdl_c")]
        [Arguments("//server/share/a.vmdl_c")]
        [Arguments(@"\\?\UNC\server\share\a.vmdl_c")]
        [Arguments(@"\??\UNC\server\share\a.vmdl_c")]
        public async Task PathOnTheNetworkIsRefused(string path)
        {
            var context = await Open(Path.Combine(Folder, "model.vmdl_c"));
            var first = Log.Count;
            var found = context.FindFileWithContext(path);
            await Do(context.Dispose);

            await Assert.That(found).IsNull();

            // Any other missing file has no such line
            await Assert.That(Log.ReadFrom(first).Any(line => line.Message.Contains($"\"{path}\"", StringComparison.Ordinal))).IsTrue();
        }

        [Test]
        [NotInParallel(nameof(Settings))]
        public async Task BadSearchPathLeavesTheOthersAndAllPackagesClose()
        {
            // Ends the search for the game in this folder
            await File.WriteAllTextAsync(Path.Combine(Folder, "gameinfo.gi"), "\"GameInfo\" { }");

            var missing = Path.Combine(Folder, "missing.vpk");
            var damaged = Path.Combine(Folder, "damaged.vpk");
            var good = Path.Combine(Folder, "good.vpk");
            var loose = Path.Combine(Folder, "loose");
            await File.WriteAllTextAsync(damaged, "no package");
            await File.WriteAllBytesAsync(good, TestPackage.Create("a.txt", "in the package"u8.ToArray()));
            Directory.CreateDirectory(loose);
            await File.WriteAllTextAsync(Path.Combine(loose, "a.txt"), "in the folder");
            await File.WriteAllTextAsync(Path.Combine(loose, "b.txt"), "in the folder");

            var context = await Open(Path.Combine(Folder, "model.vmdl_c"));
            var child = await Open("material.vmat_c", context);
            Settings.Change(config => config with { GameSearchPaths = [Path.Combine(Folder, "gone"), loose, missing, damaged, good] });

            try
            {
                context.MountGameAndSearchPaths(CancellationToken.None);
            }
            finally
            {
                Settings.Change(static config => config with { GameSearchPaths = [] });
            }

            await Assert.That(child.FindFile("a.txt").Package?.FilePath).IsEqualTo(good);
            await Assert.That(child.FindFile("b.txt").PathOnDisk).IsEqualTo(Path.Combine(loose, "b.txt"));

            await Do(context.Dispose);
            await WaitForEarlyClosing();
            await Assert.That(FileCheck.IsOpen(good)).IsTrue();

            await Do(child.Dispose);
            await context.DisposalCompleted.WaitAsync(Timeout);
            await Assert.That(FileCheck.IsOpen(good)).IsFalse();
            await Assert.That(FileCheck.IsOpen(damaged)).IsFalse();
        }

        [Test]
        public async Task DamagedPackagesOfAGameLeaveTheOthers()
        {
            var mod = Directory.CreateDirectory(Path.Combine(Folder, "mod")).FullName;
            var addon = Directory.CreateDirectory(Path.Combine(Folder, "mod_addons", "mine")).FullName;
            var dependency = Directory.CreateDirectory(Path.Combine(Folder, "mod_addons", "other")).FullName;
            var damaged = Path.Combine(mod, "pak01_dir.vpk");
            var damagedDependency = Path.Combine(dependency, "pak01_dir.vpk");
            await File.WriteAllTextAsync(Path.Combine(mod, "gameinfo.gi"), "\"GameInfo\" { \"FileSystem\" { \"AllowAddonDependencies\" \"1\" \"SearchPaths\" { \"Game\" \"mod\" \"AddonRoot\" \"mod_addons\" } } }");
            await File.WriteAllTextAsync(Path.Combine(addon, "addoninfo.txt"), "\"AddonInfo\" { \"Dependencies\" { \"0\" \"other\" } }");
            await File.WriteAllTextAsync(damaged, "no package");
            await File.WriteAllTextAsync(damagedDependency, "no package");
            await File.WriteAllBytesAsync(Path.Combine(mod, "pak02_dir.vpk"), TestPackage.Create("a.txt", "in the package"u8.ToArray()));

            var context = await Open(Path.Combine(addon, "model.vmdl_c"));
            context.MountGameAndSearchPaths(CancellationToken.None);
            var found = context.FindFile("a.txt").PackageEntry;
            await Do(context.Dispose);
            await context.DisposalCompleted.WaitAsync(Timeout);

            await Assert.That(found).IsNotNull();
            await Assert.That(FileCheck.IsOpen(damaged)).IsFalse();
            await Assert.That(FileCheck.IsOpen(damagedDependency)).IsFalse();
        }

        [Test]
        public async Task DamagedShaderPackageLeavesTheOneBeside()
        {
            await File.WriteAllTextAsync(Path.Combine(Folder, "shaders_vulkan_dir.vpk"), "no package");
            await File.WriteAllBytesAsync(Path.Combine(Folder, "shaders_pc_dir.vpk"), TestPackage.Create("a.txt", "in the package"u8.ToArray()));

            var context = await Open("model.vmdl_c");
            context.AddDiskPathToSearch(Folder);
            context.LoadShader("any.vfx");
            var found = context.FindFile("a.txt").PackageEntry;
            await Do(context.Dispose);
            await context.DisposalCompleted.WaitAsync(Timeout);

            await Assert.That(found).IsNotNull();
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
            await Assert.That(FileCheck.IsOpen(mountedPath)).IsFalse();
            await Assert.That(FileCheck.IsOpen(outer.FileName)).IsFalse();
        }
    }
}
