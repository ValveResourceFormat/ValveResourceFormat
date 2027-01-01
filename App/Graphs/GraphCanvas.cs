using SkiaSharp;
using ValveResourceFormat.Graphs;

namespace ValveResourceFormat.App.Graphs;

/// <summary>
/// Draws a graph with Skia, on the graphics card or into a bitmap. Used by one thread at a time, which also changes the graph.
/// Drawing the same graph again allocates nothing.
/// </summary>
/// <param name="document">Graph to draw.</param>
/// <param name="palette">Colors at the start.</param>
internal sealed class GraphCanvas(GraphDocument document, GraphPalette palette) : IDisposable
{
    /// <summary>Part of the graph that a selection or search draws in the same strength, from the back to the front.</summary>
    private enum Tier
    {
        /// <summary>Everything that the selection or search leaves out.</summary>
        Background,

        /// <summary>Nodes with a longer way to the selected node.</summary>
        Chain,

        /// <summary>Selection with the direct neighbors, or the matches of the search.</summary>
        Focus,
    }

    /// <summary>Space around the nodes that belongs to the graph, in units.</summary>
    private const float Padding = 200f;

    /// <summary>Largest width and height of <see cref="DrawPicture"/> in pixels.</summary>
    private const float LargestPictureSize = 8192f;

    /// <summary>Distance that the glow of a selected node reaches beyond the edge, in units.</summary>
    private const float GlowReach = 36f;

    private readonly GraphDots Dots = new();
    private readonly GraphWires Wires = new(document, palette);
    private readonly GraphNodes Nodes = new(document.Geometry, palette);

    private readonly SKPaint DimPaint = new();
    private readonly SKPaint ChainPaint = new() { Color = SKColors.Black.WithAlpha(150) };

    private GraphSelection Selection => document.Selection;

    public GraphPalette Palette
    {
        get;
        set
        {
            field = value;
            Wires.Palette = value;
            Nodes.Palette = value;
        }
    } = palette;

    /// <summary>Node under the pointer, or null.</summary>
    public GraphNode? HoveredNode { get; set; }

    /// <summary>Wire under the pointer, or null.</summary>
    public GraphWire? HoveredWire { get; set; }

    /// <inheritdoc cref="GraphWires.IsStraight"/>
    public bool HasStraightWires
    {
        get => Wires.IsStraight;
        set => Wires.IsStraight = value;
    }

    /// <inheritdoc cref="GraphNodes.IconResolver"/>
    public Func<string, SKImage?>? IconResolver
    {
        get => Nodes.IconResolver;
        set => Nodes.IconResolver = value;
    }

    /// <summary>Whether any node shows. Otherwise there is only the grid.</summary>
    public bool HasVisibleNodes
    {
        get
        {
            for (var i = 0; i < document.Nodes.Count; i++)
            {
                if (!document.Nodes[i].Hidden)
                {
                    return true;
                }
            }

            return false;
        }
    }

    public void Dispose()
    {
        Dots.Dispose();
        Wires.Dispose();
        Nodes.Dispose();
        DimPaint.Dispose();
        ChainPaint.Dispose();
    }

    /// <inheritdoc cref="GraphWires.IsAt"/>
    public bool IsAt(GraphWire wire, Vector2 point) => Wires.IsAt(wire, point);

    /// <inheritdoc cref="GraphWires.ClearShapes"/>
    public void ClearWireShapes() => Wires.ClearShapes();

    /// <summary>Gets the area of the visible nodes with the space around, or a fixed one without any.</summary>
    public SKRect GetBounds()
    {
        document.EnsureGeometry();

        SKRect? nodes = null;

        for (var i = 0; i < document.Nodes.Count; i++)
        {
            var node = document.Nodes[i];

            if (!node.Hidden)
            {
                var place = GetPlace(node);
                nodes = nodes is { } others ? SKRect.Union(others, place) : place;
            }
        }

        if (nodes is not { } bounds)
        {
            return new SKRect(-1000, -1000, 1000, 1000);
        }

        bounds.Inflate(Padding, Padding);
        return bounds;
    }

    /// <summary>Gets the area of a node without the sockets, in units.</summary>
    public SKRect GetPlace(GraphNode node)
    {
        var size = document.Geometry.SizeOf(node);
        return SKRect.Create(node.Position.X, node.Position.Y, size.X, size.Y);
    }

