using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.Threading;
using System.Threading.Tasks;

namespace ValveResourceFormat.UI.Base;

/// <summary>
/// Background work, written as a UI thread method that awaits everything through the job.
/// After a cancel, these awaits throw <see cref="OperationCanceledException"/>, even when a result was ready.
/// UI thread only, except for <see cref="Token"/> and <see cref="IsCancelled"/>.
/// </summary>
[SuppressMessage("Design", "CA1001:Types that own disposable fields should be disposable", Justification = "A task that the job has left may still use its token")]
public sealed class Job
{
    /// <summary>Number of idle threads that stay. The Nvidia driver leaks about 16 KB for each thread that ends.</summary>
    private const int LargestIdleCount = 64;

    /// <summary>Threads for <see cref="RunLong"/>, of which up to <see cref="LargestIdleCount"/> stay idle.</summary>
    private static readonly ReusedThreads LongWorkThreads = new(nameof(RunLong), ThreadPriority.Normal, LargestIdleCount);

    private readonly CancellationTokenSource Stopping = new();

    /// <summary>Timestamp of <see cref="Stopwatch"/> at the start.</summary>
    private readonly long StartedAt = Stopwatch.GetTimestamp();

    /// <summary>Time since the start.</summary>
    public TimeSpan Elapsed => Stopwatch.GetElapsedTime(StartedAt);

    /// <summary>Owner that has started the job.</summary>
    internal JobOwner Owner { get; }

    /// <summary>Description of the work, such as "Verifying package".</summary>
    public string Title { get; }

    /// <summary>Current step of the work, or empty.</summary>
    public string Status { get; set; } = string.Empty;

    /// <summary>Whether <see cref="Cancel"/> was called before the end.</summary>
    public bool IsCancelled => Stopping.IsCancellationRequested;

    /// <summary>Token that tells the work to stop.</summary>
    public CancellationToken Token => Stopping.Token;

    /// <summary>Task that ends when the method of the job has ended, and never fails.</summary>
    public Task Ended { get; internal set; } = Task.CompletedTask;

    /// <summary>Error that ended the job, or null. An error after a cancel doesn't count.</summary>
    public Exception? Error { get; internal set; }

    /// <summary>Whether the job waits for an answer of the user, also while the dialog is queued.</summary>
    public bool IsAsking { get; set; }

    internal Job(JobOwner owner, string title)
    {
        Owner = owner;
        Title = title;
    }

    /// <summary>Tells the work to stop. Does nothing once the job has ended.</summary>
    public void Cancel()
    {
        if (!Ended.IsCompleted)
        {
            // Cancel() would run registered callbacks before returning
            _ = Stopping.CancelAsync();
        }
    }

    /// <inheritdoc cref="Run{T}(Func{Task{T}})"/>
    public Task Run(Action work) => Run(() =>
    {
        work();
        return true;
    });

    /// <inheritdoc cref="Run{T}(Func{Task{T}})"/>
    public Task Run(Func<Task> work) => Run(async () =>
    {
        await WithAllErrors(work());
        return true;
    });

    /// <inheritdoc cref="Run{T}(Func{Task{T}})"/>
    public Task<T> Run<T>(Func<T> work) => Run(() => Task.FromResult(work()));

    /// <summary>
    /// Runs the work on the thread pool. After a cancel, throws only once the work has stopped,
    /// so the job can close files that the work reads. A late result is disposed.
    /// </summary>
    public Task<T> Run<T>(Func<Task<T>> work) => TakeResult(RunOnPool(work));

    /// <inheritdoc cref="RunLong{T}(Func{Task{T}})"/>
    public Task RunLong(Action work) => RunLong(() =>
    {
        work();
        return true;
    });

    /// <inheritdoc cref="RunLong{T}(Func{Task{T}})"/>
    public Task RunLong(Func<Task> work) => RunLong(async () =>
    {
        await WithAllErrors(work());
        return true;
    });

