using System.IO;
using System.Runtime.Versioning;
using System.Threading.Tasks;
using Microsoft.Win32;
using TUnit.Core.Enums;
using ValveResourceFormat.App.Configuration;
using ValveResourceFormat.App.Platform;

namespace Tests.Viewer
{
    /// <summary>Tests of installing and uninstalling the app in a temporary folder, with text files as executables.</summary>
    [RunOn(OS.Windows)]
    [SupportedOSPlatform("windows10.0.19041")]
    public sealed class AppInstallerTest : IDisposable
    {
        /// <summary>Keys of other programs, in the form of <see cref="TestRegistry.Describe"/>.</summary>
        private const string OtherKeys = """
            Software\Classes\.vpk\OpenWithProgids\Other.Program None
            Software\Classes\.zip\ String Archive
            """;

        private readonly string Folder = Directory.CreateTempSubdirectory(nameof(AppInstallerTest)).FullName;
        private readonly RegistryKey UserKey;
        private readonly InstallPlaces Places;

        /// <summary>Number of calls of <see cref="InstallPlaces.NotifyShell"/>.</summary>
        private int NotifiedCount;

        private string InstallFolder => Places.InstallFolder;

        private string InstalledPath => Path.Join(InstallFolder, "Source2Viewer.exe");

        private string ShortcutPath => Path.Join(Places.ShortcutFolder, "Source 2 Viewer.lnk");

        private string PortablePath => Path.Join(Folder, "downloads", "viewer (1).exe");

        public AppInstallerTest()
        {
            UserKey = TestRegistry.Create(Path.Join(Folder, "registry"));

            Places = new InstallPlaces
            {
                UserKey = UserKey,
                InstallFolder = Path.Join(Folder, "installed"),
                ShortcutFolder = Path.Join(Folder, "programs"),
                TemporaryFolder = Path.Join(Folder, "temporary"),
                NotifyShell = () => NotifiedCount++,
            };

            Directory.CreateDirectory(Places.ShortcutFolder);
            Directory.CreateDirectory(Places.TemporaryFolder);
            Directory.CreateDirectory(Path.GetDirectoryName(PortablePath)!);
            Write(PortablePath, new string('n', 5000));

            SetValue(@"Software\Classes\.vpk\OpenWithProgids", "Other.Program", Array.Empty<byte>(), RegistryValueKind.None);
            SetValue(@"Software\Classes\.zip", "", "Archive");
        }

        public void Dispose()
        {
            UserKey.Dispose();
            Directory.Delete(Folder, recursive: true);
        }

        private static void Write(string path, string text) => File.WriteAllText(path, text);

        private static string Read(string path) => File.ReadAllText(path);

        private void SetValue(string path, string name, object value, RegistryValueKind kind = RegistryValueKind.String)
        {
            using var key = UserKey.CreateSubKey(path);
            key.SetValue(name, value, kind);
        }

        /// <summary>Writes the files and keys of an earlier install.</summary>
        private void WriteOlderInstall()
        {
            Directory.CreateDirectory(InstallFolder);
            Write(InstalledPath, "old build");
            Write(Path.Join(InstallFolder, "settings.vdf"), "settings");
            Write(Path.Join(InstallFolder, "vpk.ico"), "old icon");
            Write(ShortcutPath, "old shortcut");

            SetValue(@"Software\Classes\.vpk\OpenWithProgids", "VRF.Source2Viewer.vpk", Array.Empty<byte>(), RegistryValueKind.None);
            SetValue(@"Software\Classes\VRF.Source2Viewer.vpk", "", "Valve Pak File");
            SetValue(@"Software\Classes\VRF.Source2Viewer.vpk\shell\open\command", "", @"""C:\old.exe"" ""%1""");
            SetValue(@"Software\Classes\VRF.Source2Viewer.vpk\DefaultIcon", "", @"C:\old.ico");
            SetValue(@"Software\Classes\vpk", "", "URL:Valve Pak protocol");
            SetValue(@"Software\Classes\vpk", "URL Protocol", "");
            SetValue(@"Software\Classes\vpk\shell\open\command", "", @"""C:\old.exe"" ""%1""");
            SetValue(@"Software\Microsoft\Windows\CurrentVersion\Uninstall\Source2Viewer", "DisplayName", "Source 2 Viewer");
            SetValue(@"Software\Microsoft\Windows\CurrentVersion\Uninstall\Source2Viewer", "DisplayVersion", "1.2.3");
            SetValue(@"Software\Microsoft\Windows\CurrentVersion\Uninstall\Source2Viewer", "EstimatedSize", 1, RegistryValueKind.DWord);
        }

        /// <summary>Reads the command that opens files or links, or null for none.</summary>
        /// <param name="type">Name of the key below <c>Software\Classes</c>.</param>
        private string? ReadCommand(string type)
        {
            using var key = UserKey.OpenSubKey($@"Software\Classes\{type}\shell\open\command");
            return key?.GetValue(null) as string;
        }

        private string? ReadUninstallCommand()
        {
            using var key = UserKey.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Uninstall\Source2Viewer");
            return key?.GetValue("UninstallString") as string;
        }

        private async Task AssertOpensFilesAndLinks(string exePath)
        {
            await Assert.That(ReadCommand("VRF.Source2Viewer.vpk")).IsEqualTo($"\"{exePath}\" \"%1\"");
            await Assert.That(ReadCommand("vpk")).IsEqualTo($"\"{exePath}\" \"%1\"");
        }

