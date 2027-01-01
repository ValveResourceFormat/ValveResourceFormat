using System.Collections.Immutable;
using System.Diagnostics.CodeAnalysis;
using System.Drawing;
using System.Threading;
using System.Threading.Tasks;
using SkiaSharp;
using ValveResourceFormat.App.Drawing;
using ValveResourceFormat.App.Viewers;
using ValveResourceFormat.Graphs;
using ValveResourceFormat.Renderer;
using ValveResourceFormat.UI.Base;
using ValveResourceFormat.UI.Core;

namespace ValveResourceFormat.App.Graphs;

/// <summary>Viewer for a graph, which Skia draws into the picture. Only the viewer thread uses the graph.</summary>
[SuppressMessage("Design", "CA1001:Types that own disposable fields should be disposable", Justification = "Disposed in DisposeGraphics")]
internal abstract class GLGraphViewer : GLFlatViewer
{
    private const float LargestZoom = 2f;

    /// <summary>Part of the view that the graph fills at the start and after Ctrl+0, in the direction that fits tighter.</summary>
    private const float FittedPart = 0.9f;

    /// <summary>Part of the view that the graph fills at the smallest zoom, in the direction that fits tighter.</summary>
    private const float SmallestPart = 0.3f;

    /// <summary>Zoom below which <see cref="GoTo"/> shows a node at 100%.</summary>
    private const float SmallestNodeZoom = 0.4f;

    /// <summary>Distance in pixels around the view in which nodes and wires are drawn too.</summary>
    private const float HiddenMargin = 50f;

    public static readonly string[] WireShapeNames = ["Curved", "Straight"];

    private readonly GraphDocument Document = new();
    private readonly GraphCanvas Canvas;
    private readonly GraphPointer Pointer;
    private readonly GraphRows Rows;
    private readonly SkiaSurface Surface;
    private readonly ThreadQueue UiQueue;

    /// <summary>Newest value for <see cref="Summary"/>.</summary>
    private GraphSummary LoadedSummary = GraphSummary.Empty;

    /// <summary>Newest value for <see cref="SearchText"/>.</summary>
    private string SearchedText = string.Empty;

    /// <summary>Newest value for <see cref="CheckedTypes"/>.</summary>
    private ImmutableHashSet<string> FilteredTypes = [];

    /// <summary>Node that <see cref="FindNext"/> goes on from, or null to begin at the first match.</summary>
    private GraphNode? LastMatch;

    public override GraphInput ViewportInput { get; }

    public override IViewportRows ViewportRows => Rows;

    /// <summary>Whether the graph has no nodes, or only hidden ones.</summary>
    public ViewerValue<bool> HasNothingToShow { get; }

    /// <summary>Counts, types and legend of the graph.</summary>
    public ViewerValue<GraphSummary> Summary { get; }

    /// <summary>Text that the nodes in full strength have in the title or subtitle. Empty for no search.</summary>
    public ViewerValue<string> SearchText { get; }

    /// <summary>Index in <see cref="WireShapeNames"/>.</summary>
    public ViewerValue<int> WireShape { get; }

    /// <summary>Checked ones of <see cref="GraphSummary.Types"/>. Isolated nodes and <see cref="ShowEverything"/> can show others too.</summary>
    public ViewerValue<ImmutableHashSet<string>> CheckedTypes { get; }

    /// <summary>Raised on the UI thread with the path that an opened node names. Not raised after a newer input in the view.</summary>
    public event Action<string>? FileOpened;

    /// <summary>Raised on the UI thread when a context menu opens. Not raised after a newer input in the view.</summary>
    public event Action<GraphMenu>? MenuRequested;