    /// <inheritdoc cref="RunLong{T}(Func{Task{T}})"/>
    public Task<T> RunLong<T>(Func<T> work) => RunLong(() => Task.FromResult(work()));

    /// <summary>
    /// Runs work that can take seconds, such as the load of a file, as <see cref="Run{T}(Func{Task{T}})"/> does.
    /// The part before the first unfinished await gets a separate thread, and leaves the thread pool free for short work.
    /// </summary>
    public Task<T> RunLong<T>(Func<Task<T>> work) => TakeResult(RunOnSeparateThread(work));

    /// <summary>Waits until work has stopped, and disposes the result after a cancel.</summary>
    private async Task<T> TakeResult<T>(Task<T> task)
    {
        await WithAllErrors(task);
        var result = await task;

        if (IsCancelled)
        {
            await DisposeAsync(result);
        }

        ThrowIfCancelled();
        return result;
    }

    /// <inheritdoc cref="Wait(Task)"/>
    public async Task<T> Wait<T>(Task<T> task)
    {
        await Wait((Task)task);
        return await task;
    }

    /// <summary>
    /// Waits for a task that the job doesn't run, such as the answer of a dialog.
    /// After a cancel, throws at once without stopping the task. A late result is not disposed, and a late error is logged.
    /// </summary>
    public async Task Wait(Task task)
    {
        await task.WaitAsync(Token).ConfigureAwait(ConfigureAwaitOptions.ContinueOnCapturedContext | ConfigureAwaitOptions.SuppressThrowing);

        if (IsCancelled)
        {
            LogLateError(task);
        }

        ThrowIfCancelled();
        await WithAllErrors(task);
    }

    /// <summary>
    /// Waits for a task, and throws all errors of <see cref="Task.WhenAll(Task[])"/> as an <see cref="AggregateException"/>.
    /// A plain await throws only the first error.
    /// </summary>
    private static async Task WithAllErrors(Task task)
    {
        try
        {
            await task;
        }
        catch when (task.Exception?.InnerExceptions.Count > 1)
        {
            throw task.Exception;
        }
    }

#pragma warning disable RS0030 // Everything else in the app starts work and delays through a job
    /// <summary>Waits for the given time, or throws at once after a cancel.</summary>
    public Task Delay(TimeSpan delay) => Wait(Task.Delay(delay, Token));

    private Task<T> RunOnPool<T>(Func<Task<T>> work) => Task.Run(work, Token);

    // From the pool, because the UI thread would wait until a new thread runs
    private Task<T> RunOnSeparateThread<T>(Func<Task<T>> work) => RunOnPool(() =>
    {
        // Without the token, because RunSynchronously throws for a cancelled task
        var task = new Task<Task<T>>(() =>
        {
            Token.ThrowIfCancellationRequested();
            return work();
        });
        LongWorkThreads.Run(task.RunSynchronously);
        return task.Unwrap();
    });

    /// <summary>
    /// Logs the error of an abandoned task. Runs on the thread pool, because the UI thread may have ended.
    /// Gets only the title, because the task can go on for long and would keep the job in memory.
    /// </summary>
    private void LogLateError(Task task)
        => task.ContinueWith(static (ended, title) => LogError((string)title!, ended.Exception!), Title, CancellationToken.None, TaskContinuationOptions.OnlyOnFaulted, TaskScheduler.Default);
#pragma warning restore RS0030

    private static async ValueTask DisposeAsync<T>(T result)
    {
        if (result is IAsyncDisposable asyncDisposable)
        {
            await asyncDisposable.DisposeAsync();
        }
        else
        {
            (result as IDisposable)?.Dispose();
        }
    }

    internal void ThrowIfCancelled() => Token.ThrowIfCancellationRequested();

    internal static void LogError(string title, Exception exception) => Log.Error(nameof(Job), $"Failed on \"{title}\": {exception}");
}
