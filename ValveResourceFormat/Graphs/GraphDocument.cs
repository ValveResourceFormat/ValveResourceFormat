using System.Linq;
using System.Threading;

namespace ValveResourceFormat.Graphs;

/// <summary>
/// A graph and everything derived from it: nodes, wires, selection and search state, measured
/// geometry and layout. Holds no drawing or input state, so a host presents it without the graph
/// needing to know a window exists.
/// </summary>
internal sealed class GraphDocument
{
    private readonly List<GraphNode> nodes = [];
    private readonly List<GraphWire> wires = [];
    private int nextNodeSequence;
    private string? searchHighlight;

    /// <summary>Live node list in z-order; do not mutate.</summary>
    public IReadOnlyList<GraphNode> Nodes => nodes;

    /// <summary>Live wire list in creation order; do not mutate.</summary>
    public IReadOnlyList<GraphWire> Wires => wires;

    /// <summary>All geometry measured from the model: sizes, socket pivots, routed wires.</summary>
    public GraphGeometry Geometry { get; } = new();

    /// <summary>Current selection; a host's render tiers and focus actions derive from it.</summary>
    public GraphSelection Selection { get; } = new();

    /// <summary>Legend rows describing this graph's color semantics, declared by the frontend.</summary>
    public List<GraphLegendEntry> Legend { get; } = [];

    /// <summary>Which layout improvements the placement engine applies.</summary>
    public GraphLayoutOptions LayoutOptions { get; private init; } = new();

    /// <summary>Live search filter; nodes that do not match are meant to be drawn dimmed.</summary>
    public string? SearchHighlight
    {
        get => searchHighlight;
        set => searchHighlight = string.IsNullOrWhiteSpace(value) ? null : value;
    }

    public int NodeCount => nodes.Count;

    public int WireCount => wires.Count;

    /// <summary>Adds a node, stamping it with the creation order the layout runs in.</summary>
    /// <typeparam name="T">The node type being added.</typeparam>
    /// <param name="node">The node to add.</param>
    /// <returns>The same node.</returns>
    public T AddNode<T>(T node) where T : GraphNode
    {
        ArgumentNullException.ThrowIfNull(node);

        node.Sequence = nextNodeSequence++;
        nodes.Add(node);
        return node;
    }

    /// <summary>Wires an output socket to an input socket.</summary>
    /// <param name="from">The output socket the wire leaves.</param>
    /// <param name="to">The input socket the wire enters.</param>
    /// <param name="dashed">Whether this is a secondary binding rather than primary flow.</param>
    /// <param name="label">Short text drawn at the wire's midpoint.</param>
    /// <returns>The new wire.</returns>
    public GraphWire Connect(GraphSocket from, GraphSocket to, bool dashed = false, string? label = null)
    {
        ArgumentNullException.ThrowIfNull(from);
        ArgumentNullException.ThrowIfNull(to);

        if (from.IsInput || !to.IsInput)
        {
            throw new ArgumentException("Wires connect an output socket to an input socket.");
        }

        if (to.Wires.Any(existing => existing.From == from))
        {
            throw new InvalidOperationException("Connection already exists");
        }

        if (!to.AllowMultiple)
        {
            foreach (var existing in to.Wires.ToArray())
            {
                Disconnect(existing);
            }
        }

        var wire = new GraphWire(from, to) { Dashed = dashed, Label = label };
        AddWire(wire);
        return wire;
    }

    private void AddWire(GraphWire wire)
    {
        wire.From.Wires.Add(wire);
        wire.To.Wires.Add(wire);
        wires.Add(wire);
    }

    /// <summary>
    /// Wires an output socket to an input socket, or when the two are already wired, joins
    /// <paramref name="label"/> onto the existing wire's label instead.
    /// </summary>
    /// <param name="from">The output socket the wire leaves.</param>
    /// <param name="to">The input socket the wire enters.</param>
    /// <param name="dashed">Whether a new wire is a secondary binding rather than primary flow.</param>
    /// <param name="label">Short text drawn at the wire's midpoint.</param>
    /// <returns>The new or existing wire.</returns>
    public GraphWire ConnectOrMerge(GraphSocket from, GraphSocket to, bool dashed = false, string? label = null)
    {
        ArgumentNullException.ThrowIfNull(to);

        var existing = to.Wires.Find(wire => wire.From == from);

        if (existing == null)
        {
            return Connect(from, to, dashed, label);
        }

        if (label != null)
        {
            existing.Label = existing.Label == null ? label : $"{existing.Label} | {label}";
        }

        return existing;
    }

