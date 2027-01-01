using System.Linq;

namespace ValveResourceFormat.App.Main;

/// <summary>Part of the main window: a bar with tabs and the selected tab below, or two panes beside each other.</summary>
internal sealed class Pane
{
    /// <summary>Tabs of the pane, or null for two panes.</summary>
    public TabList? Tabs { get; }

    /// <summary>Left one of two panes, or null for a pane with tabs.</summary>
    public Pane? Left { get; }

    /// <summary>Right one of two panes, or null for a pane with tabs.</summary>
    public Pane? Right { get; }

    /// <summary>Bars from left to right, also those of the panes inside.</summary>
    public IEnumerable<TabList> AllLists => Tabs == null ? Left!.AllLists.Concat(Right!.AllLists) : [Tabs];

    /// <summary>All tabs from left to right, also those of the panes inside.</summary>
    public IEnumerable<Tab> AllTabs => AllLists.SelectMany(static list => list.Tabs);

    /// <summary><see cref="AllTabs"/> and the quick previews inside.</summary>
    public IEnumerable<Tab> AllTabsAndPreviews => AllTabs.Concat(AllTabs.SelectMany(static tab => tab.View?.Previews ?? []));

    /// <summary>Returns the bar that contains a tab, or null for a closed tab.</summary>
    public TabList? FindList(Tab tab) => AllLists.FirstOrDefault(list => list.Tabs.Contains(tab));

    public Pane(TabList tabs)
    {
        Tabs = tabs;
    }

    public Pane(Pane left, Pane right)
    {
        Left = left;
        Right = right;
    }
}
