using System.Linq;
using System.Threading.Tasks;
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

    /// <summary>
    /// Number of selections so far, also of the tab that was selected already.
    /// A command that closes other tabs counts each closed one before the selected tab too. Each number scrolls the selected tab into view.
    /// </summary>
    public int SelectionCount { get; private set; }

    /// <summary>Adds a tab to the right of the selected one, and selects the new tab.</summary>
    public void Add(Tab tab)
    {
        var index = Selected == null ? 0 : Items.IndexOf(Selected) + 1;
        Insert(index, tab);
    }

    /// <summary>Adds a tab at an index, and selects the new tab.</summary>
    public void Insert(int index, Tab tab)
    {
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
        SelectionCount++;
        app.ActiveTabs = this;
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

    /// <summary>Closes all tabs for the user.</summary>
    public void CloseAll() => RequestClose(Items);

    /// <summary>Closes all tabs but one for the user.</summary>
    public void CloseOthers(Tab tab) => RequestClose(Items.Where(item => item != tab), tab);

    /// <summary>Closes all tabs to the left of a tab for the user.</summary>
    public void CloseToLeft(Tab tab) => RequestClose(Items.Take(Items.IndexOf(tab)), tab);

    /// <summary>Closes all tabs to the right of a tab for the user.</summary>
    public void CloseToRight(Tab tab) => RequestClose(Items.Skip(Items.IndexOf(tab) + 1), tab);

    /// <summary>Closes tabs for the user, from the last to the first, until a view refuses.</summary>
    /// <param name="tabs">Tabs to close, from left to right.</param>
    /// <param name="kept">Tab that gets selected in place of a closed one, or null. Nothing happens when that tab is closed already.</param>
    private void RequestClose(IEnumerable<Tab> tabs, Tab? kept = null)
    {
        if (kept != null && !Items.Contains(kept))
        {
            return;
        }

        // Lets go of each closed tab while the view of another one asks
        var closing = new Queue<Tab>(tabs.Reverse());

        app.Jobs.Start("Close tabs", async job =>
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
            app.RestoreWindow();
        }

        return await confirming;
    }

    /// <summary>Removes a tab at once without asking, and closes the file after the frame. Does nothing for a tab that is closed already.</summary>
    /// <param name="tab">Tab to close.</param>
    /// <param name="kept">Tab that gets selected in place of the selected one, or null for the one that opened the tab.</param>
    public void Close(Tab tab, Tab? kept = null)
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
            var next = kept ?? tab.OpenedFrom;

            // That tab can be in another pane
            if (next == null || !Items.Contains(next))
            {
                next = Items[Math.Min(index, Items.Count - 1)];
            }

            Show(next);
        }
        else if (kept != null && index <= Items.IndexOf(Selected!))
        {
            // The bar can be scrolled beyond the tabs that are left
            SelectionCount++;
        }

        // Also in other panes
        foreach (var item in app.Pane.AllTabs)
        {
            if (item.OpenedFrom == tab)
            {
                item.OpenedFrom = null;
            }
        }

        tab.OpenedFrom = null;
        app.Closing.CloseAfterFrame(tab);
    }
}