    /// <summary>Removes a wire from both its sockets and from the graph.</summary>
    /// <param name="wire">The wire to remove.</param>
    public void Disconnect(GraphWire wire)
    {
        ArgumentNullException.ThrowIfNull(wire);

        wire.From.Wires.Remove(wire);
        wire.To.Wires.Remove(wire);
        wires.Remove(wire);
        Geometry.RemoveWire(wire);
    }

    /// <summary>Removes wires from both their sockets and from the graph.</summary>
    /// <param name="removed">The wires to remove.</param>
    public void Disconnect(IReadOnlySet<GraphWire> removed)
    {
        ArgumentNullException.ThrowIfNull(removed);

        foreach (var wire in removed)
        {
            wire.From.Wires.Remove(wire);
            wire.To.Wires.Remove(wire);
            Geometry.RemoveWire(wire);
        }

        wires.RemoveAll(removed.Contains);
    }

    /// <summary>Removes a socket from its node and drops its geometry.</summary>
    /// <param name="node">The node holding the socket.</param>
    /// <param name="socket">The socket to remove.</param>
    public void RemoveSocket(GraphNode node, GraphSocket socket)
    {
        ArgumentNullException.ThrowIfNull(node);

        node.RemoveSocket(socket);
        Geometry.RemoveSocket(socket);
    }

    /// <summary>Discards the whole graph and everything derived from it.</summary>
    public void Clear()
    {
        nodes.Clear();
        wires.Clear();
        Legend.Clear();
        Selection.Clear();
        Geometry.Clear();
        nextNodeSequence = 0;
        searchHighlight = null;
    }

    /// <summary>Measures every node whose content changed since it was last measured.</summary>
    /// <returns>Whether any node was remeasured.</returns>
    public bool EnsureGeometry()
    {
        var anyChanged = false;

        foreach (var node in nodes)
        {
            anyChanged |= GraphMetrics.Measure(node, Geometry);
        }

        return anyChanged;
    }

    /// <summary>Measured size of one node, remeasuring it first if its content changed.</summary>
    /// <param name="node">The node to size.</param>
    public Vector2 MeasuredSizeOf(GraphNode node)
    {
        EnsureGeometry();
        return Geometry.SizeOf(node);
    }

    /// <summary>Moves a node to the top of the z-order.</summary>
    /// <param name="node">The node to raise.</param>
    public void BringNodeToFront(GraphNode node)
    {
        if (nodes.Remove(node))
        {
            nodes.Add(node);
        }
    }

    /// <summary>Makes a node the primary selection and raises its whole chain above the rest.</summary>
    /// <param name="node">The node to select.</param>
    public void SelectNode(GraphNode node)
    {
        ArgumentNullException.ThrowIfNull(node);

        Selection.SetPrimary(node);

        if (nodes.RemoveAll(Selection.Connected.Contains) == 0)
        {
            return;
        }

        foreach (var connectedNode in Selection.Connected)
        {
            if (connectedNode != node)
            {
                nodes.Add(connectedNode);
            }
        }

        nodes.Add(node);
    }

    /// <summary>Selects a node, or clears the selection when it is already in the selected chain.</summary>
    /// <param name="node">The node to toggle.</param>
    public void ToggleSelection(GraphNode node)
    {
        if (Selection.PrimaryNode == node || Selection.Connected.Contains(node))
        {
            Selection.Clear();
        }
        else
        {
            SelectNode(node);
        }
    }

    /// <summary>Selects a wire, or clears it when that wire is already selected.</summary>
    /// <param name="wire">The wire to toggle.</param>
    public void SelectWire(GraphWire wire) => Selection.SelectWire(wire);

    public void ClearSelection() => Selection.Clear();

    /// <summary>Whether a node matches the active search filter.</summary>
    /// <param name="node">The node to test.</param>
    public bool MatchesSearchHighlight(GraphNode node)
    {
        ArgumentNullException.ThrowIfNull(node);

        return searchHighlight == null || TitleOrSubtitleContains(node, searchHighlight);
    }

    private static bool TitleOrSubtitleContains(GraphNode node, string text)
        => node.Title.Contains(text, StringComparison.OrdinalIgnoreCase)
        || (node.Subtitle?.Contains(text, StringComparison.OrdinalIgnoreCase) ?? false);

