using System.Threading.Tasks;
using ValveResourceFormat.UI.Base;
using ValveResourceFormat.UI.Controls;
using ValveResourceFormat.UI.Core;

namespace ValveResourceFormat.App.Main;

/// <summary>
/// View that loads once and in the background, for a <see cref="Tab"/> or a tab of an <see cref="InnerTabsView"/>.
/// The loading panel covers the view until it is ready, and an error replaces the page. UI thread only.
/// </summary>
internal sealed class TabContent : IInnerTabItem
{
    /// <summary>Tab of the window that contains the view.</summary>
    private readonly Tab Tab;

    /// <summary>Text of the inner tab, or null for the content of the whole <see cref="Tab"/>.</summary>
    private readonly string? InnerTitle;

    private readonly Func<Job, Task<View>> Open;

    /// <summary>Job of the load, or null before the first call of <see cref="Load"/> or <see cref="LoadInside"/>.</summary>
    private Job? Loading;

    /// <summary>View that <see cref="Open"/> has returned, which closes with the tab even when the rest of the load fails.</summary>
    private View? OpenedView;

    /// <summary>Whether to show no loading panel, because the view was ready once or the <see cref="Tab"/> shows the panel.</summary>
    private bool HidesPanel;

    public string Title
    {
        get
        {
            if (Error != null && IsViewer)
            {
                return "Viewer Error";
            }

            return InnerTitle ?? Tab.Title;
        }
    }

    /// <summary>Whether an inner tab shows the viewer of the file, and not a part of the file.</summary>
    public bool IsViewer { get; init; }

    /// <summary>Controls of the view, which keep the state while the tab is hidden. An error replaces the page.</summary>
    public Page Page { get; private set; }

    /// <summary>Loaded view, or null before the load has ended.</summary>
    public View? View { get; private set; }

    /// <summary>Error that the tab shows, or null.</summary>
    public Exception? Error { get; private set; }

    /// <summary>Key hints of the view, or the general ones without a view or after an error.</summary>
    public KeyHint[] KeyHints => Error == null && View != null ? View.KeyHints : AppKeyHints.All;

    public bool IsLoading => View == null && Error == null;

    /// <summary>Whether the view or an error can show without the loading panel.</summary>
    public bool IsReady => Error != null || View is { IsReady: true };

    /// <param name="tab">Tab of the window that contains the view.</param>
    /// <param name="innerTitle">Text of the inner tab, or null for the content of the whole tab.</param>
    /// <param name="open">Method that loads the content through the job, and creates the view.</param>
    public TabContent(Tab tab, string? innerTitle, Func<Job, Task<View>> open)
    {
        Tab = tab;
        InnerTitle = innerTitle;
        Open = open;
        Page = new Page(Build, Fail, tab.Jobs);
    }

    /// <summary>Loads the content, unless that has happened already.</summary>
    /// <returns>Task that ends when the content is loaded, failed or closed, and never fails.</returns>
    public Task Load()
    {
        Loading ??= Tab.Loads.Start($"Open {Title}", LoadAsync);
        return Loading.Ended;
    }

    /// <summary>Loads the content of an inner tab as a part of the load of the <see cref="Tab"/>.</summary>
    /// <param name="job">Job that loads the tab.</param>
    public Task LoadInside(Job job)
    {
        HidesPanel = true;
        Loading = job;
        return LoadAsync(job);
    }

    private async Task LoadAsync(Job job)
    {
        try
        {
            OpenedView = await Open(job);
            await OpenedView.LoadAsync(job);
            View = OpenedView;
        }
        catch (Exception e)
        {
            // Nobody waits for a cancelled load any more, so an error of the file is not even logged
            job.Token.ThrowIfCancellationRequested();
            Fail(e);
        }
    }

    private void Build(Ui ui)
    {
        Load();
        HidesPanel |= IsReady;

        using (ui.Stack())
        {
            if (View != null)
            {
                using (ui.Area())
                {
                    View.Build(ui);
                }
            }

            if (!HidesPanel)
            {
                ui.LoadingPanel(Tab.Icon, Tab.Context?.FileName ?? Tab.Title, Loading!.Status, Loading.Elapsed);
            }
        }
    }

    /// <summary>Shows an error in place of the content.</summary>
    private void Fail(Exception error)
    {
        // The old page can fail again when a control loses the focus
        if (Error != null)
        {
            return;
        }

        var path = Tab.Context?.DisplayPath;
        var name = $"\"{path ?? Tab.Title}\"";

        if (InnerTitle != null)
        {
            name = $"{InnerTitle} of {name}";
        }

        Error = error;
        Page = Page.Replace(new ErrorPage(Tab.App, Tab.Jobs, error, path).Build);
        Log.Error(nameof(Tab), $"Failed to open {name}: {error}");
    }

    /// <summary>Closes the view, also after a failed load. Call after the end of all jobs of the tab.</summary>
    public Task CloseAsync() => Tab.TryDisposeAsync(OpenedView);
}
