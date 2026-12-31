using System.Threading;
using System.Threading.Tasks;
using ValveResourceFormat.UI.Base;
using ValveResourceFormat.UI.Controls;
using ValveResourceFormat.UI.Core;

namespace ValveResourceFormat.App.Main;

/// <summary>
/// View with a bar of tabs inside of a file, and the content of the selected one below.
/// The selected tab loads with the file, and any other one when it first shows.
/// </summary>
/// <param name="tab">Tab that owns the view.</param>
internal sealed class InnerTabsView(Tab tab) : View(tab)
{
    private readonly List<TabContent> Items = [];

    /// <summary>Tabs in reading order.</summary>
    public IReadOnlyList<TabContent> Tabs => Items;

    /// <summary>Selected tab, or null without tabs.</summary>
    public TabContent? Selected { get; private set; }

    public override bool IsReady => Selected?.IsReady ?? true;

    /// <summary>Tab with the first viewer, or null. Any other viewer shows only a part of the file, such as a graph.</summary>
    public TabContent? ViewerTab => Items.Find(static item => item.IsViewer);

    public override KeyHint[] KeyHints => Selected?.KeyHints ?? base.KeyHints;

    /// <summary>Adds a tab with a view of its own as the last one.</summary>
    /// <param name="title">Text of the tab.</param>
    /// <param name="open">Method that loads the content through the job, and creates the view.</param>
    public TabContent Add(string title, Func<Job, Task<View>> open) => Add(new TabContent(Tab, title, open));

    private TabContent Add(TabContent item)
    {
        Items.Add(item);
        Selected ??= item;
        return item;
    }

    /// <summary>Adds a tab with the viewer of the file as the last one. When the viewer fails, the tab shows the error as "Viewer Error".</summary>
    /// <param name="title">Text of the tab.</param>
    /// <param name="create">Function that creates the viewer and the view.</param>
    public TabContent AddViewer(string title, Func<View> create)
        => Add(new TabContent(Tab, title, _ => Task.FromResult(create())) { IsViewer = true });

    /// <summary>Adds a tab with prepared content, such as a text, as the last one.</summary>
    /// <param name="title">Text of the tab.</param>
    /// <param name="getContent">Function that prepares the content on a separate thread.</param>
    public TabContent AddContent(string title, Func<CancellationToken, ViewerContent> getContent)
    {
        return Add(title, async job =>
        {
            var content = await job.RunLong(() => getContent(job.Token));
            return content.CreateView(Tab);
        });
    }

    /// <summary>Selects a tab.</summary>
    /// <param name="item">Tab to select.</param>
    /// <param name="movesFocus">Whether the content of the tab gets the focus. False while the file loads.</param>
    public void Select(TabContent item, bool movesFocus = true)
    {
        Selected = item;
        item.Page.OnSelected(movesFocus);
    }

    /// <summary>Loads the selected tab together with the file, so that one loading panel covers the bar too.</summary>
    public override Task LoadAsync(Job job) => Selected?.LoadInside(job) ?? Task.CompletedTask;

    public override void Build(Ui ui)
    {
        if (Selected == null)
        {
            ui.Placeholder("Nothing to show");
            return;
        }

        var result = ui.InnerTabBar("Inner tabs", Items, Selected);

        if (result.Selected != null)
        {
            Select(result.Selected, movesFocus: !result.IsByKey);
        }

        ui.NextIsMain();
        ui.BuildPage(Selected.Page);
    }

    public override async ValueTask DisposeAsync()
    {
        foreach (var item in Items)
        {
            await item.CloseAsync();
        }

        await base.DisposeAsync();
    }
}
