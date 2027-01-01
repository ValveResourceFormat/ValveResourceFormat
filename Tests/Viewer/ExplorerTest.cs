using System.Drawing;
using System.Linq;
using System.Threading.Tasks;
using SDL;
using ValveResourceFormat.App.Configuration;
using ValveResourceFormat.App.Main;
using ValveResourceFormat.App.Welcome;
using ValveResourceFormat.UI.Controls;
using ValveResourceFormat.UI.Core;

namespace Tests.Viewer
{
    /// <summary>Tests of the bookmarks and recent files in the explorer, which change while they show.</summary>
    [NotInParallel(nameof(Settings))]
    public sealed class ExplorerTest : IDisposable
    {
        private readonly TestApp TestApp = new(new TestPlatform(), new Size(600, 600));

        private ControlEntry Entry => TestApp.Content.Describe().Find(static control => control.Role == Role.Tree)!;

        public ExplorerTest()
        {
            var explorer = new Explorer(TestApp.App);

            TestApp.App.Windows[0].BuildContent = ui =>
            {
                explorer.UpdateLists();
                ui.Tree("Explorer", explorer);
            };
        }

        public void Dispose()
        {
            Settings.Change(static _ => new AppConfig());
            TestApp.Dispose();
        }

        /// <summary>Changes the settings, and runs a frame.</summary>
        private void Show(string[] bookmarks, string[] recentFiles)
        {
            Settings.Change(config => config with { BookmarkedFiles = bookmarks, RecentFiles = recentFiles });
            TestApp.Content.SetOutdated();
            TestApp.RunFrame();
        }

        private void Act(ControlAction action, int row)
        {
            TestApp.Content.Act(Entry, action, row: row);
            TestApp.RunFrame();
        }

        /// <summary>Lists the rows up to the last recent file, with the selected one in brackets.</summary>
        private string GetRows()
        {
            var rows = Entry.GetRows(0, Entry.Total).TakeWhile(static row => row.Text != "Embedded Resources");
            return string.Join(' ', rows.Select(static row => row.IsSelected ? $"[{row.Text}]" : row.Text));
        }

        [Test]
        public async Task ListsShowTheNewestFirstAndKeepTheSelectedFile()
        {
            Show(["a", "b"], ["b", "x"]);
            Act(ControlAction.Select, 5);
            await Assert.That(GetRows()).IsEqualTo("Bookmarks b a Recent files x [b]");

            Show(["a", "b", "c"], ["x", "y", "b"]);
            await Assert.That(GetRows()).IsEqualTo("Bookmarks c b a Recent files [b] y x");

            Show(["a", "b", "c"], ["x", "y"]);
            await Assert.That(GetRows()).IsEqualTo("Bookmarks c b a [Recent files] y x");
        }

        [Test]
        public async Task ClosedListStaysClosedAfterItWasEmpty()
        {
            Show(["a"], ["x"]);
            Act(ControlAction.Collapse, 0);

            Show([], []);
            Show(["b"], ["y"]);
            await Assert.That(GetRows()).IsEqualTo("Bookmarks Recent files y");
        }

        [Test]
        public async Task PathThatIsInTheFileTwiceHasTwoRows()
        {
            Show(["a", "a"], []);
            Show(["a", "a", "b"], []);
            await Assert.That(GetRows()).IsEqualTo("Bookmarks b a a Recent files");
        }

        [Test]
        [NotInParallel([nameof(Settings), nameof(Automation)])]
        public async Task ClosingAFileGoesBackToTheExplorer()
        {
            TestApp.ShowMainPage();
            var explorer = new Explorer(TestApp.App);
            var tab = TestApp.CreateTab("Explorer", (tab, _) => Task.FromResult<View>(new ExplorerView(tab, explorer)));
            TestApp.Post(() => TestApp.App.ActiveTabs.Add(tab));
            TestApp.OpenTab("Right");
            TestApp.Run(() => TestApp.App.ActiveTabs.Select(tab));

            Show([TestFixtures.Path("phonemes.txt")], []);
            TestApp.Run(() => TestApp.Content.Act(Entry, ControlAction.Open, row: 1));
            TestApp.RunUntil(() => TestApp.App.ActiveTab is { Title: "phonemes.txt", IsLoading: false });
            var opened = TestApp.Titles;
            TestApp.Type(SDL_Keycode.SDLK_W, SDL_Keymod.SDL_KMOD_LCTRL);

            await Assert.That(opened).IsEqualTo("Explorer [phonemes.txt] Right");
            await Assert.That(TestApp.Titles).IsEqualTo("[Explorer] Right");
        }
    }
}