        [Test]
        [Arguments(false)]
        [Arguments(true)]
        public async Task UninstallRemovesWhatAnInstallHasAddedOrTakenOver(bool replacesOlderInstall)
        {
            if (replacesOlderInstall)
            {
                WriteOlderInstall();
            }

            var startedPath = new AppInstaller(Places, PortablePath).Install();

            await Assert.That(startedPath).IsEqualTo(InstalledPath);
            await AssertOpensFilesAndLinks(InstalledPath);
            await Assert.That(ReadUninstallCommand()).IsEqualTo($"\"{InstalledPath}\" --uninstall");
            await Assert.That(UninstallEntry.ReadVersion(UserKey)).IsEqualTo(AppInfo.Version.ToString());
            await Assert.That(new FileInfo(InstalledPath).Length).IsEqualTo(5000);
            await Assert.That(File.Exists(InstalledPath + ".old")).IsEqualTo(replacesOlderInstall);
            await Assert.That(Read(ShortcutPath)).IsNotEqualTo("old shortcut");

            // An install keeps an existing icon
            var hasOldIcon = Read(Path.Join(InstallFolder, "vpk.ico")) == "old icon";
            await Assert.That(hasOldIcon).IsEqualTo(replacesOlderInstall);

            var hasUninstalled = new AppInstaller(Places, InstalledPath).Uninstall(isAppRunning: false);

            await Assert.That(hasUninstalled).IsTrue();
            await Assert.That(TestRegistry.Describe(UserKey)).IsEqualTo($"{OtherKeys}\nSoftware\\Microsoft\\Windows\\CurrentVersion\\Uninstall");
            await Assert.That(Directory.Exists(InstallFolder) || File.Exists(ShortcutPath)).IsFalse();
            await Assert.That(Directory.GetFiles(Places.TemporaryFolder).Length).IsEqualTo(1);
            await Assert.That(File.Exists(PortablePath)).IsTrue();
            await Assert.That(NotifiedCount).IsEqualTo(2);
        }

        [Test]
        public async Task BuildThatCannotBeCopiedRegistersItself()
        {
            Write(Path.ChangeExtension(PortablePath, ".dll"), "");
            var startedPath = new AppInstaller(Places, PortablePath).Install();

            await Assert.That(startedPath).IsNull();
            await AssertOpensFilesAndLinks(PortablePath);
            await Assert.That(UninstallEntry.ReadVersion(UserKey)).IsNull();
            await Assert.That(string.Join(' ', Directory.GetFiles(InstallFolder))).IsEqualTo(Path.Join(InstallFolder, "vpk.ico"));
            await Assert.That(File.Exists(ShortcutPath)).IsFalse();
        }

        [Test]
        public async Task InstalledCopyRegistersItselfWithoutAShortcut()
        {
            WriteOlderInstall();
            File.Delete(ShortcutPath);

            // Windows ignores the case of a path
            var startedPath = new AppInstaller(Places, InstalledPath.ToUpperInvariant()).Install();

            await Assert.That(startedPath).IsNull();
            await AssertOpensFilesAndLinks(InstalledPath.ToUpperInvariant());
            await Assert.That(UninstallEntry.ReadVersion(UserKey)).IsEqualTo(AppInfo.Version.ToString());
            await Assert.That(File.Exists(ShortcutPath)).IsFalse();
        }

        [Test]
        public async Task OtherCopyOnlyRemovesTheAssociations()
        {
            new AppInstaller(Places, PortablePath).Install();
            var hasUninstalled = new AppInstaller(Places, PortablePath).Uninstall(isAppRunning: true);

            await Assert.That(hasUninstalled).IsTrue();
            await Assert.That(ReadCommand("VRF.Source2Viewer.vpk") ?? ReadCommand("vpk")).IsNull();
            await Assert.That(UninstallEntry.ReadVersion(UserKey)).IsEqualTo(AppInfo.Version.ToString());
            await Assert.That(File.Exists(InstalledPath) && File.Exists(ShortcutPath)).IsTrue();
        }

        [Test]
        public async Task RunningAppKeepsEverythingInstalled()
        {
            new AppInstaller(Places, PortablePath).Install();
            var keys = TestRegistry.Describe(UserKey);
            var hasUninstalled = new AppInstaller(Places, InstalledPath).Uninstall(isAppRunning: true);

            await Assert.That(hasUninstalled).IsFalse();
            await Assert.That(TestRegistry.Describe(UserKey)).IsEqualTo(keys);
            await Assert.That(File.Exists(InstalledPath) && File.Exists(ShortcutPath)).IsTrue();
        }

        [Test]
        public async Task FileInUseKeepsOnlyTheFolder()
        {
            new AppInstaller(Places, PortablePath).Install();
            var usedPath = Path.Join(InstallFolder, "settings.vdf");

            using (File.Create(usedPath))
            {
                await Assert.That(() => new AppInstaller(Places, InstalledPath).Uninstall(isAppRunning: false)).Throws<IOException>();
            }

            await Assert.That(File.Exists(usedPath)).IsTrue();
            await Assert.That(File.Exists(InstalledPath) || File.Exists(ShortcutPath)).IsFalse();
            await Assert.That(UninstallEntry.ReadVersion(UserKey)).IsNull();
        }
    }
}
