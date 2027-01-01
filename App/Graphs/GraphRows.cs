using System.Linq;
using ValveResourceFormat.App.Drawing;
using ValveResourceFormat.Graphs;
using ValveResourceFormat.UI.Core;

namespace ValveResourceFormat.App.Graphs;

/// <summary>Nodes of a graph as rows, in the order of <see cref="GraphNode.Sequence"/>. UI thread only, unless stated otherwise.</summary>
internal sealed class GraphRows : IViewportRows
{
    private readonly GLGraphViewer Viewer;

    /// <summary>Title of each node, with the type, rows and connections as cells.</summary>
    private readonly ViewerValue<RowEntry[]> Rows;

    /// <summary>Index of the selected node, or -1.</summary>
    private readonly ViewerValue<int> Selected;

    /// <summary>Nodes of the rows. Viewer thread only.</summary>
    private GraphNode[] Nodes = [];

    /// <summary>Newest value for <see cref="Rows"/>, which is never changed. Viewer thread only.</summary>
    private RowEntry[] LoadedRows = [];

    /// <param name="viewer">Viewer that runs the actions.</param>
    /// <param name="values">Values of the viewer.</param>
    /// <param name="selection">Selection of the graph.</param>
    public GraphRows(GLGraphViewer viewer, ViewerValues values, GraphSelection selection)
    {
        Viewer = viewer;
        Rows = values.Add(() => LoadedRows);
        Selected = values.Add(() => selection.PrimaryNode?.Sequence ?? -1);
    }

    /// <summary>Describes the nodes of a new graph. Viewer thread only.</summary>
    public void Load(GraphDocument document)
    {
        Nodes = [.. document.Nodes];
        LoadedRows = [.. Nodes.Select(CreateRow)];
    }

    public int Count => Rows.Value.Length;

    public RowEntry Describe(int row) => Rows.Value[row] with { IsSelected = row == Selected.Value };

    public bool Act(ControlAction action, int row)
    {
        switch (action)
        {
            case ControlAction.Select:
                Selected.Set(row, () => Viewer.Select(Nodes[row]));
                return true;

            case ControlAction.Open:
                Selected.Set(row, () => Viewer.Select(Nodes[row]));
                Viewer.OpenSelected();
                return true;

            case ControlAction.Menu:
                Selected.Set(row, () => Viewer.Select(Nodes[row]));
                Viewer.OpenSelectedMenu();
                return true;

            case ControlAction.ScrollIntoView:
                Selected.Set(row, () => Viewer.Reveal(Nodes[row]));
                return true;

            default:
                return false;
        }
    }

    private static RowEntry CreateRow(GraphNode node) => new(node.Sequence, node.Title)
    {
        Cells = [node.Subtitle ?? string.Empty, GetRows(node), GetConnections(node)],
    };

    private static string GetRows(GraphNode node)
    {
        var texts = new List<string>();

        foreach (var row in node.Rows)
        {
            switch (row)
            {
                case TextRow text:
                    texts.Add(text.Text);
                    break;

                case ResourceRow resource:
                    texts.Add(resource.Text);
                    break;

                case AnnotationRow annotation:
                    texts.Add(annotation.Text);
                    break;

                case SocketRow socket:
                    texts.Add(socket.Socket.Name);
                    break;

                case PairedSocketRow pair:
                    texts.Add(pair.Input?.Name ?? string.Empty);
                    texts.Add(pair.Output?.Name ?? string.Empty);
                    break;
            }
        }

        return string.Join(", ", texts.Where(static text => text.Length > 0));
    }

    private static string GetConnections(GraphNode node)
    {
        var sources = node.Neighbors(upstream: true).Select(static source => $"from {source.Title}");
        var targets = node.Neighbors(upstream: false).Select(static target => $"to {target.Title}");

        return string.Join(", ", sources.Concat(targets).Distinct());
    }
}
