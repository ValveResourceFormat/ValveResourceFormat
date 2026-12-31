using System.Diagnostics.CodeAnalysis;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using ValveResourceFormat.App.Configuration;
using ValveResourceFormat.App.Drawing;
using ValveResourceFormat.App.Files;
using ValveResourceFormat.App.Platform;
using ValveResourceFormat.IO;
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

    /// <summary>Tabs and paths that <see cref="OpenOnceAsync"/> opens at the moment, or whose missing file a dialog tells about.</summary>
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

    /// <summary>All tabs of the main window.</summary>
    public Pane Pane { get; set; }

    /// <summary>Tabs of the pane where a tab was selected last, which get new tabs and the shortcuts for tabs.</summary>
    public TabList ActiveTabs { get; set; }

    /// <summary>Selected tab of <see cref="ActiveTabs"/>, or null without tabs.</summary>
    public Tab? ActiveTab => ActiveTabs.Selected;

    /// <summary>Width of the tree in the next package that opens, in pixels at 100% scale.</summary>
    public float PackageTreeWidth { get; set; } = 320;

    /// <summary>Task that ends when the first frame with all icons was presented. Never ends when the app closes earlier.</summary>
    public Task FirstFrame => FirstFrameDone.Task;

    /// <param name="platform">Platform of the app.</param>
    /// <param name="loadViewer">Method that loads a file, called on a separate thread.</param>
    /// <param name="writeSettings">Method that writes the changed settings to disk.</param>
    public Application(IPlatform platform, Func<VrfGuiContext, CancellationToken, Task<IViewer>> loadViewer, Func<Job, Task> writeSettings)
    {
        Platform = platform;
        LoadViewer = loadViewer;
        WriteSettings = writeSettings;
        Jobs = CreateJobOwner();
        ClosingJobs = CreateJobOwner();
        Closing = new AppClosing(this);
        SavingJobs = new JobOwner((_, error) => Closing.ShowSaveError(error));
        ActiveTabs = new TabList(this);
        Pane = new Pane(ActiveTabs);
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
    /// <param name="work">Method that awaits everything through the job, and uses nothing that a tab owns.</param>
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
    /// <param name="job">Job that searches for the file. The tab loads without the job.</param>
    /// <exception cref="FileNotFoundException">The file doesn't exist, or a link leads to the network. No tab has opened.</exception>
    public async Task<Tab> OpenPathAsync(string path, Job job)
    {
        var context = await LinkedFile.FindAsync(path, job);
        return Open(context, openedFrom: null, isFound: true);
    }

    /// <summary>Opens a file, unless an earlier call for the same tab or path still runs. A dialog tells when the file is gone.</summary>
    /// <param name="key">Tab or path that opens.</param>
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

        foreach (var tab in Pane.AllTabs)
        {
            tab.UpdateFile();
        }
    });

    /// <summary>Selects a tab, and replaces it by a new tab with the same file. The old tab closes without asking.</summary>
    /// <param name="tab">Tab to replace.</param>
    /// <param name="job">Job that searches for the file. The new tab loads without the job.</param>
    /// <returns>New tab, or null when the old one is closed or has no file.</returns>
    /// <exception cref="FileNotFoundException">The loaded file is gone. The old tab stays with the content.</exception>
    public async Task<Tab?> ReopenAsync(Tab tab, Job job)
    {
        Pane.FindList(tab)?.Select(tab);

        if (tab.Context == null)
        {
            return null;
        }

        var isMissing = tab.Context.Entry == null && tab.View != null && !await job.RunLong(() => File.Exists(tab.Context.FileName));

        if (Pane.FindList(tab) is not { } tabs)
        {
            return null;
        }

        if (isMissing)
        {
            throw LinkedFile.CreateMissingError(tab.Context.FileName);
        }

        // Another tab can be selected by now
        tabs.Select(tab);

        var reopened = Open(tab.Context.CreateCopy(), tab.OpenedFrom, isRecentFile: false);
        tabs.Close(tab);
        return reopened;
    }

    /// <summary>Opens a file in a new tab to the right of the selected one. The file loads at once, also when another tab gets selected.</summary>
    /// <param name="context">Context of the file, or of a path or link that <see cref="LinkedFile.FindAsync"/> takes. The tab closes the context.</param>
    /// <param name="openedFrom">Tab that gets selected again when the new one closes, or null.</param>
    /// <param name="isRecentFile">Whether a file on disk is logged, and moves to the end of the recent files. False for a tab that opens again.</param>
    /// <param name="isFound">Whether the context is a result of <see cref="LinkedFile.FindAsync"/>, which the load then doesn't call again.</param>
    public Tab Open(VrfGuiContext context, Tab? openedFrom, bool isRecentFile = true, bool isFound = false)
    {
        var tab = new Tab(this, TabLabel.ForFile(context), (tab, job) => LoadFileAsync(tab, job, isRecentFile, isFound))
        {
            Context = context,
            OpenedFrom = openedFrom,
        };

        ActiveTabs.Add(tab);
        tab.Load();
        return tab;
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
        FirstFrameDone.SetResult();
    }
}
