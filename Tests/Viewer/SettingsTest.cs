using System.IO;
using System.Linq;
using System.Threading.Tasks;
using ValveResourceFormat.App.Configuration;
using ValveResourceFormat.IO;
using ValveResourceFormat.UI.Base;

namespace Tests.Viewer
{
    public class SettingsTest
    {
        private static string Folder => TestSettingsFolder.Folder;

        private static string SettingsPath => Path.Combine(Folder, "settings.vdf");

        [After(HookType.Test)]
        public void DeleteFolder()
        {
            if (Directory.Exists(Folder))
            {
                Directory.Delete(Folder, recursive: true);
            }

            File.Delete(Folder);
            typeof(Settings).GetProperty(nameof(Settings.Config))!.SetValue(null, new AppConfig());
        }

        [Test]
        [NotInParallel([nameof(Settings), nameof(Log)])]
        public async Task SkippedChangeIsWrittenDown()
        {
            var first = Log.Count;

            await Assert.That(Settings.SkipOutsideChange("copy a text")).IsTrue();
            await Assert.That(Settings.SkipOutsideChange("open a link")).IsTrue();

            await Assert.That(await File.ReadAllTextAsync(Path.Combine(Folder, "skipped.log"))).IsEqualTo($"copy a text{Environment.NewLine}open a link{Environment.NewLine}");
            await Assert.That(GetLines(first, Log.Category.WARN)).IsEqualTo("Skipped, S2V_SETTINGS_FOLDER is set: copy a text\nSkipped, S2V_SETTINGS_FOLDER is set: open a link");
        }

        [Test]
        [NotInParallel([nameof(Settings), nameof(Log)])]
        public async Task ChangeIsAlsoSkippedWithoutAFolder()
        {
            // A file with the same path prevents creating the folder
            await File.WriteAllTextAsync(Folder, string.Empty);
            var first = Log.Count;

            await Assert.That(Settings.SkipOutsideChange("copy a text")).IsTrue();

            await Assert.That(GetLines(first, Log.Category.WARN)).StartsWith("Skipped, S2V_SETTINGS_FOLDER is set: copy a text\nFailed to write skipped.log: ");
        }

        [Test]
        [NotInParallel([nameof(Settings), nameof(Log)])]
        public async Task LoadCreatesOnlyTheFolder()
        {
            var first = Log.Count;

            Settings.Load();

            await Assert.That(Directory.GetFileSystemEntries(Folder)).IsEmpty();
            await Assert.That(Settings.Config.TextViewerFontSize).IsEqualTo(10);
            await Assert.That(Settings.Config._VERSION_DO_NOT_MODIFY).IsEqualTo(18);
            await Assert.That(GetLines(first)).IsEmpty();
        }

        [Test]
        [NotInParallel([nameof(Settings), nameof(Log)])]
        [Arguments("")]
        [Arguments("C:/missing/folder")]
        public async Task OnlyAnEmptyOpenDirectoryBecomesTheOneOfSteam(string saved)
        {
            WriteSettings($"\"ValveResourceFormat\" {{ \"OpenDirectory\" \"{saved}\" }}");
            var steam = Path.Join(GameFolderLocator.SteamPath, "steamapps", "common");
            var expected = saved.Length == 0 && Directory.Exists(steam) ? steam : saved;

            Settings.Load();

            await Assert.That(Settings.Config.OpenDirectory).IsEqualTo(expected);
        }

        [Test]
        [NotInParallel([nameof(Settings), nameof(Log)])]
        public async Task LoadFailsWithoutAFolder()
        {
            await File.WriteAllTextAsync(Folder, string.Empty);

            await Assert.That(Settings.Load).Throws<IOException>();
        }

        [Test]
        [NotInParallel([nameof(Settings), nameof(Log)])]
        [Arguments("", "")]
        [Arguments("0", "")]
        [Arguments("17", "Settings version changed: 17 -> 18")]
        [Arguments("18", "")]
        [Arguments("19", "Settings version changed: 19 -> 18")]
        public async Task VersionOfTheFileIsReplacedInMemory(string version, string expectedLine)
        {
            var content = "\"ValveResourceFormat\" { \"TextViewerFontSize\" \"12\" ";
            content += version.Length > 0 ? $"\"_VERSION_DO_NOT_MODIFY\" \"{version}\" }}" : "}";
            WriteSettings(content);
            var first = Log.Count;

            Settings.Load();

            await Assert.That(Settings.Config.TextViewerFontSize).IsEqualTo(12);
            await Assert.That(Settings.Config._VERSION_DO_NOT_MODIFY).IsEqualTo(18);
            await Assert.That(GetLines(first)).IsEqualTo(expectedLine);
            await AssertOnlyFileIs(content);
        }

