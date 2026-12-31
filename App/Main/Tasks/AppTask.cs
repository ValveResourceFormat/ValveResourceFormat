using System.Threading.Tasks;
using ValveResourceFormat.App.Files;
using ValveResourceFormat.UI.Base;
using ValveResourceFormat.UI.Core;

namespace ValveResourceFormat.App.Main;

/// <summary>
/// Work of the app that goes on beside everything else, such as an export. The entry in the list of tasks stays until the user closes it.
/// UI thread only, except for <see cref="Progress"/> and <see cref="AddError"/>. Created by <see cref="Application.StartTask"/>.
/// </summary>
internal sealed class AppTask
{
    /// <summary>Time in which "Close" does nothing after the end. A click there can be meant for "Cancel".</summary>
    private static readonly TimeSpan CloseDelay = TimeSpan.FromMilliseconds(500);

    private readonly Application App;

    /// <summary>File that the work reads, for the report of an error, or null.</summary>
    private readonly string? SourcePath;

    /// <summary>End of <see cref="EndAsync"/>.</summary>
    private readonly Task Ended;

    private BuildDelay ShowingDelay;
    private BuildDelay ClosingDelay;

    /// <summary>Whether the work has thrown an error. Those of <see cref="AddError"/> don't count.</summary>
    private bool HasFailed;

    public string Title { get; }

    /// <summary>File or folder that the task writes, or null for none. The app asks before it closes while a task with a path runs.</summary>
    public string? Path { get; }

    public bool CanCancel { get; }

    /// <summary>Context for the files that the work reads, or null for none and after the end. Keeps the package open until the work has stopped.</summary>
    public VrfGuiContext? Context { get; private set; }

    public WorkProgress Progress { get; }

    /// <summary>Job of the work.</summary>
    public Job Job { get; }

    /// <summary>Whether the work has stopped and <see cref="Context"/> is released.</summary>
    public bool HasEnded => Ended.IsCompleted;

    /// <summary>Time until a cancel and number of failed files. Empty without either, and after a failure.</summary>
    public string Result { get; private set; } = string.Empty;

    /// <summary>Errors in the order of arrival. A task that goes on after an error can have several.</summary>
    public List<AppTaskError> Errors { get; } = [];

    /// <inheritdoc cref="Application.StartTask"/>
    public AppTask(Application app, string title, string? path, VrfGuiContext? context, Func<AppTask, Job, Task> work, bool canCancel)
    {
        App = app;
        Title = title;
        Path = path;
        CanCancel = canCancel;
        SourcePath = context?.DisplayPath;
        Context = context == null ? null : new VrfGuiContext(context.FileName, context);
        Progress = new WorkProgress(title);
        Job = app.TaskJobs.Start(title, job => RunAsync(job, work));
        Ended = EndAsync();
    }

    /// <summary>Adds the error of a file after which the work goes on, such as one of many in an export. Any thread.</summary>
    /// <param name="error">Error to show in the entry.</param>
    /// <param name="file">Path of the file that failed.</param>
    /// <param name="reportedFile">Path for the report, such as a <c>vpk:</c> link, or null for the same.</param>
    public void AddError(Exception error, string file, string? reportedFile = null)
        => App.UiQueue.Post(() => Add(error, file, reportedFile ?? file));

    private void Add(Exception error, string? file, string? reportedFile)
    {
        ErrorReport.LogError(error, file ?? Title);
        Errors.Add(new AppTaskError(App, error, file, reportedFile));
    }

    private async Task RunAsync(Job job, Func<AppTask, Job, Task> work)
    {
        try
        {
            await work(this, job);
        }
        catch (Exception e) when (!job.IsCancelled)
        {
            HasFailed = true;

            if (e is not AggregateException several)
            {
                Add(e, SourcePath, SourcePath);
                return;
            }

            foreach (var error in several.Flatten().InnerExceptions)
            {
                Add(error, SourcePath, SourcePath);
            }
        }
    }

    /// <summary>Releases the context and shows the result, also for a task that was cancelled before it has begun.</summary>
    private async Task EndAsync()
    {
        await Job.Ended;
        var elapsed = Progress.Elapsed;

        // The last errors of AddError can still be in the queue
        await Task.Yield();

        // The entry stays, and would keep everything that the context has read
        Context?.Dispose();
        Context = null;

        if (HasFailed)
        {
            // The error is in the entry and the log already
            Progress.Stop();
            return;
        }

        var time = WorkProgress.FormatTime(elapsed);
        var end = AppendFailedFiles($"Export completed in {time}");

        if (Job.IsCancelled)
        {
            Progress.Stop();
            end = Path == null ? $"Cancelled after {time}" : AppendFailedFiles($"Export cancelled after {time}");
            Result = end;
        }
        else
        {
            Progress.Complete(elapsed);
            Result = DescribeFailedFiles();
        }

        if (Path != null)
        {
            Log.Info(nameof(AppTask), end);
        }
    }

    private string AppendFailedFiles(string end)
    {
        var failedFiles = DescribeFailedFiles();
        return failedFiles.Length > 0 ? $"{end}, {failedFiles}" : end;
    }

    private string DescribeFailedFiles() => Errors.Count switch
    {
        0 => string.Empty,
        1 => "1 file failed",
        _ => $"{Errors.Count} files failed",
    };

    /// <summary>Whether the entry shows. A task that runs waits for a moment, so that quick work doesn't flash. Call in each build.</summary>
    public bool IsShown(Ui ui) => HasEnded || ShowingDelay.HasPassed(ui);

    /// <summary>Whether the user can close the entry already. Call in each build after the end.</summary>
    public bool IsClosable(Ui ui) => ClosingDelay.HasPassed(ui, CloseDelay);
}