    protected GLGraphViewer(ViewerSetup setup) : base(setup)
    {
        UiQueue = setup.UiQueue;
        Surface = new SkiaSurface(setup.Platform);
        Canvas = new GraphCanvas(Document, new GraphPalette(Theme));
        Pointer = new GraphPointer(Document, Canvas, PanZoom);
        Rows = new GraphRows(this, Values, Document.Selection);
        HasNothingToShow = Value(() => !Canvas.HasVisibleNodes);
        Summary = Value(() => LoadedSummary);
        SearchText = Value(() => SearchedText, Search);
        WireShape = Value(() => Canvas.HasStraightWires ? 1 : 0, index => Canvas.HasStraightWires = index == 1);
        CheckedTypes = Value(() => FilteredTypes, Filter);
        ViewportInput = new GraphInput(Values, Queue, PanZoom, Pointer, ShowAll);
        ViewportInput.NodeOpened += OpenNode;
        ViewportInput.MenuRequested += OpenMenu;
    }

    /// <summary>Adds the nodes and wires, and lays them out.</summary>
    /// <param name="document">Empty graph to fill.</param>
    /// <param name="cancellationToken">Token that ends the layout when the viewer closes.</param>
    protected abstract void BuildGraph(GraphDocument document, CancellationToken cancellationToken);

    protected override void Load()
    {
        base.Load();
        LoadGraph();
    }

    /// <summary>Builds and describes the graph, without OpenGL.</summary>
    internal void LoadGraph()
    {
        BuildGraph(Document, Queue.ClosingToken);
        Rows.Load(Document);
        LoadedSummary = GraphSummary.Create(Document);
        FilteredTypes = [.. LoadedSummary.Types];
    }

    protected override void DisposeGraphics()
    {
        Canvas.Dispose();
        Surface.Dispose();
        base.DisposeGraphics();
    }

    protected override bool FollowPointer() => Pointer.Follow(ViewportInput.State);

    protected override void OnResize(int w, int h)
    {
        var displayScale = DisplayScale;
        PanZoom.Scale(displayScale / Pointer.ContentScale);
        Pointer.ContentScale = displayScale;

        // Nodes can have moved since the last frame
        var bounds = Canvas.GetBounds();
        var viewSize = new Size(w, h);
        var size = new Vector2(bounds.Width, bounds.Height) * displayScale;
        var corner = new Vector2(bounds.Left, bounds.Top) * displayScale;
        var smallestZoom = Math.Min(1f, SmallestPart * GetFittingZoom(bounds, viewSize));

        PanZoom.SetContent(size, smallestZoom, LargestZoom, corner);
        PanZoom.Resize(new Vector2(w, h), centers: false);

        if (DrawnSize.IsEmpty)
        {
            PanZoom.ShowAll(GetStartZoom(bounds, viewSize));
        }
    }

    /// <summary>Gets the zoom at which an area fills the view in the direction that fits tighter.</summary>
    private float GetFittingZoom(SKRect bounds, Size viewSize)
        => Math.Min(viewSize.Width / bounds.Width, viewSize.Height / bounds.Height) / Pointer.ContentScale;

    private float GetStartZoom(SKRect bounds, Size viewSize)
        => Math.Min(FittedPart * GetFittingZoom(bounds, viewSize), LargestZoom);

    /// <summary>Glides to the whole graph.</summary>
    private void ShowAll()
    {
        var bounds = Canvas.GetBounds();
        PanZoom.GlideTo(GetStartZoom(bounds, DrawnSize), new Vector2(bounds.MidX, bounds.MidY) * Pointer.ContentScale);
    }

    /// <summary>Selects a node, and puts the whole chain in front.</summary>
    internal void Select(GraphNode node) => Document.SelectNode(node);

    /// <summary>Selects a node and glides to it. The zoom stays, unless the texts are too small to read.</summary>
    internal void GoTo(GraphNode node)
    {
        Select(node);

        var zoom = PanZoom.Zoom < SmallestNodeZoom ? 1f : PanZoom.Zoom;
        var place = Canvas.GetPlace(node);
        PanZoom.GlideTo(zoom, new Vector2(place.MidX, place.MidY) * Pointer.ContentScale);
    }

