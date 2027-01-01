using System.Drawing;
using System.Linq;
using System.Threading.Tasks;
using SDL;
using ValvePak;
using ValveResourceFormat.App.Files;
using ValveResourceFormat.App.Main;
using ValveResourceFormat.App.PackageBrowser;
using ValveResourceFormat.UI.Core;

namespace Tests.Viewer
{
    /// <summary>Tests of the tree and the list of a package, which follow each other.</summary>
    public sealed class PackageViewTest : IDisposable
    {
        private readonly TestApp TestApp = new(new TestPlatform(), new Size(800, 600));
        private readonly PackageFolder Root = new("test.vpk", null);

        private ControlEntry Tree => TestApp.FindEntry("Folders", Role.Tree);

        private PackageView View => (PackageView)TestApp.App.ActiveTab.View!;

        private ControlEntry Files => TestApp.FindEntry("Files", Role.ListBox);

        /// <summary>Selected row of the tree, and the rows of the list. The selected one is in brackets, and the focused one has a star.</summary>
        private string Shown => $"{Tree.Value}: {string.Join(' ', Files.GetRows(0, Files.Total).Select(Describe))}";

        /// <summary>Names of the items in the first visible line.</summary>
        private string FirstLine
        {
            get
            {
                var shown = Files.GetRows(0, Files.Total).FindAll(static row => row.Bounds != null);
                return string.Join(' ', shown.TakeWhile(row => row.Bounds!.Value.Top == shown[0].Bounds!.Value.Top).Select(static row => row.Text));
            }
        }

        public PackageViewTest()
        {
            AddFile(Root, "a/b", "z", "txt", 1);
            AddFile(Root, "a/b", "Y", "vmdl_c", 2000);
            AddFile(Root, "a/b", "x", " ", 1);
            AddFile(Root, "a/c", "w", "txt", 5);
            AddFile(Root, " ", "v", "txt", 1);
            Root.Sort();
            TestApp.ShowMainPage();
            var tab = new Tab(TestApp.App, "Package", AppIcons.Icons["File"], (tab, _) => Task.FromResult<View>(new PackageView(tab, Root)))
            {
                Context = new VrfGuiContext("test.vpk", null) { CurrentPackage = new EditedPackage() },
            };

            TestApp.Post(() => TestApp.App.ActiveTabs.Add(tab));
            TestApp.RunUntil(() => tab.View != null);
            Wait();
        }

        public void Dispose() => TestApp.Dispose();

        private static void AddFile(PackageFolder root, string folder, string name, string type, uint size)
            => root.AddFile(new PackageEntry { DirectoryName = folder, FileName = name, TypeName = type, Length = size });

        private static string Describe(RowEntry row)
        {
            var text = row.IsSelected ? $"[{row.Text}]" : row.Text;
            return row.IsFocused ? $"*{text}" : text;
        }

        /// <summary>Whether a folder is open in the tree.</summary>
        private bool? IsOpen(string folder) => Tree.GetRows(0, Tree.Total).First(row => row.Text == folder).IsExpanded;

        private void Wait()
        {
            TestApp.RunFrame();
            TestApp.RunUntil(() => TestApp.App.ActiveTab.Jobs.IsIdle);
            TestApp.RunFrame();
        }

        private void PressKey(SDL_Keycode key, SDL_Keymod modifiers = SDL_Keymod.SDL_KMOD_NONE)
        {
            TestApp.Input.Type(key, modifiers);
            Wait();
        }

        private void Click(ControlEntry list, string text, SDLButton button = SDLButton.SDL_BUTTON_LEFT, int count = 1)
        {
            var place = list.GetRows(0, list.Total).First(row => row.Text == text).Bounds!.Value;
            TestApp.Input.Time += TimeSpan.FromSeconds(2);

            for (var i = 0; i < count; i++)
            {
                TestApp.Input.Click(place.Location + place.Size / 2, button);
            }

            Wait();
        }

