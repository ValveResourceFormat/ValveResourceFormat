using System.Diagnostics.CodeAnalysis;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using ValvePak;
using ValveResourceFormat.App.Drawing;
using ValveResourceFormat.App.Files;
using ValveResourceFormat.App.Platform;
using ValveResourceFormat.IO;
using ValveResourceFormat.UI.Base;
using ValveResourceFormat.UI.Text;

namespace ValveResourceFormat.App.Main;

/// <summary>State of the app, owned by the UI thread.</summary>
[SuppressMessage("Design", "CA1001:Types that own disposable fields should be disposable", Justification = "Lives as long as the process")]
internal sealed class Application
{
    // Code that awaits the first frame must not run in the middle of that frame
    private readonly TaskCompletionSource FirstFrameDone = new(TaskCreationOptions.RunContinuationsAsynchronously);

    private readonly CancellationTokenSource StoppingSource = new();

    private readonly Func<VrfGuiContext, PackageEntry?, Task<IViewer>> LoadViewer;

    /// <summary>Tabs that were closed since the end of the last frame.</summary>
    private readonly List<Tab> ClosedTabs = [];

    /// <summary>Tasks that close the files of closed tabs.</summary>
    private readonly List<Task> ClosingTasks = [];

    public IPlatform Platform { get; }

    /// <summary>Work posted to the UI thread, from any thread.</summary>
    public ThreadQueue UiQueue { get; } = new();

    /// <summary>Background work that belongs to no tab.</summary>
    public JobOwner Jobs { get; } = new();

    public Fonts Fonts { get; } = new();

    /// <summary>All windows, with the main window first.</summary>
    public List<AppWindow> Windows { get; } = [];

    /// <summary>Viewers that have not ended yet, including those of closed views.</summary>
    public List<GLThread> Viewers { get; } = [];

    /// <summary>All tabs of the main window.</summary>
    public Pane Pane { get; set; }

    /// <summary>Tabs of the pane that was used last, which get new tabs and the shortcuts for tabs.</summary>
    public TabList ActiveTabs { get; set; }

    /// <summary>Selected tab of <see cref="ActiveTabs"/>, or null without tabs.</summary>
    public Tab? ActiveTab => ActiveTabs.Selected;

    /// <summary>Task that ends when the first frame with all icons was presented. Never ends when the app closes earlier.</summary>
    public Task FirstFrame => FirstFrameDone.Task;

    /// <summary>Token that is cancelled when the app closes, for work outside of the UI thread.</summary>
    public CancellationToken Stopping => StoppingSource.Token;

    /// <summary>Whether the windows are hidden for good. The UI thread draws no more frames and ends.</summary>
    public bool IsClosed { get; private set; }

    /// <param name="platform">Platform of the app.</param>
    /// <param name="loadViewer">Method that loads a file on the thread pool. The entry is null for a file on disk.</param>
    public Application(IPlatform platform, Func<VrfGuiContext, PackageEntry?, Task<IViewer>> loadViewer)
    {
        Platform = platform;
        LoadViewer = loadViewer;
        ActiveTabs = new TabList(this);
        Pane = new Pane(ActiveTabs);
    }

    /// <summary>Starts <see cref="OpenFilesAsync"/> for the files of a command line.</summary>
    public void OpenCommandLineArgFiles(string[] args) => Jobs.Start("Open files", job => OpenFilesAsync(args, job));

    /// <summary>Opens files one after another, each in a tab. A file that doesn't exist is only logged.</summary>
    public async Task OpenFilesAsync(IReadOnlyList<string> paths, Job job)
    {
        foreach (var path in paths)
        {
            var file = await job.Run(() => FindFile(path));

            if (file == null)
            {
                Log.Error(nameof(Application), $"File '{path}' does not exist.");
                continue;
            }

            OpenFile(file);
        }
    }

