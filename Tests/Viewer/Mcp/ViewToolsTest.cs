#if DEBUG
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using ValveResourceFormat.App.Drawing;
using ValveResourceFormat.App.Main;
using ValveResourceFormat.App.Mcp;
using ValveResourceFormat.App.Shell;

namespace Tests.Viewer
{
    /// <summary>Tests of the tools that wait for frames of a viewer.</summary>
    public sealed class ViewToolsTest : IDisposable
    {
        private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(30);

        private readonly TestMcpApp TestApp = new();

        private Application App => TestApp.App;

        public void Dispose() => TestApp.Dispose();

        private async Task<ColorViewer> OpenViewer()
        {
            await App.UiQueue.Run(() =>
            {
                App.Windows[0].BuildContent = new MainPage(App, App.Windows[0]).Build;
                GalleryViewerView.Open(App);
                return true;
            });

            // Waits for the load
            await TestApp.Eval("return 1;");
            return (ColorViewer)await App.UiQueue.Run(() => TabFinder.GetViewer(App.ActiveTab!)!);
        }

        /// <summary>Minimizes the window, so that the viewer draws only for the tools.</summary>
        /// <returns>Number of frames so far.</returns>
        private async Task<long> Minimize(ColorViewer viewer)
        {
            App.Windows[0].PlatformWindow.IsMinimized = true;
            App.UiQueue.Wake();
            await Assert.That(SpinWait.SpinUntil(() => viewer.Pictures.IsHidden, Timeout)).IsTrue();

            // The UI thread can still be deleting the pictures
            await App.UiQueue.Run(() => true);
            return await viewer.Queue.Run(() => viewer.PaintedFrames);
        }

        [Test]
        public async Task MinimizedWindowDrawsExactlyTheFramesOfATool()
        {
            var viewer = await OpenViewer();
            var before = await Minimize(viewer);
            var reply = await TestApp.Call("screenshot", new JsonObject { ["settle_frames"] = 4 }).WaitAsync(Timeout);

            await Assert.That((int?)JsonNode.Parse(reply)!["width"] > 0).IsTrue();
            await Assert.That(await viewer.Queue.Run(() => viewer.PaintedFrames)).IsEqualTo(before + 5);
        }

        [Test]
        [Arguments("cancel", "The call was cancelled.")]
        [Arguments("close", "No tab with id")]
        [Arguments("fail", "Error while rendering: ")]
        public async Task CallThatWaitsForFramesEndsAtOnce(string reason, string expected)
        {
            var viewer = await OpenViewer();
            await App.UiQueue.Run(() =>
            {
                viewer.Delay.Set(100);
                return true;
            });

            var before = await Minimize(viewer);
            var call = TestApp.Call("screenshot", new JsonObject { ["settle_frames"] = 200 }, id: 2);

            while (await viewer.Queue.Run(() => viewer.PaintedFrames) == before)
            {
                await Assert.That(call.IsCompleted).IsFalse();
            }

            switch (reason)
            {
                case "cancel":
                    await TestApp.Send("""{"method":"notifications/cancelled","params":{"requestId":2}}""");
                    break;

                case "close":
                    App.UiQueue.Post(() => App.ActiveTabs.Close(App.ActiveTab!));
                    break;

                default:
                    // No duration, so the next frame throws
                    App.UiQueue.Post(() => viewer.Delay.Set(float.NaN));
                    break;
            }

            // All frames would take 20 seconds
            await Assert.That(await call.WaitAsync(TimeSpan.FromSeconds(10))).StartsWith(expected);
        }
    }
}
#endif
