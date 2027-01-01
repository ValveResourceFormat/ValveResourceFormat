using System.Diagnostics.CodeAnalysis;
using System.Drawing;
using System.IO;
using System.Threading.Tasks;
using ValveKeyValue;
using ValvePak;
using ValveResourceFormat.App.Configuration;
using ValveResourceFormat.App.Main;
using ValveResourceFormat.App.PackageBrowser;
using ValveResourceFormat.ToolsAssetInfo;
using ValveResourceFormat.UI.Core;
using static SDL.SDL_Keycode;

namespace Tests.Viewer
{
    /// <summary>Tests of the asset info of a file, in a package with a map that refers to a script.</summary>
    [NotInParallel([nameof(Settings), nameof(Automation)])]
    public sealed class AssetInfoTest : IDisposable
    {
        private const string MapPath = "maps/cs_script_demo.vmap";

        // Not a temporary folder. The search for the game looks into all folders beside, and there can be many.
        private readonly string Folder = Directory.CreateDirectory(Path.Combine(AppContext.BaseDirectory, $"{nameof(AssetInfoTest)}-{Guid.NewGuid()}")).FullName;

        private readonly TestApp TestApp = new(new TestPlatform(), new Size(1000, 600));

        private Application App => TestApp.App;

        public AssetInfoTest()
        {
            // Ends the search for the game in this folder
            File.WriteAllText(Path.Combine(Folder, "gameinfo.gi"), "\"GameInfo\" { }");
            TestApp.ShowMainPage();
        }

        public void Dispose()
        {
            TestApp.CloseTabs();
            TestApp.Dispose();
            Directory.Delete(Folder, recursive: true);
        }

        /// <summary>Opens the package beside an asset info file.</summary>
        private void OpenPackage(byte[] assetInfo)
        {
            File.WriteAllBytes(Path.Combine(Folder, "readonly_tools_asset_info.bin"), assetInfo);
            var path = Path.Combine(Folder, "test.vpk");

            using (var package = new Package())
            {
                package.AddFile($"{MapPath}_c", "map"u8.ToArray());
                package.AddFile("chess.vjs_c", "unknown"u8.ToArray());
                package.AddFile("maps/scripts/chess.vjs_c", "script"u8.ToArray());
                package.Write(path);
            }

            TestApp.OpenFile(path);
        }

        /// <summary>Uses "View asset info" on a file of the package, and waits for the tab.</summary>
        private Tab ViewAssetInfo(Tab packageTab, string path)
        {
            var file = packageTab.Context!.CurrentPackage!.FindEntry(path)!;
            TestApp.Run(() => AssetInfoView.Open(packageTab, file));
            TestApp.RunUntil(() => !App.ActiveTab.IsLoading);
            TestApp.RunFrames();
            return App.ActiveTab;
        }

        private void OpenReference()
        {
            var references = TestApp.FindEntry("References", Role.Tree);
            TestApp.Run(() => TestApp.Content.Act(references, ControlAction.Open, row: 1));
        }

        [Test]
        public async Task TabIsTheLastOneAndHasNoFile()
        {
            OpenPackage(await File.ReadAllBytesAsync(TestFixtures.Path("readonly_tools_asset_info_v16.bin")));
            var packageTab = App.ActiveTab;
            TestApp.OpenTab("other");
            TestApp.Run(() => App.ActiveTabs.Select(packageTab));

            var tab = ViewAssetInfo(packageTab, "maps/scripts/chess.vjs_c");
            await Assert.That(TestApp.Titles).IsEqualTo("test.vpk other [chess.vjs]");
            await Assert.That(tab.Path).IsEqualTo("maps/scripts/chess.vjs");
            await Assert.That(TestApp.FocusedName).IsEqualTo("Facts");
            TestApp.Type(SDLK_F5);
            TestApp.WaitForJobs();
            await Assert.That(App.ActiveTab).IsSameReferenceAs(tab);
        }

