using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using ValveResourceFormat;
using ValveResourceFormat.App.Configuration;
using ValveResourceFormat.App.FileTypes;
using ValveResourceFormat.App.Main;
using ValveResourceFormat.App.Platform;
using ValveResourceFormat.UI.Core;
using static SDL.SDL_Keycode;
using static SDL.SDL_Keymod;

namespace Tests.Viewer
{
    /// <summary>Tests of files with inner tabs.</summary>
    [NotInParallel([nameof(Settings), nameof(Automation)])]
    public sealed class ResourceViewTest : IDisposable
    {
        private readonly string Folder = Directory.CreateDirectory(Path.Combine(AppContext.BaseDirectory, $"{nameof(ResourceViewTest)}-{Guid.NewGuid()}")).FullName;

        // No test shows the picture of a viewer, and the other tabs only open once a viewer shows or fails
        private readonly TestApp TestApp = new(new TestPlatform
        {
            MakeContextWindow = static () => Task.FromException<PlatformWindow>(new InvalidOperationException("The test has no OpenGL")),
        }, new Size(900, 700));

        private InnerTabsView InnerTabs => (InnerTabsView)TestApp.App.ActiveTab.View!;

        private ControlEntry Scenes => TestApp.FindEntry("Scenes", Role.Table);

        private string Text => string.Join('\n', TestApp.FindEntry("Text", Role.TextField).GetRows(0, 1000).Select(static row => row.Text));

        public ResourceViewTest()
        {
            // Ends the search for the game in this folder
            File.WriteAllText(Path.Combine(Folder, "gameinfo.gi"), "\"GameInfo\" { }");
            TestApp.ShowMainPage();
        }

        public void Dispose()
        {
            Settings.Change(static _ => new AppConfig());
            TestApp.CloseTabs();
            TestApp.Dispose();
            Directory.Delete(Folder, recursive: true);
        }

        private void Open(string name, byte[] content)
        {
            var path = Path.Combine(Folder, name);
            File.WriteAllBytes(path, content);
            TestApp.OpenFile(path);
        }

        private ControlEntry Blocks => TestApp.FindEntry("Blocks", Role.Table);

        private ControlEntry? Dialog => TestApp.Content.Describe().Find(static entry => entry.Role == Role.Dialog);

        private void OpenFixture(string name, string fixture) => Open(name, File.ReadAllBytes(TestFixtures.Path(fixture)));

        private void ShowTab(string title)
        {
            TestApp.Click(title);
            TestApp.RunUntil(() => InnerTabs.Selected!.IsReady);
            TestApp.RunFrames();
        }

        [Test]
        public async Task TextFollowsTheSelectedScene()
        {
            OpenFixture("dev_zoo.vcdlist_c", "dev_zoo.vcdlist_c");
            var rows = Scenes.GetRows(0, Scenes.Total);
            await Assert.That(Scenes.Value).IsNull();
            await Assert.That(Text).IsEmpty();

            TestApp.Type(SDLK_HOME);
            TestApp.WaitForJobs();
            await Assert.That(Scenes.Value).IsEqualTo("dev_zoo.vcdlist");
            await Assert.That(Text).IsEqualTo(string.Concat(rows.Skip(1).Select(static row => $"{row.Text}\n")));

            TestApp.Type(SDLK_DOWN);
            TestApp.WaitForJobs();
            await Assert.That(Scenes.Value).IsEqualTo(rows[1].Text);
            await Assert.That(Text).Contains("ignorePhonemes");

            TestApp.Type(SDLK_SPACE, SDL_KMOD_LCTRL);
            TestApp.WaitForJobs();
            await Assert.That(Text).IsEmpty();

            // The list itself has no duration, which comes before every other one
            TestApp.Click("Duration (s)");
            TestApp.Click("Duration (s)");
            TestApp.WaitForJobs();
            await Assert.That(Scenes.GetRows(Scenes.Total - 1, 1).Single().Text).IsEqualTo("dev_zoo.vcdlist");
        }

