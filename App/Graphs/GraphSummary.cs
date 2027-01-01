using System.Globalization;
using ValveResourceFormat.Graphs;

namespace ValveResourceFormat.App.Graphs;

/// <summary>Description of a graph for the sidebar, hidden nodes included. Never changes. Only the viewer thread reads the content of <see cref="Islands"/>.</summary>
/// <param name="Counts">Lines with the numbers of nodes, connections and islands.</param>
/// <param name="Types">Different subtitles of the nodes in the order of the names, empty for fewer than two.</param>
/// <param name="Lines">Rows of the legend for wires and sockets.</param>
/// <param name="NodeColors">Rows of the legend for the headers and bodies of nodes.</param>
/// <param name="Islands">Nodes that wires connect, one list for each island.</param>
internal sealed record GraphSummary(
    string[] Counts,
    string[] Types,
    GraphLegendEntry[] Lines,
    GraphLegendEntry[] NodeColors,
    List<List<GraphNode>> Islands)
{
    public static GraphSummary Empty { get; } = new([], [], [], [], []);

    /// <summary>Describes a graph that nobody changes meanwhile.</summary>
    public static GraphSummary Create(GraphDocument document)
    {
        var islands = document.GetComponents();
        var types = document.GetDistinctSubtitles();
        var (lines, nodeColors) = GetLegend(document);

        if (types.Count < 2)
        {
            types = [];
        }

        return new GraphSummary(GetCounts(document, islands.Count), [.. types], lines, nodeColors, islands);
    }

    private static string[] GetCounts(GraphDocument document, int islandCount)
    {
        var (selfLoops, orphans) = document.CountSelfLoopsAndOrphans();

        List<string> counts =
        [
            FormatCount(document.NodeCount, "node"),
            FormatCount(document.WireCount, "connection"),
            FormatCount(islandCount, "island"),
        ];

        if (selfLoops > 0)
        {
            counts.Add(FormatCount(selfLoops, "self-loop"));
        }

        if (orphans > 0)
        {
            counts.Add(FormatCount(orphans, "unconnected node"));
        }

        return [.. counts];
    }

    private static string FormatCount(int count, string noun)
    {
        var ending = count == 1 ? string.Empty : "s";
        return string.Create(CultureInfo.InvariantCulture, $"{count} {noun}{ending}");
    }

    /// <summary>Gets the rows of the legend whose color the graph has. Only the color counts, not its meaning.</summary>
    private static (GraphLegendEntry[] Lines, GraphLegendEntry[] NodeColors) GetLegend(GraphDocument document)
    {
        HashSet<GraphHue> headers = [];
        HashSet<GraphHue> tints = [];
        HashSet<GraphHue> solid = [];
        HashSet<GraphHue> dashed = [];

        foreach (var node in document.Nodes)
        {
            headers.Add(node.EffectiveCategory);

            if (node.BodyTint is { } tint)
            {
                tints.Add(tint);
            }

            // A solid wire has the color of a socket, which also shows without a wire
            foreach (var socket in node.Inputs)
            {
                solid.Add(socket.Hue);
            }

            foreach (var socket in node.Outputs)
            {
                solid.Add(socket.Hue);
            }
        }

        foreach (var wire in document.Wires)
        {
            if (wire.Dashed)
            {
                dashed.Add(wire.From.Hue);
            }
        }

        List<GraphLegendEntry> lines = [];
        List<GraphLegendEntry> nodeColors = [];

        foreach (var entry in document.Legend)
        {
            switch (entry.Kind)
            {
                case GraphLegendKind.Wire when solid.Contains(entry.Hue):
                case GraphLegendKind.DashedWire when dashed.Contains(entry.Hue):
                    lines.Add(entry);
                    break;

                case GraphLegendKind.Category when headers.Contains(entry.Hue):
                case GraphLegendKind.BodyTint when tints.Contains(entry.Hue):
                    nodeColors.Add(entry);
                    break;
            }
        }

        return ([.. lines], [.. nodeColors]);
    }
}
