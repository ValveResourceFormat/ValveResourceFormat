using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging.Abstractions;
using ValveResourceFormat.App.Drawing;
using ValveResourceFormat.App.Graphs;
using ValveResourceFormat.Graphs;
using ValveResourceFormat.IO;
using ValveResourceFormat.Renderer;
using ValveResourceFormat.UI.Base;

namespace Tests.Viewer
{
    /// <summary>Tests of the nodes that a graph shows after the filter, the search and the items of the menu.</summary>
    public sealed class GraphVisibilityTest
    {
        /// <summary>Viewer that is never started, so the test runs the posted work.</summary>
        private sealed class TestGraphViewer(ViewerSetup setup) : GLGraphViewer(setup)
        {
            private GraphDocument Document = new();

            public string? Selected => Document.Selection.PrimaryNode?.Title;

            protected override void BuildGraph(GraphDocument document, CancellationToken cancellationToken)
            {
                Document = document;
                AddNodes(document);
            }

            /// <summary>Goes to the next match, and lists the visible nodes.</summary>
            public string FindNext(string text)
            {
                SearchText.Set(text);
                FindNext();
                Queue.RunPending();
                return GetShown(Document);
            }
        }

        /// <summary>Adds the chain "a1", "b2", "a3", the wire from "b4" to "c5", and "note" without a subtitle.</summary>
        private static void AddNodes(GraphDocument document)
        {
            var first = AddNode(document, "a1", "a");
            var second = AddNode(document, "b2", "b");
            var third = AddNode(document, "a3", "a");
            var fourth = AddNode(document, "b4", "b");
            var fifth = AddNode(document, "c5", "c");
            document.AddNode(new GraphNode { Title = "note" });
            document.Connect(first.Outputs[0], second.Inputs[0]);
            document.Connect(second.Outputs[0], third.Inputs[0]);
            document.Connect(fourth.Outputs[0], fifth.Inputs[0]);
        }

        private static GraphNode AddNode(GraphDocument document, string title, string type)
        {
            var node = document.AddNode(new GraphNode { Title = title, Subtitle = type });
            node.AddInput("In", GraphHue.Cyan);
            node.AddOutput("Out", GraphHue.Orange);
            return node;
        }

        /// <summary>Lists the titles of the visible nodes.</summary>
        private static string GetShown(GraphDocument document)
            => string.Join(' ', document.Nodes.Where(static node => !node.Hidden).Select(static node => node.Title).Order());

        /// <summary>The last action decides, except for a node without a subtitle, which the filter never changes.</summary>
        [Test]
        public async Task LastActionDecides()
        {
            var document = new GraphDocument();
            AddNodes(document);
            var second = document.Nodes.Single(static node => node.Title == "b2");
            var fifth = document.Nodes.Single(static node => node.Title == "c5");

            document.SetSubtitleFilter(["a", "c"]);
            await Assert.That(GetShown(document)).IsEqualTo("a1 a3 c5 note");
            document.Isolate(second, GraphIsolateMode.Chain);
            await Assert.That(GetShown(document)).IsEqualTo("a1 a3 b2");
            document.Isolate(second, GraphIsolateMode.Downstream);
            await Assert.That(GetShown(document)).IsEqualTo("a3 b2");
            document.Isolate(second, GraphIsolateMode.Upstream);
            await Assert.That(GetShown(document)).IsEqualTo("a1 b2");
            document.SetSubtitleFilter(["c"]);
            await Assert.That(GetShown(document)).IsEqualTo("c5");
            document.Isolate(fifth, GraphIsolateMode.Island);
            await Assert.That(GetShown(document)).IsEqualTo("b4 c5");
            document.ShowAllNodes();
            await Assert.That(GetShown(document)).IsEqualTo("a1 a3 b2 b4 c5 note");
            document.SetSubtitleFilter([]);
            await Assert.That(GetShown(document)).IsEqualTo("note");
        }

        /// <summary>A hidden match shows with its island. Another text goes on from the last match, until a search finds nothing.</summary>
        [Test]
        public async Task SearchShowsTheIslandOfAHiddenMatch()
        {
            using var files = new GameFileLoader(null, null);
#pragma warning disable CA2000 // Without a context of OpenGL, there is nothing to dispose
            var viewer = new TestGraphViewer(new ViewerSetup(new TestPlatform(), new ThreadQueue(), new RendererContext(files, NullLogger.Instance)));
#pragma warning restore CA2000
            viewer.LoadGraph();

            await Assert.That(viewer.FindNext("b")).IsEqualTo("a1 a3 b2 b4 c5 note");
            await Assert.That(viewer.Selected).IsEqualTo("b2");

            viewer.CheckedTypes.Set(["a", "b"]);
            await Assert.That(viewer.FindNext("c5")).IsEqualTo("b4 c5");
            await Assert.That(viewer.Selected).IsEqualTo("c5");

            await Assert.That(viewer.FindNext("a")).IsEqualTo("a1 a3 b2");
            await Assert.That(viewer.Selected).IsEqualTo("a1");
            viewer.FindNext("a");
            await Assert.That(viewer.Selected).IsEqualTo("a3");

            await Assert.That(viewer.FindNext("nothing")).IsEqualTo("a1 a3 b2");
            await Assert.That(viewer.Selected).IsEqualTo("a3");
            viewer.FindNext("a");
            await Assert.That(viewer.Selected).IsEqualTo("a1");
        }
    }
}
