using System.Diagnostics.CodeAnalysis;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using ValveResourceFormat.App.Configuration;
using ValveResourceFormat.App.Drawing;
using ValveResourceFormat.App.Files;
using ValveResourceFormat.App.Platform;
using ValveResourceFormat.UI.Base;
using ValveResourceFormat.UI.Drawing;
using ValveResourceFormat.UI.Text;

namespace ValveResourceFormat.App.Main;

/// <summary>State of the app, owned by the UI thread.</summary>
[SuppressMessage("Design", "CA1001:Types that own disposable fields should be disposable", Justification = "Lives as long as the process")]
internal sealed class Application
{
    // Code that awaits the first frame must not run in the middle of that frame
    private readonly TaskCompletionSource FirstFrameDone = new(TaskCreationOptions.RunContinuationsAsynchronously);

    private readonly Func<VrfGuiContext, CancellationToken, Task<IViewer>> LoadViewer;

    private readonly Func<Job, Task> WriteSettings;

    /// <summary>Task that ends with the last job of <see cref="SaveSettings"/>.</summary>
    private Task SettingsSaved = Task.CompletedTask;

    /// <summary>Keys of <see cref="OpenOnceAsync"/> that open at the moment, or whose missing file a dialog tells about.</summary>
    private readonly HashSet<object> Opening = [];

    public IPlatform Platform { get; }

    /// <summary>Work posted to the UI thread, from any thread.</summary>
    public ThreadQueue UiQueue { get; } = new();

    public AppClosing Closing { get; }

    /// <summary>Background work that belongs to no tab.</summary>
    public JobOwner Jobs { get; }

    /// <summary>Jobs of <see cref="Tasks"/>. Apart from <see cref="Jobs"/>, because automation waits for the end of those after an action.</summary>
    public JobOwner TaskJobs { get; } = new();

    /// <summary>Jobs that ask before the app closes. Outlive the dialog that is open meanwhile.</summary>
    public JobOwner ClosingJobs { get; }

    /// <summary>Jobs that must not stop halfway, such as saves. Never cancelled, and the windows stay open until all have ended.</summary>
    public JobOwner SavingJobs { get; }

    /// <summary>Slot of the one native dialog for files or folders that can be open. The next one waits.</summary>
    public SemaphoreSlim FileDialogSlot { get; } = new(1);

    /// <summary>Reports of the error dialogs that are open or wait.</summary>
    public HashSet<string> ShownErrors { get; } = [];

    /// <summary>Tasks that run, and those whose result the user has not closed yet, in the order of the start.</summary>
    public List<AppTask> Tasks { get; } = [];

    public Fonts Fonts { get; } = new();

    /// <summary>All windows, with the main window first.</summary>
    public List<AppWindow> Windows { get; } = [];

    /// <summary>Viewers that have not ended yet, including those of closed views.</summary>
    public List<GLThread> Viewers { get; } = [];

    /// <summary>Decoder that exports and icons use, or null to decode all textures in software. Starts after the first frame.</summary>
    public GLTextureDecoder? TextureDecoder { get; init; }

#if DEBUG
    public ShaderWatcher ShaderWatcher { get; }

    /// <summary>Clock of the scenes in all viewers.</summary>
    public AutomationClock Clock { get; } = new();
#endif

    /// <summary>All tabs of the main window.</summary>
    public Pane Pane { get; set; }

    /// <summary>Tabs of the pane where a tab was selected last, which get new tabs and the shortcuts for tabs.</summary>
    public TabList ActiveTabs { get; set; }

    /// <summary>Selected tab of <see cref="ActiveTabs"/>.</summary>
    public Tab ActiveTab => ActiveTabs.Selected;

    /// <summary>Callback that opens the tab "About" or selects the open one, or null without a main page.</summary>
    public Action? OpenAbout { get; set; }

    /// <summary>State of the install buttons, or null where the app can't be installed and for the installed copy.</summary>
    public AppInstallation? Installation { get; set; }

    /// <summary>Width of the tree in the next package that opens, in pixels at 100% scale.</summary>
    public float PackageTreeWidth { get; set; } = 320;

    /// <summary>Task that ends when the first frame with all icons was presented. Never ends when the app closes earlier.</summary>
    public Task FirstFrame => FirstFrameDone.Task;