        [Test]
        public async Task MouseGoesThroughFoldersAndTheTreeFollows()
        {
            await Assert.That(Shown).IsEqualTo("test.vpk: *a v.txt");

            Click(Files, "a", count: 2);
            await Assert.That(Shown).IsEqualTo("a: *.. b c");
            await Assert.That(IsOpen("a")).IsTrue();
            Click(Files, "b");
            await Assert.That(Shown).IsEqualTo("b: .. *[b] c");
            await Assert.That(IsOpen("b")).IsFalse();
            Click(Files, "b", count: 2);
            await Assert.That(Shown).IsEqualTo("b: *.. a Y.vmdl_c x z.txt");
            await Assert.That(IsOpen("b")).IsTrue();
            RepeatedFrame.AllocatesNothing(() => TestApp.Content.Build(new Size(800, 600), 1, TimeSpan.Zero));

            // The right button selects a file in the tree too, and shows nothing else
            Click(Files, "z.txt");
            await Assert.That(Tree.Value).IsEqualTo("b");
            Click(Files, "x", SDLButton.SDL_BUTTON_RIGHT);
            await Assert.That(Shown).IsEqualTo("x: .. a Y.vmdl_c *[x] z.txt");
            Click(Tree, "c", SDLButton.SDL_BUTTON_RIGHT);
            await Assert.That(Shown).IsEqualTo("c: .. a Y.vmdl_c *[x] z.txt");

            // A click outside of the open menu would only close it
            PressKey(SDL_Keycode.SDLK_ESCAPE);
            Click(Tree, "c");
            await Assert.That(Shown).IsEqualTo("c: *.. a w.txt");

            // The folder that was left has the focus
            Click(Files, ".. a", count: 2);
            await Assert.That(Shown).IsEqualTo("a: .. b *c");
        }

        /// <summary>The list can show rows of files and folders that are gone, until they are sorted again.</summary>
        [Test]
        public async Task TreeKeepsTheSelectionWhenAnItemIsGone()
        {
            var root = new PackageFolder("test.vpk", null);
            AddFile(root, "a", "w", "txt", 5);
            AddFile(root, " ", "v", "txt", 1);
            root.Sort();
            var tree = new PackageTree(root);
            var selected = tree.SelectedRow;
            var folder = root.Folders["a"];
            var file = root.Files[0];

            root.Folders.Remove("a");
            root.ChangeFiles([file], []);
            tree.ShowChange([], opened: null);
            tree.Reveal(folder, opens: true);

            await Assert.That(tree.Reveal(file)).IsFalse();
            await Assert.That(tree.SelectedRow).IsEqualTo(selected);
        }

        [Test]
        public async Task ArrowOfAFolderAroundTheSelectedOneLeavesTheList()
        {
            Click(Files, "a", count: 2);
            Click(Files, "b", count: 2);
            var shown = Shown;

            var row = Tree.GetRows(0, Tree.Total).First(static row => row.Text == "a").Bounds!.Value;
            TestApp.Input.Click(new Point(row.X + 12, row.Y + row.Height / 2));
            Wait();
            await Assert.That(IsOpen("a")).IsFalse();
            await Assert.That(Shown).IsEqualTo(shown.Replace("b:", "a:", StringComparison.Ordinal));

            Click(Tree, "a");
            await Assert.That(Shown).IsEqualTo("a: *.. b c");
        }

        /// <summary>Adds 100.txt to 199.txt to a folder, and shows the folder in the list.</summary>
        private List<PackageEntry> AddNumberedFiles()
        {
            var files = Enumerable.Range(100, 100).Select(static number => new PackageEntry { DirectoryName = "a", FileName = $"{number}", TypeName = "txt", Length = 1 }).ToList();
            Root.ChangeFiles([], files);
            TestApp.Run(() => View.ShowChange([], removed: [], opened: null));
            Wait();
            Click(Files, "a", count: 2);
            return files;
        }