    /// <summary>Gets the full path of a file. A numbered part of a package gives the package beside the part.</summary>
    /// <returns>Path, or null when the file doesn't exist.</returns>
    private static string? FindFile(string path)
    {
        if (!File.Exists(path))
        {
            return null;
        }

        var fileName = Path.GetFullPath(path);

        if (PackageFileNames.TryGetArchiveChunkDirectoryFile(fileName, out var fixedPackage))
        {
            Log.Warn(nameof(Application), $"You opened \"{Path.GetFileName(fileName)}\" but there is \"{Path.GetFileName(fixedPackage)}\"");
            fileName = fixedPackage;
        }

        return fileName;
    }

    /// <summary>Opens a file on disk in a new tab.</summary>
    private void OpenFile(string fileName)
    {
        Log.Info(nameof(Application), $"Opening {fileName}");
        Open(new VrfGuiContext(fileName, null), entry: null, openedFrom: null);
    }

    /// <summary>Opens a file in a new tab to the right of the selected one. The file loads at once, also when another tab gets selected.</summary>
    /// <param name="context">Context of the file. The tab closes the context.</param>
    /// <param name="entry">Entry in the package of the parent context, or null for a file on disk.</param>
    /// <param name="openedFrom">Tab that gets selected again when the new one closes, or null.</param>
    public Tab Open(VrfGuiContext context, PackageEntry? entry, Tab? openedFrom)
    {
        var title = Path.GetFileName(context.FileName);
        var icon = AppIcons.ForExtension(Path.GetExtension(context.FileName.AsSpan()).TrimStart('.'));

        var tab = new Tab(this, title, context.FileName, icon, LoadFileAsync)
        {
            Context = context,
            Entry = entry,
            OpenedFrom = openedFrom,
        };

        ActiveTabs.Add(tab);
        tab.Load();
        return tab;
    }

    private async Task<View> LoadFileAsync(Tab tab, Job job)
    {
        tab.Viewer = await job.Run(() =>
        {
            // Files in a package search in the game of the package
            if (tab.Entry == null)
            {
                tab.Context!.MountGame();
            }

            return LoadViewer(tab.Context!, tab.Entry);
        });

        return tab.Viewer.CreateView(tab);
    }

    /// <summary>Closes the file of a removed tab after the frame. The last build of the frame can still return a change to the view.</summary>
    public void CloseAfterFrame(Tab tab) => ClosedTabs.Add(tab);

    /// <summary>Begins to close the files of the tabs that were closed in the frame.</summary>
    public void OnFrameEnded()
    {
        ClosingTasks.RemoveAll(static task => task.IsCompleted);

        foreach (var tab in ClosedTabs)
        {
            ClosingTasks.Add(tab.CloseAsync());
        }

        ClosedTabs.Clear();
    }

    /// <summary>Shows the main window, which stays hidden until a frame with all icons was presented.</summary>
    public void OnFirstFrame()
    {
        Platform.ShowWindow(Windows[0].PlatformWindow);
        FirstFrameDone.SetResult();
    }

    /// <summary>Hides the windows for good. The UI thread then closes the tabs and viewers, and ends.</summary>
    public void Close()
    {
        foreach (var window in Windows)
        {
            Platform.HideWindow(window.PlatformWindow);
        }

        IsClosed = true;

        // Cancel last, because the token aborts a script that called Close.
        // Cancel() would run registered callbacks before returning.
        // CancelAsync() starts a task that finishes twice when the abort hits the start of the task.
        StoppingSource.CancelAfter(TimeSpan.Zero);
    }

    /// <summary>Cancels all jobs, and closes all tabs and viewers. The queue of the UI thread has to run meanwhile.</summary>
    /// <returns>Task that ends when everything is closed, also what was closed earlier.</returns>
    public async Task CloseViewsAsync()
    {
        // Also closes the tabs of a frame that the closing of the app has interrupted
        OnFrameEnded();

        foreach (var tab in Pane.AllTabs)
        {
            ClosingTasks.Add(tab.CloseAsync());
        }

        foreach (var viewer in Viewers)
        {
            ClosingTasks.Add(viewer.CloseAsync());
        }

        await Task.WhenAll([Jobs.CloseAsync(), .. ClosingTasks]);
    }
}
