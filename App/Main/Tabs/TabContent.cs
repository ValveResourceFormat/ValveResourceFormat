using System.Threading.Tasks;
using ValveResourceFormat.App.Configuration;
using ValveResourceFormat.UI.Base;
using ValveResourceFormat.UI.Controls;
using ValveResourceFormat.UI.Core;
using ValveResourceFormat.UI.Drawing;

namespace ValveResourceFormat.App.Main;

/// <summary>
/// View that loads once and in the background, for a <see cref="Tab"/>, an inner tab or a part of another view.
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

    /// <summary>Error that <see cref="Page"/> shows, or null.</summary>
    private Exception? ShownError;

    /// <summary>Whether to show no loading panel: the view was ready once, <see cref="LoadInside"/> loads the view, or this is a preview.</summary>
    private bool HidesPanel;

    public string Title
    {
        get
        {
            if (Error != null && IsMain)
            {
                return "Viewer Error";
            }

            return InnerTitle ?? Tab.Title;
        }
    }

    /// <summary>Whether an inner tab stands for the whole file, and not for a part of the file. Then "Viewer Error" replaces the title after an error.</summary>
    public bool IsMain { get; init; }

    /// <summary>Whether an inner tab has the picture of a viewer.</summary>
    public bool IsViewer { get; init; }

    /// <summary>Controls of the view, which keep the state while the tab is hidden. An error replaces the page.</summary>
    public Page Page { get; private set; }

    /// <summary>Loaded view, or null before the load has ended.</summary>
    public View? View { get; private set; }

    /// <summary>Error of the load or of the view, or null. That of a hidden view is there at once, and shows with the tab.</summary>
    public Exception? Error => ShownError ?? View?.Error;

    /// <summary>Label of the view for the title, or null for the one of the tab and after an error.</summary>
    public TabLabel? TitleLabel => Error == null ? View?.TitleLabel : null;

    /// <inheritdoc cref="View.ShownView"/>
    public View? ShownView => Error == null ? View?.ShownView : null;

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

    /// <summary>Loads the content as a part of another job, such as the load of the <see cref="Tab"/>. Shows no loading panel.</summary>
    /// <param name="job">Job that loads the content. The caller shows the progress.</param>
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
        HidesPanel |= IsReady || (InnerTitle == null && Tab.PreviewedIn != null);
        var cover = InnerTitle == null ? Tab.Cover : null;

        using (ui.Stack())
        {
            if (View != null)
            {
                using (ui.Block(!HidesPanel || cover != null))
                using (ui.Area())
                {
                    View.Build(ui);
                }
            }

            if (!HidesPanel)
            {
                BuildLoadingPanel(ui);
            }

            cover?.Build(ui);
        }
    }

    private void BuildLoadingPanel(Ui ui)
    {
        Icon? icon = null;
        var name = "Loading file, please wait…";

        // An inner tab is below the name of the file already
        if (InnerTitle == null)
        {
            icon = Tab.Icon;
            name = Tab.Context?.FileName ?? Tab.Path;
        }

        ui.LoadingPanel(icon, name, Loading!.Status, Loading.Elapsed);
    }

    /// <summary>Shows an error in place of the content.</summary>
    private void Fail(Exception error)
    {
        // The old page can fail again when a control loses the focus
        if (ShownError != null)
        {
            return;
        }

        var path = Tab.ReportedPath;
        var name = $"\"{path ?? Tab.Title}\"";

        if (InnerTitle != null)
        {
            name = $"{InnerTitle} of {name}";
        }

        ShownError = error;
        Page = Page.Replace(new ErrorPage(Tab.App, Tab.Jobs, error, path).Build);
        Log.Error(nameof(Tab), $"Failed to open {name}: {error}");
        UpdateChecker.OnErrorShown();
    }

    /// <summary>Closes the view, also after a failed load. Call after the end of all jobs of the tab.</summary>
    public Task CloseAsync() => Tab.TryDisposeAsync(OpenedView);
}
