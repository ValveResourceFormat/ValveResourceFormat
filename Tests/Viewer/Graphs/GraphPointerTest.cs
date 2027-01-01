using System.Drawing;
using System.Linq;
using System.Threading.Tasks;
using SDL;
using SkiaSharp;
using ValveResourceFormat.App.Drawing;
using ValveResourceFormat.App.Graphs;
using ValveResourceFormat.App.Viewers;
using ValveResourceFormat.Graphs;
using ValveResourceFormat.UI.Base;
using ValveResourceFormat.UI.Controls;
using ValveResourceFormat.UI.Core;
using ValveResourceFormat.UI.Drawing;
using static SDL.SDL_Keycode;

namespace Tests.Viewer
{
    /// <summary>Tests of the mouse and keyboard on the nodes and wires of a graph, which shows at 100%.</summary>
    public sealed class GraphPointerTest
    {
        /// <summary>Graph with the chain "First", "Second", "Third", and "Alone" below the wire between the first two.</summary>
        private sealed class TestGraph : IDisposable
        {
            public GraphDocument Document { get; } = new();
            public GraphCanvas Canvas { get; }
            public PanZoom PanZoom { get; } = new(static () => false);
            public GraphPointer Pointer { get; }

            public GraphNode First { get; }
            public GraphNode Second { get; }
            public GraphNode Third { get; }
            public GraphNode Alone { get; }

            private int PressCount;

            public TestGraph()
            {
                First = AddNode("First", 100, 100);
                Second = AddNode("Second", 500, 100);
                Third = AddNode("Third", 800, 100);
                Alone = AddNode("Alone", 300, 300);
                Document.Connect(First.Outputs[0], Second.Inputs[0], label: "once");
                Document.Connect(Second.Outputs[0], Third.Inputs[0]);

                Canvas = new GraphCanvas(Document, new GraphPalette(Theme.Dark));
                Canvas.GetBounds();
                PanZoom.SetContent(new Vector2(2000), 0.1f, 2f);
                PanZoom.Resize(new Vector2(1000, 600));
                PanZoom.ShowAll(1f);
                Pointer = new GraphPointer(Document, Canvas, PanZoom);
            }

            private GraphNode AddNode(string title, float x, float y)
            {
                var node = Document.AddNode(new GraphNode { Title = title, Position = new Vector2(x, y) });
                node.AddInput("In", GraphHue.Orange);
                node.AddOutput("Out", GraphHue.Orange);
                return node;
            }

            public Point GetSocket(GraphSocket socket)
            {
                var place = Document.Geometry.PivotOf(socket);
                return new Point((int)place.X, (int)place.Y);
            }

            public static Point GetCorner(GraphNode node) => new((int)node.Position.X, (int)node.Position.Y);

            public void Press(Point position, KeyModifiers modifiers = KeyModifiers.None)
                => Pointer.Press(++PressCount, position, isMiddle: false, modifiers);

            public GraphPointerState CreateDrag(Point position, bool hasCtrl = false)
                => new(position, PressCount, IsDragged: true, hasCtrl);

            public bool DragTo(Point position, bool hasCtrl = false) => Pointer.Follow(CreateDrag(position, hasCtrl));

            public void Dispose() => Canvas.Dispose();
        }

        [Test]
        public async Task PressSelectsTheFrontNodeOrAWire()
        {
            using var graph = new TestGraph();
            var selection = graph.Document.Selection;
            var wire = graph.Document.Wires[0];
            var socket = graph.GetSocket(graph.Second.Inputs[0]);

            graph.Press(socket - new Size(8, 8));
            await Assert.That(selection.PrimaryNode).IsEqualTo(graph.Second);
            graph.Pointer.End();

            graph.Press(socket - new Size(20, 0));
            await Assert.That(selection.Wire).IsEqualTo(wire);
            graph.Press(socket - new Size(20, 9));
            await Assert.That(selection.IsEmpty).IsTrue();
            graph.Pointer.End();

            // The last selected one of two nodes at the same place is in front, unless it is hidden
            graph.Alone.Position = graph.Second.Position;
            graph.Document.SelectNode(graph.Second);
            graph.Document.ClearSelection();
            graph.Press(TestGraph.GetCorner(graph.Alone));
            await Assert.That(selection.PrimaryNode).IsEqualTo(graph.Second);
            graph.Pointer.End();
            graph.Second.Hidden = true;
            graph.Press(TestGraph.GetCorner(graph.Alone));
            await Assert.That(selection.PrimaryNode).IsEqualTo(graph.Alone);
        }