        [Test]
        public async Task LoadedBlockTakesTheFocusOfTheLastOne()
        {
            using var mayLoad = new ManualResetEventSlim(true);
            using var file = new ValveResourceFormat.Resource();
            file.Read(TestFixtures.Path("lod_test.vmdl_c"));
            var blocks = BlockItem.FindAll(file, BlockType.MVTX);

            var tab = TestApp.CreateTab("File", (tab, _) => Task.FromResult<View>(new RepeatedBlocksView(tab, blocks, (_, token) =>
            {
                mayLoad.Wait(token);
                return new ViewerContent.HexDump(new byte[1000]);
            })));
            TestApp.Post(() => TestApp.App.ActiveTabs.Add(tab));
            TestApp.Load(tab);
            mayLoad.Reset();

            TestApp.Type(SDLK_DOWN);
            TestApp.Focus("Hex");
            var last = TestApp.Find("Hex");
            mayLoad.Set();
            TestApp.WaitForJobs();

            await Assert.That(TestApp.Find("Hex")).IsNotSameReferenceAs(last);
            await Assert.That(TestApp.FocusedName).IsEqualTo("Hex");
            await Assert.That(Blocks.Value).IsEqualTo("lod1");
        }

        [Test]
        public async Task ReferenceOpensTheFileOrTellsThatNoneExists()
        {
            var materials = Directory.CreateDirectory(Path.Combine(Folder, "materials", "vrf_lod_test"));
            await File.WriteAllTextAsync(Path.Combine(materials.FullName, "lod1.vmat"), "text");
            Settings.Change(config => config with { GameSearchPaths = [Folder] });
            OpenFixture("model.vmdl_c", "lod_test.vmdl_c");
            ShowTab("References");

            // The folder, and then the first file
            TestApp.Type(SDLK_DOWN);
            TestApp.Type(SDLK_DOWN);
            TestApp.Type(SDLK_RETURN);
            TestApp.RunUntil(() => Dialog != null);
            await Assert.That(Dialog!.Description).Contains("materials/vrf_lod_test/lod0.vmat");

            TestApp.Type(SDLK_RETURN);
            TestApp.WaitForJobs();
            TestApp.Type(SDLK_DOWN);
            TestApp.Type(SDLK_RETURN);
            TestApp.WaitForJobs();
            await Assert.That(TestApp.Titles).IsEqualTo("model.vmdl_c [lod1.vmat]");
        }

        [Test]
        public async Task SameReferenceInTwoPackagesOpensBothFiles()
        {
            var app = TestApp.App;
            Open("a.vpk", TestPackage.Create("same.txt", "a"u8.ToArray()));
            var first = app.ActiveTab;
            Open("b.vpk", TestPackage.Create("same.txt", "b"u8.ToArray()));
            var second = app.ActiveTab;
            TestApp.RunUntil(() => !second.IsLoading);

            // The second call of a tab is the one of a double Enter
            TestApp.Run(() =>
            {
                foreach (var tab in new[] { first, first, second })
                {
                    tab.Jobs.Start("Open file", job => app.OpenReferenceAsync("same.txt", tab.Context!, tab, job));
                }
            });
            TestApp.RunUntil(() => first.Jobs.IsIdle && second.Jobs.IsIdle);

            var opened = TestApp.OpenedTabs.Where(static tab => tab.Title == "same.txt");
            var packages = opened.Select(static tab => Path.GetFileName(tab.Context!.ParentGuiContext!.FileName)).Order();
            await Assert.That(string.Join(' ', packages)).IsEqualTo("a.vpk b.vpk");
        }

        [Test]
        public async Task KeyValuesThatCannotBeParsedShowTheirText()
        {
            Open("broken.kv3", [.. "<!-- kv3 -->\n{ name = \"caf"u8, 0xE9, 0]);

            await Assert.That(InnerTabs.Selected!.Title).IsEqualTo("KV3");
            await Assert.That(Text).IsEqualTo("<!-- kv3 -->\n{ name = \"caf\uFFFD\0");
        }

        [Test]
        public async Task ImagesAreNoViewer()
        {
            OpenFixture("images.vtxt_c", "dashboard_page_halloween2015.vxml_c");

            await Assert.That(InnerTabs.Tabs[0].Title).IsEqualTo("PANORAMA IMAGES");
            await Assert.That(InnerTabs.Selected!.Title).IsEqualTo("DATA");
        }
    }
}