        [Test]
        public async Task ReferencesOpenAsLongAsThePackageIsOpen()
        {
            OpenPackage(await File.ReadAllBytesAsync(TestFixtures.Path("readonly_tools_asset_info_v16.bin")));
            var packageTab = App.ActiveTab;
            var tab = ViewAssetInfo(packageTab, "maps/scripts/chess.vjs_c");

            OpenReference();
            TestApp.RunUntil(() => App.ActiveTab != tab && !App.ActiveTab.IsLoading);
            await Assert.That(App.ActiveTab.Context!.FileName).IsEqualTo($"{MapPath}_c");

            var context = packageTab.Context!;
            TestApp.Run(() => App.ActiveTabs.CloseOthers(tab));
            TestApp.RunUntilEnded(context.DisposalCompleted);
            TestApp.RunFrames();
            OpenReference();
            TestApp.RunUntil(() => TestApp.Content.TopDialog != null);
            TestApp.RunFrame();
            await Assert.That(TestApp.Content.Describe().Exists(static entry => entry.Name == $"File '{MapPath}' does not exist.")).IsTrue();
            TestApp.Type(SDLK_ESCAPE);
            await Assert.That(TestApp.Titles).IsEqualTo("[chess.vjs]");
        }

        [Test]
        public async Task FileWithoutAnAssetShowsOnlyTheFacts()
        {
            OpenPackage(await File.ReadAllBytesAsync(TestFixtures.Path("readonly_tools_asset_info_v16.bin")));
            var tab = ViewAssetInfo(App.ActiveTab, "chess.vjs_c");

            await Assert.That(tab.Title).IsEqualTo("chess.vjs_c");
            await Assert.That(TestApp.FindEntry("Facts", Role.TextField).GetRows(0, 1)[0].Text).IsEqualTo("Name: chess.vjs_c");
            await Assert.That(TestApp.Content.Describe().Exists(static entry => entry.Role is Role.Separator or Role.Tree)).IsFalse();
        }

        [Test]
        public async Task EachTabShowsTheErrorOfTheOneRead()
        {
            var assetInfo = await File.ReadAllBytesAsync(TestFixtures.Path("readonly_tools_asset_info_v16.bin"));
            OpenPackage(assetInfo[..^500]);
            var packageTab = App.ActiveTab;
            var first = ViewAssetInfo(packageTab, "maps/scripts/chess.vjs_c");
            var second = ViewAssetInfo(packageTab, "chess.vjs_c");

            await Assert.That(first.Error).IsNotNull();
            await Assert.That(second.Error).IsSameReferenceAs(first.Error);
            await Assert.That(TestApp.Content.Describe().Exists(static entry => entry.Name == "chess.vjs_c" && entry.Role == Role.Label)).IsTrue();

            TestApp.Run(() => App.ActiveTabs.Select(packageTab));
            TestApp.Click("Filters");
            TestApp.WaitForJobs();
            await Assert.That(TestApp.Find("Asset info filter").Value).IsEqualTo("No asset info");
        }

        /// <param name="version">Version of a sample. The first has subasset definitions, and the second references to subassets.</param>
        [Test]
        [Arguments(15)]
        [Arguments(16)]
        [UnconditionalSuppressMessage("Trimming", "IL2026:RequiresUnreferencedCode", Justification = "The tests are not trimmed")]
        public async Task TextHasAllPropertiesOfAnAsset(int version)
        {
            var assetInfo = new ToolsAssetInfo();
            assetInfo.Read(TestFixtures.Path($"readonly_tools_asset_info_v{version}.bin"));
            var serializer = KVSerializer.Create(KVSerializationFormat.KeyValues1Text);

            foreach (var asset in assetInfo.Files.Values)
            {
                // By reflection, which finds each property of the class
                await Assert.That(SingleAssetInfo.CreateText(asset)).IsEqualTo(serializer.SerializeWithSourceMap(asset, "Asset Info").Text);
            }
        }
    }
}