    /// <summary>Goes to a node. A hidden one shows with the nodes that wires connect to it, in place of all others.</summary>
    internal void Reveal(GraphNode node)
    {
        if (node.Hidden)
        {
            ChangeShown(() => Document.Isolate(node, GraphIsolateMode.Island));
        }

        GoTo(node);
    }

    private void Search(string text)
    {
        SearchedText = text;
        Document.SearchHighlight = text;
    }

    /// <summary>Goes to the next node that has <see cref="SearchText"/>, or to the first one after the last. UI thread only.</summary>
    public void FindNext() => Values.Send(() =>
    {
        LastMatch = Document.FindNextNode(SearchedText, LastMatch);

        if (LastMatch != null)
        {
            Reveal(LastMatch);
        }
    });

    private void Filter(ImmutableHashSet<string> types)
    {
        FilteredTypes = types;
        ChangeShown(() => Document.SetSubtitleFilter(types));
        ShowVisible();
    }

    /// <summary>Hides all nodes except those that belong to a node, whatever showed before. UI thread only.</summary>
    public void Isolate(GraphNode node, GraphIsolateMode mode) => Values.Send(() =>
    {
        ChangeShown(() => Document.Isolate(node, mode));
        ShowVisible();
    });

    /// <summary>Shows all nodes, also those of types that are not checked. UI thread only.</summary>
    public void ShowEverything() => Values.Send(() =>
    {
        ChangeShown(Document.ShowAllNodes);
        ShowVisible();
    });

    /// <summary>Clears the search and the selection, checks all types, shows all nodes, and draws curved wires. UI thread only.</summary>
    public void Reset()
    {
        var types = ImmutableHashSet.Create(Summary.Value.Types);
        SearchText.Set(string.Empty);
        WireShape.Set(0);

        // Without the filter, because all nodes show afterwards
        CheckedTypes.Set(types, () => FilteredTypes = types);

        Values.Send(() =>
        {
            LastMatch = null;
            Document.ClearSelection();
        });
        ShowEverything();
    }

    /// <summary>Copies the graph for a layout on another thread, after all changes that were sent before. Any thread.</summary>
    public Task<GraphDocument> CopyForLayoutAsync() => Queue.Run(Document.CopyForLayout);

    /// <summary>Ends the drag of a node, and takes over the positions and routes of a copy. Any thread.</summary>
    /// <param name="copy">Result of <see cref="CopyForLayoutAsync"/>, which another thread has laid out.</param>
    /// <param name="showsAll">Whether to also end a drag of the view, and glide to the visible nodes.</param>
    public Task TakeLayoutAsync(GraphDocument copy, bool showsAll) => Queue.Run(() =>
    {
        Pointer.EndNodeDrag();
        Document.TakeLayout(copy);
        Canvas.ClearWireShapes();

        if (showsAll)
        {
            Pointer.End();
            ShowVisible();
        }

        return true;
    });

    /// <summary>Hides or shows nodes. Every change of <see cref="GraphNode.Hidden"/> goes through this method.</summary>
    private void ChangeShown(Action change)
    {
        Pointer.End();
        change();
    }

    /// <summary>Glides to the visible nodes. Without any, the view stays where it is.</summary>
    private void ShowVisible()
    {
        if (Canvas.HasVisibleNodes)
        {
            ShowAll();
        }
    }

    /// <summary>Opens the context menu of the selected node, if there is one. UI thread only.</summary>
    public void OpenSelectedMenu() => OpenMenu(null);

    /// <param name="position">Pixel of the picture under the pointer, or null for the selected node.</param>
    private void OpenMenu(Point? position)
    {
        var inputCount = ViewportInput.InputCount;

        Values.Send(() =>
        {
            var menu = CreateMenu(position);

            if (menu != null)
            {
                PostUnlessPressed(inputCount, () => MenuRequested?.Invoke(menu));
            }
        });
    }