    /// <param name="platform">Platform of the app.</param>
    /// <param name="loadViewer">Method that loads a file, called on a separate thread.</param>
    /// <param name="writeSettings">Method that writes the changed settings to disk.</param>
    /// <param name="createPinnedTab">Method that creates the first tab, which can't be closed.</param>
    public Application(IPlatform platform, Func<VrfGuiContext, CancellationToken, Task<IViewer>> loadViewer, Func<Job, Task> writeSettings, Func<Application, Tab> createPinnedTab)
    {
        Platform = platform;
        LoadViewer = loadViewer;
        WriteSettings = writeSettings;
        Jobs = CreateJobOwner();
        ClosingJobs = CreateJobOwner();
        Closing = new AppClosing(this);
        SavingJobs = new JobOwner((_, error) => Closing.ShowSaveError(error));

        var pinned = createPinnedTab(this);
        ActiveTabs = new TabList(this, pinned);
        Pane = new Pane(ActiveTabs);
#if DEBUG
        ShaderWatcher = new ShaderWatcher(UiQueue, Jobs);
#endif

        // Loaded for automation also when another tab shows first
        UiQueue.Post(() => pinned.Load());
    }

    /// <summary>Creates an owner whose failed jobs open the error dialog, over the dialog of the job if there is one.</summary>
    /// <param name="getContext">Function that returns the path of the file that the jobs are for, or null for none.</param>
    public JobOwner CreateJobOwner(Func<string?>? getContext = null)
        => new(onError: (owner, error) => ErrorReport.ShowError(this, error, owner, getContext?.Invoke()));

    /// <summary>Restores a minimized main window, which would not show a question or an error.</summary>
    public void RestoreWindow() => Platform.RestoreWindow(Windows[0].PlatformWindow);

    /// <summary>Runs the work that was posted since the last call. An error stops only the work that threw.</summary>
    /// <returns>Whether there was any work.</returns>
    public bool RunPosted()
    {
        try
        {
            return UiQueue.RunPending();
        }
        catch (Exception e)
        {
            ErrorReport.ShowError(this, e);
            return true;
        }
    }

    /// <summary>Gets the theme from the settings.</summary>
    public static Theme GetTheme(IPlatform platform) => Settings.Config.Theme switch
    {
        AppTheme.Light => Theme.Light,
        AppTheme.Dark => Theme.Dark,
        _ => platform.IsSystemDark ? Theme.Dark : Theme.Light,
    };

    /// <summary>Shows all windows in the theme from the settings. A later change of the system theme counts with the next call.</summary>
    public void UpdateTheme()
    {
        Theme.Current = GetTheme(Platform);

        foreach (var window in Windows)
        {
            Platform.UpdateFrameTheme(window.PlatformWindow);
        }

        foreach (var viewer in Viewers)
        {
            if (viewer is GLBaseControl control)
            {
                control.SetTheme(Theme.Current);
            }
        }
    }

    /// <summary>Saves the settings once all earlier saves have ended. An error opens the error dialog.</summary>
    public void SaveSettings()
    {
        var earlier = SettingsSaved;

        SettingsSaved = SavingJobs.Start("Save settings", async job =>
        {
            await job.Wait(earlier);
            await WriteSettings(job);
        }).Ended;
    }

    /// <summary>Starts work that outlives the tab, and lists it above the bottom panel until the user closes the entry.</summary>
    /// <param name="title">Description of the work, such as "Extracting files".</param>
    /// <param name="path">File or folder that the work writes, or null for none.</param>
    /// <param name="context">Context that the work reads from, or null for none. The work uses <see cref="AppTask.Context"/>, which keeps the package open.</param>
    /// <param name="work">Method that awaits everything through the job. A view that the work uses has to cancel the job when it closes.</param>
    /// <param name="canCancel">Whether the user can cancel the work.</param>
    /// <exception cref="ObjectDisposedException">The context has closed already.</exception>
    public AppTask StartTask(string title, string? path, VrfGuiContext? context, Func<AppTask, Job, Task> work, bool canCancel = true)
    {
        var task = new AppTask(this, title, path, context, work, canCancel);
        Tasks.Add(task);
        return task;
    }

    /// <summary>Opens paths on disk, <c>steam:</c> paths and <c>vpk:</c> links at once, each in a tab. One that is not found shows the error there.</summary>
    public void OpenFiles(IReadOnlyList<string> paths)
    {
        foreach (var path in paths)
        {
            Open(new VrfGuiContext(path, null), openedFrom: null);
        }
    }

    /// <summary>Opens a path on disk, a <c>steam:</c> path or a <c>vpk:</c> link in a new tab.</summary>
    /// <param name="path">Path or link.</param>
    /// <param name="openedFrom">Tab that gets selected again when the new one closes, or null.</param>
    /// <param name="job">Job that searches for the file. The tab loads without the job.</param>
    /// <exception cref="FileNotFoundException">The file doesn't exist, or a link leads to the network. No tab has opened.</exception>
    public async Task<Tab> OpenPathAsync(string path, Tab? openedFrom, Job job)
    {
        var context = await LinkedFile.FindAsync(path, job);
        return Open(context, openedFrom, isFound: true);
    }

