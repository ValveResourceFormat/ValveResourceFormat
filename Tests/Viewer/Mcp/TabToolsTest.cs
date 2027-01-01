#if DEBUG
using System.IO;
using System.Linq;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using ValvePak;
using ValveResourceFormat.App.Configuration;
using ValveResourceFormat.App.Files;
using ValveResourceFormat.App.FileTypes;
using ValveResourceFormat.App.Main;
using ValveResourceFormat.App.Mcp;
using ValveResourceFormat.UI.Base;

namespace Tests.Viewer
{
    [NotInParallel(nameof(Settings))]
    public sealed class TabToolsTest : IDisposable
    {
        private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(30);

        private readonly string Folder = Directory.CreateTempSubdirectory(nameof(TabToolsTest)).FullName;
        private readonly string PackagePath;

        private readonly TestMcpApp TestApp;

        /// <summary>Gate that every load goes through, also after a cancel. Closed while a test holds it.</summary>
        private readonly SemaphoreSlim LoadGate = new(1);

        public TabToolsTest()
        {
            // Ends the search for the game in this folder
            File.WriteAllText(Path.Combine(Folder, "gameinfo.gi"), "\"GameInfo\" { }");

            PackagePath = Path.Combine(Folder, "outer.vpk");
            File.WriteAllBytes(PackagePath, TestPackage.Create("maps/inner.vpk", TestPackage.Create("a.txt", "Text"u8.ToArray())));
            TestApp = new TestMcpApp(LoadAsync);
        }

        public void Dispose()
        {
            TestApp.Dispose();
            LoadGate.Dispose();
            Directory.Delete(Folder, recursive: true);
        }

        private async Task<IViewer> LoadAsync(VrfGuiContext context, CancellationToken cancellationToken)
        {
            await LoadGate.WaitAsync(CancellationToken.None);
            LoadGate.Release();
            return await ViewerFactory.CreateAndLoadAsync(context, cancellationToken);
        }

        private Task<string> Open(string link, int id = 1) => TestApp.Call("open_file", new JsonObject { ["path"] = link }, id);

        [Test]
        public async Task PackagesOfALinkCloseWithTheLastTab()
        {
            var opened = JsonNode.Parse(await Open($"vpk:{PackagePath}:maps/inner.vpk:a.txt"))!;
            var tab = (int)opened["tab"]!;
            await Assert.That((string?)opened["viewer"]).IsEqualTo(nameof(ByteViewer));

            var innerPackage = (await TestApp.App.UiQueue.Run(() => TestApp.App.ActiveTab.Context!.ParentGuiContext))!;
            var outerPackage = innerPackage.ParentGuiContext!;

            // The only tab closes right after its replacement has opened, which needs the same packages
            var reopened = JsonNode.Parse(await TestApp.Call("reload_tab", []))!;
            await Assert.That((int)reopened["replaced"]!).IsEqualTo(tab);

            var listed = JsonNode.Parse(await TestApp.Call("list_package", []))!;
            await Assert.That((string?)listed["files"]![0]!["path"]).IsEqualTo("a.txt");
            await Assert.That(innerPackage.DisposalCompleted.IsCompleted).IsFalse();

            await TestApp.Call("close_tab", []);
            await outerPackage.DisposalCompleted.WaitAsync(Timeout);
        }

        [Test]
        public async Task CallThatWaitsForALoadEndsWithTheTabOrACancel()
        {
            await LoadGate.WaitAsync();

            var closed = Open(PackagePath);
            await WaitForTab();
            await TestApp.App.UiQueue.Run(() =>
            {
                TestApp.App.ActiveTabs.Close(TestApp.App.ActiveTab);
                return true;
            });
            await Assert.That(await closed.WaitAsync(Timeout)).Contains("No tab with id");

            var cancelled = Open(PackagePath, id: 2);
            var tab = await WaitForTab();
            await TestApp.Send("""{"method":"notifications/cancelled","params":{"requestId":2}}""");
            await Assert.That(await cancelled.WaitAsync(Timeout)).IsEqualTo("The call was cancelled.");

            // Only the call has ended, and the load goes on
            var listing = TestApp.Call("list_package", []);
            LoadGate.Release();
            await Assert.That(await listing.WaitAsync(Timeout)).Contains("maps/inner.vpk");
            await Assert.That(await TestApp.App.UiQueue.Run(() => TestApp.App.Pane.AllTabs.Last())).IsSameReferenceAs(tab);
        }

        [Test]
        public async Task CancelledCallCancelsTheJob()
        {
            using var cancelling = new CancellationTokenSource();
            var started = new TaskCompletionSource<Job>(TaskCreationOptions.RunContinuationsAsynchronously);

            var call = TestApp.App.RunJob("Wait", async job =>
            {
                started.SetResult(job);
                await job.Delay(System.Threading.Timeout.InfiniteTimeSpan);
                return true;
            }, cancelling.Token);

            var job = await started.Task.WaitAsync(Timeout);
            await cancelling.CancelAsync();

            await Assert.That(async () => await call).Throws<OperationCanceledException>();
            await job.Ended.WaitAsync(Timeout);
            await Assert.That(job.IsCancelled).IsTrue();
        }

        /// <summary>Waits until a call has opened a tab.</summary>
        private async Task<Tab> WaitForTab()
        {
            using var limit = new CancellationTokenSource(Timeout);

            while (true)
            {
                limit.Token.ThrowIfCancellationRequested();

                if (await TestApp.App.UiQueue.Run(() => TestApp.App.ActiveTab) is { IsPinned: false } tab)
                {
                    return tab;
                }
            }
        }
    }
}
#endif
