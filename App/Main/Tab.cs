using System.Threading.Tasks;
using ValvePak;
using ValveResourceFormat.App.Files;
using ValveResourceFormat.UI.Base;
using ValveResourceFormat.UI.Controls;
using ValveResourceFormat.UI.Core;
using ValveResourceFormat.UI.Drawing;

namespace ValveResourceFormat.App.Main;

/// <summary>Tab with content that loads once and in the background. UI thread only.</summary>
internal sealed class Tab : ITabItem
{
    private readonly Func<Tab, Job, Task<View>> Open;

    /// <summary>Job of <see cref="Load"/>, or null before the first call.</summary>
    private Job? Loading;

    private View? View;

    public Application App { get; }

    public string Title { get; }

    public string Path { get; }

    public Icon Icon { get; }

    /// <summary>Title of the window while the tab is selected.</summary>
    public string WindowTitle { get; }

    /// <summary>Controls of the content, which keep the state while the tab is hidden. An error replaces the page.</summary>
    public Page Page { get; private set; }

    /// <summary>Background work that ends with the tab.</summary>
    public JobOwner Jobs { get; } = new();

    /// <summary>Context of the file, or null for a tab without one. Closes with the tab.</summary>
    public VrfGuiContext? Context { get; init; }

    /// <summary>Entry of the file in the package of the parent context, or null for a file on disk.</summary>
    public PackageEntry? Entry { get; init; }

    /// <summary>Loaded file, or null. Closes with the tab.</summary>
    public IViewer? Viewer { get; set; }

    /// <summary>Tab that gets selected again when this one closes. Null once the user has selected another tab.</summary>
    public Tab? OpenedFrom { get; set; }

    public TabState State { get; private set; }

    /// <summary>Error that the tab shows, or null.</summary>
    public Exception? Error { get; private set; }

    /// <param name="app">App that contains the tab.</param>
    /// <param name="title">Text of the tab.</param>
    /// <param name="path">Path of the file or name of the content, for the tooltip and the title of the window.</param>
    /// <param name="icon">Icon of the tab.</param>
    /// <param name="open">Method that loads the content through the job, and creates the view.</param>
    public Tab(Application app, string title, string path, Icon icon, Func<Tab, Job, Task<View>> open)
    {
        App = app;
        Title = title;
        Path = path;
        WindowTitle = AppWindow.FormatTitle(path);
        Icon = icon;
        Open = open;
        Page = new Page(Build, Fail);
    }

    /// <summary>Loads the content, unless that has happened already.</summary>
    /// <returns>Task that ends when the tab is ready, failed or closed, and never fails. Code that awaits the task runs before the first build of the view.</returns>
    public Task Load()
    {
        Loading ??= Jobs.Start($"Open {Title}", LoadAsync);
        return Loading.Ended;
    }

    private async Task LoadAsync(Job job)
    {
        try
        {
            View = await Open(this, job);
            State = TabState.Ready;
        }
        catch (Exception e) when (!job.IsCancelled)
        {
            Fail(e);
        }
    }

    private void Build(Ui ui)
    {
        Load();

        if (State == TabState.Ready)
        {
            View!.Build(ui);
        }
    }

    private void BuildError(Ui ui)
    {
        using (ui.Column(hasSpacing: true))
        {
            ui.Label(Error!.Message, wraps: true);
        }
    }

    /// <summary>Shows an error in place of the content.</summary>
    private void Fail(Exception error)
    {
        // The old page can fail again when a control loses the focus
        if (State == TabState.Failed)
        {
            return;
        }

        Error = error;
        State = TabState.Failed;
        Page = Page.Replace(BuildError);
        Log.Error(nameof(Tab), $"Failed to open \"{Context?.FileName ?? Title}\": {error}");
    }

    /// <summary>Ends the jobs, and closes the view, the viewer and the file. An error in one step doesn't stop the next one.</summary>
    public async Task CloseAsync()
    {
        await Jobs.CloseAsync();

        try
        {
            if (View != null)
            {
                await View.DisposeAsync();
            }
        }
        catch (Exception e)
        {
            LogError(e);
        }

        try
        {
            Viewer?.Dispose();
        }
        catch (Exception e)
        {
            LogError(e);
        }

        if (Context != null)
        {
            Context.Dispose();
            await Context.DisposalCompleted;
        }

        void LogError(Exception error) => Log.Error(nameof(Tab), $"Failed to close \"{Title}\": {error}");
    }
}
