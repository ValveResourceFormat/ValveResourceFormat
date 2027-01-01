using System.Drawing;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using ValveResourceFormat.App.Configuration;
using ValveResourceFormat.App.Main;
using ValveResourceFormat.UI.Core;

namespace Tests.Viewer
{
    /// <summary>Tests of the install buttons, with an install that changes nothing.</summary>
    [NotInParallel([nameof(Settings), nameof(Automation)])]
    public sealed class AppInstallationTest : IDisposable
    {
        private readonly TestApp TestApp = new(new TestPlatform(), new Size(1280, 1200));

        /// <summary>Event that lets the install go on.</summary>
        private readonly ManualResetEventSlim CanEnd = new();

        private string? InstalledVersion;

        private Application App => TestApp.App;

        public void Dispose()
        {
            CanEnd.Dispose();
            TestApp.Dispose();
        }

        /// <summary>Waits for <see cref="CanEnd"/>, and then ends as the test asks.</summary>
        private string? Install(string result)
        {
            CanEnd.Wait();

            if (result == "error")
            {
                throw new InvalidOperationException("No space left");
            }

            if (result == "registered")
            {
                return null;
            }

            InstalledVersion = "1.2.3";
            return "installed.exe";
        }

        private void ShowSettings(string result)
        {
            App.Installation = new AppInstallation(App, () => Install(result), () => InstalledVersion);
            TestApp.ShowMainPage();

            // Opens the settings at the updates, where the button is
            TestApp.Click("Version");
            TestApp.RunFrames();
        }

        private bool IsDisabled(string button) => !TestApp.FindEntry(button, Role.Button).IsEnabled;

        private void WaitForInstall()
        {
            CanEnd.Set();
            TestApp.RunUntil(() => App.SavingJobs.IsIdle && App.Jobs.IsIdle || App.Closing.IsClosed || TestApp.Content.TopDialog != null);
            TestApp.RunFrames();
        }

        [Test]
        [Arguments("copied", null)]
        [Arguments("registered", "File association registered")]
        [Arguments("error", "An error occurred")]
        public async Task InstallEndsWithARestartOrAMessage(string result, string? message)
        {
            ShowSettings(result);
            TestApp.Click("Install app");
            TestApp.RunFrames();
            var isDisabledMeanwhile = IsDisabled("Install app");
            WaitForInstall();

            var hasRestarted = App.Closing.RestartPath == "installed.exe";
            await Assert.That(isDisabledMeanwhile).IsTrue();
            await Assert.That(hasRestarted).IsEqualTo(message == null);

            if (message != null)
            {
                var names = TestApp.Content.Describe().Select(static entry => entry.Name);
                await Assert.That(names).Contains(message);
                await Assert.That(IsDisabled("Install app")).IsFalse();
            }
        }

        [Test]
        public async Task CanceledRestartNamesTheInstalledVersion()
        {
            ShowSettings("copied");

            var tab = TestApp.CreateTab("Unsaved", static (tab, _) => Task.FromResult<View>(new TestView(tab)
            {
                Confirming = static _ => Task.FromResult(false),
            }));

            TestApp.Post(() => App.ActiveTabs.Add(tab));
            TestApp.Load(tab);
            TestApp.Run(App.Installation!.Start);
            WaitForInstall();
            TestApp.RunUntil(() => App.Installation.ButtonText != "Install app");

            await Assert.That(App.Installation.ButtonText).IsEqualTo("Replace installed version (1.2.3)");
            await Assert.That(App.Closing.IsClosing).IsFalse();
        }

        [Test]
        public async Task OpenDialogKeepsTheAppOpen()
        {
            ShowSettings("copied");
            TestApp.Run(App.Installation!.Start);
            TestApp.OpenDialog();
            TestApp.RunUntil(() => TestApp.Content.TopDialog != null);
            CanEnd.Set();
            TestApp.RunUntil(() => App.Installation.ButtonText != "Install app");

            await Assert.That(App.Installation.ButtonText).IsEqualTo("Replace installed version (1.2.3)");
            await Assert.That(App.Closing.IsClosing).IsFalse();
            await Assert.That(TestApp.Content.TopDialog).IsNotNull();
        }

        [Test]
        public async Task ClosingDuringTheInstallStartsNothing()
        {
            ShowSettings("copied");
            TestApp.Run(App.Installation!.Start);
            TestApp.Run(App.Closing.RequestClose);
            TestApp.RunFrames();
            CanEnd.Set();
            TestApp.RunUntil(() => App.Closing.IsClosed);

            await Assert.That(App.Closing.RestartPath).IsNull();
        }
    }
}
