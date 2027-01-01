#if DEBUG
using System.Linq;
using ValveResourceFormat.App.Configuration;
using ValveResourceFormat.App.Files;
using ValveResourceFormat.App.Main;
using ValveResourceFormat.UI.Controls;
using ValveResourceFormat.UI.Core;
using ValveResourceFormat.UI.Drawing;

namespace ValveResourceFormat.App.Shell;

/// <summary>Tabs, and parts of the title row and of the bottom panel.</summary>
internal sealed class GalleryWindow : GalleryPage
{
    /// <summary>Tab that equals no other one with the same title.</summary>
    private sealed class MainTab(string title, string iconName, bool isPinned = false, bool isLoading = false) : ITabItem
    {
        public string Title => title;
        public string Path => title;
        public Icon Icon => AppIcons.Icons[iconName];
        public bool IsPinned => isPinned;
        public bool IsLoading => isLoading;
    }

    private sealed record InnerTab(string Title) : IInnerTabItem;

    private static readonly string[] InnerTitles = ["MODEL", "a&b", "i", "MVTX (11)", "日本語", "AG2 ANIMATION GRAPH (a name that doesn't fit)", "DATA"];

    private readonly List<MainTab> MainTabs =
    [
        new("Pinned", "Log", isPinned: true),
        new("Tab", "File"),
        new("Tab that loads", "File", isLoading: true),
        new("Tab with a title that is too long for the width", "File"),
    ];

    private MainTab SelectedTab;

    /// <summary>Number of selections so far.</summary>
    private int SelectionCount;

    private readonly InnerTab[] InnerTabs = [.. InnerTitles.Select(static title => new InnerTab(title))];

    private InnerTab SelectedInnerTab;

    public GalleryWindow(Tab tab) : base(tab, "Tabs and window")
    {
        SelectedTab = MainTabs[1];
        SelectedInnerTab = InnerTabs[0];
    }

    protected override void Build(Ui ui)
    {
        using (ui.Group("Main tabs"))
        {
            BuildMainTabs(ui);
        }

        using (ui.Group("Inner tabs"))
        {
            SelectedInnerTab = ui.InnerTabBar("Example inner tabs", InnerTabs, SelectedInnerTab).Selected ?? SelectedInnerTab;
            ui.NextLooks(new ControlLook(ControlState.Normal, HasFocusRing: true));
            SelectedInnerTab = ui.InnerTabBar("Focused inner tabs", InnerTabs, SelectedInnerTab).Selected ?? SelectedInnerTab;
        }

        using (ui.Group("Buttons of the title row"))
        using (ui.Row(wraps: true, hasSpacing: true))
        {
            foreach (var state in GalleryState.All)
            {
                using (state.OpenNamed(ui))
                using (ui.TitleRow())
                {
                    ui.TitleBarButton(AppIcons.Icons["Discord"], "");
                }
            }
        }

        using (ui.Group("Bottom panel"))
        using (ui.BottomPanel())
        {
            ui.PanelTitle("Title");
            ui.KeyHints(AppKeyHints.All);
        }

        using (ui.Group("Buttons of the bottom panel"))
        using (ui.Row(wraps: true, hasSpacing: true))
        {
            foreach (var state in GalleryState.Enabled)
            {
                using (state.OpenNamed(ui))
                {
                    ui.PanelUpdate("Update available", AppIcons.Icons["UpdateAvailable"], AppIcons.Icons["UpdateAvailableBlack"]);
                    state.ApplyTo(ui);
                    ui.PanelVersion(AppInfo.DisplayVersion);
                }
            }
        }
    }

    private void BuildMainTabs(Ui ui)
    {
        var result = ui.TabBar("Example tabs", "Plus button", MainTabs, SelectedTab, SelectionCount);

        if (result.Selected is { } selected)
        {
            SelectedTab = selected;
            SelectionCount++;
        }

        if (result.Moved is { } moved)
        {
            MainTabs.Remove(moved);
            MainTabs.Insert(result.MovedTo, moved);
        }

        var closed = result.Closed;

        if (result.Menu is { } menu)
        {
            using (ui.ContextMenu())
            using (ui.Disable(menu.Tab.IsPinned))
            {
                if (ui.MenuItem("Close"))
                {
                    closed = menu.Tab;
                }
            }
        }

        if (result.IsPlusClicked)
        {
            MainTabs.Add(new("New tab", "File"));
        }

        if (closed != null)
        {
            MainTabs.Remove(closed);

            if (closed == SelectedTab)
            {
                SelectedTab = MainTabs[0];
            }
        }
    }
}
#endif
