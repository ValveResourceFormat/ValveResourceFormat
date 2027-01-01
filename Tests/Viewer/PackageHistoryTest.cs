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
    /// <summary>Tests of the path box, and of Back and Forward in a package.</summary>
    public sealed class PackageHistoryTest : IDisposable
    {
        private readonly TestApp TestApp = new(new TestPlatform(), new Size(900, 600));

        private ControlEntry Tree => TestApp.FindEntry("Folders", Role.Tree);

        private ControlEntry Files => TestApp.FindEntry("Files", Role.ListBox);

        private List<RowEntry> Rows => Files.GetRows(0, Files.Total);

        /// <summary>Path box, first visible row and focused row.</summary>
        private string Place
        {
            get
            {
                var first = Rows.First(static row => row.Bounds != null).Text;
                var focused = Rows.FirstOrDefault(static row => row.IsFocused)?.Text;
                return $"{TestApp.FindEntry("Path", Role.TextField).Value}|{first}|{focused}";
            }
        }

        public PackageHistoryTest()
        {
            var root = new PackageFolder("test.vpk", null);
            AddFile(root, " ", "door");
            AddFile(root, "many/a", "door");
            AddFile(root, "many/b/c", "window");

            for (var i = 0; i < 100; i++)
            {
                AddFile(root, "many", $"{i:000}");
            }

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

        private static void AddFile(PackageFolder root, string folder, string name)
            => root.AddFile(new PackageEntry { DirectoryName = folder, FileName = name, TypeName = "txt" });

        private void Wait()
        {
            TestApp.RunFrame();
            TestApp.RunUntil(() => TestApp.App.ActiveTab.Jobs.IsIdle);
            TestApp.RunFrames();
        }

        private void PressKey(SDL_Keycode key, SDL_Keymod modifiers = SDL_Keymod.SDL_KMOD_NONE)
        {
            TestApp.Input.Type(key, modifiers);
            Wait();
        }

        private void Act(ControlEntry entry, ControlAction action, string? value = null, string? row = null)
        {
            int? index = row == null ? null : entry.GetRows(0, entry.Total).Find(item => item.Text == row)!.Index;
            TestApp.Post(() => TestApp.Content.Act(entry, action, value, index));
            Wait();
        }

        private void EnterPath(string path)
        {
            Act(TestApp.FindEntry("Path", Role.TextField), ControlAction.Set, path);
            Act(TestApp.FindEntry("Path", Role.TextField), ControlAction.Submit);
        }

        [Test]
        [Arguments("many\\b/c/", "c", "..", "many/b/c/")]
        [Arguments("/many/a/door.txt", "door.txt", "..", "many/a/")]
        [Arguments("many/none/a", "many", "..", "many/")]
        [Arguments("MANY", "test.vpk", "many", "")]
        [Arguments("", "test.vpk", "many", "")]
        public async Task PathLeadsToTheDeepestFolder(string path, string selected, string firstRow, string reached)
        {
            EnterPath("many/b");
            EnterPath(path);

            await Assert.That(Tree.Value).EndsWith(selected);
            await Assert.That(Rows[0].Text).StartsWith(firstRow);
            await Assert.That(TestApp.FindEntry("Path", Role.TextField).Value).IsEqualTo(reached);
        }

        [Test]
        public async Task FoldersComeBackWhereTheyWereLeft()
        {
            Act(Files, ControlAction.Open, row: "many");
            TestApp.Input.MoveTo(Files.Control);
            TestApp.Input.TurnWheel(-3);
            Wait();
            var before = Place;
            await Assert.That(before).DoesNotContain("|..|");

            // From the tree, a folder shows from the start
            Act(Tree, ControlAction.Select, row: "a");
            await Assert.That(Place).IsEqualTo("many/a/|.. many|.. many");

            // The button of the mouse acts on release, wherever the focus is. The folder that was left scrolls into view.
            TestApp.Input.MoveTo(TestApp.Find("Search text"));
            TestApp.Input.Press(SDLButton.SDL_BUTTON_X1);
            Wait();
            await Assert.That(Place).StartsWith("many/a/");
            TestApp.Input.Release(SDLButton.SDL_BUTTON_X1);
            Wait();
            await Assert.That(Place).IsEqualTo("many/|..|a");
            await Assert.That(Files.Value).IsNull();

            // Without a row for the folder that was left, the list is where it was
            TestApp.Input.MoveTo(Files.Control);
            TestApp.Input.TurnWheel(-3);
            Wait();
            before = Place;
            Act(Tree, ControlAction.Select, row: Tree.GetRows(0, 1)[0].Text);
            Act(Tree, ControlAction.Focus);
            PressKey(SDL_Keycode.SDLK_LEFT, SDL_Keymod.SDL_KMOD_LALT);
            await Assert.That(Place).IsEqualTo(before);

            // Up is a new step to the place of the last visit
            Act(Files, ControlAction.Open, row: "b");
            Act(Files, ControlAction.Focus);
            PressKey(SDL_Keycode.SDLK_BACKSPACE);
            await Assert.That(Place).IsEqualTo("many/|..|b");
            await Assert.That(TestApp.Find("Forward").IsEnabled).IsFalse();
            PressKey(SDL_Keycode.SDLK_AC_BACK);
            await Assert.That(Place).StartsWith("many/b/");
        }

        [Test]
        public async Task FocusedRowIsInViewAfterAnotherOrder()
        {
            Act(Files, ControlAction.Open, row: "many");
            var focused = Rows[^5].Text;
            Act(Files, ControlAction.Select, row: focused);
            Act(Tree, ControlAction.Select, row: Tree.GetRows(0, 1)[0].Text);
            TestApp.Click("Ascending");
            Wait();
            Act(TestApp.FindEntry("Back", Role.Button), ControlAction.Press);

            var row = Rows.First(static row => row.IsFocused);
            await Assert.That(row.Text).IsEqualTo(focused);
            await Assert.That(row.Bounds).IsNotNull();
        }
    }
}
