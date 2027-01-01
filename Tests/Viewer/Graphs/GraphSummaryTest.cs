using System.Linq;
using System.Threading.Tasks;
using ValveResourceFormat.App.Graphs;
using ValveResourceFormat.Graphs;

namespace Tests.Viewer
{
    /// <summary>Tests of what the sidebar says about a graph.</summary>
    public sealed class GraphSummaryTest
    {
        /// <summary>A row of the legend needs its color at the same kind of part, such as a header. Types that differ only in case are one type.</summary>
        [Test]
        public async Task LegendHasOnlyTheColorsOfTheGraph()
        {
            var document = new GraphDocument();
            var source = document.AddNode(new GraphNode { Title = "Source", Subtitle = "same", Category = GraphHue.Blue });
            var target = document.AddNode(new GraphNode { Title = "Target", Subtitle = "Same", BodyTint = GraphHue.Green, Hidden = true });
            var output = source.AddOutput("Out", GraphHue.Orange);
            document.Connect(output, target.AddInput("In", GraphHue.Orange), dashed: true);
            target.AddInput("Free", GraphHue.Cyan);

            document.Legend.Add(new("Header", GraphHue.Blue));
            document.Legend.Add(new("Header of no node", GraphHue.Cyan));
            document.Legend.Add(new("Tint", GraphHue.Green, GraphLegendKind.BodyTint));
            document.Legend.Add(new("Tint of no node", GraphHue.Blue, GraphLegendKind.BodyTint));
            document.Legend.Add(new("Dashed wire", GraphHue.Orange, GraphLegendKind.DashedWire));
            document.Legend.Add(new("Solid instead of dashed", GraphHue.Cyan, GraphLegendKind.DashedWire));
            document.Legend.Add(new("Socket without a wire", GraphHue.Cyan, GraphLegendKind.Wire));
            document.Legend.Add(new("Wire in the color of a header", GraphHue.Blue, GraphLegendKind.Wire));

            var summary = GraphSummary.Create(document);

            await Assert.That(string.Join(", ", summary.Lines.Select(static entry => entry.Label))).IsEqualTo("Dashed wire, Socket without a wire");
            await Assert.That(string.Join(", ", summary.NodeColors.Select(static entry => entry.Label))).IsEqualTo("Header, Tint");
            await Assert.That(summary.Types).IsEmpty();
        }
    }
}