    public void Draw(in GraphFrame frame)
    {
        document.EnsureGeometry();

        frame.Canvas.Clear(Palette.Canvas);
        Dots.Draw(frame, Palette.GridDot);
        DrawTier(frame, Tier.Background);

        if (Selection.IsEmpty && document.SearchHighlight == null)
        {
            return;
        }

        DimPaint.Color = Palette.Canvas.WithAlpha(165);
        frame.Canvas.DrawRect(frame.Visible, DimPaint);

        if (document.SearchHighlight == null && Selection.Connected.Count > 1)
        {
            frame.Canvas.SaveLayer(ChainPaint);
            DrawTier(frame, Tier.Chain);
            frame.Canvas.Restore();
        }

        DrawTier(frame, Tier.Focus);
    }

    /// <summary>Draws the whole graph on the processor with one pixel for each unit, or smaller to fit into <see cref="LargestPictureSize"/>.</summary>
    /// <returns>Picture that the caller disposes.</returns>
    public SKBitmap DrawPicture()
    {
        var bounds = GetBounds();
        var scale = Math.Min(1f, LargestPictureSize / Math.Max(bounds.Width, bounds.Height));
        var width = Math.Max(1, (int)(bounds.Width * scale));
        var height = Math.Max(1, (int)(bounds.Height * scale));
        var picture = new SKBitmap(width, height, SKColorType.Bgra8888, SKAlphaType.Opaque);

        using var canvas = new SKCanvas(picture);
        canvas.Scale(scale);
        canvas.Translate(-bounds.Left, -bounds.Top);
        Draw(new GraphFrame(canvas, bounds, scale, scale));
        return picture;
    }

    private void DrawTier(in GraphFrame frame, Tier tier)
    {
        // Index the lists, because enumerating an IReadOnlyList allocates
        for (var i = 0; i < document.Wires.Count; i++)
        {
            var wire = document.Wires[i];

            if (wire.From.Owner.Hidden || wire.To.Owner.Hidden || GetTier(wire) != tier || !frame.Visible.IntersectsWith(Wires.GetReach(wire)))
            {
                continue;
            }

            var isSelected = wire == Selection.Wire;
            var isWide = isSelected || wire == HoveredWire;
            Wires.Draw(frame, wire, isWide, isSelected || TouchesSelectedNode(wire));
        }

        for (var i = 0; i < document.Nodes.Count; i++)
        {
            var node = document.Nodes[i];

            if (node.Hidden)
            {
                continue;
            }

            var look = GetLook(node);

            if (GetTier(node, look) != tier)
            {
                continue;
            }

            var place = GetPlace(node);
            var reach = place;
            reach.Inflate(GlowReach, GlowReach);

            if (frame.Visible.IntersectsWith(reach))
            {
                Nodes.Draw(frame, node, place, look);
            }
        }
    }

    private bool TouchesSelectedNode(GraphWire wire)
        => Selection.PrimaryNode is { } selected && (wire.From.Owner == selected || wire.To.Owner == selected);

    private Tier GetTier(GraphWire wire)
    {
        if (document.SearchHighlight != null)
        {
            var isMatch = document.MatchesSearchHighlight(wire.From.Owner) && document.MatchesSearchHighlight(wire.To.Owner);
            return isMatch ? Tier.Focus : Tier.Background;
        }

        if (wire == Selection.Wire || TouchesSelectedNode(wire))
        {
            return Tier.Focus;
        }

        var isInChain = Selection.Connected.Contains(wire.From.Owner) && Selection.Connected.Contains(wire.To.Owner);
        return isInChain ? Tier.Chain : Tier.Background;
    }

    private Tier GetTier(GraphNode node, NodeLook look)
    {
        if (look is not (NodeLook.Normal or NodeLook.Hovered))
        {
            return Tier.Focus;
        }

        if (document.SearchHighlight != null)
        {
            return document.MatchesSearchHighlight(node) ? Tier.Focus : Tier.Background;
        }

        return Selection.Connected.Contains(node) ? Tier.Chain : Tier.Background;
    }

    private NodeLook GetLook(GraphNode node)
    {
        if (node == Selection.PrimaryNode)
        {
            return NodeLook.Selected;
        }

        var unconnectedLook = node == HoveredNode ? NodeLook.Hovered : NodeLook.Normal;

        // A search replaces the looks around the selection
        if (document.SearchHighlight != null)
        {
            return unconnectedLook;
        }

        if (Selection.Wire is { } wire)
        {
            return wire.From.Owner == node || wire.To.Owner == node ? NodeLook.Connected : unconnectedLook;
        }

        var isInput = Selection.DirectIn.Contains(node);
        var isOutput = Selection.DirectOut.Contains(node);

        if (isInput && isOutput)
        {
            return NodeLook.Connected;
        }

        if (isInput)
        {
            return NodeLook.Input;
        }

        return isOutput ? NodeLook.Output : unconnectedLook;
    }
}