    /// <summary>
    /// Finds the next node whose title or subtitle contains <paramref name="query"/>, cycling in
    /// creation order from just after <paramref name="after"/>. Matches cycle in that order rather
    /// than in the z-ordered node list, which mutates as nodes are clicked.
    /// </summary>
    /// <param name="query">Text to search for.</param>
    /// <param name="after">The node the previous match was found at, or null to start over.</param>
    public GraphNode? FindNextNode(string query, GraphNode? after)
    {
        if (nodes.Count == 0 || string.IsNullOrWhiteSpace(query))
        {
            return null;
        }

        GraphNode? next = null;
        GraphNode? first = null;

        foreach (var node in nodes)
        {
            if (!TitleOrSubtitleContains(node, query))
            {
                continue;
            }

            if (first == null || node.Sequence < first.Sequence)
            {
                first = node;
            }

            if (after != null && node.Sequence > after.Sequence && (next == null || node.Sequence < next.Sequence))
            {
                next = node;
            }
        }

        return next ?? first;
    }

    /// <summary>Distinct node subtitles (entity classnames, node types), sorted.</summary>
    public List<string> GetDistinctSubtitles()
    {
        var subtitles = new SortedSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var node in nodes)
        {
            if (!string.IsNullOrEmpty(node.Subtitle))
            {
                subtitles.Add(node.Subtitle);
            }
        }

