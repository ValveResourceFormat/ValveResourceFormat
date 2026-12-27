#if DEBUG
using System.Linq;
using System.Text.Json.Nodes;
using System.Threading.Tasks;
using ValveResourceFormat.App.Files;
using ValveResourceFormat.App.Main;
using ValveResourceFormat.App.Mcp;
using ValveResourceFormat.UI.Controls;
using ValveResourceFormat.UI.Core;

namespace Tests.Viewer
{
    public sealed class ControlToolsTest : IDisposable
    {
        private readonly TestMcpApp App = new();
        private string Text = string.Empty;
        private int Presses;

        public void Dispose() => App.Dispose();

        /// <summary>Shows a page with a button, a field in a row, and a text.</summary>
        private Task ShowPage() => App.App.OnUi(() => App.App.Windows[0].BuildContent = ui =>
        {
            using (ui.Column())
            {
                ui.GroupName = "World";

                if (ui.Button("Run"))
                {
                    Presses++;
                }

                using (ui.Row("File name:"))
                {
                    ui.TextField("", ref Text);
                }

                using (ui.Hide(true))
                {
                    ui.Button("Stop");
                }
            }

            ui.Label($"Pressed {Presses} times");
        }, default);

        [Test]
        public async Task PressesAButtonAndFillsAField()
        {
            await ShowPage();

            var button = await App.Call("use_control", new() { ["name"] = "run", ["action"] = "press" });
            var field = await App.Call("use_control", new() { ["name"] = "File name", ["kind"] = "textbox", ["action"] = "set", ["value"] = "map.vmap" });
            var label = await App.Call("find_controls", new() { ["name"] = "Pressed 1 times" });
            var fields = JsonNode.Parse(await App.Call("find_controls", new() { ["kind"] = "textbox" }))!.AsArray();

            await Assert.That(button).StartsWith("""{"kind":"button","name":"Run","group":"World","bounds":[""");
            await Assert.That(field).StartsWith("""{"kind":"textbox","name":"File name","group":"World","value":"map.vmap","bounds":[""");
            await Assert.That(label).StartsWith("""[{"kind":"text","name":"Pressed 1 times","bounds":[""");
            await Assert.That(fields.Count).IsEqualTo(1);
            await Assert.That((string)fields[0]!["value"]!).IsEqualTo("map.vmap");
            await Assert.That(Presses).IsEqualTo(1);
        }

        [Test]
        public async Task FlagsAndEmptyValuesAreListed()
        {
            await ShowPage();

            var field = await App.Call("use_control", new() { ["name"] = "File name", ["action"] = "focus" });
            var hidden = await App.Call("find_controls", new() { ["name"] = "Stop" });
            var nothing = await App.Call("find_controls", new() { ["name"] = "Nope" });

            await Assert.That(field).StartsWith("""{"kind":"textbox","name":"File name","group":"World","value":"","focused":true,"bounds":[""");
            await Assert.That(hidden).StartsWith("""[{"kind":"button","name":"Stop","group":"World","hidden":true,"source":"Tests/Viewer/ControlToolsTest.cs:""");
            await Assert.That(nothing).IsEqualTo("[]");
        }

        [Test]
        public async Task TabsHaveAPositionInTheirBar()
        {
            Tab[] tabs = [CreateTab("a"), CreateTab("b"), CreateTab("c")];
            await App.App.OnUi(() => App.App.Windows[0].BuildContent = ui => ui.TabBar("Tabs", tabs, tabs[1]), default);

            var second = await App.Call("find_controls", new() { ["name"] = "b" });
            var third = await App.Call("find_controls", new() { ["name"] = "c" });

            await Assert.That(second).StartsWith("""[{"kind":"tab","name":"b","selected":true,"position":2,"total":3,"bounds":[""");
            await Assert.That(third).StartsWith("""[{"kind":"tab","name":"c","position":3,"total":3,"bounds":[""");

            Tab CreateTab(string title) => new(App.App, title, title, AppIcons.ForExtension("txt"), static (_, _) => throw new InvalidOperationException());
        }