        /// <summary>Shift clears the selection on a node of the chain, and begins no drag then.</summary>
        [Test]
        public async Task ShiftClearsTheChain()
        {
            using var graph = new TestGraph();
            var selection = graph.Document.Selection;
            var place = graph.Third.Position;

            graph.Document.SelectNode(graph.First);
            graph.Press(TestGraph.GetCorner(graph.Third), KeyModifiers.Shift);
            await Assert.That(selection.IsEmpty).IsTrue();
            graph.DragTo(new Point(900, 400));
            await Assert.That(graph.Third.Position).IsEqualTo(place);

            graph.Document.SelectNode(graph.Alone);
            graph.Press(new Point(10, 10), KeyModifiers.Shift);
            await Assert.That(graph.DragTo(new Point(5, 5))).IsFalse();
            await Assert.That(selection.PrimaryNode).IsEqualTo(graph.Alone);
        }

        /// <summary>The node stays below the pointer after a zoom. Ctrl moves the chain from then on, and Escape puts all back.</summary>
        [Test]
        public async Task DragMovesNodesUntilTheyArePutBack()
        {
            using var graph = new TestGraph();
            Vector2[] route = [new(300, 50), new(400, 50)];
            graph.Document.Geometry.RouteOf(graph.Document.Wires[0]).SetRoute(route);
            graph.Third.Hidden = true;

            graph.Press(TestGraph.GetCorner(graph.Second) + new Size(5, 5));
            graph.DragTo(new Point(605, 205));
            await Assert.That(graph.Second.Position).IsEqualTo(new Vector2(600, 200));
            await Assert.That(graph.Document.Geometry.RouteOf(graph.Document.Wires[0]).IsRouted).IsFalse();

            graph.PanZoom.GlideTo(2f, new Vector2(500, 300));
            await Assert.That(graph.DragTo(new Point(605, 205))).IsFalse();
            graph.DragTo(new Point(510, 210), hasCtrl: true);
            await Assert.That(graph.Second.Position).IsEqualTo(new Vector2(500, 250));
            await Assert.That(graph.First.Position).IsEqualTo(new Vector2(0, 150));
            await Assert.That(graph.Third.Position).IsEqualTo(new Vector2(700, 150));
            await Assert.That(graph.Alone.Position).IsEqualTo(new Vector2(300, 300));

            graph.Pointer.PutBack();
            await Assert.That(graph.Second.Position).IsEqualTo(new Vector2(500, 100));
            await Assert.That(graph.First.Position).IsEqualTo(new Vector2(100, 100));
            await Assert.That(graph.Third.Position).IsEqualTo(new Vector2(800, 100));
            await Assert.That(graph.Document.Geometry.RouteOf(graph.Document.Wires[0]).Waypoints.SequenceEqual(route)).IsTrue();

            graph.DragTo(new Point(100, 100));
            await Assert.That(graph.Second.Position).IsEqualTo(new Vector2(500, 100));
        }

        [Test]
        public async Task EndNodeDragKeepsTheViewDrag()
        {
            using var graph = new TestGraph();
            var place = graph.Alone.Position;

            graph.Press(TestGraph.GetCorner(graph.Alone));
            graph.Pointer.EndNodeDrag();
            graph.DragTo(new Point(400, 400));
            await Assert.That(graph.Alone.Position).IsEqualTo(place);

            graph.Press(new Point(10, 10));
            graph.Pointer.EndNodeDrag();
            await Assert.That(graph.DragTo(new Point(5, 5))).IsTrue();
        }

        /// <summary>The node has a wire to both sides, one with a label, and one to itself.</summary>
        [Test]
        public void DragAllocatesNothing()
        {
            using var graph = new TestGraph();
            using var bitmap = new SKBitmap(1000, 600);
            using var target = new SKCanvas(bitmap);
            graph.Document.Connect(graph.Second.Outputs[0], graph.Second.Inputs[0]);
            var start = TestGraph.GetCorner(graph.Second);
            graph.Press(start);

            // The UI thread creates the states
            var near = graph.CreateDrag(start + new Size(10, 10));
            var far = graph.CreateDrag(start + new Size(40, 40));
            var isFar = false;

            void Move()
            {
                isFar = !isFar;
                var state = isFar ? far : near;
                graph.Pointer.Follow(state);
                graph.Canvas.GetBounds();
                graph.Canvas.Draw(new GraphFrame(target, new SKRect(0, 0, 1000, 600), Zoom: 1, PixelsPerUnit: 1));
            }

            RepeatedFrame.AllocatesNothing(Move, "a drag");
        }

