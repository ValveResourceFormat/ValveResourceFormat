#if DEBUG
using System.Drawing;
using System.Linq;
using System.Text.Json.Nodes;
using System.Threading.Tasks;
using ValveResourceFormat.App.Drawing;
using ValveResourceFormat.App.Files;
using ValveResourceFormat.App.Main;
using ValveResourceFormat.App.Shell;
using ValveResourceFormat.App.Viewers;
using ValveResourceFormat.UI.Controls;
using ValveResourceFormat.UI.Core;

namespace Tests.Viewer
{
    /// <summary>Tests of <c>list_controls</c> and <c>set_controls</c> with a view whose buttons start jobs.</summary>
    public sealed class SidebarToolsTest : IDisposable
    {
        private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(30);

        private sealed class SidebarView(Tab tab, ColorViewer viewer) : ViewerView<ColorViewer>(tab, viewer)
        {
            private bool IsChecked;

            private Vector4 Vector;

            protected override void BuildSidebar(Ui ui)
            {
                ui.Checkbox("Check", ref IsChecked);

                using (ui.PropertyRow("Vector"))
                {
                    ui.VectorField(ref Vector, count: 3);
                }

                if (ui.Button("Ask"))
                {
                    Tab.Jobs.Start("Ask", job => new MessageDialog(MessageIcon.Warning, "Title", "Text").Ask(Tab.App.Windows[0].Content, job));
                }

                if (ui.Button("Fail"))
                {
                    Tab.Jobs.Start("Fail", static _ => throw new InvalidOperationException("Reason"));
                }

                if (ui.Button("Close the dialog"))
                {
                    Tab.Jobs.Start("Close the dialog", async job =>
                    {
                        var content = Tab.App.Windows[0].Content;
                        content.TopDialog!.Cancel();

                        // Ends after the first frame without the dialog
                        while (content.TopDialog != null)
                        {
                            await job.Wait(Task.Delay(1));
                        }

                        throw new InvalidOperationException("Reason");
                    });
                }

                if (ui.Button("Close"))
                {
                    Tab.Jobs.Start("Wait", static job => job.Wait(Task.Delay(Timeout)));
                    Tab.App.UiQueue.Post(() => Tab.App.ActiveTabs.Close(Tab));
                }
            }
        }

        private readonly TestMcpApp TestApp = new();

        private Application App => TestApp.App;

        public void Dispose() => TestApp.Dispose();

        /// <param name="isPreview">Whether the view has the sidebar of a quick preview.</param>
        private async Task Open(bool isPreview = false)
        {
            await App.UiQueue.Run(() =>
            {
                App.Windows[0].BuildContent = new MainPage(App, App.Windows[0]).Build;
                App.ActiveTabs.Add(new Tab(App, "View", AppIcons.ForExtension(""), static (tab, _) =>
                    Task.FromResult<View>(new SidebarView(tab, new ColorViewer(tab.App.Platform, tab.App.UiQueue))))
                {
                    PreviewedIn = isPreview ? App.ActiveTab : null,
                });
                return true;
            });
        }

        /// <param name="changes">Array in JSON.</param>
        private Task<string> Change(string changes)
            => TestApp.Call("set_controls", new JsonObject { ["changes"] = JsonNode.Parse(changes) }).WaitAsync(Timeout);

        /// <summary>Reads the value of each control that has one.</summary>
        private async Task<string> ReadValues()
        {
            var groups = JsonNode.Parse(await TestApp.Call("list_controls", []).WaitAsync(Timeout))!.AsArray();
            var controls = groups.SelectMany(static group => group!["controls"]!.AsArray());
            return string.Join(' ', controls.Select(static control => control!["value"]?.ToJsonString()).OfType<string>());
        }

        [Test]
        [Arguments("""{"name":"Nope"}""", "Change 2 of 3", "'Nope'")]
        [Arguments("""{"name":"Vector","value":[1,2]}""", "Change 2 of 3", "3 numbers")]
        [Arguments("""{"name":"Fail"}""", "InvalidOperationException", "Reason")]
        public async Task CallEndsWithTheFirstChangeThatFails(string change, string expected, string reason)
        {
            await Open();
            var reply = await Change($$"""[{"name":"check","value":true},{{change}},{"name":"Vector","value":[1,2,3]}]""");

            await Assert.That(reply).Contains(expected).And.Contains(reason);
            await Assert.That(await ReadValues()).IsEqualTo("true [0,0,0]");
        }

        [Test]
        public async Task CallEndsWhenItsTabCloses()
        {
            await Open();
            await Assert.That(await Change("""[{"name":"Close"}]""")).Contains("No tab with id");
        }

        /// <summary>The work of a change closes a dialog that was open before, and fails later.</summary>
        [Test]
        public async Task CallWaitsForWorkThatClosesAnEarlierDialog()
        {
            await Open();
            await Change("""[{"name":"Ask"}]""");
            await Assert.That(await Change("""[{"name":"Close the dialog"}]""")).Contains("Reason");
        }

        [Test]
        public async Task ChangesGoOnBehindTheDialogsThatTheyOpen()
        {
            await Open();
            var reply = await Change("""[{"name":"Ask"},{"name":"Ask"},{"name":"Vector","value":[1,-2.5,3]}]""");

            await Assert.That(JsonNode.Parse(reply)!["controls"]!.AsArray().Count).IsEqualTo(2);
            await Assert.That(await ReadValues()).IsEqualTo("false [1,-2.5,3]");
        }

        [Test]
        public async Task NarrowPreviewKeepsItsSidebar()
        {
            await Open(isPreview: true);
            var wide = await TestApp.Call("list_controls", []).WaitAsync(Timeout);
            await Assert.That((string?)JsonNode.Parse(wide)![0]!["controls"]![0]!["name"]).IsEqualTo("View");

            App.Windows[0].PlatformWindow.RequestFrame(new Size(400, 464), 1);
            await Assert.That(await Change("""[{"name":"Check","value":true}]""")).DoesNotContain("hidden");
            await Assert.That(await ReadValues()).StartsWith("true");
        }
    }
}
#endif
