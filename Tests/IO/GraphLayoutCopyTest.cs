using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using ValveResourceFormat;
using ValveResourceFormat.Graphs;
using ValveResourceFormat.ResourceTypes;

namespace Tests.IO
{
    public class GraphLayoutCopyTest
    {
        /// <summary>Builds a graph with loops, dashed wires and a hidden node, which the layout can finish without a time limit.</summary>
        private static GraphDocument CreateGraph()
        {
            using var resource = new Resource();
            resource.Read(TestFixtures.Path("viewmodel_inspects.vnmgraph+ak47.vnmgraph_c"));

            var document = new GraphDocument();
            var builder = new NmGraphBuilder(((BinaryKV3)resource.DataBlock!).Data)
            {
                DrawStateMachines = true,
                DrawParameterWires = true,
            };
            builder.Build(document);
            document.LayoutOptions.LayoutBudgetMs = 0;
            document.Nodes[5].Hidden = true;
            return document;
        }

        /// <summary>Lists the places of the nodes in creation order, and the routes of the wires.</summary>
        private static string Describe(GraphDocument document)
        {
            var places = document.Nodes.OrderBy(static node => node.Sequence).Select(static node => $"{node.Sequence} {node.Position}");
            var routes = document.Wires.Select(wire => string.Join(' ', document.Geometry.TryRouteOf(wire)?.Waypoints ?? []));
            return string.Join('\n', places.Concat(routes));
        }

        [Test]
        public async Task CopyGetsTheSameLayout()
        {
            var document = CreateGraph();
            var opened = Describe(document);
            var copy = document.CopyForLayout();
            copy.LayoutNodesPacked();
            await Assert.That(Describe(document)).IsEqualTo(opened);

            // Changes the z-order
            document.SelectNode(document.Nodes[3]);
            document.TakeLayout(copy);
            var taken = Describe(document);
            document.LayoutNodesPacked();
            await Assert.That(taken).IsEqualTo(Describe(document));
        }

        /// <summary>The passes start from the routes and places of the original. A cancel ends them without an exception.</summary>
        [Test]
        public async Task CopyIsReducedFromTheSamePlaces()
        {
            var document = CreateGraph();
            document.LayoutNodesPacked();
            document.Nodes[8].Position += new Vector2(40, 900);
            var moved = Describe(document);

            var copy = document.CopyForLayout();
            copy.ReduceVisualComplexity(new CancellationToken(canceled: true));
            document.TakeLayout(copy);
            await Assert.That(Describe(document)).IsEqualTo(moved);

            copy = document.CopyForLayout();
            copy.ReduceVisualComplexity();
            document.ReduceVisualComplexity();
            await Assert.That(Describe(copy)).IsEqualTo(Describe(document));
            await Assert.That(Describe(document)).IsNotEqualTo(moved);
        }
    }
}
