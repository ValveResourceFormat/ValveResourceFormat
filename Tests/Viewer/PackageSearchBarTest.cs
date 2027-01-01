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
        private readonly TestApp TestApp = new(new TestPlatform(), new Size(1300, 600));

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

        /// <summary>Searches as Enter in the search text does.</summary>
        private void Search()
        {
            TestApp.Post(() => TestApp.Content.Act(TestApp.FindEntry("Search text", Role.TextField), ControlAction.Submit));
            Wait();
        }

        /// <summary>Selects a folder in the tree.</summary>
        private void SelectFolder(int row)
        {
            TestApp.Post(() => TestApp.Content.Act(TestApp.FindEntry("Folders", Role.Tree), ControlAction.Select, row: row));
            Wait();
        }

        /// <summary>Chooses "Search in folder" in the menu of a folder in the tree.</summary>
        private void SearchInFolder(int row)
        {
            TestApp.Post(() => TestApp.Content.Act(TestApp.FindEntry("Folders", Role.Tree), ControlAction.Menu, row: row));
            Wait();
            TestApp.Click("Search in folder");
            Wait();
        }

        private void Press(string name)
        {
            TestApp.Post(() => TestApp.Content.Act(TestApp.FindEntry(name, Role.Button), ControlAction.Press));
            Wait();
        }

        /// <summary>Path of the folder that shows, or the number of results and the folder that limits them.</summary>
        private string Shown
        {
            get
            {
                var path = TestApp.FindEntry("Path", Role.TextField);
                return path.Description?.EndsWith(" in", StringComparison.Ordinal) == true ? $"{path.Description} {path.Value}" : path.Value!;
            }
        }

        /// <summary>Texts of the filters beside the path.</summary>
        private string Chips
        {
            get
            {
                var chips = TestApp.Content.Describe().Where(static entry => entry.Description == "Remove filter");
                return string.Join('|', chips.Select(static entry => entry.Name));
            }
        }

        private string? FilterCount => TestApp.FindEntry("Filters", Role.Button).Value;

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
            RepeatedFrame.AllocatesNothing(() => TestApp.Content.Build(new Size(1300, 600), 1, TimeSpan.Zero));

            // The new text replaces the selected one
            PressKey(SDL_Keycode.SDLK_F, SDL_Keymod.SDL_KMOD_LCTRL);
            TestApp.Input.TypeText("nothing");
            PressKey(SDL_Keycode.SDLK_RETURN);
            await Assert.That(TestApp.FindEntry("Files", Role.ListBox).Value).IsEqualTo("No results");

            // Also from a button beside the text
            PressKey(SDL_Keycode.SDLK_TAB);
            PressKey(SDL_Keycode.SDLK_ESCAPE);
            await Assert.That(TestApp.FocusedName).IsEqualTo("Folders");

            PressKey(SDL_Keycode.SDLK_DOWN);
            await Assert.That(Found).IsEqualTo(".. doors scripts cs_script_demo.vmap_c");
        }

        [Test]
        public async Task FiltersCountAtOnceInAFolderAndInResults()
        {
            SelectFolder(1);
            Press("Filters");
            Set("Extension", Role.Dropdown, "vmap_c");
            await Assert.That(Found).IsEqualTo(".. doors scripts cs_script_demo.vmap_c");
            Set("Extension", Role.Dropdown, "vjs");
            await Assert.That(Found).IsEqualTo(".. doors scripts");
            Set("Asset info filter", Role.Dropdown, "IsChildResource");
            PressKey(SDL_Keycode.SDLK_ESCAPE);
            await Assert.That(Chips).IsEqualTo("Extension: vjs|IsChildResource = any");
            await Assert.That(FilterCount).IsEqualTo("2");

            Search();
            await Assert.That(Found).IsEqualTo("chess.vjs");
            Press("IsChildResource = any");
            await Assert.That(Chips).IsEqualTo("Extension: vjs");
            await Assert.That(Found).IsEqualTo("chess.vjs door.vjs");
            await Assert.That(Shown).IsEqualTo("2 results in ");

            // A compiled file has the values of the uncompiled one
            Press("Filters");
            Set("Extension", Role.Dropdown, "Any extension");
            await Assert.That(Shown).IsEqualTo("maps/");

            // Without the last filter there is no search, and Back shows the one before
            PressKey(SDL_Keycode.SDLK_ESCAPE);
            Press("Back");
            await Assert.That(Found).IsEqualTo("chess.vjs door.vjs");
            await Assert.That(Chips).IsEqualTo("Extension: vjs");
            Press("Forward");
            Press("Extension: vjs");
            Press("Filters");
            Set("Asset info filter", Role.Dropdown, "IsChildResource");
            Set("Asset info value", Role.Dropdown, "0");
            PressKey(SDL_Keycode.SDLK_ESCAPE);
            Search();
            await Assert.That(Found).IsEqualTo("chess.vjs cs_script_demo.vmap_c");

            // Another key starts without a value
            Press("Filters");
            Set("Asset info filter", Role.Dropdown, "WorldModelDocAll");
            await Assert.That(TestApp.Find("Asset info value").Value).IsEqualTo("(Any value)");
            await Assert.That(Found).IsEqualTo("cs_script_demo.vmap_c");
        }

        [Test]
        public async Task FilterOfResultsLeavesATextThatIsNotSearchedYet()
        {
            Set("Search text", Role.TextField, "door");
            Search();
            Set("Search text", Role.TextField, "chess");
            Press("Filters");
            Set("Extension", Role.Dropdown, "vjs");
            await Assert.That(Found).IsEqualTo("door.vjs");
            await Assert.That(TestApp.Find("Search text").Value).IsEqualTo("chess");

            // The change makes no step of its own
            PressKey(SDL_Keycode.SDLK_ESCAPE);
            Press("Back");
            await Assert.That(Shown).IsEmpty();
            await Assert.That(TestApp.FindEntry("Back", Role.Button).IsEnabled).IsFalse();
            Press("Forward");
            await Assert.That(Found).IsEqualTo("door.vjs");

            // Nor does a change that leads to the search before
            Press("Filters");
            Set("Search type", Role.Dropdown, "Full path");
            PressKey(SDL_Keycode.SDLK_ESCAPE);
            Search();
            Press("Full path");
            await Assert.That(Found).IsEqualTo("door.vjs");
            Press("Back");
            await Assert.That(Shown).IsEmpty();
        }

        [Test]
        public async Task CrossLeavesTheResults()
        {
            SelectFolder(1);
            Press("Filters");
            TestApp.Post(() => TestApp.Content.Act(TestApp.FindEntry("Sounds", Role.Toggle), ControlAction.Press));
            Wait();
            PressKey(SDL_Keycode.SDLK_ESCAPE);
            Set("Search text", Role.TextField, "door");
            Search();
            await Assert.That(Found).IsEmpty();
            await Assert.That(Shown).IsEqualTo("0 results in ");

            Press("End search");
            await Assert.That(Found).IsEqualTo(".. doors scripts");
            await Assert.That(TestApp.Find("Search text").Value).IsEmpty();
            await Assert.That(TestApp.FocusedName).IsEqualTo("Search text");
            await Assert.That(TestApp.FindEntry("End search", Role.Button).IsEnabled).IsFalse();

            // The filter stays until its chip goes
            Press("Sounds");
            await Assert.That(Found).IsEqualTo(".. doors scripts cs_script_demo.vmap_c");
            await Assert.That(FilterCount).IsNull();
        }

        [Test]
        public async Task OptionsWithoutATextFindNothing()
        {
            TestApp.Click("Regex");
            Search();
            await Assert.That(Shown).IsEmpty();
            Set("Search text", Role.TextField, "(");
            Search();
            await Assert.That(Shown).IsEmpty();
            Set("Search text", Role.TextField, "^door");
            Search();
            await Assert.That(Found).IsEqualTo("door.txt door.vjs");

            // Hex bytes ignore the options, which stay on
            Press("Filters");
            Set("Search type", Role.Dropdown, "File contents hex bytes");
            PressKey(SDL_Keycode.SDLK_ESCAPE);
            await Assert.That(TestApp.FocusedName).IsEqualTo("Search text");
            await Assert.That(Chips).IsEqualTo("File contents hex bytes");
            await Assert.That(TestApp.Find("Regex").IsEnabled).IsFalse();
            Set("Search text", Role.TextField, "77 6F 6F 64");
            Search();
            await Assert.That(Found).IsEqualTo("chess.vjs door.txt");
            await Assert.That(TestApp.Find("Regex").IsSelected).IsTrue();
        }

        [Test]
        public async Task ResultsOfTheSameTypeAreSortedByName()
        {
            Set("Search text", Role.TextField, "vjs");
            Search();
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
            Set("Search text", Role.TextField, "door");
            Search();
            var rows = TestApp.FindEntry("Files", Role.ListBox).GetRows(0, 2);
            await Assert.That(string.Join(' ', rows.SelectMany(static row => row.Cells))).IsEqualTo("4 B txt  10 B vjs maps/doors");
            await Assert.That(Shown).IsEqualTo("2 results in ");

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
            await Assert.That(Shown).IsEmpty();

            // The press disables Forward, and no other button gets the focus
            TestApp.Focus("Forward");
            PressKey(SDL_Keycode.SDLK_RETURN);
            await Assert.That(TestApp.Find("Search text").Value).IsEqualTo("door");
            await Assert.That(Found).IsEqualTo("door.txt door.vjs");
            await Assert.That(TestApp.FocusedName).IsNull();
        }

        [Test]
        public async Task FolderLimitsTheSearchUntilAnyWayOut()
        {
            SearchInFolder(1);
            await Assert.That(Chips).IsEqualTo("In maps/");
            await Assert.That(TestApp.FocusedName).IsEqualTo("Search text");
            Set("Search text", Role.TextField, "door");
            Search();
            await Assert.That(Found).IsEqualTo("door.vjs");

            // The path shows the folder now, and not a chip
            await Assert.That(Shown).IsEqualTo("1 result in maps/");
            await Assert.That(Chips).IsEmpty();
            await Assert.That(FilterCount).IsNull();

            TestApp.Post(() => TestApp.Content.Act(TestApp.FindEntry("Files", Role.ListBox), ControlAction.Menu, row: 0));
            Wait();
            PressKey(SDL_Keycode.SDLK_ESCAPE);
            await Assert.That(TestApp.FindEntry("Folders", Role.Tree).Value).IsEqualTo("door.vjs");
            await Assert.That(Shown).IsEqualTo("1 result in maps/");

            TestApp.Post(() => TestApp.Content.Act(TestApp.FindEntry("Path", Role.TextField), ControlAction.Select, row: 0));
            Wait();
            await Assert.That(Found).IsEqualTo("door.txt door.vjs");

            // A typed path leads out of the search, and the focus stays
            Set("Path", Role.TextField, "maps/scripts");
            PressKey(SDL_Keycode.SDLK_RETURN);
            await Assert.That(TestApp.FocusedName).IsEqualTo("Path");
            await Assert.That(Found).IsEqualTo(".. maps chess.vjs");
            await Assert.That(Shown).IsEqualTo("maps/scripts/");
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
            var request = new SearchRequest(new PackageSearchQuery("door", PackageSearchType.FileName), FileFilter.None, folder);
            var (matches, _) = request.Find(root, package, progress: null, CancellationToken.None);
            await Assert.That(matches).Count().IsEqualTo(1);
        }
    }
}
