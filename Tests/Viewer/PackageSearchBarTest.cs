using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using SDL;
using ValvePak;
using ValveResourceFormat.App.Configuration;
using ValveResourceFormat.App.PackageBrowser;
using ValveResourceFormat.IO;
using ValveResourceFormat.UI.Core;

namespace Tests.Viewer
{
    /// <summary>Tests of the search in an opened package.</summary>
    [NotInParallel(nameof(Settings))]
    public sealed class PackageSearchBarTest : IDisposable
    {
        // Not a temporary folder. The search for the game looks into all folders beside, and there can be many.
        private readonly string Folder = Directory.CreateDirectory(Path.Combine(AppContext.BaseDirectory, $"{nameof(PackageSearchBarTest)}-{Guid.NewGuid()}")).FullName;
        private readonly string PackagePath;
        private readonly TestApp TestApp = new(new TestPlatform(), new Size(1000, 600));

        /// <summary>Names in the list.</summary>
        private string Found
        {
            get
            {
                var files = TestApp.FindEntry("Files", Role.ListBox);
                return string.Join(' ', files.GetRows(0, files.Total).Select(static row => row.Text));
            }
        }

        public PackageSearchBarTest()
        {
            PackagePath = Path.Combine(Folder, "test.vpk");

            using (var package = new Package())
            {
                package.AddFile("door.txt", "wood"u8.ToArray());
                package.AddFile("maps/cs_script_demo.vmap_c", "map"u8.ToArray());
                package.AddFile("maps/doors/door.vjs", "metal door"u8.ToArray());
                package.AddFile("maps/scripts/chess.vjs", "wood"u8.ToArray());
                package.Write(PackagePath);
            }

            File.Copy(Path.Combine(TestContext.TestDirectory!, "Files", "readonly_tools_asset_info_v16.bin"), Path.Combine(Folder, "readonly_tools_asset_info.bin"));

            TestApp.ShowMainPage();
            TestApp.Run(() => TestApp.App.OpenFiles([PackagePath]));
            TestApp.RunUntil(() => TestApp.App.ActiveTab.View != null);
            Wait();
        }

        public void Dispose()
        {
            TestApp.CloseTabs();
            TestApp.Dispose();
            Directory.Delete(Folder, recursive: true);
        }

        /// <summary>Waits until the search and the asset info are done.</summary>
        private void Wait()
        {
            TestApp.RunFrame();
            TestApp.RunUntil(() => TestApp.App.ActiveTab.Jobs.IsIdle && TestApp.App.Jobs.IsIdle);
            TestApp.RunFrames();
        }

        private void PressKey(SDL_Keycode key, SDL_Keymod modifiers = SDL_Keymod.SDL_KMOD_NONE)
        {
            TestApp.Input.Type(key, modifiers);
            Wait();
        }

        private void Set(string name, Role role, string value)
        {
            TestApp.Post(() => TestApp.Content.Act(TestApp.FindEntry(name, role), ControlAction.Set, value));
            Wait();
        }

        private void Press(string name)
        {
            TestApp.Post(() => TestApp.Content.Act(TestApp.FindEntry(name, Role.Button), ControlAction.Press));
            Wait();
        }

        private bool HasText(string text) => TestApp.Content.Describe().Exists(entry => entry.Name == text);

        private bool CanFind => TestApp.Find("Find").IsEnabled;

