using System.Drawing;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging.Abstractions;
using ValveResourceFormat.App.Configuration;
using ValveResourceFormat.App.Drawing;
using ValveResourceFormat.App.Graphs;
using ValveResourceFormat.Graphs;
using ValveResourceFormat.IO;
using ValveResourceFormat.Renderer;

namespace Tests.Viewer
{
    /// <summary>Tests of which long work on a graph wins, and when the whole graph needs a new layout.</summary>
    [NotInParallel([nameof(Settings), nameof(Automation)])]
    public sealed class GraphWorkTest : IDisposable
    {
        /// <summary>Viewer that is never started, so the test runs the posted work.</summary>
        private sealed class TestGraphViewer(ViewerSetup setup) : GLGraphViewer(setup)
        {
            public GraphDocument Document { get; private set; } = new();

            /// <summary>Adds the chain "a", "b" and "c", with all nodes at the same place.</summary>
            protected override void BuildGraph(GraphDocument document, CancellationToken cancellationToken)
            {
                Document = document;
                GraphSocket? last = null;

                foreach (var title in new[] { "a", "b", "c" })
                {
                    var node = document.AddNode(new GraphNode { Title = title });
                    var input = node.AddInput("In", GraphHue.Cyan);

                    if (last != null)
                    {
                        document.Connect(last, input);
                    }

                    last = node.AddOutput("Out", GraphHue.Orange);
                }
            }
        }

        private readonly GameFileLoader Files = new(null, null);
        private readonly TestApp TestApp = new(new TestPlatform(), new Size(870, 600));
        private readonly TestGraphViewer Viewer;
        private readonly GraphWork Work;

        /// <summary>Different places from left to right, which are three once the whole chain is laid out.</summary>
        private int ColumnCount => Viewer.Document.Nodes.Select(static node => node.Position.X).Distinct().Count();

        public GraphWorkTest()
        {
            TestApp.ShowMainPage();
#pragma warning disable CA2000 // Without a context of OpenGL, there is nothing to dispose
            Viewer = new TestGraphViewer(new ViewerSetup(new TestPlatform(), TestApp.App.UiQueue, new RendererContext(Files, NullLogger.Instance)));
#pragma warning restore CA2000
            Viewer.LoadGraph();
            Work = new GraphWork(TestApp.OpenTab("graph"), Viewer);
        }

        public void Dispose()
        {
            TestApp.CloseTabs();
            TestApp.Dispose();
            Files.Dispose();
        }

        private void RunUntilEnded()
        {
            TestApp.RunUntil(() =>
            {
                Viewer.Queue.RunPending();
                return !Work.IsRunning;
            });
        }

        [Test]
        public async Task WholeLayoutIsDueAfterOneOfAPart()
        {
            TestApp.Run(() => Work.StartLayout(isWhole: false));
            await Assert.That(Work.NeedsWholeLayout).IsTrue();
            RunUntilEnded();
            await Assert.That(Work.NeedsWholeLayout).IsTrue();
            await Assert.That(ColumnCount).IsEqualTo(3);

            TestApp.Run(() => Work.StartLayout(isWhole: true));
            TestApp.Run(() => Work.StartLayout(isWhole: false));
            RunUntilEnded();
            await Assert.That(Work.NeedsWholeLayout).IsTrue();

            TestApp.Run(() => Work.StartLayout(isWhole: true));
            RunUntilEnded();
            await Assert.That(Work.NeedsWholeLayout).IsFalse();
        }

        [Test]
        public async Task NewestWorkWins()
        {
            TestApp.Run(Work.StartReducing);
            await Assert.That(Work.IsReducing).IsTrue();
            await Assert.That(Work.Layout).IsNull();

            TestApp.Run(() => Work.StartLayout(isWhole: true));
            var task = TestApp.App.Tasks.Single();
            await Assert.That(task.Job.IsCancelled).IsTrue();
            await Assert.That(Work.IsReducing).IsFalse();
            await Assert.That(Work.Layout).IsNotNull();

            RunUntilEnded();
            await Assert.That(ColumnCount).IsEqualTo(3);
            await Assert.That(task.Errors).IsEmpty();

            TestApp.Run(Work.StartReducing);
            TestApp.Run(Work.Cancel);
            await Assert.That(Work.IsRunning).IsFalse();
            await Assert.That(TestApp.App.Tasks[^1].Job.IsCancelled).IsTrue();
        }

        /// <summary>A failed layout of the whole graph leaves the places, and stays due.</summary>
        [Test]
        public async Task ErrorLeavesThePlaces()
        {
            TestApp.Run(() => Work.StartLayout(isWhole: false));
            RunUntilEnded();
            var place = Viewer.Document.Nodes[2].Position;

            // A socket of a node that is not in the graph
            Viewer.Document.Connect(new GraphNode().AddOutput("Out", GraphHue.Orange), Viewer.Document.Nodes[0].Inputs[0]);
            TestApp.Run(() => Work.StartLayout(isWhole: true));
            RunUntilEnded();

            await Assert.That(Viewer.Document.Nodes[2].Position).IsEqualTo(place);
            await Assert.That(Work.NeedsWholeLayout).IsTrue();
            TestApp.RunFrames();
            await Assert.That(TestApp.Content.Describe().Exists(static entry => entry.Role == ValveResourceFormat.UI.Core.Role.Dialog)).IsTrue();
        }
    }
}