    /// <summary>Opens a file, unless an earlier call with the same key still runs. A dialog tells when the file is gone.</summary>
    /// <param name="key">Tab that opens again, or path, with the context around a relative one.</param>
    /// <param name="job">Job that searches for the file, and shows the dialog.</param>
    /// <param name="open">Method that opens the file through the job.</param>
    public async Task OpenOnceAsync(object key, Job job, Func<Task> open)
    {
        if (!Opening.Add(key))
        {
            return;
        }

        try
        {
            await open();
        }
        catch (FileNotFoundException e)
        {
            Log.Error(nameof(Application), e.Message);
            await new MessageDialog(MessageIcon.Error, AppInfo.Name, e.Message).Ask(Windows[0].Content, job);
        }
        finally
        {
            Opening.Remove(key);
        }
    }

    /// <summary>Opens the files of later starts in the running app, until the app closes.</summary>
    public void TakeFiles() => Platform.TakeFiles(files => UiQueue.Post(() => OpenTakenFiles(files)));

    private void OpenTakenFiles(IReadOnlyList<string> files)
    {
        // The main thread can post files just before the app closes
        if (Closing.IsClosed)
        {
            return;
        }

        OpenFiles(files);
        Platform.RaiseWindow(Windows[0].PlatformWindow);
    }

    /// <summary>Updates the open tabs once the installed games are found, with their short paths and the icons of the games.</summary>
    public void UpdateTabsWithGames() => Jobs.Start("Find installed games", async job =>
    {
        try
        {
            await job.Wait(InstalledSteamGames.FindAsync());
        }
        catch (Exception) when (!job.IsCancelled)
        {
            // The search has logged the error, and the tabs stay as they are
            return;
        }

        foreach (var tab in Pane.AllTabsAndPreviews)
        {
            tab.UpdateFile();
        }
    });

    /// <summary>Selects a tab, and replaces it by a new tab with the same file. The old tab closes without asking.</summary>
    /// <param name="tab">Tab to replace.</param>
    /// <param name="job">Job that searches for the file. The new tab loads without the job.</param>
    /// <returns>New tab, or null when the old one is closed, has no file or is an editor.</returns>
    /// <exception cref="FileNotFoundException">The loaded file is gone. The old tab stays with the content.</exception>
    public async Task<Tab?> ReopenAsync(Tab tab, Job job)
    {
        Pane.FindList(tab)?.Select(tab);

        if (tab.File is not { } file)
        {
            return null;
        }

        var isMissing = file.Entry == null && tab.View != null && !await job.RunLong(() => File.Exists(file.FileName));

        if (Pane.FindList(tab) is not { } tabs)
        {
            return null;
        }

        if (isMissing)
        {
            throw LinkedFile.CreateMissingError(file.FileName);
        }

        // Another tab can be selected by now
        tabs.Select(tab);

        var reopened = Open(file.CreateCopy(), tab.OpenedFrom, isRecentFile: false);
        tabs.Close(tab);
        return reopened;
    }

    /// <summary>Opens a file in a new tab to the right of the selected one. The file loads at once, also when another tab gets selected.</summary>
    /// <param name="context">Context of the file, or of a path or link that <see cref="LinkedFile.FindAsync"/> takes. The tab closes the context.</param>
    /// <param name="openedFrom">Tab that gets selected again when the new one closes, or null. For a quick preview, the tab of the package.</param>
    /// <param name="isRecentFile">Whether a file on disk is logged, and moves to the end of the recent files. False for a tab that opens again.</param>
    /// <param name="isFound">Whether the context is a result of <see cref="LinkedFile.FindAsync"/>, which the load then doesn't call again.</param>
    /// <param name="isWithoutViewer">Value of <see cref="Tab.IsWithoutViewer"/>. The tab has the viewer again after <see cref="ReopenAsync"/>.</param>
    /// <param name="viewerStart">Value of <see cref="Tab.ViewerStart"/>.</param>
    public Tab Open(VrfGuiContext context, Tab? openedFrom, bool isRecentFile = true, bool isFound = false, bool isWithoutViewer = false, ViewerStart? viewerStart = null)
    {
        var tab = new Tab(this, TabLabel.ForFile(context), (tab, job) => LoadFileAsync(tab, job, isRecentFile, isFound))
        {
            Context = context,
            OpenedFrom = openedFrom?.PreviewedIn ?? openedFrom,
            IsWithoutViewer = isWithoutViewer,
            ViewerStart = viewerStart,
        };

        ActiveTabs.Add(tab);
        return tab;
    }