        [Test]
        public async Task ReplacedFilesKeepPlacesAndSelections()
        {
            var old = AddNumberedFiles();

            foreach (var list in new[] { Tree, Files })
            {
                TestApp.Post(() => TestApp.Content.Act(list, ControlAction.Select, row: 60));
                TestApp.Post(() => TestApp.Content.Act(list, ControlAction.ScrollIntoView, row: 70));
                Wait();
            }

            var shown = Shown;
            var places = (Tree.ScrollPosition, Files.ScrollPosition);

            var replaced = old.ToDictionary(static file => file, static file => new PackageEntry { DirectoryName = "a", FileName = file.FileName, TypeName = "txt", Length = 2 });
            Root.ChangeFiles([.. old], [.. replaced.Values]);
            TestApp.Run(() => View.ShowChange(replaced, removed: [], opened: null));
            Wait();
            await Assert.That(shown).Contains("[");
            await Assert.That(Shown).IsEqualTo(shown);
            await Assert.That(places.Item1).IsGreaterThan(0);
            await Assert.That(places.Item2).IsGreaterThan(0);
            await Assert.That((Tree.ScrollPosition, Files.ScrollPosition)).IsEqualTo(places);
        }

        /// <summary>Removes a folder with everything inside, and shows that.</summary>
        private void Remove(string path)
        {
            var folder = Root.FindFolder(path)!;
            HashSet<PackageEntry> files = [.. folder.EnumerateFiles()];
            Root.ChangeFiles(files, []);
            Root.RemoveFolders([folder]);
            TestApp.Run(() => View.ShowChange([], files, opened: null));
            Wait();
        }

        [Test]
        public async Task RemovedFoldersLeaveTheHistory()
        {
            Click(Files, "a", count: 2);
            Click(Tree, "c");
            Click(Tree, "b");
            Remove("a/b");

            // The closest folder that is left shows as a new step
            await Assert.That(Shown).IsEqualTo("a: *.. c");
            await Assert.That(TestApp.FindEntry("Path", Role.TextField).Value).IsEqualTo("a/");
            await Assert.That(Tree.GetRows(0, Tree.Total)[1].Text).IsEqualTo("a");
            PressKey(SDL_Keycode.SDLK_LEFT, SDL_Keymod.SDL_KMOD_LALT);
            await Assert.That(Shown).IsEqualTo("c: *.. a w.txt");

            // The top folder is left twice in a row
            Click(Tree, Tree.GetRows(0, 1)[0].Text);
            Remove("a");
            await Assert.That(Shown).EndsWith("test.vpk: *v.txt");
            await Assert.That(TestApp.Find("Back").IsEnabled).IsTrue();
            PressKey(SDL_Keycode.SDLK_LEFT, SDL_Keymod.SDL_KMOD_LALT);
            await Assert.That(Shown).EndsWith("test.vpk: *v.txt");
            await Assert.That(TestApp.Find("Back").IsEnabled).IsFalse();
        }

        [Test]
        public async Task BackGoesToAFileThatWasReplacedMeanwhile()
        {
            Click(Files, "a", count: 2);
            Click(Files, "b", count: 2);
            Click(Files, "z.txt");
            Click(Tree, "c");

            var old = Root.FindFolder("a/b")!.Files.Find(static file => file.FileName == "z")!;
            var file = new PackageEntry { DirectoryName = "a/b", FileName = "z", TypeName = "txt", Length = 2 };
            Root.ChangeFiles([old], [file]);
            TestApp.Run(() => View.ShowChange(new() { [old] = file }, removed: [], opened: null));
            Wait();
            PressKey(SDL_Keycode.SDLK_LEFT, SDL_Keymod.SDL_KMOD_LALT);

            await Assert.That(Shown).IsEqualTo("b: .. a Y.vmdl_c x *z.txt");
        }

