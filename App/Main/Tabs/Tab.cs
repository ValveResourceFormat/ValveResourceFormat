using System.Threading.Tasks;
using ValveResourceFormat.App.Drawing;
using ValveResourceFormat.App.Files;
using ValveResourceFormat.UI.Base;
using ValveResourceFormat.UI.Controls;
using ValveResourceFormat.UI.Core;
using ValveResourceFormat.UI.Drawing;

namespace ValveResourceFormat.App.Main;

/// <summary>Tab with content that loads once and in the background. UI thread only.</summary>
internal sealed class Tab : ITabItem
{
    private readonly TabContent Content;

    private TabLabel Label;

    /// <inheritdoc cref="TabContent.View"/>
    public View? View => Content.View;

    public Application App { get; }

    public string Title => Label.Title;

    /// <summary>Path of the file with the packages around it, or name of the content. For the tooltip and the title of the window.</summary>
    public string Path => Label.Path;

    /// <summary>Icon of the installed game that contains the package, else of the file type or the content.</summary>
    public Icon Icon => AppIcons.ForGame(Label.GameAppID) ?? Label.Icon;

    /// <inheritdoc cref="TabLabel.WindowTitle"/>
    public string WindowTitle => Label.WindowTitle;

    /// <inheritdoc cref="TabLabel.PanelTitle"/>
    public string PanelTitle => Label.PanelTitle;

    /// <inheritdoc cref="TabContent.KeyHints"/>
    public KeyHint[] KeyHints => Content.KeyHints;

    /// <inheritdoc cref="TabContent.Page"/>
    public Page Page => Content.Page;

    /// <summary>Background work that ends with the tab.</summary>
    public JobOwner Jobs { get; }

    /// <summary>Loads of the content and of the tabs inside. Not cancelled with the <see cref="Jobs"/> before the last saves, because the tab would look empty meanwhile.</summary>
    public JobOwner Loads { get; }

    /// <summary>Context of the file, or null for a tab without one. Has the opened path or link until the file is found. Closes with the tab.</summary>
    public VrfGuiContext? Context { get; set; }

    /// <summary>Loaded file, or null. Closes with the tab.</summary>
    public IViewer? Viewer { get; set; }

    /// <summary>Tab that gets selected again when this one closes. Null once the user has selected another tab.</summary>
    public Tab? OpenedFrom { get; set; }

    /// <summary>Answer to the last request of the user to close the tab, or null. Requests before the answer wait for the same one.</summary>
    public Task<bool>? Confirming { get; set; }

    public bool IsLoading => Content.IsLoading;

    /// <inheritdoc cref="TabContent.Error"/>
    public Exception? Error => Content.Error;

    /// <summary>Error of the viewer in an inner tab, or null. The view itself still shows the other tabs.</summary>
    public Exception? ViewerError => (View as InnerTabsView)?.ViewerTab?.Error;

    /// <summary>Creates a tab for a page of the app.</summary>
    /// <param name="app">App that contains the tab.</param>
    /// <param name="title">Text of the tab and title of the window.</param>
    /// <param name="icon">Icon of the tab.</param>
    /// <param name="open">Method that loads the content through the job, and creates the view.</param>
    public Tab(Application app, string title, Icon icon, Func<Tab, Job, Task<View>> open) : this(app, new TabLabel(title, title, icon), open)
    {
    }

    /// <param name="app">App that contains the tab.</param>
    /// <param name="label">Texts and icon of the tab.</param>
    /// <param name="open">Method that loads the content through the job, and creates the view.</param>
    public Tab(Application app, TabLabel label, Func<Tab, Job, Task<View>> open)
    {
        App = app;
        Label = label;
        Jobs = app.CreateJobOwner(() => Context?.DisplayPath);
        Loads = app.CreateJobOwner(() => Context?.DisplayPath);
        Content = new TabContent(this, null, job => open(this, job));
    }

    /// <summary>Changes the file of the tab, and closes the older context. Call before anything reads from <see cref="Context"/>.</summary>
    /// <param name="context">Value of <see cref="Context"/>.</param>
    public void SetFile(VrfGuiContext context)
    {
        Context!.Dispose();
        Context = context;
        UpdateFile();
    }

    /// <summary>Updates the texts and the icon of a file, which depend on the installed games found so far.</summary>
    public void UpdateFile()
    {
        if (Context != null)
        {
            Label = TabLabel.ForFile(Context);
        }
    }

    /// <summary>Creates what a viewer needs, for the file of the tab.</summary>
#pragma warning disable CA2000 // The viewer disposes the renderer context
    public ViewerSetup CreateViewerSetup() => new(App.Platform, App.UiQueue, Context!.CreateRendererContext());
#pragma warning restore CA2000

    /// <inheritdoc cref="TabContent.Load"/>
    public Task Load() => Content.Load();

    /// <inheritdoc cref="View.ConfirmCloseAsync"/>
    public async Task<bool> ConfirmCloseAsync(Job job) => View == null || await View.ConfirmCloseAsync(job);

    /// <summary>
    /// Ends the jobs, and closes the view, the viewer and the file. An error in one step doesn't stop the next one.
    /// The package of the file can stay open for other files, until <see cref="VrfGuiContext.DisposalCompleted"/>.
    /// </summary>
    public async Task CloseAsync()
    {
        await Task.WhenAll(Jobs.CloseAsync(), Loads.CloseAsync());
        await Content.CloseAsync();
        await TryDisposeAsync(Viewer);
        Context?.Dispose();
    }

    /// <summary>Closes a part of the content, and only logs an error.</summary>
    public async Task TryDisposeAsync(IAsyncDisposable? part)
    {
        if (part == null)
        {
            return;
        }

        try
        {
            await part.DisposeAsync();
        }
        catch (Exception e)
        {
            Log.Error(nameof(Tab), $"Failed to close \"{Title}\": {e}");
        }
    }
}