    /// <summary>Creates a tab that shows inside of the tab of a package, and doesn't load yet.</summary>
    /// <param name="context">Context of a file in the package. The tab closes the context.</param>
    /// <param name="previewedIn">Value of <see cref="Tab.PreviewedIn"/>.</param>
    public Tab CreatePreview(VrfGuiContext context, Tab previewedIn)
        => new(this, TabLabel.ForFile(context), (tab, job) => LoadFileAsync(tab, job, isRecentFile: false, isFound: true))
        {
            Context = context,
            PreviewedIn = previewedIn,
        };

    /// <summary>Opens a file that the content of another file names, in a new tab. Nothing happens for a missing one, apart from the log.</summary>
    /// <param name="path">Path of the file, tried with <c>_c</c> at the end first, and then as it is.</param>
    /// <param name="context">Context to search the file in, such as the one of the file with the name.</param>
    /// <param name="openedFrom">Tab that gets selected again when the new one closes.</param>
    /// <param name="job">Job of that tab, which searches for the file. The new tab loads without the job.</param>
    /// <param name="viewerStart">Value of <see cref="Tab.ViewerStart"/>.</param>
    /// <returns>New tab, or null when the file was not found.</returns>
    public async Task<Tab?> OpenNamedFileAsync(string path, VrfGuiContext context, Tab openedFrom, Job job, ViewerStart? viewerStart = null)
    {
        var found = await job.RunLong(() => context.FindFileWithContext(path));

        if (found == null)
        {
            return null;
        }

        return Open(VrfGuiContext.Create(found), openedFrom, isRecentFile: false, isFound: true, viewerStart: viewerStart);
    }

    /// <summary>Opens a file as <see cref="OpenNamedFileAsync"/> does. A dialog tells when the file is missing or on the network.</summary>
    /// <param name="path">Path of the file, which the dialog shows as it is.</param>
    /// <param name="context">Context to search the file in.</param>
    /// <param name="openedFrom">Tab that gets selected again when the new one closes.</param>
    /// <param name="job">Job of that tab.</param>
    public Task OpenReferenceAsync(string path, VrfGuiContext context, Tab openedFrom, Job job)
    {
        Log.Debug(nameof(Application), $"Opening {path} from external refs");

        // Another package can have a file with the same path
        return OpenOnceAsync((path, context), job, async () =>
        {
            if (await OpenNamedFileAsync(path, context, openedFrom, job) == null)
            {
                throw LinkedFile.CreateMissingError(path);
            }
        });
    }

    /// <summary>Opens a page of the app that shows only once, such as the settings. Selects the tab with the same title instead if there is one.</summary>
    /// <param name="page">New tab without a file.</param>
    /// <param name="tabs">Tabs that get the new one.</param>
    /// <param name="index">Index of the new tab, or null for the place to the right of the selected one.</param>
    /// <returns>Selected tab.</returns>
    public Tab OpenPage(Tab page, TabList tabs, int? index = null)
    {
        foreach (var list in Pane.AllLists)
        {
            foreach (var tab in list.Tabs)
            {
                if (tab.Context == null && tab.Title == page.Title)
                {
                    list.Select(tab);
                    return tab;
                }
            }
        }

        if (index is { } place)
        {
            tabs.Insert(place, page);
        }
        else
        {
            tabs.Add(page);
        }

        return page;
    }

    private async Task<View> LoadFileAsync(Tab tab, Job job, bool isRecentFile, bool isFound)
    {
        if (tab.Context!.Entry == null && !isFound)
        {
            tab.SetFile(await LinkedFile.FindAsync(tab.Context.FileName, job, tab.Context.ParentGuiContext));
        }

        if (tab.Context.Entry == null && isRecentFile)
        {
            var fileName = tab.Context.FileName;
            Log.Info(nameof(Application), $"Opening {VrfGuiContext.GetDisplayPath(fileName)}");
            Settings.TrackRecentFile(fileName);
            SaveSettings();
        }

        tab.Viewer = await job.RunLong(() => LoadViewer(tab.Context, job.Token));
        return tab.Viewer.CreateView(tab);
    }

    /// <summary>Shows the main window, which stays hidden until a frame with all icons was presented.</summary>
    public void OnFirstFrame()
    {
        Platform.ShowWindow(Windows[0].PlatformWindow);
        TextureDecoder?.Start();
        FirstFrameDone.SetResult();
    }
}
