using System.Drawing;
using ValveResourceFormat.App.Viewers;
using ValveResourceFormat.Graphs;
using ValveResourceFormat.UI.Core;

namespace ValveResourceFormat.App.Graphs;

/// <summary>Finds what is under the pointer in a graph. Selects it, drags nodes and the view, and marks what the pointer is over. Viewer thread only.</summary>
/// <param name="document">Graph with the selection.</param>
/// <param name="canvas">Drawing of the graph, which shows what is under the pointer.</param>
/// <param name="panZoom">Zoom and place of the view.</param>
internal sealed class GraphPointer(GraphDocument document, GraphCanvas canvas, PanZoom panZoom)
{
    /// <summary>Distance from the center of a socket that belongs to the node, in units and in both directions.</summary>
    private const float SocketReach = GraphMetrics.SocketRadius + 3f;

    /// <summary>Places of the moved nodes before the drag.</summary>
    private readonly Dictionary<GraphNode, Vector2> StartPlaces = [];

    /// <summary>Routes of the wires at the moved nodes before the drag.</summary>
    private readonly Dictionary<GraphWire, Vector2[]> StartRoutes = [];

    /// <summary>Number of the last press.</summary>
    private int PressNumber;

    /// <summary>Whether the last press drags the view.</summary>
    private bool DragsView;

    /// <summary>Node that the last press drags, or null.</summary>
    private GraphNode? DraggedNode;

    /// <summary>Distance from the pointer to the upper left corner of <see cref="DraggedNode"/> in units.</summary>
    private Vector2 DraggedFrom;

    /// <summary>Pixel of the picture that the view or the node has followed last.</summary>
    private Point LastPosition;

    /// <summary>Pixels of <see cref="PanZoom"/> for each unit at a zoom of 1, which is the scale of the display.</summary>
    public float ContentScale { get; set; } = 1f;

    /// <summary>Whether the current drag has moved nodes.</summary>
    public bool MovesNodes => StartPlaces.Count > 0;

    private Vector2 ToGraph(Point position)
    {
        var (zoom, corner) = panZoom.Shown;
        return (new Vector2(position.X, position.Y) + corner) / (zoom * ContentScale);
    }

    private Vector2 ToPicture(Vector2 point)
    {
        var (zoom, corner) = panZoom.Shown;
        return point * (zoom * ContentScale) - corner;
    }

    /// <summary>Selects what is under the pointer, or begins to drag the view.</summary>
    /// <param name="number">Number for <see cref="GraphPointerState.Press"/>, from 1 on.</param>
    /// <param name="position">Pixel of the picture under the pointer.</param>
    /// <param name="isMiddle">Whether the middle button was pressed, and not the left one.</param>
    /// <param name="modifiers">Modifiers that were held.</param>
    public void Press(int number, Point position, bool isMiddle, KeyModifiers modifiers)
    {
        PressNumber = number;
        LastPosition = position;

        if (isMiddle)
        {
            DragsView = true;
            return;
        }

        var point = ToGraph(position);
        var (node, wire) = Find(point);
        var hasOnlyShift = modifiers == KeyModifiers.Shift;

        if (node != null)
        {
            if (hasOnlyShift)
            {
                document.ToggleSelection(node);
            }
            else
            {
                document.SelectNode(node);
            }

            if (node == document.Selection.PrimaryNode)
            {
                DraggedNode = node;
                DraggedFrom = node.Position - point;
            }
        }
        else if (wire != null)
        {
            document.SelectWire(wire);
        }
        else if (!hasOnlyShift)
        {
            document.ClearSelection();
            DragsView = modifiers == KeyModifiers.None;
        }
    }

    /// <summary>Moves what the last press drags, or else marks what is under the pointer.</summary>
    /// <returns>Whether the picture has changed.</returns>
    public bool Follow(GraphPointerState state)
    {
        if (!DragsView && DraggedNode == null)
        {
            return Hover(state.Position);
        }

        // The state can already belong to the next press, whose work still waits
        return state.Press == PressNumber && Move(state);
    }

    /// <summary>Moves what the last press drags to the place of the release, and ends the drag.</summary>
    public void Release(GraphPointerState state)
    {
        Move(state);
        End();
    }

    /// <summary>Ends a drag. Everything stays where it is.</summary>
    public void End()
    {
        DragsView = false;
        EndNodeDrag();
    }

    /// <summary>Ends the drag of a node. A drag of the view goes on.</summary>
    public void EndNodeDrag()
    {
        DraggedNode = null;
        StartPlaces.Clear();
        StartRoutes.Clear();
    }

