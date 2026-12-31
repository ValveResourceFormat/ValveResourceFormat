using System.Linq;
using System.Runtime.CompilerServices;
using ValveResourceFormat.UI.Core;
using ValveResourceFormat.UI.Drawing;

namespace ValveResourceFormat.UI.Controls;

/// <summary>Bar with tabs that share the width, in the look of a browser.</summary>
public static class TabBarControl
{
    /// <summary>
    /// Shows the tabs beside each other, and a plus button behind the last one. A press selects a tab, and so do the arrow keys while the bar has the focus.
    /// The caller changes the tabs according to the result, and builds the context menu of a tab.
    /// </summary>
    /// <param name="ui">Builder of the content.</param>
    /// <param name="name">Name for automation.</param>
    /// <param name="plusName">Name of the plus button for automation and the tooltip.</param>
    /// <param name="tabs">Tabs from left to right.</param>
    /// <param name="selected">Selected tab, or null without tabs.</param>
    /// <param name="selectionCount">Number of selections so far. Each one scrolls to the selected tab, also when that is the same one.</param>
    public static TabBarResult<T> TabBar<T>(this Ui ui, string name, string plusName, IReadOnlyList<T> tabs, T? selected, int selectionCount, [CallerFilePath] string file = "", [CallerLineNumber] int line = 0)
        where T : class, ITabItem
    {
        var bar = ui.Add<TabBarBackground>(Role.TabList, name, file, line, new LayoutStyle
        {
            Arrangement = Arrangement.Row,
            Width = Sizing.Grow,
            Height = new Sizing(Grows: false, FitsContent: true),
            // Space beside the round corners of the content
            Padding = new Edges(Theme.LargeRadius, 0, Theme.LargeRadius, 0),
            Gap = Theme.ThinSpacing,
            AlignY = Alignment.Center,
            ClipsX = true,
        });

        bar.Begin(ui, tabs.Count);
        TabBarMenu<T>? menu = null;

        if (ui.GetMenu(bar) is { Target: TabBarMenu<ITabItem> target } shown)
        {
            var tab = (T)target.Tab;
            menu = new TabBarMenu<T>(tab, target.Position, target.Total);
            shown.IsTargetGone = !tabs.Contains(tab);
        }

        // Tabs that keep their places can still be scrolled, also when the rest would fit
        var keepsArrows = bar.HoldsWidths && bar.HasArrows;

        using (ui.Enter(bar, file, line))
        {
            bar.LeftArrow = TabArrowButton.Add(ui, "Scroll left", pointsRight: false, keepsArrows);
            var result = AddTabs(ui, bar, tabs, selected, selectionCount, menu, keepsArrows, file, line);
            bar.RightArrow = TabArrowButton.Add(ui, "Scroll right", pointsRight: true, keepsArrows);
            bar.PlusButton = TabPlusButton.Add(ui, plusName);

            if (bar.LeftArrow.IsClicked)
            {
                bar.Scroll(-1);
            }

            if (bar.RightArrow.IsClicked)
            {
                bar.Scroll(1);
            }

            return result with { IsPlusClicked = bar.PlusButton.IsClicked };
        }
    }

    /// <summary>Adds the row of tabs to the bar.</summary>
    private static TabBarResult<T> AddTabs<T>(Ui ui, TabBarBackground bar, IReadOnlyList<T> tabs, T? selected, int selectionCount, TabBarMenu<T>? menu, bool keepsArrows, string file, int line)
        where T : class, ITabItem
    {
        // Kept arrows stay at both ends, also when the tabs need less space
        var width = keepsArrows ? Sizing.Grow : default;
        var strip = ui.Add<TabStrip>(Role.Group, string.Empty, file, line, TabStrip.Style with { Width = width });

        bar.Strip = strip;
        strip.SelectionCount = selectionCount;
        strip.UpdateDrag(ui, tabs.Count);

        T? chosen = null;
        T? closed = null;
        T? moved = null;
        var dragged = FindDragged(strip, tabs);

        using (ui.Enter(strip, file, line))
        {
            for (var i = 0; i < tabs.Count; i++)
            {
                var index = GetIndexAt(i, dragged, strip.DropIndex);
                var item = tabs[index];

                using (ui.Item(item, file, line))
                {
                    var tab = TabButton.Add(ui, item, item == selected, file, line);
                    bar.Tabs.Add(tab);
                    tab.IsRemoved = false;
                    tab.HasMenu = item == menu?.Tab;
                    tab.Position = index + 1;
                    tab.Total = tabs.Count;

                    if (tab.IsChosen || i == bar.KeyTarget)
                    {
                        chosen = item;
                    }

                    if (tab.IsDropped)
                    {
                        moved = item;
                    }

                    if (tab.IsClosed)
                    {
                        closed = item;
                    }

                    if (tab.CloseButton!.IsClicked)
                    {
                        closed = item;
                        bar.HoldsWidths = true;
                    }
                }
            }

            foreach (var tab in strip.Pictures.Shown)
            {
                if (strip.Pictures.ShowsRemoved(ui, tab))
                {
                    using (ui.Item(tab.Tab!, file, line))
                    {
                        TabButton.Add(ui, tab.Tab!, isSelected: false, file, line).IsRemoved = true;
                    }
                }
            }

            if (tabs.Count == 0)
            {
                // Tab without a width, which keeps the height of the bar
                using (ui.OpenContainer(TabButton.Style with { Width = Sizing.Fixed(0) }, file, line))
                {
                    ItemIcon.Add(ui, icon: null, Theme.IconSize);
                }
            }
        }

        return new TabBarResult<T>(chosen, closed, moved, strip.DropIndex, IsByKey: bar.KeyTarget != null, menu, IsPlusClicked: false);
    }

    /// <summary>Finds the index of the dragged tab, or -1 for none.</summary>
    private static int FindDragged<T>(TabStrip strip, IReadOnlyList<T> tabs) where T : class, ITabItem
    {
        for (var i = 0; i < tabs.Count; i++)
        {
            if (tabs[i] == strip.Dragged?.Tab)
            {
                return i;
            }
        }

        return -1;
    }

    /// <summary>Gets the index of the tab that shows at a position, while the others make room for the dragged one.</summary>
    /// <param name="position">Position in the bar, from 0 on.</param>
    /// <param name="dragged">Index of the dragged tab, or -1 for none.</param>
    /// <param name="dropIndex">Position of the dragged tab.</param>
    private static int GetIndexAt(int position, int dragged, int dropIndex)
    {
        if (dragged < 0)
        {
            return position;
        }

        if (position == dropIndex)
        {
            return dragged;
        }

        // Index among the tabs without the dragged one
        var index = position < dropIndex ? position : position - 1;
        return index < dragged ? index : index + 1;
    }
}
