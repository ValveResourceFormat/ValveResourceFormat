using System.Linq;
using System.Threading.Tasks;
using ValveResourceFormat.App.Drawing;
using ValveResourceFormat.App.Files;
using ValveResourceFormat.IO;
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

    /// <inheritdoc cref="TabContent.ShownView"/>
    public View? ShownView => Content.ShownView;

    public Application App { get; }

    public string Title => Label.Title;

    /// <summary>Path of the file with the packages around it, or name of the content. For the tooltip and the title of the window.</summary>
    public string Path => Label.Path ?? Label.Title;

    /// <summary>Icon of the installed game that contains the package, else of the file type or the content.</summary>
    public Icon Icon => AppIcons.ForGame(Label.GameAppID) ?? Label.Icon;

    /// <inheritdoc cref="TabLabel.Game"/>
    public GameFolderLocator.SteamLibraryGameInfo? Game => Label.Game;

    /// <summary>Label with the texts for the title of the window.</summary>
    public TabLabel TitleLabel => Content.TitleLabel ?? Label;

    /// <inheritdoc cref="TabLabel.WindowTitle"/>
    public string WindowTitle => TitleLabel.WindowTitle;

    /// <inheritdoc cref="TabLabel.PanelTitle"/>
    public string PanelTitle => TitleLabel.PanelTitle;

    /// <inheritdoc cref="TabContent.KeyHints"/>
    public KeyHint[] KeyHints => Content.KeyHints;

    /// <inheritdoc cref="TabContent.Page"/>
    public Page Page => Content.Page;

    /// <summary>Background work that ends with the tab.</summary>
    public JobOwner Jobs { get; }

    /// <summary>Job in <see cref="Jobs"/> that waits for an answer of the user, or null. Closing the tab would lose the answer.</summary>
    public Job? AskingJob => Jobs.GetRunningJobs().FirstOrDefault(static job => job.IsAsking);

    /// <summary>Loads of the content and of the tabs inside. Not cancelled with the <see cref="Jobs"/> before the last saves, because the tab would look empty meanwhile.</summary>
    public JobOwner Loads { get; }

    /// <summary>Context of the file, or null for a tab without one. Has the opened path or link until the file is found. Closes with the tab.</summary>
    public VrfGuiContext? Context { get; set; }

    /// <summary>Context of the file for links, exports, reloading and tools. Null for a page and for an editor.</summary>
    public VrfGuiContext? File => IsEditor ? null : Context;

    /// <summary>Path for error reports: the link of the <see cref="Context"/>, or the path of a tab without one. Null for a page of the app.</summary>
    public string? ReportedPath => Context?.DisplayPath ?? Label.Path;

    /// <summary>Loaded file, or null. Closes with the tab.</summary>
    public IViewer? Viewer { get; set; }

    public bool IsPinned { get; init; }

    /// <summary>Whether a compiled file shows only the inner tabs of its blocks. Other files ignore that.</summary>
    public bool IsWithoutViewer { get; init; }

    /// <summary>Camera and state for the first 3D view of the file, or null. A tab that loads again has none.</summary>
    public ViewerStart? ViewerStart { get; init; }

    /// <summary>Whether the tab edits the package of <see cref="Context"/>.</summary>
    public bool IsEditor { get; init; }

    /// <summary>Whether an editor of the package loads, which takes the place of this tab.</summary>
    public bool BecomesEditor { get; set; }

    /// <summary>Tab that gets selected again when this one closes. Null once the user has selected another tab.</summary>
    public Tab? OpenedFrom { get; set; }

    /// <summary>Answer to the last request of the user to close the tab, or null. Requests before the answer wait for the same one.</summary>
    public Task<bool>? Confirming { get; set; }

    /// <summary>Progress of work that blocks the content of the tab, or null. Set by the constructor of a <see cref="TabCover"/>.</summary>
    public TabCover? Cover { get; set; }

    /// <summary>Tab of the package that shows this one as a quick preview, or null for a tab of a <see cref="TabList"/>.</summary>
    public Tab? PreviewedIn { get; init; }

    public bool IsLoading => Content.IsLoading;

    /// <inheritdoc cref="TabContent.IsReady"/>
    public bool IsReady => Content.IsReady;

    /// <inheritdoc cref="TabContent.Error"/>
    public Exception? Error => Content.Error;

    /// <summary>Error of the inner tab that stands for the whole file, or null. The view itself still shows the other tabs.</summary>
    public Exception? ViewerError => (View as InnerTabsView)?.MainTab?.Error;

    /// <summary>Creates a tab for a page of the app.</summary>
    /// <param name="app">App that contains the tab.</param>
    /// <param name="title">Text of the tab and title of the window.</param>
    /// <param name="icon">Icon of the tab.</param>
    /// <param name="open">Method that loads the content through the job, and creates the view.</param>
    public Tab(Application app, string title, Icon icon, Func<Tab, Job, Task<View>> open) : this(app, new TabLabel(title, null, icon), open)
    {
    }

    /// <param name="app">App that contains the tab.</param>
    /// <param name="label">Texts and icon of the tab.</param>
    /// <param name="open">Method that loads the content through the job, and creates the view.</param>
    public Tab(Application app, TabLabel label, Func<Tab, Job, Task<View>> open)
    {
        App = app;
        Label = label;
        Jobs = app.CreateJobOwner(() => ReportedPath);
        Loads = app.CreateJobOwner(() => ReportedPath);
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
        if (File is { } file)
        {
            Label = TabLabel.ForFile(file);
        }
    }

    /// <summary>Takes over the new path of the previewed file after a rename in an editor.</summary>
    public void UpdateFileName()
    {
        Context!.UpdateFileName();
        UpdateFile();
    }

    /// <summary>Changes the texts and the icon of a tab without a file, such as once the load knows the path.</summary>
    public void SetLabel(TabLabel label) => Label = label;

    /// <summary>Marks the title of an editor whose package has unsaved changes. Call once, until <see cref="SetLabel"/> sets a label without the mark.</summary>
    public void MarkUnsaved() => Label = Label.MarkUnsaved();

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
