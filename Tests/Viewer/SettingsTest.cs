using System.Drawing;
using System.IO;
using System.Linq;
using System.Runtime.Versioning;
using System.Threading.Tasks;
using TUnit.Core.Enums;
using ValveResourceFormat.App.Configuration;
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
            Settings.Change(static _ => new AppConfig());
        }

        [Test]
        [NotInParallel([nameof(Settings), nameof(Log)])]
        [Arguments("", false)]
        [Arguments("0", false)]
        [Arguments("17", true)]
        [Arguments("18", false)]
        [Arguments("19", true)]
        public async Task VersionOfTheFileIsReplacedInMemory(string version, bool isLogged)
        {
            var content = "\"ValveResourceFormat\" { \"TextViewerFontSize\" \"12\" ";
            content += version.Length > 0 ? $"\"_VERSION_DO_NOT_MODIFY\" \"{version}\" }}" : "}";
            WriteSettings(content);
            var first = Log.Count;

            Settings.Load();

            await Assert.That(Settings.IsFirstStart).IsFalse();
            await Assert.That(Settings.Config.TextViewerFontSize).IsEqualTo(12);
            await Assert.That(Settings.Config._VERSION_DO_NOT_MODIFY).IsEqualTo(18);
            await Assert.That(GetLines(first).Length > 0).IsEqualTo(isLogged);
            await AssertOnlyFileIs(content);
        }

        [Test]
        [NotInParallel([nameof(Settings), nameof(Log)])]
        [Arguments("")]
        [Arguments("\0\0\0\0")]
        [Arguments("\"ValveResourceFormat\" { \"TextViewerFontSize\" \"12\"")]
        [Arguments("\"ValveResourceFormat\" { \"TextViewerFontSize\" \"12\" \"Them")]
        [Arguments("\"ValveResourceFormat\" { \"TextViewerFontSize\" \"12\" \"Theme\" \"abc\" }")]
        [Arguments("\"ValveResourceFormat\" { \"TextViewerFontSize\" \"12\" \"Theme\" \"\" }")]
        [Arguments("\"ValveResourceFormat\" { \"TextViewerFontSize\" \"12\" \"OpenDirectory\" \"a\\\"b\" }")]
        public async Task DamagedFileIsRenamedAndReplaced(string content)
        {
            WriteSettings(content);
            var first = Log.Count;

            Settings.Load();

            var renamed = Directory.GetFiles(Folder, "settings.corrupted-*.txt").Single();

            await Assert.That(Settings.IsFirstStart).IsTrue();
            await Assert.That(Settings.Config.TextViewerFontSize).IsEqualTo(10);
            await Assert.That(Settings.Config._VERSION_DO_NOT_MODIFY).IsEqualTo(18);
            await Assert.That(GetLines(first)).Contains(SettingsPath);
            await Assert.That(GetLines(first)).Contains(Path.GetFileName(renamed));
            await Assert.That(await File.ReadAllTextAsync(renamed)).IsEqualTo(content);
            await Assert.That(ReadSettings().TextViewerFontSize).IsEqualTo(10);
        }

        [Test]
        [NotInParallel([nameof(Settings), nameof(Log)])]
        public async Task FileThatCannotBeReadAtTheStartIsNeverSaved()
        {
            const string Content = "\"ValveResourceFormat\" { \"TextViewerFontSize\" \"12\" }";
            WriteSettings(Content);
            var first = Log.Count;

            using (File.Open(SettingsPath, FileMode.Open, FileAccess.Read, FileShare.None))
            {
                Settings.Load();
            }

            using var app = CreateSavingApp();
            Settings.Change(static config => config with { Theme = AppTheme.Light });
            Save(app);

            await Assert.That(Settings.IsFirstStart).IsFalse();
            await Assert.That(Settings.Config.TextViewerFontSize).IsEqualTo(10);
            await Assert.That(GetLines(first)).Contains(SettingsPath);
            await AssertOnlyFileIs(Content);
        }

        [Test]
        [NotInParallel([nameof(Settings), nameof(Log), nameof(Automation)])]
        public async Task NextSaveTriesFailedChangesAgain()
        {
            const string Content = "\"ValveResourceFormat\" { \"TextViewerFontSize\" \"12\" }";
            WriteSettings(Content);
            Settings.Load();
            using var app = CreateSavingApp();

            // The new file can't replace a folder
            File.Delete(SettingsPath);
            Directory.CreateDirectory(SettingsPath);
            Settings.Change(static config => config with { Theme = AppTheme.Light });
            Save(app);
            var files = Directory.GetFileSystemEntries(Folder);
            Directory.Delete(SettingsPath);
            WriteSettings(Content);

            Settings.Change(static config => config with { Volume = 0.25f });
            Save(app);
            var saved = ReadSettings();

            await Assert.That(files.Single()).IsEqualTo(SettingsPath);
            await Assert.That(saved.Theme).IsEqualTo(AppTheme.Light);
            await Assert.That(saved.Volume).IsEqualTo(0.25f);
            await Assert.That(saved.TextViewerFontSize).IsEqualTo(12);
        }

        [Test]
        [NotInParallel([nameof(Settings), nameof(Log), nameof(Automation)])]
        [Arguments(false, "y other")]
        [Arguments(true, "")]
        public async Task ListsOfAnotherAppAreKeptUnlessAllRecentFilesAreCleared(bool clearsRecentFiles, string expectedRecentFiles)
        {
            WriteSettings("""
                "ValveResourceFormat"
                {
                    "GameSearchPaths" { "0" "a" "1" "b" }
                    "BookmarkedFiles" { "0" "a" "1" "b" }
                    "RecentFiles" { "0" "x" "1" "y" }
                }
                """);
            Settings.Load();
            using var app = CreateSavingApp();

            Settings.Save(SettingsPath, Settings.Config, [static config => config with
            {
                GameSearchPaths = [.. config.GameSearchPaths, "c", "other"],
                BookmarkedFiles = [.. config.BookmarkedFiles, "c", "other"],
                RecentFiles = [.. config.RecentFiles, "other"],
            }]);
            Settings.RemoveSearchPath("a");
            Settings.AddSearchPath("c");
            Settings.AddSearchPath("d");
            Settings.RemoveBookmark("a");
            Settings.AddBookmarks("c", "d");
            Settings.RemoveRecentFile("x");

            if (clearsRecentFiles)
            {
                Settings.ClearRecentFiles();
            }

            Save(app);

            var saved = ReadSettings();
            await Assert.That(string.Join(' ', saved.GameSearchPaths)).IsEqualTo("b c other d");
            await Assert.That(string.Join(' ', saved.BookmarkedFiles)).IsEqualTo("b c other d");
            await Assert.That(string.Join(' ', saved.RecentFiles)).IsEqualTo(expectedRecentFiles);
        }

        [Test]
        [NotInParallel([nameof(Settings), nameof(Log), nameof(Automation)])]
        public async Task SavedCamerasAreMergedWithThoseOfAnotherApp()
        {
            WriteSettings("""
                "ValveResourceFormat" { "SavedCameras" {
                    "a" { "0" "1" "1" "2" "2" "3" "3" "0" "4" "0" }
                    "Camera at 1 -2 3" { "0" "1" "1" "-2" "2" "3" "3" "0" "4" "0" }
                } }
                """);
            Settings.Load();
            using var app = CreateSavingApp();

            Settings.Save(SettingsPath, Settings.Config, [static config => config with
            {
                SavedCameras = new Dictionary<string, IReadOnlyList<float>>(config.SavedCameras) { ["other"] = [0, 0, 0, 0, 0] },
            }]);
            Settings.RemoveCamera("a");
            Settings.AddCamera([1.2f, -2.4f, 2.6f, 0, 0]);
            Settings.AddCamera([1.3f, -2.3f, 2.7f, 0.5f, -1.5f]);
            var shown = string.Join('|', Settings.Config.SavedCameras.Keys);
            Save(app);

            var saved = ReadSettings().SavedCameras;
            await Assert.That(shown).IsEqualTo("Camera at 1 -2 3|Camera at 1 -2 3 (#1)|Camera at 1 -2 3 (#2)");
            await Assert.That(string.Join('|', saved.Keys)).IsEqualTo("Camera at 1 -2 3|other|Camera at 1 -2 3 (#1)|Camera at 1 -2 3 (#2)");
            await Assert.That(saved["Camera at 1 -2 3 (#2)"].SequenceEqual([1.3f, -2.3f, 2.7f, 0.5f, -1.5f])).IsTrue();
        }

        [Test]
        [NotInParallel([nameof(Settings), nameof(Log), nameof(Automation)])]
        public async Task SettingChangedDuringASaveIsSavedWithTheNextOne()
        {
            Settings.Load();
            using var app = CreateSavingApp();
            Settings.Volume.Set(0.25f);
            Settings.TrackRecentFile("before");
            Settings.ClearRecentFiles();

            app.Run(() => app.App.SavingJobs.Start("Save", job =>
            {
                var saving = Settings.SaveAsync(job);
                Settings.Volume.Set(0.75f);
                Settings.TrackRecentFile("meanwhile");
                Settings.ClearRecentFiles();
                return saving;
            }));
            app.RunUntil(() => app.App.SavingJobs.IsIdle);
            var first = ReadSettings().Volume;

            Save(app);

            await Assert.That(first).IsEqualTo(0.25f);
            await Assert.That(ReadSettings().Volume).IsEqualTo(0.75f);
            await Assert.That(ReadSettings().RecentFiles).IsEmpty();
        }

        [Test]
        [NotInParallel([nameof(Settings), nameof(Log)])]
        public async Task AppsThatSaveAtTheSameTimeLoseNothing()
        {
            const int Saves = 20;
            WriteSettings("\"ValveResourceFormat\" { \"BookmarkedFiles\" { \"0\" \"kept\" \"1\" \"removed\" } \"RecentFiles\" { \"0\" \"removed\" } }");

            // Both apps have read the file before the first save
            var config = ReadSettings();

            await Task.WhenAll(
                Task.Run(() =>
                {
                    Settings.Save(SettingsPath, config, [static config => config with
                    {
                        Theme = AppTheme.Light,
                        BookmarkedFiles = [.. config.BookmarkedFiles.Where(static file => file != "removed")],
                        RecentFiles = [.. config.RecentFiles.Where(static file => file != "removed")],
                    }]);
                    SaveBookmarks("a");
                }),
                Task.Run(() =>
                {
                    Settings.Save(SettingsPath, config, [static config => config with { Volume = 0.25f }]);
                    SaveBookmarks("b");
                }));

            void SaveBookmarks(string prefix)
            {
                for (var i = 0; i < Saves; i++)
                {
                    var file = $"{prefix}{i}";
                    Settings.Save(SettingsPath, config, [config => config with { BookmarkedFiles = [.. config.BookmarkedFiles, file] }]);
                }
            }

            var saved = ReadSettings();

            string GetBookmarks(string prefix) => string.Join(' ', saved.BookmarkedFiles.Where(file => file.StartsWith(prefix, StringComparison.Ordinal)));

            await Assert.That(saved.Theme).IsEqualTo(AppTheme.Light);
            await Assert.That(saved.Volume).IsEqualTo(0.25f);
            await Assert.That(saved.RecentFiles).IsEmpty();
            await Assert.That(saved.BookmarkedFiles[0]).IsEqualTo("kept");
            await Assert.That(saved.BookmarkedFiles.Count).IsEqualTo(1 + Saves * 2);
            await Assert.That(GetBookmarks("a")).IsEqualTo(string.Join(' ', Enumerable.Range(0, Saves).Select(static i => $"a{i}")));
            await Assert.That(GetBookmarks("b")).IsEqualTo(string.Join(' ', Enumerable.Range(0, Saves).Select(static i => $"b{i}")));
        }

        [Test]
        [NotInParallel([nameof(Settings), nameof(Log)])]
        [Arguments(null, 0.25f, 1)]
        [Arguments("damaged", 0.25f, 1)]
        [Arguments("\"ValveResourceFormat\" { \"Theme\" \"2\" \"_VERSION_DO_NOT_MODIFY\" \"19\" }", 0.5f, 2)]
        public async Task SaveWritesAllSettingsOnlyWithoutAValidFile(string? content, float expectedVolume, int expectedTheme)
        {
            Directory.CreateDirectory(Folder);

            if (content != null)
            {
                WriteSettings(content);
            }

            var config = new AppConfig { Theme = AppTheme.Light, Volume = 0.25f, FieldOfView = 100, _VERSION_DO_NOT_MODIFY = 18 };
            Settings.Save(SettingsPath, config, [static config => config with { FieldOfView = 100 }]);
            var saved = ReadSettings();

            await Assert.That(saved.Volume).IsEqualTo(expectedVolume);
            await Assert.That((int)saved.Theme).IsEqualTo(expectedTheme);
            await Assert.That(saved.FieldOfView).IsEqualTo(100);
            await Assert.That(saved._VERSION_DO_NOT_MODIFY).IsEqualTo(18);

            var renamed = Directory.GetFiles(Folder, "settings.corrupted-*.txt").Select(File.ReadAllText);
            await Assert.That(renamed.SingleOrDefault()).IsEqualTo(content == "damaged" ? content : null);
        }

        [Test]
        [NotInParallel([nameof(Settings), nameof(Log)])]
        public async Task OpenedFileMovesToTheEndOfTheLast20()
        {
            Settings.Load();

            for (var i = 0; i < 21; i++)
            {
                Settings.TrackRecentFile($"{i}");
            }

            Settings.TrackRecentFile("5");
            Settings.TrackRecentFile("C:/A");
            Settings.TrackRecentFile("c:/a");

            await Assert.That(string.Join(' ', Settings.Config.RecentFiles)).IsEqualTo("3 4 6 7 8 9 10 11 12 13 14 15 16 17 18 19 20 5 C:/A c:/a");
        }

        [Test]
        [RunOn(OS.Windows)]
        [SupportedOSPlatform("windows10.0.19041")]
        [NotInParallel([nameof(Settings), nameof(Log)])]
        public async Task SettingsFolderKeepsTheAppFromInstalling()
        {
            await Assert.That(AppInstaller.TryCreateForUser("test the install")).IsNull();
            await Assert.That(await File.ReadAllTextAsync(Path.Combine(Folder, "skipped.log"))).IsEqualTo($"test the install{Environment.NewLine}");
        }

        private static TestApp CreateSavingApp() => new(new TestPlatform(), new Size(765, 464), writeSettings: Settings.SaveAsync);

        private static void Save(TestApp app)
        {
            app.Run(app.App.SaveSettings);
            app.RunUntil(() => app.App.SavingJobs.IsIdle);
        }

        private static AppConfig ReadSettings() => SettingsFile.Read(File.ReadAllText(SettingsPath));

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
        private static string GetLines(int first)
        {
            var lines = Log.ReadFrom(first).Where(static line => line.Component == nameof(Settings));
            return string.Join('\n', lines.Select(line => line.Message));
        }
    }
}