        [Test]
        public async Task ActionThatAUserCannotDoFails()
        {
            await ShowPage();

            await Assert.That(await App.Call("use_control", new() { ["name"] = "Stop", ["action"] = "press" })).IsEqualTo("ERROR 'Stop' is hidden, so a user cannot change it.");
            await Assert.That(await App.Call("use_control", new() { ["name"] = "Run", ["action"] = "submit" })).IsEqualTo("ERROR 'Run' has no action 'submit'.");
            await Assert.That(await App.Call("use_control", new() { ["name"] = "Run" })).IsEqualTo("ERROR Missing 'action'.");
            await Assert.That(await App.Call("use_control", new() { ["name"] = "Run", ["action"] = "press", ["index"] = "first" })).IsEqualTo("ERROR 'index' must be an integer, got \"first\".");

            var unknownKind = await App.Call("find_controls", new() { ["kind"] = "label" });
            await Assert.That(unknownKind).StartsWith("ERROR 'kind' must be one of ");
            await Assert.That(unknownKind).Contains("textbox");
        }

        [Test]
        public async Task ScrollsToADisabledControlAndSaysWhenNothingScrolls()
        {
            await App.App.OnUi(() => App.App.Windows[0].BuildContent = static ui =>
            {
                using (ui.Scroll("Area"))
                {
                    ui.Add<TestBox>(Role.Icon, "Box", nameof(ControlToolsTest), 1).SetSize(50, 1000);

                    using (ui.Disable(true, "The reason"))
                    {
                        ui.Button("Disabled");
                    }
                }
            }, default);

            var button = await App.Call("use_control", new() { ["name"] = "Disabled", ["action"] = "scroll_into_view" });
            var press = await App.Call("use_control", new() { ["name"] = "Disabled", ["action"] = "press" });
            await App.Call("use_control", new() { ["name"] = "Area", ["action"] = "page_down" });
            var end = await App.Call("use_control", new() { ["name"] = "Area", ["action"] = "page_down" });
            var area = JsonNode.Parse(await App.Call("find_controls", new() { ["name"] = "Area" }))![0]!;

            await Assert.That(button).StartsWith("""{"kind":"button","name":"Disabled","description":"The reason","disabled":true,"bounds":[""");
            await Assert.That(press).IsEqualTo("ERROR 'Disabled' is disabled, so a user cannot change it.");
            await Assert.That(end).IsEqualTo("ERROR 'Area' does not scroll any further.");
            await Assert.That((int)area["scroll"]![0]!).IsEqualTo((int)area["scroll"]![1]!);
        }

        [Test]
        public async Task WaitsForAControlThatShowsLater()
        {
            await ShowPage();

            var waiting = App.Call("find_controls", new() { ["name"] = "Pressed 1 times", ["wait"] = 60 });
            await App.App.OnUi(() => Presses++, default);
            var found = await waiting;
            var nothing = await App.Call("find_controls", new() { ["name"] = "Pressed 2 times", ["wait"] = 1 });

            await Assert.That(found).StartsWith("""[{"kind":"text","name":"Pressed 1 times",""");
            await Assert.That(nothing).IsEqualTo("[]");
        }

        [Test]
        public async Task SchemaListsTheKinds()
        {
            var (_, body) = await App.Send("""{"id":1,"method":"tools/list"}""");
            var tools = JsonNode.Parse(body)!["result"]!["tools"]!.AsArray();
            var kind = tools.Single(tool => (string)tool!["name"]! == "find_controls")!["inputSchema"]!["properties"]!["kind"]!;
            var names = kind["enum"]!.AsArray().Select(name => (string?)name).ToList();

            await Assert.That(names).Contains("text");
            await Assert.That(names).Contains("textbox");
            await Assert.That(names).DoesNotContain((string?)null);
        }
    }
}
#endif
