#if DEBUG
using System.ComponentModel;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using ValveResourceFormat.App.Main;

namespace ValveResourceFormat.App.Mcp;

/// <summary>Tools that open, close and describe tabs.</summary>
internal sealed class TabTools(Application app, TabFinder tabFinder)
{
    [Tool("Open a file and wait for its tab to load. If the viewer fails, the tab stays open: pass its id instead of opening the file again.")]
    private async Task<object> OpenFile(
        [Description("Absolute path, or vpk:<package path>:<inner path> for a file in a package, as list_package gives.")] string path,
        CancellationToken cancellationToken = default)
    {
        var tab = await app.RunJob($"Open {path}", job => app.OpenPathAsync(path, openedFrom: null, job), cancellationToken).ConfigureAwait(false);

        return await WaitForOpened(tab, $"'{path}'", cancellationToken).ConfigureAwait(false);
    }

    [Tool("Reopen a tab from its file and wait for it to load. The tab gets a new id, and 'replaced' is the old one.")]
    private async Task<object> ReloadTab(
        [Description("Tab id. Defaults to the active tab.")] int? tab = null,
        CancellationToken cancellationToken = default)
    {
        var replaced = await app.OnUi(() => tabFinder.Find(tab), cancellationToken).ConfigureAwait(false);
        var replacedId = tabFinder.IdOf(replaced);

        var reopened = await app.RunJob($"Reload {replaced.Title}", async job =>
        {
            var reopened = await app.ReopenAsync(replaced, job);

            if (reopened == null)
            {
                tabFinder.RequireOpen(replaced);
                throw new ToolException($"Tab {replacedId} has no file to reopen.");
            }

            return reopened;
        }, cancellationToken).ConfigureAwait(false);

        var description = await WaitForOpened(reopened, $"tab {replacedId}", cancellationToken).ConfigureAwait(false);

        return McpJson.Merge(description, new { Replaced = replacedId });
    }

    /// <summary>Waits for the load of a new tab, and describes the tab.</summary>
    /// <param name="tab">New tab.</param>
    /// <param name="what">File or replaced tab, as the error messages name it.</param>
    /// <param name="cancellationToken">Token of the tool.</param>
    private Task<object> WaitForOpened(Tab tab, string what, CancellationToken cancellationToken)
    {
        var id = tabFinder.IdOf(tab);

        return tabFinder.WaitForLoad(tab, () =>
        {
            if (tab.Error != null)
            {
                throw new ToolException($"Tab {id} failed to load {what}: {ToolException.Describe(tab.Error)}");
            }

            if (tab.ViewerError != null)
            {
                throw new ToolException($"Tab {id} opened {what}, but its viewer failed: {TabFinder.FormatError(tab.ViewerError)}");
            }

            return tabFinder.Describe(tab);
        }, cancellationToken, what);
    }

    [Tool("Close a tab.")]
    private object CloseTab(
        [Description("Tab id. Defaults to the active tab.")] int? tab = null,
        [Description("Close a package editor with unsaved changes without saving them.")] bool discard = false)
    {
        // TODO: Refuse to close a package editor with unsaved changes without 'discard'
        var closed = tabFinder.Find(tab);

        if (closed.IsPinned)
        {
            throw new ToolException($"Tab {tabFinder.IdOf(closed)} cannot be closed.");
        }

        app.Pane.FindList(closed)!.Close(closed);

        return new { Closed = tabFinder.IdOf(closed) };
    }

    [Tool("List the inner tabs of a tab, such as the DATA and block tabs of a resource. 'name' selects one, which creates its content. Errors from that show in get_log.")]
    private async Task<object> SelectSubTab(
        [Description("Tab id. Defaults to the active tab.")] int? tab = null,
        [Description("Exact title of the inner tab to select.")] string? name = null,
        CancellationToken cancellationToken = default)
    {
        var outer = await app.OnUi(() => tabFinder.Find(tab), cancellationToken).ConfigureAwait(false);

        var view = await tabFinder.WaitForLoad(outer, () =>
        {
            var view = outer.View as InnerTabsView;

            if (outer.Error != null || view is not { Tabs.Count: > 0 })
            {
                throw new ToolException($"Tab {tabFinder.IdOf(outer)} has no inner tabs.");
            }

            return view;
        }, cancellationToken).ConfigureAwait(false);

        if (name != null)
        {
            var selected = await app.OnUi(() => Select(view, name), cancellationToken).ConfigureAwait(false);
            await tabFinder.WaitForLoad(outer, () => selected.IsLoading ? null : selected, cancellationToken, $"inner tab '{name}'").ConfigureAwait(false);
        }

        return await app.OnUi(() => new
        {
            Tabs = view.Tabs.Select(static innerTab => innerTab.Title).ToList(),
            Selected = view.Selected!.Title,
        }, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Selects an inner tab by title, and loads the content, also while the tab around is hidden.</summary>
    private static TabContent Select(InnerTabsView view, string name)
    {
        var innerTab = view.Tabs.FirstOrDefault(innerTab => innerTab.Title == name)
            ?? throw new ToolException($"No inner tab '{name}', the tabs are {string.Join(", ", view.Tabs.Select(static innerTab => innerTab.Title))}.");

        view.Select(innerTab, movesFocus: false);
        innerTab.Load();
        return innerTab;
    }
}
#endif
