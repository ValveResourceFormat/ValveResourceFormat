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

        private ControlEntry Tree => TestApp.FindEntry("Folders", Role.Tree);

        private ControlEntry Files => TestApp.FindEntry("Files", Role.Table);

        /// <summary>Selected row of the tree, and the rows of the list. The selected one is in brackets, and the focused one has a star.</summary>
        private string Shown => $"{Tree.Value}: {string.Join(' ', Files.GetRows(0, Files.Total).Select(Describe))}";

        public PackageViewTest()
        {
            var root = new PackageFolder("test.vpk", null);

            AddFile(root, "a/b", "z", "txt", 1);
            AddFile(root, "a/b", "Y", "vmdl_c", 2000);
            AddFile(root, "a/b", "x", " ", 1);
            AddFile(root, "a/c", "w", "txt", 5);
            AddFile(root, " ", "v", "txt", 1);
            root.Sort();
            TestApp.ShowMainPage();
            var tab = new Tab(TestApp.App, "Package", AppIcons.Icons["File"], (tab, _) => Task.FromResult<View>(new PackageView(tab, root)))
            {
                Context = new VrfGuiContext("test.vpk", null),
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
            tree.ShowChange(opened: null);
            tree.Reveal(folder, opens: true);

            await Assert.That(tree.Reveal(file)).IsFalse();
            await Assert.That(tree.SelectedRow).IsEqualTo(selected);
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
        [Arguments("Name", 0, "ascending", ".. a|Y.vmdl_c|x|z.txt")]
        [Arguments("Name", 1, "descending", ".. a|z.txt|x|Y.vmdl_c")]
        [Arguments("Size", 1, "descending", ".. a|Y.vmdl_c|x|z.txt")]
        [Arguments("Size", 2, "ascending", ".. a|x|z.txt|Y.vmdl_c")]
        [Arguments("Type", 1, "ascending", ".. a|x|z.txt|Y.vmdl_c")]
        [Arguments("Type", 2, "descending", ".. a|Y.vmdl_c|z.txt|x")]
        public async Task EveryColumnSortsInBothDirections(string title, int clicks, string direction, string expected)
        {
            Click(Files, "a", count: 2);
            Click(Files, "b", count: 2);

            for (var i = 0; i < clicks; i++)
            {
                TestApp.Input.Click(TestApp.Find(title));
                Wait();
            }

            await Assert.That(TestApp.Find(title).Value).IsEqualTo(direction);
            await Assert.That(string.Join('|', Files.GetRows(0, Files.Total).Select(static row => row.Text))).IsEqualTo(expected);
        }
    }
}