        [Test]
        public async Task KeysSearchAndReturnToTheTree()
        {
            PressKey(SDL_Keycode.SDLK_F, SDL_Keymod.SDL_KMOD_LCTRL);
            await Assert.That(TestApp.FocusedName).IsEqualTo("Search text");

            // Without a limit, Enter does nothing
            PressKey(SDL_Keycode.SDLK_RETURN);
            await Assert.That(Found).IsEqualTo("maps door.txt");

            // The keys of one frame, which end with the search
            TestApp.Input.TypeText("door");
            PressKey(SDL_Keycode.SDLK_RETURN);
            await Assert.That(Found).IsEqualTo("door.txt door.vjs");
            await Assert.That(TestApp.FocusedName).IsEqualTo("Search text");
            RepeatedFrame.AllocatesNothing(() => TestApp.Content.Build(new Size(1000, 600), 1, TimeSpan.Zero));

            // The new text replaces the selected one
            PressKey(SDL_Keycode.SDLK_F, SDL_Keymod.SDL_KMOD_LCTRL);
            TestApp.Input.TypeText("nothing");
            PressKey(SDL_Keycode.SDLK_RETURN);
            await Assert.That(TestApp.FindEntry("Files", Role.ListBox).Value).IsEqualTo("No results");

            // Also from another control of the bar
            PressKey(SDL_Keycode.SDLK_TAB);
            PressKey(SDL_Keycode.SDLK_ESCAPE);
            await Assert.That(TestApp.FocusedName).IsEqualTo("Folders");

            PressKey(SDL_Keycode.SDLK_DOWN);
            await Assert.That(Found).IsEqualTo(".. doors scripts cs_script_demo.vmap_c");
        }

        [Test]
        public async Task FiltersLimitTheSearch()
        {
            var tree = TestApp.FindEntry("Folders", Role.Tree);
            Press("Filters");
            await Assert.That(CanFind).IsFalse();

            // The folder of the selected row counts, also after another selection
            await Assert.That(TestApp.Find("Search only in: no folder selected").IsEnabled).IsFalse();
            TestApp.Post(() => TestApp.Content.Act(tree, ControlAction.Select, row: 1));
            Wait();
            Set("Search only in: maps/", Role.Checkbox, "true");
            Set("Extension", Role.Dropdown, "vjs");
            Press("Find");
            await Assert.That(Found).IsEqualTo("chess.vjs door.vjs");

            Set("Asset info filter", Role.Dropdown, "IsChildResource");
            Press("Find");
            await Assert.That(Found).IsEqualTo("chess.vjs");
            await Assert.That(TestApp.FindEntry("Filters (3)", Role.Button).IsExpanded).IsTrue();

            // A compiled file has the values of the uncompiled one
            Set("Extension", Role.Dropdown, "Any extension");
            Set("Asset info value", Role.Dropdown, "0");
            Press("Find");
            await Assert.That(Found).IsEqualTo("chess.vjs cs_script_demo.vmap_c");

            // Another key starts without a value
            Set("Asset info filter", Role.Dropdown, "WorldModelDocAll");
            await Assert.That(TestApp.Find("Asset info value").Value).IsEqualTo("(Any value)");
            Press("Find");
            await Assert.That(Found).IsEqualTo("cs_script_demo.vmap_c");
        }

        [Test]
        public async Task OptionsWithoutATextFindNothing()
        {
            Press("Filters");
            Set("Regex", Role.Checkbox, "true");
            await Assert.That(CanFind).IsFalse();
            Set("Search text", Role.TextField, "(");
            await Assert.That(CanFind).IsFalse();
            Set("Search text", Role.TextField, "^door");
            await Assert.That(CanFind).IsTrue();

            // Hex bytes ignore the options, which stay checked
            Set("Search type", Role.Dropdown, "File contents hex bytes");
            await Assert.That(CanFind).IsFalse();
            Set("Search text", Role.TextField, "77 6F 6F 64");
            Press("Find");
            await Assert.That(Found).IsEqualTo("chess.vjs door.txt");
            await Assert.That(TestApp.Find("Regex").Value).IsEqualTo("true");
        }

        [Test]
        public async Task ResultsOfTheSameTypeAreSortedByName()
        {
            Set("Search text", Role.TextField, "vjs");
            Press("Find");
            Set("Sort by", Role.Dropdown, "Type");
            Wait();
            await Assert.That(Found).IsEqualTo("chess.vjs door.vjs");

            TestApp.Click("Ascending");
            Wait();
            await Assert.That(Found).IsEqualTo("chess.vjs door.vjs");
        }

