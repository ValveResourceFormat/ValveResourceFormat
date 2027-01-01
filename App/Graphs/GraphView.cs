using System.Threading.Tasks;
using ValveResourceFormat.App.Files;
using ValveResourceFormat.App.Main;
using ValveResourceFormat.App.Viewers;
using ValveResourceFormat.Graphs;
using ValveResourceFormat.UI.Base;
using ValveResourceFormat.UI.Controls;
using ValveResourceFormat.UI.Core;
using ValveResourceFormat.UI.Drawing;

namespace ValveResourceFormat.App.Graphs;

/// <summary>View with the picture of a <see cref="GLGraphViewer"/>.</summary>
/// <param name="tab">Tab that owns the view.</param>
/// <param name="viewer">Viewer that draws the picture, not started yet.</param>
internal sealed class GraphView(Tab tab, GLGraphViewer viewer) : FlatView<GLGraphViewer>(tab, viewer)
{
    /// <summary>Number of rows above which "Filter" scrolls.</summary>
    private const int LargestTypeCount = 12;

    private static readonly KeyHint[] Hints =
    [
        new("Drag", "Pan", AppIcons.Icons["Keys.MouseLeftDrag"]),
        new("Scroll", "Zoom", AppIcons.Icons["Keys.MouseScroll"]),
        new("Shift+Click", "Multi-select", AppIcons.Icons["Keys.Shift"], AppIcons.Icons["Keys.MouseLeft"]),
        new("Ctrl+Drag", "Move connected", AppIcons.Icons["Keys.Ctrl"], AppIcons.Icons["Keys.MouseLeftDrag"]),
        new("Right click", "Menu", AppIcons.Icons["Keys.MouseRight"]),
        new("Ctrl+0", "Fit", AppIcons.Icons["Keys.Ctrl"], AppIcons.Icons["Keys.0"]),
        new("Ctrl+C", "Copy", AppIcons.Icons["Keys.Ctrl"], AppIcons.Icons["Keys.C"]),
        new("F11", "Fullscreen", AppIcons.Icons["Keys.F11"]),
    ];

    /// <summary>Types of the nodes in <see cref="TypeRows"/>.</summary>
    private string[] Types = [];

    private CheckRows TypeRows = new(new CheckItems([]));

    /// <summary>Target of the last opened menu, or null before the first one.</summary>
    private GraphMenu? GraphMenu;

    public override KeyHint[] KeyHints => Hints;

    protected override bool HasShaders => false;

    public override async Task LoadAsync(Job job)
    {
        await base.LoadAsync(job);

        Viewer.FileOpened += OpenFile;
        Viewer.MenuRequested += OpenMenu;
    }

    private void OpenFile(string path) => Tab.Jobs.Start("Open file", job => Tab.App.OpenReferenceAsync(path, Tab.Context!, Tab, job));

    private void OpenMenu(GraphMenu menu)
    {
        GraphMenu = menu;
        Menu.Open(menu.Position, menu.IsByKey);
    }

    protected override void BuildSidebar(Ui ui)
    {
        var summary = Viewer.Summary.Value;

        using (ui.Column())
        {
            foreach (var line in summary.Counts)
            {
                using (ui.Item(line))
                {
                    ui.Label(line);
                }
            }
        }

        using (ui.Group("Search"))
        {
            BuildSearch(ui);
        }

        using (ui.Group("View"))
        using (ui.Column("Wires:"))
        {
            ui.Dropdown("", Viewer.WireShape, GLGraphViewer.WireShapeNames);
        }

        if (summary.Types != Types)
        {
            Types = summary.Types;
            TypeRows = new CheckRows(new CheckItems(Types));
        }

        ui.CheckList("Filter", TypeRows, Viewer.CheckedTypes, LargestTypeCount);

        using (ui.Group("Legend"))
        {
            BuildLegend(ui, "Line types", summary.Lines);
            BuildLegend(ui, "Node types", summary.NodeColors);
        }
    }

    private void BuildSearch(Ui ui)
    {
        var text = Viewer.SearchText.Value;

        if (ui.TextField("Search", ref text, out var isSubmitted, placeholder: "Name search (Enter = next)", repeats: true))
        {
            Viewer.SearchText.Set(text);
        }

        if (isSubmitted)
        {
            Viewer.FindNext();
        }
    }

    private static void BuildLegend(Ui ui, string title, GraphLegendEntry[] entries)
    {
        if (entries.Length == 0)
        {
            return;
        }

        using (ui.Item(title))
        using (ui.Column(title, namesControls: false, hasSpacing: true))
        {
            foreach (var entry in entries)
            {
                using (ui.Item(entry.Label))
                {
                    BuildLegendRow(ui, entry);
                }
            }
        }
    }

    private static void BuildLegendRow(Ui ui, GraphLegendEntry entry)
    {
        var theme = Theme.Current;
        var hue = theme.Graph.Hues[(int)entry.Hue];

        switch (entry.Kind)
        {
            case GraphLegendKind.Wire:
                ui.LegendRow(entry.Label, hue.Signal, LegendSample.Line);
                break;

            case GraphLegendKind.DashedWire:
                ui.LegendRow(entry.Label, hue.Signal, LegendSample.DashedLine);
                break;

            case GraphLegendKind.Category:
                ui.LegendRow(entry.Label, hue.Category, LegendSample.Square);
                break;

            case GraphLegendKind.BodyTint:
                ui.LegendRow(entry.Label, theme.GetGraphBodyTint(hue), LegendSample.Square);
                break;
        }
    }

    protected override void BuildMenu(Ui ui)
    {
        var menu = GraphMenu!;
        var node = menu.Node;

        if (menu.Path is { } path && ui.MenuItem($"Open {path}"))
        {
            OpenFile(path);
        }

        if (node != null && menu.HasOtherIslands && ui.MenuItem("Focus on this island"))
        {
            Viewer.Isolate(node, GraphIsolateMode.Island);
        }

        if (ui.MenuItem("Show everything"))
        {
            Viewer.ShowEverything();
        }

        if (node == null)
        {
            return;
        }

        ui.MenuSeparator();

        if (ui.MenuItem("Isolate chain"))
        {
            Viewer.Isolate(node, GraphIsolateMode.Chain);
        }

        if (ui.MenuItem("Isolate upstream"))
        {
            Viewer.Isolate(node, GraphIsolateMode.Upstream);
        }

        if (ui.MenuItem("Isolate downstream"))
        {
            Viewer.Isolate(node, GraphIsolateMode.Downstream);
        }

        if (menu.GroupName is { } group && ui.MenuItem($"Isolate group '{group}'"))
        {
            Viewer.Isolate(node, GraphIsolateMode.Group);
        }
    }

    protected override void BuildOverlay(Ui ui)
    {
        if (Viewer.HasNothingToShow.Value)
        {
            ui.Placeholder("Nothing to show");
        }
    }
}
