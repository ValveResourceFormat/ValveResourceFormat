using System.Drawing;
using System.IO;
using System.Threading.Tasks;
using ValveResourceFormat.App.Configuration;
using ValveResourceFormat.UI.Core;
using static SDL.SDL_Keycode;
using static SDL.SDL_Keymod;

namespace Tests.Viewer
{
    /// <summary>Tests of the tab with the settings in the main window.</summary>
    [NotInParallel([nameof(Settings), nameof(Automation)])]
    public sealed class SettingsViewTest : IDisposable
    {
        private readonly TestPlatform Platform = new();
        private readonly TestApp TestApp;

        /// <summary>Camera FOV in the settings at each save.</summary>
        private readonly List<float> Saves = [];

        private TestInput Input => TestApp.Input;

        public SettingsViewTest()
        {
            TestApp = new TestApp(Platform, new Size(765, 1350), writeSettings: _ =>
            {
                Saves.Add(Settings.Config.FieldOfView);
                return Task.CompletedTask;
            });
        }

        public void Dispose()
        {
            TestApp.Dispose();
            Settings.Change(static _ => new AppConfig());
        }

        /// <summary>Clicks the item of the menu bar.</summary>
        private void OpenSettings()
        {
            Input.Click(Find("Settings", Role.MenuItem));
            TestApp.RunFrame();
            TestApp.RunFrame();
        }

        private Control Find(string name, Role role) => TestApp.FindEntry(name, role).Control;

        [Test]
        public async Task ShowingAndLeavingThePageKeepsValuesThatTheControlsCannotHave()
        {
            var config = new AppConfig
            {
                ViewmodelFieldOfView = 80,
                MaxTextureSize = 1000,
                ShadowResolution = 1500,
                AntiAliasingSamples = 64,
                Vsync = 2,
                QuickFilePreview = 7,
            };

            Settings.Change(_ => config);
            TestApp.ShowMainPage();
            OpenSettings();

            // Through all controls
            for (var i = 0; i < 30; i++)
            {
                Input.Type(SDLK_TAB);
            }

            TestApp.RunFrame();
            TestApp.OpenTab("a");

            await Assert.That(Settings.Config).IsSameReferenceAs(config);
        }

        [Test]
        public async Task SelectedSectionFollowsThePageExceptAfterAClick()
        {
            TestApp.ShowMainPage();
            OpenSettings();

            var sections = Find("Sections", Role.ListBox);
            var page = Find("Settings page", Role.ScrollArea);

            // Too short to reach the top, as is the section behind it
            Input.Click(sections.DescribeRow(5).Bounds!.Value.Location);
            TestApp.RunFrame();
            var clicked = (sections.Value, page.ScrollPosition);
            var fullRange = page.ScrollRange;

            Input.Type(SDLK_UP);
            TestApp.RunFrame();
            var above = sections.Value;

            Input.MoveTo(page);
            Input.TurnWheel(20);
            TestApp.RunFrame();
            var start = (sections.Value, page.ScrollPosition);

            // Home also scrolls while the first section is selected
            Input.TurnWheel(-1);
            Input.Type(SDLK_HOME);
            TestApp.RunFrame();
            var home = (sections.Value, page.ScrollPosition);

            Input.TurnWheel(-20);
            TestApp.RunFrame();
            var end = sections.Value;

            // In a lower window, the page no longer stands at its end
            Input.Click(sections.DescribeRow(6).Bounds!.Value.Location);
            TestApp.RunFrame();
            TestApp.Window.RequestFrame(new Size(765, 700), 1);
            TestApp.RunFrame();

            await Assert.That(clicked).IsEqualTo(("Updates", fullRange));
            await Assert.That(above).IsEqualTo("Search paths");
            await Assert.That(start).IsEqualTo(("General", 0));
            await Assert.That(home).IsEqualTo(("General", 0));
            await Assert.That(end).IsEqualTo("About");
            await Assert.That(sections.Value).IsNotEqualTo("About");
        }

        [Test]
        public async Task OnlyAWidePageHasTheListOfSections()
        {
            TestApp.ShowMainPage();
            OpenSettings();
            var sections = Find("Sections", Role.ListBox);

            TestApp.Window.RequestFrame(new Size(320, 700), 1);
            TestApp.RunFrame();
            var isHiddenWhenNarrow = sections.IsHidden;

            TestApp.Window.RequestFrame(new Size(765, 700), 1);
            TestApp.RunFrame();

            await Assert.That(isHiddenWhenNarrow).IsTrue();
            await Assert.That(sections.IsHidden).IsFalse();
        }

