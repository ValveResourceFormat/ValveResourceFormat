#if DEBUG
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using ValveResourceFormat.App.Drawing;
using ValveResourceFormat.App.Main;
using ValveResourceFormat.App.PackageBrowser;
using ValveResourceFormat.App.Shell;
using ValveResourceFormat.App.Viewers;

namespace ValveResourceFormat.App.Mcp;

/// <summary>Finds, describes and waits for the tab that a tool acts on.</summary>
internal sealed class TabFinder(Application app, ControlFinder controlFinder)
{
    private static readonly TimeSpan LoadTimeout = TimeSpan.FromMinutes(3);

    private readonly IdRegistry<Tab> Ids = new();

    public int IdOf(Tab tab) => Ids.IdOf(tab);

    /// <summary>Gets the tab with an id, or the active one for null. Call on the UI thread.</summary>
    public Tab Find(int? id)
    {
        if (id == null)
        {
            return app.ActiveTab;
        }

        return app.Pane.AllTabs.FirstOrDefault(tab => IdOf(tab) == id) ?? throw CreateNotOpenError(id.Value);
    }

    /// <summary>Finds a tab for a script, which can be closed by now, or returns null. Any thread can call this.</summary>
    public Tab? FindForScript(int id) => Ids.Find(id);

    /// <summary>Throws for a tab that was closed. Call on the UI thread.</summary>
    public void RequireOpen(Tab tab)
    {
        if (app.Pane.FindList(tab) == null)
        {
            throw CreateNotOpenError(tab);
        }
    }

    /// <summary>Creates the error for a closed tab. Any thread can call this.</summary>
    public ToolException CreateNotOpenError(Tab tab) => CreateNotOpenError(IdOf(tab));

    private static ToolException CreateNotOpenError(int id) => new($"No tab with id {id}. get_status lists the open tabs.");

    /// <summary>
    /// Calls <paramref name="read"/> on the UI thread after the first frame in which a tab has loaded or failed.
    /// Closing the tab fails the call at once. A cancel or timeout only ends the wait, and the load goes on.
    /// </summary>
    /// <param name="tab">Tab that was opened or found before.</param>
    /// <param name="read">Callback that returns the result, or null to wait for another frame.</param>
    /// <param name="cancellationToken">Token of the tool.</param>
    /// <param name="what">File or replaced tab for the error of the time limit, or null to leave out the tab.</param>
    public Task<T> WaitForLoad<T>(Tab tab, Func<T?> read, CancellationToken cancellationToken, string? what = null)
        where T : class
    {
        var seconds = LoadTimeout.TotalSeconds.ToString("F0", CultureInfo.InvariantCulture);
        var error = $"The tab is still loading after {seconds}s.";

        if (what != null)
        {
            error = $"Tab {IdOf(tab)} is still loading {what} after {seconds}s. Tools that act on it wait for the load.";
        }

        return UiCalls.LimitWait(token => controlFinder.WaitFor(ReadLoaded, token), cancellationToken, LoadTimeout, error);

        T? ReadLoaded()
        {
            RequireOpen(tab);

            return tab.IsLoading ? null : read();
        }
    }

    /// <summary>Waits for the load of a new tab, and describes the tab.</summary>
    /// <param name="tab">New tab.</param>
    /// <param name="what">Name of the content for the error messages, such as the path in quotation marks.</param>
    /// <param name="cancellationToken">Token of the tool.</param>
    public Task<object> WaitForOpened(Tab tab, string what, CancellationToken cancellationToken)
    {
        var id = IdOf(tab);

        return WaitForLoad(tab, () =>
        {
            if (tab.Error != null)
            {
                throw new ToolException($"Tab {id} failed to load {what}: {ToolException.Describe(tab.Error)}");
            }

            if (tab.ViewerError != null)
            {
                throw new ToolException($"Tab {id} opened {what}, but its viewer failed: {FormatError(tab.ViewerError)}");
            }

            return Describe(tab);
        }, cancellationToken, what);
    }

    /// <summary>Gets the quick preview that the tab of a package shows, or the tab itself. Call on the UI thread.</summary>
    public static Tab GetShown(Tab tab) => (tab.View as PackageView)?.ShownPreview ?? tab;

    /// <summary>Gets the first viewer of a tab or of its quick preview, or null without one or after an error. Call on the UI thread.</summary>
    public static GLBaseControl? GetViewer(Tab tab)
    {
        tab = GetShown(tab);

        if (tab.Error != null || tab.ViewerError != null)
        {
            return null;
        }

        return GetView(tab)?.GLViewer;
    }

    /// <summary>Gets the view with the first viewer of a tab or quick preview, also after an error, or null. Call on the UI thread.</summary>
    public static ViewerView? GetView(Tab tab)
    {
        tab = GetShown(tab);
        var view = tab.View is InnerTabsView { ViewerTab: { } viewerTab } ? viewerTab.View : tab.View;
        return view as ViewerView;
    }

    /// <summary>Describes a tab for a reply. Call on the UI thread.</summary>
    public object Describe(Tab tab)
    {
        var path = tab.File?.DisplayPath;

        // The path of a file ends with the title of its tab
        var title = path != null && path.EndsWith(tab.Title, StringComparison.Ordinal) ? null : tab.Title;
        var viewer = GetViewer(tab);
        var type = viewer?.GetType() ?? tab.Viewer?.GetType();
        var simulation = (viewer as GLWorldViewer)?.Simulation?.State;

        return new
        {
            Tab = IdOf(tab),
            Title = title,
            Path = path,
            Viewer = tab.IsLoading ? null : type?.Name,
            Active = McpJson.Flag(tab == app.ActiveTab),
            Loading = McpJson.Flag(tab.IsLoading),
            Simulation = simulation == SimulationState.Stopped ? null : simulation,
            Errors = GetErrors(tab),
        };
    }

    /// <summary>Formats the error of a tab or quick preview, or the errors of the failed inner tabs. Call on the UI thread.</summary>
    public static List<string> GetErrors(Tab tab)
    {
        tab = GetShown(tab);

        if (tab.Error != null)
        {
            return [FormatError(tab.Error)];
        }

        return tab.View is InnerTabsView view ? [.. view.Tabs.Select(static innerTab => innerTab.Error).OfType<Exception>().Select(FormatError)] : [];
    }

    /// <summary>Formats the type with the namespace and the first line of the message.</summary>
    public static string FormatError(Exception error)
    {
        var text = error.ToString();
        var lineEnd = text.AsSpan().IndexOfAny('\r', '\n');

        return lineEnd < 0 ? text : text[..lineEnd];
    }
}
#endif