        [Test]
        public async Task ListKeepsItsPlaceWhenFilesGoOrGetOtherNames()
        {
            var files = AddNumberedFiles();
            TestApp.Post(() => TestApp.Content.Act(Files, ControlAction.ScrollIntoView, row: 64));
            Wait();
            Click(Files, "158.txt");
            var first = FirstLine.Split(' ')[0];

            // Above the first visible row, the focused one, and the last one
            HashSet<PackageEntry> removed = [files[3], files[58], files[99]];
            Root.ChangeFiles(removed, []);
            TestApp.Run(() => View.ShowChange([], removed, opened: null));
            Wait();
            await Assert.That(Shown).Contains(" 157.txt *159.txt ");
            await Assert.That(Shown).DoesNotContain("[");
            await Assert.That(first).IsNotEqualTo("..");
            await Assert.That(FirstLine).Contains(first);

            var renamed = files[50];
            var renamedRow = Files.GetRows(0, Files.Total).First(static row => row.Text == "150.txt").Index;
            TestApp.Post(() => TestApp.Content.Act(Files, ControlAction.Select, row: renamedRow));
            Wait();
            renamed.FileName = "1575";
            Root.MoveFile(renamed, Root.FindFolder("a")!);

            // In the first frame, without one that has the new name at the old place
            TestApp.Run(() => View.ShowChange([], [], opened: null));
            await Assert.That(Shown).Contains(" 157.txt *[1575.txt] 159.txt ");
        }

        [Test]
        public async Task KeysGoThroughFoldersAndLeaveTheTree()
        {
            TestApp.Post(() => TestApp.Content.Act(Files, ControlAction.Focus));
            Wait();
            TestApp.Input.TypeText("a");
            PressKey(SDL_Keycode.SDLK_RETURN);
            await Assert.That(Shown).IsEqualTo("a: *.. b c");

            // The letter from the folder before doesn't count
            TestApp.Input.TypeText("b");
            Wait();
            await Assert.That(Shown).IsEqualTo("a: .. *[b] c");
            PressKey(SDL_Keycode.SDLK_RETURN);
            PressKey(SDL_Keycode.SDLK_BACKSPACE);
            await Assert.That(Shown).IsEqualTo("a: .. *b c");
            PressKey(SDL_Keycode.SDLK_UP, SDL_Keymod.SDL_KMOD_LALT);
            PressKey(SDL_Keycode.SDLK_BACKSPACE);
            await Assert.That(Shown).IsEqualTo("test.vpk: *a v.txt");
            await Assert.That(Files.IsFocused).IsTrue();
        }

        [Test]
        [Arguments("Name", "Ascending", ".. a|Y.vmdl_c|x|z.txt", ".. a|z.txt|x|Y.vmdl_c")]
        [Arguments("Size", "Descending", ".. a|Y.vmdl_c|x|z.txt", ".. a|x|z.txt|Y.vmdl_c")]
        [Arguments("Type", "Ascending", ".. a|x|z.txt|Y.vmdl_c", ".. a|Y.vmdl_c|z.txt|x")]
        public async Task EveryColumnSortsInBothDirections(string title, string direction, string expected, string turnedAround)
        {
            Click(Files, "a", count: 2);
            Click(Files, "b", count: 2);

            TestApp.Post(() => TestApp.Content.Act(TestApp.FindEntry("Sort by", Role.Dropdown), ControlAction.Set, title));
            Wait();
            await Assert.That(TestApp.FindEntry("Sort by", Role.Dropdown).Value).IsEqualTo(title);
            await Assert.That(JoinFiles()).IsEqualTo(expected);

            TestApp.Click(direction);
            Wait();
            await Assert.That(JoinFiles()).IsEqualTo(turnedAround);

            string JoinFiles() => string.Join('|', Files.GetRows(0, Files.Total).Select(static row => row.Text));
        }
    }
}