    /// <summary>Ends a drag, and restores the places of the nodes and the routes of the wires.</summary>
    public void PutBack()
    {
        foreach (var (node, place) in StartPlaces)
        {
            node.Position = place;
            document.ReanchorWireWaypoints(node);
        }

        foreach (var (wire, route) in StartRoutes)
        {
            document.Geometry.RouteOf(wire).SetRoute(route);
        }

        End();
    }

    private bool Move(GraphPointerState state)
    {
        if (state.Position is not { } position || position == LastPosition)
        {
            return false;
        }

        if (DragsView)
        {
            panZoom.Drag(new Vector2(position.X - LastPosition.X, position.Y - LastPosition.Y));
            LastPosition = position;
            return true;
        }

        if (DraggedNode == null || !state.IsDragged)
        {
            return false;
        }

        LastPosition = position;
        var distance = ToGraph(position) + DraggedFrom - DraggedNode.Position;

        if (state.HasCtrl)
        {
            foreach (var node in document.Selection.Connected)
            {
                MoveNode(node, distance);
            }
        }
        else
        {
            MoveNode(DraggedNode, distance);
        }

        return true;
    }

    private void MoveNode(GraphNode node, Vector2 distance)
    {
        if (StartPlaces.TryAdd(node, node.Position))
        {
            KeepRoutes(node);
        }

        node.Position += distance;
        document.ReanchorWireWaypoints(node);
    }

    /// <summary>Remembers the routes that a movement of the node clears. A self-loop keeps its route.</summary>
    private void KeepRoutes(GraphNode node)
    {
        foreach (var wire in GraphDocument.WiresOf(node))
        {
            if (wire.From.Owner != wire.To.Owner && document.Geometry.TryRouteOf(wire) is { IsRouted: true } route)
            {
                StartRoutes.Add(wire, [.. route.Waypoints]);
            }
        }
    }

    private bool Hover(Point? position)
    {
        var (node, wire) = position is { } pointer ? Find(ToGraph(pointer)) : default;

        if (node == canvas.HoveredNode && wire == canvas.HoveredWire)
        {
            return false;
        }

        canvas.HoveredNode = node;
        canvas.HoveredWire = wire;
        return true;
    }

    /// <summary>Gets the lower left corner of the visible part of a node, in pixels of the picture. For a node outside, this is at the closest edge.</summary>
    /// <param name="node">Node to look for.</param>
    /// <param name="viewSize">Size of the picture in pixels.</param>
    public Point GetVisibleCorner(GraphNode node, Size viewSize)
    {
        var place = canvas.GetPlace(node);
        var corner = ToPicture(new Vector2(place.Left, place.Bottom));

        return new Point((int)Math.Clamp(corner.X, 0, viewSize.Width), (int)Math.Clamp(corner.Y, 0, viewSize.Height));
    }

    /// <summary>Finds the node at a pixel of the picture, or null.</summary>
    public GraphNode? FindNode(Point position) => Find(ToGraph(position)).Node;

    /// <summary>Finds the front node at a point, or else the last added wire.</summary>
    private (GraphNode? Node, GraphWire? Wire) Find(Vector2 point)
    {
        for (var i = document.Nodes.Count - 1; i >= 0; i--)
        {
            var node = document.Nodes[i];

            if (!node.Hidden && IsAt(node, point))
            {
                return (node, null);
            }
        }

        for (var i = document.Wires.Count - 1; i >= 0; i--)
        {
            var wire = document.Wires[i];

            if (!wire.From.Owner.Hidden && !wire.To.Owner.Hidden && canvas.IsAt(wire, point))
            {
                return (null, wire);
            }
        }

        return default;
    }

    /// <summary>Whether a point is on a node or one of its sockets, which reach out of the node.</summary>
    private bool IsAt(GraphNode node, Vector2 point)
    {
        var place = canvas.GetPlace(node);

        if (place.Contains(point.X, point.Y))
        {
            return true;
        }

        // Skip the sockets of a node that is too far away
        place.Inflate(SocketReach, SocketReach);
        return place.Contains(point.X, point.Y) && (IsAtSocket(node.Inputs, point) || IsAtSocket(node.Outputs, point));
    }

    private bool IsAtSocket(List<GraphSocket> sockets, Vector2 point)
    {
        foreach (var socket in sockets)
        {
            var distance = Vector2.Abs(point - document.Geometry.PivotOf(socket));

            if (distance.X <= SocketReach && distance.Y <= SocketReach)
            {
                return true;
            }
        }

        return false;
    }
}