        [Test]
        public async Task SearchComesBackWithItsValuesAndColumns()
        {
            Press("Filters");
            Set("Search text", Role.TextField, "door");
            Press("Find");
            var rows = TestApp.FindEntry("Files", Role.ListBox).GetRows(0, 2);
            await Assert.That(string.Join(' ', rows.SelectMany(static row => row.Cells))).IsEqualTo("4 B txt  10 B vjs maps/doors");
            await Assert.That(HasText("File name \"door\": 2 found")).IsTrue();

            Set("Sort by", Role.Dropdown, "Folder");
            TestApp.Click("Ascending");
            Wait();
            await Assert.That(Found).IsEqualTo("door.vjs door.txt");

            // A folder has no such column, and is sorted by the name again
            Set("Search text", Role.TextField, "other");
            PressKey(SDL_Keycode.SDLK_LEFT, SDL_Keymod.SDL_KMOD_LALT);
            await Assert.That(Found).IsEqualTo("maps door.txt");
            await Assert.That(TestApp.FindEntry("Sort by", Role.Dropdown).Value).IsEqualTo("Name");
            await Assert.That(TestApp.FindEntry("Sort by", Role.Dropdown).GetRows(0, 9)).Count().IsEqualTo(3);
            await Assert.That(HasText("File name \"door\": 2 found")).IsFalse();

            // The press disables Forward, and no other button gets the focus
            TestApp.Focus("Forward");
            PressKey(SDL_Keycode.SDLK_RETURN);
            await Assert.That(TestApp.Find("Search text").Value).IsEqualTo("door");
            await Assert.That(Found).IsEqualTo("door.txt door.vjs");
            await Assert.That(TestApp.FocusedName).IsNull();
        }

        [Test]
        public async Task FilterWithoutAFolderStaysOff()
        {
            var tree = TestApp.FindEntry("Folders", Role.Tree);
            Press("Filters");
            TestApp.Post(() => TestApp.Content.Act(tree, ControlAction.Select, row: 1));
            Wait();
            Set("Search only in: maps/", Role.Checkbox, "true");

            // The top folder doesn't limit the search
            TestApp.Post(() => TestApp.Content.Act(tree, ControlAction.Select, row: 0));
            Wait();
            Set("Search text", Role.TextField, "door");
            Press("Find");

            TestApp.Post(() => TestApp.Content.Act(tree, ControlAction.Select, row: 1));
            Wait();
            Press("Back");
            await Assert.That(Found).IsEqualTo("door.txt door.vjs");
            await Assert.That(TestApp.Find("Search only in: maps/").Value).IsEqualTo("false");
        }

        [Test]
        public async Task MenuOfAResultKeepsTheFolderOfTheSearch()
        {
            var tree = TestApp.FindEntry("Folders", Role.Tree);
            Press("Filters");
            TestApp.Post(() => TestApp.Content.Act(tree, ControlAction.Select, row: 1));
            Wait();
            Set("Search only in: maps/", Role.Checkbox, "true");
            Set("Search text", Role.TextField, "door");
            Press("Find");

            TestApp.Post(() => TestApp.Content.Act(TestApp.FindEntry("Files", Role.ListBox), ControlAction.Menu, row: 0));
            Wait();
            PressKey(SDL_Keycode.SDLK_ESCAPE);
            await Assert.That(TestApp.FindEntry("Folders", Role.Tree).Value).IsEqualTo("door.vjs");
            await Assert.That(TestApp.Find("Search only in: maps/").Value).IsEqualTo("true");
        }

        [Test]
        public async Task RemovedFolderStillFindsTheFilesInside()
        {
            var root = new PackageFolder("test.vpk", null);
            root.AddFile(new PackageEntry { DirectoryName = "removed", FileName = "door", TypeName = "txt" });
            root.Sort();
            var folder = root.Folders["removed"];
            root.Folders.Remove("removed");

            using var package = new Package();
            var request = new SearchRequest(new PackageSearchQuery("door", PackageSearchType.FileName), folder, IsOnlyInFolder: true);
            var (matches, _) = request.Find(root, package, assetInfo: null, progress: null, CancellationToken.None);
            await Assert.That(matches).Count().IsEqualTo(1);
        }
    }
}
