using ValveResourceFormat.UI.Base;

namespace ValveResourceFormat.App.Main;

/// <summary>Tabs of one bar, and the selected one. UI thread only.</summary>
internal sealed class TabList(Application app)
{
    private readonly List<Tab> Items = [];

    /// <summary>Tabs from left to right.</summary>
    public IReadOnlyList<Tab> Tabs => Items;

    /// <summary>Selected tab, or null without tabs.</summary>
    public Tab? Selected { get; private set; }

    /// <summary>Adds a tab to the right of the selected one, and selects the new tab.</summary>
    public void Add(Tab tab)
    {
        var index = Selected == null ? 0 : Items.IndexOf(Selected) + 1;
        Items.Insert(index, tab);
        Show(tab);
    }

    /// <summary>Selects a tab for the user. Another tab than the selected one clears <see cref="Tab.OpenedFrom"/> of all tabs.</summary>
    /// <param name="tab">Tab to select.</param>
    /// <param name="movesFocus">Whether the content of the tab gets the focus.</param>
    public void Select(Tab tab, bool movesFocus = true)
    {
        if (tab != Selected)
        {
            foreach (var item in Items)
            {
                item.OpenedFrom = null;
            }
        }

        Show(tab, movesFocus);
    }

    /// <summary>Selects the tab at an index, unless there are fewer tabs.</summary>
    public void SelectAt(int index)
    {
        if (index < Items.Count)
        {
            Select(Items[index]);
        }
    }

    public void SelectLast() => SelectAt(Math.Max(Items.Count - 1, 0));

    /// <summary>Selects the tab beside the selected one, and starts over at the ends.</summary>
    /// <param name="step">1 for the next tab, or -1 for the previous one.</param>
    public void SelectNext(int step)
    {
        if (Selected != null)
        {
            SelectAt((Items.IndexOf(Selected) + step + Items.Count) % Items.Count);
        }
    }

    private void Show(Tab tab, bool movesFocus = true)
    {
        Selected = tab;
        app.ActiveTabs = this;

        if (movesFocus)
        {
            tab.Page.FocusLast();
        }
        else
        {
            // An earlier selection may still wait for the content
            tab.Page.CancelFocus();
        }
    }

    /// <summary>Closes all tabs, from the last to the first.</summary>
    public void CloseAll() => CloseRange(0, Items.Count);

    /// <summary>Closes all tabs but one. Does nothing for a tab that is closed already.</summary>
    public void CloseOthers(Tab tab)
    {
        CloseToRight(tab);
        CloseToLeft(tab);
    }

    /// <summary>Closes all tabs to the left of a tab, which gets selected in place of a closed one.</summary>
    /// <inheritdoc cref="CloseOthers"/>
    public void CloseToLeft(Tab tab)
    {
        var index = Items.IndexOf(tab);

        if (index < 0)
        {
            return;
        }

        if (Items.IndexOf(Selected!) < index)
        {
            Show(tab);
        }

        CloseRange(0, index);
    }

    /// <summary>Closes all tabs to the right of a tab, which gets selected in place of a closed one.</summary>
    /// <inheritdoc cref="CloseOthers"/>
    public void CloseToRight(Tab tab)
    {
        var index = Items.IndexOf(tab);

        if (index < 0)
        {
            return;
        }

        if (Items.IndexOf(Selected!) > index)
        {
            Show(tab);
        }

        CloseRange(index + 1, Items.Count);
    }

    /// <summary>Closes the tabs from <paramref name="end"/>, which is excluded, down to <paramref name="start"/>.</summary>
    private void CloseRange(int start, int end)
    {
        for (var i = end - 1; i >= start; i--)
        {
            Close(Items[i]);
        }
    }

    /// <summary>Removes a tab at once, and closes the file after the frame. Does nothing for a tab that is closed already.</summary>
    public void Close(Tab tab)
    {
        var index = Items.IndexOf(tab);

        if (index < 0)
        {
            return;
        }

        Log.Info(nameof(Application), $"Closing {tab.Title}");
        Items.RemoveAt(index);

        if (Items.Count == 0)
        {
            Selected = null;
        }
        else if (tab == Selected)
        {
            // Prefer the tab that opened this one, unless that tab is in another pane
            var next = tab.OpenedFrom;

            if (next == null || !Items.Contains(next))
            {
                next = Items[Math.Min(index, Items.Count - 1)];
            }

            Show(next);
        }

        foreach (var item in Items)
        {
            if (item.OpenedFrom == tab)
            {
                item.OpenedFrom = null;
            }
        }

        app.CloseAfterFrame(tab);
    }
}