        return [.. subtitles];
    }

    /// <summary>Hides nodes whose subtitle is not listed; nodes without a subtitle stay visible.</summary>
    /// <param name="visibleSubtitles">The subtitles to keep visible.</param>
    public void SetSubtitleFilter(IEnumerable<string> visibleSubtitles)
    {
        var visible = new HashSet<string>(visibleSubtitles, StringComparer.OrdinalIgnoreCase);

        foreach (var node in nodes)
        {
            if (!string.IsNullOrEmpty(node.Subtitle))
            {
                node.Hidden = !visible.Contains(node.Subtitle);
            }
        }
    }

    public void ShowAllNodes()
    {
        foreach (var node in nodes)
        {
            node.Hidden = false;
        }
    }

    /// <summary>
    /// Hides every node outside the set <paramref name="mode"/> selects around
    /// <paramref name="node"/>. Isolating a group is a no-op for a node at the graph root.
    /// </summary>
    /// <param name="node">The node to isolate around.</param>
    /// <param name="mode">Which surrounding nodes to keep.</param>
    public void Isolate(GraphNode node, GraphIsolateMode mode)
    {
        ArgumentNullException.ThrowIfNull(node);

        if (mode == GraphIsolateMode.Group && node.GroupPath == null)
        {
            return;
        }

        var keep = NodesToKeep(node, mode);

        foreach (var member in nodes)
        {
            member.Hidden = !keep.Contains(member);
        }
    }

    private HashSet<GraphNode> NodesToKeep(GraphNode node, GraphIsolateMode mode)
    {
        switch (mode)
        {
            case GraphIsolateMode.Chain:
                var chain = new HashSet<GraphNode>();
                GraphSelection.TraverseConnected(node, chain);
                return chain;

            case GraphIsolateMode.Upstream:
            case GraphIsolateMode.Downstream:
                var cone = new HashSet<GraphNode> { node };
                GraphSelection.TraverseDirection(node, cone, mode == GraphIsolateMode.Upstream);
                return cone;

            case GraphIsolateMode.Group:
                var prefix = node.GroupPath + "/";
                return [.. nodes.Where(member => member.GroupPath != null
                    && (member.GroupPath == node.GroupPath || member.GroupPath.StartsWith(prefix, StringComparison.Ordinal)))];

            default:
                return [.. GetComponents().Find(component => component.Contains(node)) ?? [node]];
        }
    }

    /// <summary>The connected components of the graph, each node in exactly one list.</summary>
    public List<List<GraphNode>> GetComponents() => CollectComponents(includeHidden: true);

    public bool HasMultipleIslands() => GetComponents().Count > 1;

    /// <summary>
    /// Counts the self-loop wires and the nodes no wire touches, by walking every node and wire.
    /// </summary>
    public (int SelfLoops, int Orphans) CountSelfLoopsAndOrphans()
    {
        var selfLoops = 0;

        foreach (var wire in wires)
        {
            if (wire.From.Owner == wire.To.Owner)
            {
                selfLoops++;
            }
        }

        var orphans = nodes.Count(static node => !WiresOf(node).Any());

        return (selfLoops, orphans);
    }

    private List<List<GraphNode>> CollectComponents(bool includeHidden, bool skipDashed = false)
    {
        var visited = new HashSet<GraphNode>();
        var components = new List<List<GraphNode>>();

        foreach (var start in nodes)
        {
            if ((!includeHidden && start.Hidden) || !visited.Add(start))
            {
                continue;
            }

            var component = new List<GraphNode>();
            WalkComponent(start, visited, component, includeHidden, skipDashed);
            components.Add(component);
        }

        return components;
    }

    /// <summary>
    /// Undirected flood fill across socket wires, appending every newly visited node to
    /// <paramref name="component"/>. Callers seed <paramref name="visited"/> with the start node.
    /// </summary>
    private static void WalkComponent(GraphNode start, HashSet<GraphNode> visited, List<GraphNode> component, bool includeHidden, bool skipDashed = false)
    {
        var stack = new Stack<GraphNode>();
        stack.Push(start);

        while (stack.Count > 0)
        {
            var node = stack.Pop();
            component.Add(node);

            foreach (var wire in WiresOf(node))
            {
                if (skipDashed && wire.Dashed)
                {
                    continue;
                }

                var neighbor = wire.From.Owner == node ? wire.To.Owner : wire.From.Owner;

                if ((includeHidden || !neighbor.Hidden) && visited.Add(neighbor))
                {
                    stack.Push(neighbor);
                }
            }
        }
    }

    /// <summary>
    /// Visible components for packing: dashed wires (variable links, transitions) do not fuse two
    /// islands into one block, but a node reached only over dashed wires still packs with the
    /// island it links to the most, rather than drifting off as its own island.
    /// </summary>
    private List<List<GraphNode>> GetPackingComponents()
    {
        var components = CollectComponents(includeHidden: false, skipDashed: true);
        var componentOf = new Dictionary<GraphNode, int>();

        for (var i = 0; i < components.Count; i++)
        {
            foreach (var node in components[i])
            {
                componentOf[node] = i;
            }
        }

        var dashedOnly = new List<GraphNode>();

        foreach (var node in nodes)
        {
            if (node.Hidden || !componentOf.ContainsKey(node))
            {
                continue;
            }

            var wireCount = 0;
            var dashedCount = 0;

            foreach (var wire in WiresOf(node))
            {
                wireCount++;
                dashedCount += wire.Dashed ? 1 : 0;
            }

            if (wireCount > 0 && wireCount == dashedCount)
            {
                dashedOnly.Add(node);
            }
        }

        dashedOnly.Sort(static (a, b) => a.Sequence.CompareTo(b.Sequence));

        var shared = new Dictionary<int, (int Count, int LowestSequence)>();

        foreach (var node in dashedOnly)
        {
            shared.Clear();
            var from = componentOf[node];

            foreach (var wire in WiresOf(node))
            {
                var partner = wire.From.Owner == node ? wire.To.Owner : wire.From.Owner;

                if (partner == node || !componentOf.TryGetValue(partner, out var partnerComponent) || partnerComponent == from)
                {
                    continue;
                }

                if (!shared.TryGetValue(partnerComponent, out var entry))
                {
                    entry = (0, int.MaxValue);
                }

                shared[partnerComponent] = (entry.Count + 1, Math.Min(entry.LowestSequence, partner.Sequence));
            }

            var target = -1;
            var best = (Count: 0, LowestSequence: int.MaxValue);

            foreach (var (component, entry) in shared)
            {
                if (entry.Count > best.Count || (entry.Count == best.Count && entry.LowestSequence < best.LowestSequence))
                {
                    target = component;
                    best = entry;
                }
            }

            if (target < 0)
            {
                continue;
            }

            components[from].Remove(node);
            components[target].Add(node);
            componentOf[node] = target;
        }

        components.RemoveAll(static component => component.Count == 0);
        return components;
    }

    /// <summary>The packing components in creation order, each holding its nodes in creation order.</summary>
    private List<List<GraphNode>> GetLayoutComponents()
    {
        var components = GetPackingComponents();

        foreach (var component in components)
        {
            component.Sort(static (a, b) => a.Sequence.CompareTo(b.Sequence));
        }

        components.Sort(static (a, b) => a[0].Sequence.CompareTo(b[0].Sequence));
        return components;
    }

    /// <summary>Every wire touching a node, inputs first.</summary>
    /// <param name="node">The node to enumerate around.</param>
    public static IEnumerable<GraphWire> WiresOf(GraphNode node)
    {
        ArgumentNullException.ThrowIfNull(node);

        foreach (var socket in node.Inputs)
        {
            foreach (var wire in socket.Wires)
            {
                yield return wire;
            }
        }

        foreach (var socket in node.Outputs)
        {
            foreach (var wire in socket.Wires)
            {
                yield return wire;
            }
        }
    }

    /// <summary>The wires running inside each component, in creation order, indexed like <paramref name="components"/>.</summary>
    private List<GraphWire>[] WiresWithin(List<List<GraphNode>> components)
    {
        var componentOf = new Dictionary<GraphNode, int>();

        for (var i = 0; i < components.Count; i++)
        {
            foreach (var node in components[i])
            {
                componentOf[node] = i;
            }
        }

        var within = new List<GraphWire>[components.Count];

        for (var i = 0; i < components.Count; i++)
        {
            within[i] = [];
        }

        foreach (var wire in wires)
        {
            if (componentOf.TryGetValue(wire.From.Owner, out var from) &&
                componentOf.TryGetValue(wire.To.Owner, out var to) && from == to)
            {
                within[from].Add(wire);
            }
        }

        return within;
    }

    /// <summary>
    /// Lays out each connected component independently and packs the components toward a
    /// screen-like aspect. Hidden nodes keep their positions and take no part in either.
    /// </summary>
    /// <param name="cancellationToken">Ends the layout with an exception. The places of the nodes are not valid then.</param>
    public void LayoutNodesPacked(CancellationToken cancellationToken = default)
    {
        if (nodes.Count == 0)
        {
            return;
        }

        EnsureGeometry();
        Geometry.ClearAllRoutes();

        var components = GetLayoutComponents();
        var componentWires = WiresWithin(components);

        GraphLayout.LayoutIslands([.. components.Select(static c => c.Count)], LayoutOptions.LayoutBudgetMs, (i, sliceMs) =>
        {
            if (components[i].Count == 1)
            {
                components[i][0].Position = Vector2.Zero;
                return;
            }

            GraphModelLayout.Layout(components[i], componentWires[i], Geometry, LayoutOptions, sliceMs, cancellationToken);
        }, cancellationToken);

        var loose = components.Where(static c => c.Count == 1 && !WiresOf(c[0]).Any()).ToList();

        if (loose.Count > 0 && loose.Count < components.Count)
        {
            components = [.. components.Where(c => !loose.Contains(c))];
        }
        else
        {
            loose.Clear();
        }

        var mins = new Vector2[components.Count];
        var maxs = new Vector2[components.Count];

        for (var i = 0; i < components.Count; i++)
        {
            mins[i] = new Vector2(float.MaxValue);
            maxs[i] = new Vector2(float.MinValue);

            foreach (var node in components[i])
            {
                mins[i] = Vector2.Min(mins[i], node.Position);
                maxs[i] = Vector2.Max(maxs[i], node.Position + Geometry.SizeOf(node));
            }
        }

        var offsets = GraphLayout.PackIslands(mins, maxs);

        for (var i = 0; i < components.Count; i++)
        {
            var offset = offsets[i];

            foreach (var node in components[i])
            {
                node.Position += offset;

                foreach (var socket in node.Outputs)
                {
                    foreach (var wire in socket.Wires)
                    {
                        if (Geometry.TryRouteOf(wire) is { IsRouted: true } route)
                        {
                            for (var w = 0; w < route.Waypoints.Count; w++)
                            {
                                route.Waypoints[w] += offset;
                            }
                        }
                    }
                }
            }
        }

        StackLooseNodes(loose);
    }

    /// <summary>
    /// Puts the wireless nodes in a single column past the right edge of everything else, stacked
    /// in creation order.
    /// </summary>
    private void StackLooseNodes(List<List<GraphNode>> loose)
    {
        if (loose.Count == 0)
        {
            return;
        }

        var right = float.MinValue;

        foreach (var node in nodes)
        {
            if (!node.Hidden && !loose.Any(c => c[0] == node))
            {
                right = Math.Max(right, node.Position.X + Geometry.SizeOf(node).X);
            }
        }

        var x = right > float.MinValue ? right + GraphLayout.IslandPadding * 2f : 0f;
        var y = 0f;

        foreach (var node in loose.Select(static c => c[0]).OrderBy(static n => n.Sequence))
        {
            node.Position = new Vector2(x, y);
            y += Geometry.SizeOf(node).Y + GraphLayout.NodeSpacing;
        }
    }

    /// <summary>
    /// Re-runs the passes that follow placement with no time limit, on the islands the layout
    /// packed. A graph the budgeted pass gave up on gets the full treatment when the user
    /// explicitly asks for it. Wires whose ends moved are routed again.
    /// </summary>
    /// <param name="cancellationToken">Ends the passes early. The places reached so far are valid.</param>
    public void ReduceVisualComplexity(CancellationToken cancellationToken = default)
    {
        EnsureGeometry();

        var components = GetLayoutComponents();
        var componentWires = WiresWithin(components);

        for (var i = 0; i < components.Count; i++)
        {
            if (components[i].Count > 1)
            {
                GraphModelLayout.Refine(components[i], componentWires[i], Geometry, budgetMs: 0, cancellationToken);
            }
        }
    }

    /// <summary>
    /// Copies the nodes with their sizes and sockets, and the wires with their routes, so another
    /// thread can lay out the copy while this graph stays in use.
    /// </summary>
    public GraphDocument CopyForLayout()
    {
        EnsureGeometry();

        var copy = new GraphDocument { LayoutOptions = LayoutOptions };
        var sockets = new Dictionary<GraphSocket, GraphSocket>();

        foreach (var node in nodes)
        {
            var nodeCopy = new GraphNode { Sequence = node.Sequence, Position = node.Position, Hidden = node.Hidden };
            copy.nodes.Add(nodeCopy);

            foreach (var socket in node.Inputs)
            {
                CopySocket(socket, nodeCopy.AddInput(socket.Name, socket.Hue, socket.AllowMultiple));
            }

            foreach (var socket in node.Outputs)
            {
                CopySocket(socket, nodeCopy.AddOutput(socket.Name, socket.Hue));
            }

            // Mark the copy as measured
            var geometry = copy.Geometry.NodeOf(nodeCopy);
            geometry.Size = Geometry.SizeOf(node);
            geometry.ComputedVersion = nodeCopy.ContentVersion;
        }

        foreach (var wire in wires)
        {
            var wireCopy = new GraphWire(sockets[wire.From], sockets[wire.To]) { Dashed = wire.Dashed };
            copy.AddWire(wireCopy);
            copy.Geometry.CopyRoute(wireCopy, Geometry.TryRouteOf(wire));
        }

        return copy;

        void CopySocket(GraphSocket socket, GraphSocket socketCopy)
        {
            sockets[socket] = socketCopy;
            copy.Geometry.SetPivotOffset(socketCopy, Geometry.PivotOffsetOf(socket));
        }
    }

    /// <summary>
    /// Takes over the places of all nodes and the routes of all wires from a copy. The z-order of
    /// the nodes may have changed since <see cref="CopyForLayout"/>, but not the nodes and wires.
    /// </summary>
    /// <param name="copy">The copy after its layout.</param>
    public void TakeLayout(GraphDocument copy)
    {
        ArgumentNullException.ThrowIfNull(copy);

        var places = new Vector2[nextNodeSequence];

        foreach (var node in copy.nodes)
        {
            places[node.Sequence] = node.Position;
        }

        foreach (var node in nodes)
        {
            node.Position = places[node.Sequence];
        }

        for (var i = 0; i < wires.Count; i++)
        {
            Geometry.CopyRoute(wires[i], copy.Geometry.TryRouteOf(copy.wires[i]));
        }
    }

    /// <summary>
    /// Rebuilds the routes of the wires touching a node after it moved: a self-loop keeps its
    /// synthetic orbit pinned to the node, and a routed wire drops back to a plain curve, since a
    /// routed curve cannot follow a moving node.
    /// </summary>
    /// <param name="node">The node that moved.</param>
    public void ReanchorWireWaypoints(GraphNode node)
    {
        ArgumentNullException.ThrowIfNull(node);

        // WiresOf would allocate an iterator for each movement of a dragged node
        foreach (var socket in node.Inputs)
        {
            foreach (var wire in socket.Wires)
            {
                ReanchorWire(wire);
            }
        }

        foreach (var socket in node.Outputs)
        {
            foreach (var wire in socket.Wires)
            {
                ReanchorWire(wire);
            }
        }
    }

    private void ReanchorWire(GraphWire wire)
    {
        if (wire.From.Owner == wire.To.Owner)
        {
            GraphModelLayout.SynthesizeSelfLoop(wire, Geometry);
        }
        else
        {
            Geometry.TryRouteOf(wire)?.ClearRoute();
        }
    }
}