        [Test]
        public async Task ListOfSectionsCanLoseTheFocusWithThePage()
        {
            TestApp.ShowMainPage();
            TestApp.OpenTab("a");
            OpenSettings();

            Input.Click(Find("Sections", Role.ListBox).DescribeRow(1).Bounds!.Value.Location);
            TestApp.RunFrame();
            TestApp.Type(SDLK_TAB, SDL_KMOD_LCTRL);
            TestApp.RunFrame();
            var leftTitle = TestApp.App.ActiveTab.Title;
            TestApp.Type(SDLK_TAB, SDL_KMOD_LCTRL | SDL_KMOD_LSHIFT);
            TestApp.RunFrame();

            await Assert.That(leftTitle).IsEqualTo("a");
            await Assert.That(TestApp.Content.Describe().Exists(static entry => entry.Name == "Sections")).IsTrue();
        }

        /// <summary>Presses a button that opens a dialog, and waits until the path from there was handled.</summary>
        private void ChoosePath(string button, string path)
        {
            var dialogs = Platform.FileDialogCount;
            Platform.ChooseFiles = () => Task.FromResult<IReadOnlyList<string>>([path]);
            Input.Click(Find(button, Role.Button));
            TestApp.RunFrame();
            TestApp.RunUntil(() => Platform.FileDialogCount > dialogs && TestApp.App.ActiveTab.Jobs.IsIdle);
        }

        [Test]
        public async Task SearchPathsAreAddedOnceAndRemovedOneByOne()
        {
            var folder = Directory.CreateTempSubdirectory("SettingsViewTest").FullName;

            try
            {
                var package = Path.Combine(folder, "pak01_dir.vpk");
                await File.WriteAllTextAsync(package, string.Empty);
                Settings.Change(static _ => new AppConfig { GameSearchPaths = ["first"], OpenDirectory = "before" });
                TestApp.ShowMainPage();
                OpenSettings();

                ChoosePath("Add .vpk or gameinfo.gi", Path.Combine(folder, "pak01_003.vpk"));
                var folderOfFile = Settings.Config.OpenDirectory;
                ChoosePath("Add folder", "C:\\game");
                ChoosePath("Add .vpk or gameinfo.gi", package);

                await Assert.That(string.Join('|', Settings.Config.GameSearchPaths)).IsEqualTo($"first|{package}|C:\\game");
                await Assert.That(folderOfFile).IsEqualTo(folder);
                await Assert.That(Settings.Config.OpenDirectory).IsEqualTo("C:\\game");

                var list = Find("Search paths", Role.ListBox);
                Input.Click(list.DescribeRow(1).Bounds!.Value.Location);
                TestApp.RunFrame();

                // The second click has no selected path to remove
                Input.Click(Find("Remove", Role.Button));
                Input.Click(Find("Remove", Role.Button));
                TestApp.RunFrame();

                await Assert.That(string.Join('|', Settings.Config.GameSearchPaths)).IsEqualTo("first|C:\\game");
            }
            finally
            {
                Directory.Delete(folder, recursive: true);
            }
        }

        [Test]
        [Arguments(false)]
        [Arguments(true)]
        public async Task TypedNumberIsSavedWhenThePageNoLongerShows(bool closesApp)
        {
            TestApp.ShowMainPage();
            TestApp.OpenTab("a");
            OpenSettings();

            Input.Click(Find("Camera FOV", Role.NumberField));
            Input.Type(SDLK_A, SDL_KMOD_LCTRL);
            Input.TypeText("75");
            TestApp.RunFrame();
            var early = Saves.Count;

            if (closesApp)
            {
                TestApp.Run(TestApp.App.Closing.RequestClose);
            }
            else
            {
                TestApp.Type(SDLK_TAB, SDL_KMOD_LCTRL);
            }

            TestApp.RunUntil(() => Saves.Count > 0 && TestApp.App.SavingJobs.IsIdle);

            await Assert.That(early).IsEqualTo(0);
            await Assert.That(Saves[^1]).IsEqualTo(75);
        }
    }
}
