using System.Drawing;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using ValveResourceFormat.App.Configuration;
using ValveResourceFormat.App.Shell;

namespace Tests.Viewer
{
    /// <summary>Tests of the tabs that open at the start.</summary>
    [NotInParallel([nameof(Settings), nameof(Automation)])]
    public sealed class FirstTabsTest : IDisposable
    {
        private readonly TestApp TestApp = new(new TestPlatform(), new Size(765, 464));

        public void Dispose()
        {
            Directory.Delete(TestSettingsFolder.Folder, recursive: true);
            Settings.Change(static _ => new AppConfig());
            TestApp.Dispose();
        }

        [Test]
        [Arguments(null, "", "[Welcome]")]
        [Arguments(null, "a.txt b.txt", "Welcome a.txt [b.txt]")]
        [Arguments("1", "", "[Explorer]")]
        [Arguments("1", "a.txt b.txt", "a.txt [b.txt]")]
        [Arguments("0", "", "")]
        public async Task WelcomePageOrFilesOrExplorerOpen(string? opensExplorer, string files, string expected)
        {
            if (opensExplorer != null)
            {
                Directory.CreateDirectory(TestSettingsFolder.Folder);
                await File.WriteAllTextAsync(Path.Combine(TestSettingsFolder.Folder, "settings.vdf"), $"\"ValveResourceFormat\" {{ \"OpenExplorerOnStart\" \"{opensExplorer}\" }}");
            }

            Settings.Load();

            var previous = SynchronizationContext.Current;
            SynchronizationContext.SetSynchronizationContext(TestApp.App.UiQueue);

            // The queue never runs, so no job begins to search for games
            new MainPage(TestApp.App, TestApp.App.Windows[0]).OpenFirstTabs(files.Split(' ', StringSplitOptions.RemoveEmptyEntries));
            SynchronizationContext.SetSynchronizationContext(previous);

            await Assert.That(TestApp.Titles).IsEqualTo(expected);
        }
    }
}