    /// <summary>Describes the menu of a node and selects the node. At a pixel without a node, the selection stays.</summary>
    /// <param name="position">Pixel of the picture under the pointer, or null for the selected node.</param>
    /// <returns>Null without a pixel and a selected node.</returns>
    private GraphMenu? CreateMenu(Point? position)
    {
        var node = FindNode(position);
        Point place;

        if (position is { } pixel)
        {
            place = pixel;
        }
        else if (node != null)
        {
            place = Pointer.GetVisibleCorner(node, DrawnSize);
        }
        else
        {
            return null;
        }

        if (node != null)
        {
            Select(node);
        }

        var group = node?.GroupPath;

        return new GraphMenu(place, IsByKey: position == null, node)
        {
            Path = node?.ExternalResourceName,
            HasOtherIslands = LoadedSummary.Islands.Count > 1,
            GroupName = group?[(group.LastIndexOf('/', StringComparison.Ordinal) + 1)..],
        };
    }

    /// <summary>Finds the node at a pixel of the picture, or the selected node without a pixel.</summary>
    private GraphNode? FindNode(Point? position) => position is { } pixel ? Pointer.FindNode(pixel) : Document.Selection.PrimaryNode;

    /// <summary>Opens the selected node, if there is one. UI thread only.</summary>
    public void OpenSelected() => OpenNode(null);

    /// <param name="position">Pixel of the picture with the node, or null for the selected node.</param>
    private void OpenNode(Point? position)
    {
        var inputCount = ViewportInput.InputCount;

        Values.Send(() =>
        {
            if (FindNode(position) is { } node)
            {
                OpenNode(node, inputCount);
            }
        });
    }

    /// <summary>Opens the file of a node, after a double click or Enter.</summary>
    /// <param name="node">Node to open, which doesn't have to be selected.</param>
    /// <param name="inputCount">Value of <see cref="GraphInput.InputCount"/> for <see cref="PostUnlessPressed"/>.</param>
    protected virtual void OpenNode(GraphNode node, int inputCount)
    {
        if (node.ExternalResourceName is { } path)
        {
            PostUnlessPressed(inputCount, () => FileOpened?.Invoke(path));
        }
    }

    /// <summary>Runs an action on the UI thread, unless the view got another press or lost the focus meanwhile.</summary>
    /// <param name="inputCount">Value of <see cref="GraphInput.InputCount"/> when the user asked for the action.</param>
    /// <param name="action">Action to run.</param>
    protected void PostUnlessPressed(int inputCount, Action action) => UiQueue.Post(() =>
    {
        if (inputCount == ViewportInput.InputCount)
        {
            action();
        }
    });

    /// <summary>Draws the whole graph, whatever part shows.</summary>
    protected internal override SKBitmap ReadFrame() => Canvas.DrawPicture();

    protected override void TrimRenderTargets()
    {
        base.TrimRenderTargets();
        Surface.Trim();
    }

    protected override void OnPaint(float frameTime, Framebuffer target)
    {
        if (Canvas.Palette.Theme != Theme)
        {
            Canvas.Palette = new GraphPalette(Theme);
        }

        var (zoom, position) = PanZoom.Shown;
        var pixelsPerUnit = zoom * Pointer.ContentScale;

        var canvas = Surface.Begin(target);
        canvas.Save();
        canvas.Translate(-position.X, -position.Y);
        canvas.Scale(pixelsPerUnit);

        var visible = canvas.LocalClipBounds;
        visible.Inflate(HiddenMargin / pixelsPerUnit, HiddenMargin / pixelsPerUnit);

        Canvas.Draw(new GraphFrame(canvas, visible, zoom, pixelsPerUnit));

        canvas.Restore();
        Surface.End(GraphicsContext.RenderState);
        target.Bind(OpenTK.Graphics.OpenGL.FramebufferTarget.Framebuffer);
    }
}
