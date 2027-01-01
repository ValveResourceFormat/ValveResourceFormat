using System.Threading.Tasks;
using ValveResourceFormat.App.Configuration;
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

    /// <summary>Component of the line in the log about the end of a task with a <see cref="Path"/>, which is an export.</summary>
    private const string ExportComponent = "PackageExporter";

    private readonly Application App;

    /// <summary>End of <see cref="EndAsync"/>.</summary>
    private readonly Task Ended;

    private BuildDelay ShowingDelay;
    private BuildDelay ClosingDelay;

    /// <summary>Whether the work has thrown an error. Those of <see cref="AddError"/> don't count.</summary>
    private bool HasFailed;

    /// <summary>Number of calls of <see cref="AddError"/>. One file can add several <see cref="Errors"/>.</summary>
    private int FailedFileCount;

    public string Title { get; }

    /// <summary>File or folder that the task writes, or null for none. The app asks before it closes while a task with a path runs.</summary>
    public string? Path { get; }

    /// <summary>File or package that the work reads, or null for none. The entry shows this without a <see cref="Path"/>.</summary>
    public string? SourcePath { get; }

    /// <summary>Whether the entry has "Cancel". Work can set this to false before a part that must not stop.</summary>
    public bool CanCancel { get; set; }

    /// <summary>Context for the files that the work reads, or null for none and after the end. Keeps the package open until the work has stopped.</summary>
    public VrfGuiContext? Context { get; private set; }

    public WorkProgress Progress { get; }

    /// <summary>Job of the work.</summary>
    public Job Job { get; }

    /// <summary>Whether the work has stopped and <see cref="Context"/> is released.</summary>
    public bool HasEnded => Ended.IsCompleted;

    /// <summary>Text about the end, which shows once the work has stopped. Work without a <see cref="Path"/> can set its own. Replaced after a cancel.</summary>
    public string Result { get; set; } = string.Empty;

    /// <summary>Errors in the order of arrival. A task that goes on after an error can have several.</summary>
    public List<AppTaskError> Errors { get; } = [];

    /// <summary>Rows for <see cref="Errors"/>, for an entry that shows them as a table.</summary>
    public AppTaskErrorRows ErrorRows { get; }

    /// <inheritdoc cref="Application.StartTask"/>
    public AppTask(Application app, string title, string? path, VrfGuiContext? context, Func<AppTask, Job, Task> work, bool canCancel)
    {
        App = app;
        Title = title;
        Path = path;
        CanCancel = canCancel;
        SourcePath = context?.DisplayPath;
        Context = context?.CreateChild();
        Progress = new WorkProgress(title);
        ErrorRows = new AppTaskErrorRows(app, Errors);
        Job = app.TaskJobs.Start(title, job => RunAsync(job, work));
        Ended = EndAsync();
    }

    /// <summary>Adds the error of a file after which the work goes on, such as one of many in an export. The caller logs the error. Any thread.</summary>
    /// <param name="error">Error to show in the entry. One that contains several shows as those.</param>
    /// <param name="file">Path of the file that failed, or null for none.</param>
    /// <param name="reportedFile">Path for the report, such as a <c>vpk:</c> link, or null for the same.</param>
    public void AddError(Exception error, string? file, string? reportedFile = null)
    {
        Exception[] errors = error is AggregateException several ? [.. several.Flatten().InnerExceptions] : [error];
        var added = new List<AppTaskError>(errors.Length);

        foreach (var inner in errors)
        {
            added.Add(new AppTaskError(App, inner, file, reportedFile ?? file));
        }

        App.UiQueue.Post(() =>
        {
            FailedFileCount++;
            Errors.AddRange(added);
        });
        UpdateChecker.OnErrorShown();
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
            ErrorReport.LogError(e, SourcePath ?? Title);
            AddError(e, SourcePath);
        }
    }

    /// <summary>Releases the context and shows the result, also for a task that was cancelled before it has begun.</summary>
    private async Task EndAsync()
    {
        await Job.Ended;
        var elapsed = Progress.Elapsed;

        // The last errors can still be in the queue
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

        if (Job.IsCancelled)
        {
            Progress.Stop();
            Result = Path == null ? $"Cancelled after {time}" : AppendFailedFiles($"Export cancelled after {time}");
        }
        else
        {
            Progress.Complete(elapsed);

            if (Path != null)
            {
                Result = AppendFailedFiles($"Export completed in {time}");
            }
            else if (Result.Length == 0)
            {
                Result = DescribeFailedFiles();
            }
        }

        if (Path != null)
        {
            Log.Info(ExportComponent, Result);
        }
    }

    private string AppendFailedFiles(string end)
    {
        var failedFiles = DescribeFailedFiles();
        return failedFiles.Length > 0 ? $"{end}, {failedFiles}" : end;
    }

    private string DescribeFailedFiles() => FailedFileCount switch
    {
        0 => string.Empty,
        1 => "1 file failed",
        _ => $"{FailedFileCount} files failed",
    };

    /// <summary>Whether the entry shows. A task that runs waits for a moment, so that quick work doesn't flash. Call in each build.</summary>
    public bool IsShown(Ui ui) => HasEnded || ShowingDelay.HasPassed(ui);

    /// <summary>Whether the user can close the entry already. Call in each build after the end.</summary>
    public bool IsClosable(Ui ui) => ClosingDelay.HasPassed(ui, CloseDelay);
}
