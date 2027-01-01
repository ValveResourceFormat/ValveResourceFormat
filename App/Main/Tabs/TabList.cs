using System.Diagnostics.CodeAnalysis;
using System.Linq;
using System.Threading.Tasks;
using ValveResourceFormat.UI.Base;

namespace ValveResourceFormat.App.Main;

/// <summary>Tabs of one bar, and the selected one. UI thread only.</summary>
internal sealed class TabList
{
    private readonly Application App;

    /// <summary>Tabs from left to right, with the pinned one first.</summary>
    private readonly List<Tab> Items = [];

    /// <summary>Tabs from left to right.</summary>
    public IReadOnlyList<Tab> Tabs => Items;

    public Tab Selected { get; private set; }

    /// <summary>
    /// Number of selections so far, also of the tab that was selected already.
    /// A command that closes other tabs counts each closed one before the selected tab too. Each number scrolls the selected tab into view.
    /// </summary>
    public int SelectionCount { get; private set; }

    /// <param name="app">App that contains the tabs.</param>
    /// <param name="pinned">Tab that is selected at the start, and stays the first one.</param>
    public TabList(Application app, Tab pinned)
    {
        App = app;
        Items.Add(pinned);
        Show(pinned);
    }

    /// <summary>Adds a tab to the right of the selected one, selects the new tab and starts the load.</summary>
    public void Add(Tab tab) => Insert(Items.IndexOf(Selected) + 1, tab);

    /// <summary>Adds a tab behind all others, selects the new tab and starts the load.</summary>
    public void AddLast(Tab tab) => Insert(Items.Count, tab);

    /// <summary>Adds a tab at an index behind the pinned one, selects the new tab and starts the load.</summary>
    public void Insert(int index, Tab tab)
    {
        Items.Insert(index, tab);
        Show(tab);

        // Another tab can cover this one before the next frame
        tab.Load();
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

    public void SelectLast() => Select(Items[^1]);

    /// <summary>Selects the tab beside the selected one, and starts over at the ends.</summary>
    /// <param name="step">1 for the next tab, or -1 for the previous one.</param>
    public void SelectNext(int step) => SelectAt((Items.IndexOf(Selected) + step + Items.Count) % Items.Count);

    [MemberNotNull(nameof(Selected))]
    private void Show(Tab tab, bool movesFocus = true)
    {
        Selected = tab;
        SelectionCount++;
        App.ActiveTabs = this;
        tab.Page.OnSelected(movesFocus);
    }

    /// <summary>Moves a tab to another place.</summary>
    /// <param name="tab">Tab to move.</param>
    /// <param name="index">Index of the tab after the move.</param>
    public void Move(Tab tab, int index)
    {
        Items.Remove(tab);
        Items.Insert(Math.Min(index, Items.Count), tab);
    }

    /// <summary>Closes a tab for the user, unless the view refuses.</summary>
    public void RequestClose(Tab tab) => RequestClose([tab]);

    /// <summary>Closes all tabs but the pinned one for the user.</summary>
    public void CloseAll() => RequestClose(Items);

    /// <summary>Closes all tabs but one and the pinned one for the user.</summary>
    public void CloseOthers(Tab tab) => RequestClose(Items.Where(item => item != tab), tab);

    /// <summary>Closes all tabs to the left of a tab for the user.</summary>
    public void CloseToLeft(Tab tab) => RequestClose(Items.Take(Items.IndexOf(tab)), tab);

    /// <summary>Closes all tabs to the right of a tab for the user.</summary>
    public void CloseToRight(Tab tab) => RequestClose(Items.Skip(Items.IndexOf(tab) + 1), tab);

    /// <summary>Closes tabs for the user, from the last to the first, until a view refuses.</summary>
    /// <param name="tabs">Tabs to close, from left to right. A pinned one stays.</param>
    /// <param name="kept">Tab that gets selected in place of a closed one, or null. Nothing happens when that tab is closed already.</param>
    private void RequestClose(IEnumerable<Tab> tabs, Tab? kept = null)
    {
        if (kept != null && !Items.Contains(kept))
        {
            return;
        }

        // Lets go of each closed tab while the view of another one asks
        var closing = new Queue<Tab>(tabs.Reverse());

        App.Jobs.Start("Close tabs", async job =>
        {
            while (closing.TryDequeue(out var tab))
            {
                if (tab.Confirming is not { IsCompleted: false })
                {
                    tab.Confirming = ConfirmCloseAsync(tab, job);
                }

                if (!await job.Wait(tab.Confirming))
                {
                    return;
                }

                Close(tab, kept);
            }
        });
    }

    /// <summary>Returns whether the user may close a tab. Selects the tab when the view has to ask or fails.</summary>
    public async Task<bool> ConfirmCloseAsync(Tab tab, Job job)
    {
        // Closing another tab can also have closed this one
        if (!Items.Contains(tab))
        {
            return true;
        }

        var confirming = tab.ConfirmCloseAsync(job);

        if (!confirming.IsCompletedSuccessfully)
        {
            Show(tab);
            App.RestoreWindow();
        }

        return await confirming;
    }

    /// <summary>Removes a tab at once without asking, and closes the file after the frame. Does nothing for a pinned tab, and for one that is closed already.</summary>
    /// <param name="tab">Tab to close.</param>
    /// <param name="kept">Tab that gets selected in place of the selected one, or null for the one that opened the tab.</param>
    public void Close(Tab tab, Tab? kept = null)
    {
        var index = Items.IndexOf(tab);

        if (index < 0 || tab.IsPinned)
        {
            return;
        }

        Log.Info(nameof(Application), $"Closing {tab.Title}");
        Items.RemoveAt(index);

        if (tab == Selected)
        {
            var next = kept ?? tab.OpenedFrom;

            // That tab can be in another pane
            if (next == null || !Items.Contains(next))
            {
                next = Items[Math.Min(index, Items.Count - 1)];
            }

            Show(next);
        }
        else if (kept != null && index <= Items.IndexOf(Selected))
        {
            // The bar can be scrolled beyond the tabs that are left
            SelectionCount++;
        }

        // Also in other panes
        foreach (var item in App.Pane.AllTabs)
        {
            if (item.OpenedFrom == tab)
            {
                item.OpenedFrom = null;
            }
        }

        tab.OpenedFrom = null;
        App.Closing.CloseAfterFrame(tab);
    }
}