        /// <summary>No drag asks for the menu, and no right click or key does during one.</summary>
        [Test]
        public async Task ClickWithTheRightButtonAsksForTheMenu()
        {
            using var graph = new TestGraph();
            var viewerQueue = new ThreadQueue();
            var graphInput = new GraphInput(new ViewerValues(new ThreadQueue(), viewerQueue), viewerQueue, graph.PanZoom, graph.Pointer, static () => { }) { DragDistance = 4 };
            var requests = new List<Point?>();
            graphInput.MenuRequested += requests.Add;

            void Send(InputKind kind, MouseButton button = MouseButton.Right, int x = 10)
                => graphInput.OnInput(new InputEvent { Kind = kind, Button = button, Position = new Point(x, 10) });

            void PressMenuKey(bool isRepeat = false)
                => graphInput.OnInput(new InputEvent { Kind = InputKind.KeyPressed, Key = Key.Menu, IsRepeat = isRepeat });

            // A drag that ends at the start
            Send(InputKind.ButtonPressed);
            Send(InputKind.PointerMoved, x: 20);
            Send(InputKind.PointerMoved);
            Send(InputKind.ButtonReleased);

            // A click during a drag of the left button
            Send(InputKind.ButtonPressed, MouseButton.Left);
            Send(InputKind.ButtonPressed);
            Send(InputKind.ButtonReleased);
            PressMenuKey();
            Send(InputKind.ButtonReleased, MouseButton.Left);
            await Assert.That(requests).IsEmpty();

            Send(InputKind.ButtonPressed);
            await Assert.That(requests).IsEmpty();
            Send(InputKind.ButtonReleased, x: 12);
            PressMenuKey();
            PressMenuKey(isRepeat: true);
            await Assert.That(requests.SequenceEqual([new Point(12, 10), null])).IsTrue();
        }

        [Test]
        public async Task MouseAndKeysReachTheViewer()
        {
            using var graph = new TestGraph();
            var platform = new TestPlatform();
            platform.InputSettings = platform.InputSettings with { DragDistance = 4 };
            using var testApp = new TestApp(platform, new Size(1000, 600));
            var viewerQueue = new ThreadQueue();
            var values = new ViewerValues(testApp.App.UiQueue, viewerQueue);
            var graphInput = new GraphInput(values, viewerQueue, graph.PanZoom, graph.Pointer, static () => { });
            var opened = new List<Point?>();
            var command = ViewportCommand.None;
            var input = testApp.Input;
            graphInput.NodeOpened += opened.Add;

            testApp.App.Windows[0].BuildContent = ui =>
            {
                var pressed = ui.Viewport("View", new TestViewport(), graphInput, isFullscreen: true);
                command = pressed == ViewportCommand.None ? command : pressed;
            };
            testApp.RunFrame();

            void Run()
            {
                testApp.RunFrame();
                viewerQueue.RunPending();
                graph.Pointer.Follow(graphInput.State);
                values.Publish();
                testApp.RunFrame();
            }

            var corner = TestGraph.GetCorner(graph.Alone) + new Size(5, 5);
            input.MoveTo(corner);
            Run();
            await Assert.That(graph.Canvas.HoveredNode).IsEqualTo(graph.Alone);
            input.Send(SDL_EventType.SDL_EVENT_WINDOW_MOUSE_LEAVE);
            Run();
            await Assert.That(graph.Canvas.HoveredNode).IsNull();

            input.MoveTo(corner);
            input.Press();
            input.MoveTo(corner + new Size(50, 20));

            // A release on the title bar has no position
            testApp.Window.IsFrame = static _ => true;
            input.Release();
            testApp.Window.IsFrame = null;
            Run();
            await Assert.That(graph.Alone.Position).IsEqualTo(new Vector2(350, 320));

            // Escape ends the drag first, and then leaves fullscreen
            input.Time += TimeSpan.FromSeconds(2);
            input.Press();
            input.MoveTo(corner);
            Run();
            await Assert.That(graph.Alone.Position).IsEqualTo(new Vector2(300, 300));
            input.PressKey(SDLK_ESCAPE);
            Run();
            await Assert.That(graph.Alone.Position).IsEqualTo(new Vector2(350, 320));
            await Assert.That(command).IsEqualTo(ViewportCommand.None);
            input.PressKey(SDLK_ESCAPE);
            Run();
            await Assert.That(command).IsEqualTo(ViewportCommand.ToggleFullscreen);
            input.Release();
            await Assert.That(opened).IsEmpty();

            // The second press of a double click became a drag, and the next one didn't
            input.Time += TimeSpan.FromSeconds(2);
            input.Click(corner);
            input.Press();
            input.MoveTo(corner + new Size(30, 0));
            input.Release();
            Run();
            await Assert.That(opened).IsEmpty();

            input.Time += TimeSpan.FromSeconds(2);
            input.Click(corner);
            input.Press();
            Run();
            await Assert.That(opened).IsEmpty();
            input.Release();
            input.PressKey(SDLK_RETURN);
            Run();
            await Assert.That(opened.SequenceEqual([corner, null])).IsTrue();
        }
    }
}
