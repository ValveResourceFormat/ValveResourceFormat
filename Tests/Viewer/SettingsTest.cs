using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Source2Viewer.Configuration;
using Source2Viewer.UI.Base;

namespace Tests.Viewer
{
    public class SettingsTest
    {
        private static string Folder => TestSettingsFolder.Folder;

        [After(HookType.Test)]
        public void DeleteFolder()
        {
            if (Directory.Exists(Folder))
            {
                Directory.Delete(Folder, recursive: true);
            }

            File.Delete(Folder);
        }

        [Test]
        [NotInParallel([nameof(Settings), nameof(Log)])]
        public async Task SkippedChangeIsWrittenDown()
        {
            var first = Log.Count;

            await Assert.That(Settings.SkipOutsideChange("copy a text")).IsTrue();
            await Assert.That(Settings.SkipOutsideChange("open a link")).IsTrue();

            await Assert.That(await File.ReadAllTextAsync(Path.Combine(Folder, "skipped.log"))).IsEqualTo($"copy a text{Environment.NewLine}open a link{Environment.NewLine}");
            await Assert.That(GetWarnings(first)).IsEqualTo("Skipped, S2V_SETTINGS_FOLDER is set: copy a text\nSkipped, S2V_SETTINGS_FOLDER is set: open a link");
        }

        [Test]
        [NotInParallel([nameof(Settings), nameof(Log)])]
        public async Task ChangeIsAlsoSkippedWithoutAFolder()
        {
            // A file with the same path prevents creating the folder
            await File.WriteAllTextAsync(Folder, string.Empty);
            var first = Log.Count;

            await Assert.That(Settings.SkipOutsideChange("copy a text")).IsTrue();

            await Assert.That(GetWarnings(first)).StartsWith("Skipped, S2V_SETTINGS_FOLDER is set: copy a text\nFailed to write skipped.log: ");
        }

        private static string GetWarnings(int first)
        {
            var warnings = Log.ReadFrom(first).Where(line => line.Category == Log.Category.WARN && line.Component == nameof(Settings));
            return string.Join('\n', warnings.Select(line => line.Message));
        }
    }
}
