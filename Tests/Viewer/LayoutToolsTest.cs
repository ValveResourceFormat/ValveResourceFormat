#if DEBUG
using System.Drawing;
using System.IO;
using System.Runtime.CompilerServices;
using System.Text.Json.Nodes;
using System.Threading.Tasks;
using ValveResourceFormat.App.Files;
using ValveResourceFormat.App.Mcp;
using ValveResourceFormat.App.Shell;
using ValveResourceFormat.UI.Controls;
using ValveResourceFormat.UI.Core;

namespace Tests.Viewer
{
    public sealed class LayoutToolsTest : IDisposable
    {
        private readonly TestMcpApp App = new();

        public void Dispose() => App.Dispose();

        private Task Show(Action<Ui> build) => App.App.OnUi(() => App.App.Windows[0].BuildContent = build, default);

        private static string GetGalleryFile([CallerFilePath] string file = "") => Path.Combine(file, "../../../App/Shell/Gallery.cs");

        /// <summary>Checks that the tool describes a box as the label of the overlay does.</summary>
        private async Task CheckLikeLabel(JsonNode box, int x, int y)
        {
            var label = await App.App.OnUi(() => App.App.Windows[0].Content.InspectLayout(new Point(x, y))!.Box, default);
            var place = label.Place;

            await Assert.That((string?)box["kind"]).IsEqualTo(label.Kind);
            await Assert.That((string?)box["name"] ?? string.Empty).IsEqualTo(label.Name);
            await Assert.That(box["bounds"]!.ToJsonString()).IsEqualTo($"[{place.X},{place.Y},{place.Width},{place.Height}]");
            await Assert.That(box["smallest_size"]!.ToJsonString()).IsEqualTo($"[{label.SmallestSize.Width},{label.SmallestSize.Height}]");
            await Assert.That(box["largest_size"]!.ToJsonString()).IsEqualTo($"[{label.LargestSize.Width},{label.LargestSize.Height}]".Replace($"{int.MaxValue}", "null", StringComparison.Ordinal));
            await Assert.That(box["padding"]!.ToJsonString()).IsEqualTo($"[{label.PaddingLeft},{label.PaddingTop},{label.PaddingRight},{label.PaddingBottom}]");
            await Assert.That((int)box["gap"]!).IsEqualTo(label.Gap);
            await Assert.That((bool?)box["reaches_out_of_window"] ?? false).IsEqualTo(label.ReachesOutOfWindow);
            await Assert.That((bool?)box["reaches_out_of_parent"] ?? false).IsEqualTo(label.ReachesOutOfParent);
            await Assert.That((bool?)box["clipped"] ?? false).IsEqualTo(label.IsClipped);
            await Assert.That((string?)box["source"]).IsEqualTo(label.Source?.ToString());
        }

        /// <summary>Inspects a control by name and by a point inside, and checks that both replies are the same.</summary>
        private async Task<JsonNode> Inspect(string name, string kind)
        {
            var reply = await App.Call("inspect_layout", new() { ["name"] = name, ["kind"] = kind });
            var layout = JsonNode.Parse(reply)!;
            var x = (int)layout["box"]!["bounds"]![0]! + 1;
            var y = (int)layout["box"]!["bounds"]![1]! + 1;

            await Assert.That(await App.Call("inspect_layout", new() { ["x"] = x, ["y"] = y })).IsEqualTo(reply);
            await CheckLikeLabel(layout["box"]!, x, y);
            return layout;
        }

        [Test]
        public async Task NamesTheLineOfAButtonInTheGallery()
        {
            await Show(Gallery.Build);

            var button = JsonNode.Parse(await App.Call("find_controls", new() { ["name"] = "Click me" }))![0]!;
            var layout = await Inspect("Click me", "button");
            var line = Array.FindIndex(await File.ReadAllLinesAsync(GetGalleryFile()), static text => text.Contains("ui.Button(\"Click me\")", StringComparison.Ordinal)) + 1;

            await Assert.That((string?)button["source"]).IsEqualTo($"App/Shell/Gallery.cs:{line}");
            await Assert.That((string?)layout["box"]!["source"]).IsEqualTo((string?)button["source"]);
            await Assert.That((string?)layout["around"]![0]!["kind"]).IsEqualTo("column");
            await Assert.That((string?)layout["around"]!.AsArray()[^1]!["kind"]).IsEqualTo("window");
        }