        [Test]
        [NotInParallel([nameof(Settings), nameof(Log)])]
        [Arguments("")]
        [Arguments("\0\0\0\0")]
        [Arguments("\"ValveResourceFormat\" { \"TextViewerFontSize\" \"12\"")]
        [Arguments("\"ValveResourceFormat\" { \"TextViewerFontSize\" \"12\" \"Them")]
        [Arguments("\"ValveResourceFormat\" \"12\"")]
        [Arguments("\"ValveResourceFormat\" { \"TextViewerFontSize\" \"12\" \"Theme\" \"abc\" }")]
        [Arguments("\"ValveResourceFormat\" { \"TextViewerFontSize\" \"12\" \"Theme\" \"\" }")]
        [Arguments("\"ValveResourceFormat\" { \"TextViewerFontSize\" \"12\" \"Theme\" \"99999999999\" }")]
        [Arguments("\"ValveResourceFormat\" { \"TextViewerFontSize\" \"12\" \"MaxTextureSize\" \"1,5\" }")]
        [Arguments("\"ValveResourceFormat\" { \"TextViewerFontSize\" \"12\" \"Volume\" \"loud\" }")]
        [Arguments("\"ValveResourceFormat\" { \"TextViewerFontSize\" \"12\" \"SmoothCameraEnabled\" \"yes\" }")]
        [Arguments("\"ValveResourceFormat\" { \"TextViewerFontSize\" \"12\" \"SmoothCameraEnabled\" \"1,5\" }")]
        [Arguments("\"ValveResourceFormat\" { \"TextViewerFontSize\" \"12\" \"OpenDirectory\" { } }")]
        [Arguments("\"ValveResourceFormat\" { \"TextViewerFontSize\" \"12\" \"RecentFiles\" \"a.vpk\" }")]
        [Arguments("\"ValveResourceFormat\" { \"TextViewerFontSize\" \"12\" \"RecentFiles\" { \"0\" \"a.vpk\" \"2\" \"b.vpk\" } }")]
        [Arguments("\"ValveResourceFormat\" { \"TextViewerFontSize\" \"12\" \"SavedCameras\" { \"a\" \"1\" } }")]
        [Arguments("\"ValveResourceFormat\" { \"TextViewerFontSize\" \"12\" \"Update\" { \"Channel\" \"abc\" } }")]
        [Arguments("\"ValveResourceFormat\" { \"TextViewerFontSize\" \"12\" \"OpenDirectory\" \"a\\\"b\" }")]
        public async Task DamagedFileIsLoggedAndLeftAlone(string content)
        {
            WriteSettings(content);
            var first = Log.Count;

            Settings.Load();

            await Assert.That(Settings.Config.TextViewerFontSize).IsEqualTo(10);
            await Assert.That(Settings.Config._VERSION_DO_NOT_MODIFY).IsEqualTo(18);
            await Assert.That(GetLines(first)).StartsWith($"Failed to parse '{SettingsPath}', is it corrupted?{Environment.NewLine}");
            await AssertOnlyFileIs(content);
        }

        [Test]
        [NotInParallel([nameof(Settings), nameof(Log)])]
        public async Task LockedFileIsLoggedAndLeftAlone()
        {
            const string Content = "\"ValveResourceFormat\" { \"TextViewerFontSize\" \"12\" }";
            WriteSettings(Content);
            var first = Log.Count;

            using (File.Open(SettingsPath, FileMode.Open, FileAccess.Read, FileShare.None))
            {
                Settings.Load();
            }

            await Assert.That(Settings.Config.TextViewerFontSize).IsEqualTo(10);
            await Assert.That(GetLines(first)).StartsWith($"Failed to read '{SettingsPath}', settings will not be saved.{Environment.NewLine}");
            await AssertOnlyFileIs(Content);
        }

        private static void WriteSettings(string content)
        {
            Directory.CreateDirectory(Folder);
            File.WriteAllText(SettingsPath, content);
        }

        private static async Task AssertOnlyFileIs(string content)
        {
            await Assert.That(string.Join('\n', Directory.GetFileSystemEntries(Folder))).IsEqualTo(SettingsPath);
            await Assert.That(await File.ReadAllTextAsync(SettingsPath)).IsEqualTo(content);
        }

        /// <summary>Gets the lines of <see cref="Settings"/> in the log from line <paramref name="first"/> on.</summary>
        private static string GetLines(int first, Log.Category? category = null)
        {
            var lines = Log.ReadFrom(first).Where(line => line.Component == nameof(Settings) && (category == null || line.Category == category));
            return string.Join('\n', lines.Select(line => line.Message));
        }
    }
}