        [Test]
        public async Task DescribesAMenu()
        {
            var icon = AppIcons.Icons["Open"];
            await Show(ui =>
            {
                using (ui.TitleBar())
                using (ui.TitleRow())
                using (ui.MenuBar("Menu bar"))
                using (ui.Menu("File", icon))
                {
                    ui.MenuItem("Open", icon);
                }
            });
            await App.Call("use_control", new() { ["name"] = "File", ["action"] = "press" });

            var item = await Inspect("Open", "menuitem");
            var menu = await Inspect("File", "menu");

            await Assert.That(item["around"]!.AsArray().Count).IsEqualTo(2);
            await Assert.That(item["around"]![0]!.ToJsonString()).IsEqualTo(menu["box"]!.ToJsonString());
            await Assert.That(menu["children"]![0]!.ToJsonString()).IsEqualTo(item["box"]!.ToJsonString());
        }

        [Test]
        public async Task DescribesAnEmptyRow()
        {
            await Show(static ui => ui.OpenContainer(new LayoutStyle { Arrangement = Arrangement.Row, Width = Sizing.Grow, Height = Sizing.Fixed(20) }, "Page.cs", 7).Dispose());

            var layout = JsonNode.Parse(await App.Call("inspect_layout", new() { ["x"] = 5, ["y"] = 5 }))!;

            await CheckLikeLabel(layout["box"]!, 5, 5);
            await Assert.That(layout["box"]!.ToJsonString()).IsEqualTo("""{"kind":"row","bounds":[0,0,765,20],"unscaled_bounds":[0,0,765,20],"smallest_size":[0,20],"largest_size":[null,20],"padding":[0,0,0,0],"gap":0,"source":"Page.cs:7"}""");
        }

        [Test]
        public async Task DescribesAScaledPageThatReachesOut()
        {
            App.SetSize(new Size(900, 600), 1.5f);
            await Show(static ui =>
            {
                using (ui.OpenContainer(new LayoutStyle { Arrangement = Arrangement.Row, Padding = new Edges(2, 4, 6, 8), Gap = 10 }, "Page.cs", 1))
                {
                    ui.Add<TestBox>(Role.Viewport, "Wide", "Page.cs", 2).SetSize(1000, 30);
                    ui.Add<TestBox>(Role.Viewport, "Last", "Page.cs", 3).SetSize(50, 30);
                }

                using (ui.OpenContainer(new LayoutStyle { Width = Sizing.Fixed(60), Height = Sizing.Fixed(20), IgnoresContent = true }, "Page.cs", 4))
                {
                    ui.Add<TestBox>(Role.Viewport, "Cut", "Page.cs", 5).SetSize(120, 15);
                }
            });

            var row = JsonNode.Parse(await App.Call("inspect_layout", new() { ["x"] = 1, ["y"] = 1 }))!;
            var wide = await Inspect("Wide", "viewport");
            var cut = await Inspect("Cut", "viewport");

            await CheckLikeLabel(row["box"]!, 1, 1);
            await Assert.That((float)row["scale"]!).IsEqualTo(1.5f);
            await Assert.That(row["box"]!.ToJsonString()).IsEqualTo("""{"kind":"row","bounds":[0,0,1077,48],"unscaled_bounds":[0,0,718,32],"smallest_size":[1077,48],"largest_size":[1077,48],"padding":[3,6,9,12],"gap":15,"reaches_out_of_window":true,"reaches_out_of_parent":true,"source":"Page.cs:1"}""");
            await Assert.That(wide["box"]!.ToJsonString()).EndsWith(""","gap":0,"reaches_out_of_window":true,"source":"Page.cs:2"}""");
            await Assert.That(cut["box"]!.ToJsonString()).EndsWith(""","gap":0,"reaches_out_of_parent":true,"clipped":true,"source":"Page.cs:5"}""");
        }

        [Test]
        public async Task ErrorsNameTheReason()
        {
            await Show(static ui =>
            {
                using (ui.Hide(true))
                {
                    ui.Button("Stop");
                }
            });

            await Assert.That(await App.Call("inspect_layout", new() { ["x"] = 765, ["y"] = 5 })).IsEqualTo("ERROR The point 765, 5 is outside of the window. 'x' must be from 0 to 764, and 'y' from 0 to 463.");
            await Assert.That(await App.Call("inspect_layout", new() { ["name"] = "Stop" })).IsEqualTo("ERROR 'Stop' is hidden, so it has no place in the layout.");
            await Assert.That(await App.Call("inspect_layout", new() { ["name"] = "Nope" })).StartsWith("ERROR No control named 'Nope'.");
            await Assert.That(await App.Call("inspect_layout", new() { ["x"] = 5 })).IsEqualTo("ERROR Pass 'x' and 'y' for a point, or 'name' for a control.");
        }
    }
}
#endif
