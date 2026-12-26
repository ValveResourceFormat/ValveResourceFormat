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
    private readonly TimeProvider TimeProvider;

    private CancellationTokenSource Stopping = new();
    private bool IsCancelRequested;
    private bool IsDropRequested;

    /// <summary>Whether <see cref="RunAndKeep"/> has returned, after which only <see cref="Drop"/> cancels the job.</summary>
    private bool KeepsResult;

    private volatile bool WasCancelled;

    /// <summary>Description of the work, such as "Verifying package".</summary>
    public string Title { get; }

    /// <summary>
    /// Whether the job was cancelled or dropped before the end.
    /// Stays true when the job continues with the result of <see cref="RunAndKeep"/>.
    /// </summary>
    public bool IsCancelled => WasCancelled;

    /// <summary>
    /// Whether <see cref="Cancel"/> and <see cref="Drop"/> take effect at once.
    /// While false, both are delayed until the value is true again.
    /// </summary>
    public bool CanCancel
    {
        get;
        set
        {
            field = value;
            ApplyRequests();
        }
    } = true;

    /// <summary>Token that tells the work to stop.</summary>
    public CancellationToken Token => CanCancel ? Stopping.Token : CancellationToken.None;

    /// <summary>Task that ends when the method of the job has ended, and never fails.</summary>
    public Task Ended { get; internal set; } = Task.CompletedTask;

    private bool MustStop => CanCancel && (IsCancelRequested || IsDropRequested);

    internal Job(string title, TimeProvider timeProvider)
    {
        Title = title;
        TimeProvider = timeProvider;
    }

    /// <summary>
    /// Cancels the job for the user, but keeps the partial result of <see cref="RunAndKeep"/>.
    /// Does nothing once <see cref="RunAndKeep"/> has returned.
    /// </summary>
    public void Cancel()
    {
        if (KeepsResult)
        {
            return;
        }

        IsCancelRequested = true;
        ApplyRequests();
    }

    /// <summary>Cancels the job and discards any result, because nobody needs the job any more.</summary>
    public void Drop()
    {
        IsDropRequested = true;
        ApplyRequests();
    }

    private void ApplyRequests()
    {
        if (MustStop && !Ended.IsCompleted)
        {
            WasCancelled = true;

            // Cancel() would run registered callbacks before returning
            Stopping.CancelAsync();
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
    public async Task<T> Run<T>(Func<Task<T>> work)
    {
        ThrowIfStopped();

        var task = RunOnPool(work);
        await WithAllErrors(task);
        return TakeResult(await task);
    }

    /// <summary>
    /// Runs work that returns a partial result when <see cref="Token"/> is cancelled.
    /// After <see cref="Cancel"/>, the job continues with the partial result.
    /// Once the work has returned, only <see cref="Drop"/> cancels the job.
    /// </summary>
    public async Task<T> RunAndKeep<T>(Func<T> work)
    {
        ThrowIfStopped();
        var result = await RunOnPool(() => Task.FromResult(work()));

        KeepsResult = true;

        if (IsCancelRequested && !IsDropRequested)
        {
            // Continue the job with a token that is not cancelled
            IsCancelRequested = false;
            Stopping = new CancellationTokenSource();
        }

        return TakeResult(result);
    }

    /// <inheritdoc cref="Wait{T}(Task{T})"/>
    public Task Wait(Task task)
    {
        return Wait(WithResult());

        async Task<bool> WithResult()
        {
            await WithAllErrors(task);
            return true;
        }
    }

    /// <summary>
    /// Waits for a task that the job doesn't run, such as the answer of a dialog.
    /// After a cancel, throws at once without stopping the task, and disposes a late result.
    /// </summary>
    public async Task<T> Wait<T>(Task<T> task)
    {
        await ((Task)task).WaitAsync(Token).ConfigureAwait(ConfigureAwaitOptions.ContinueOnCapturedContext | ConfigureAwaitOptions.SuppressThrowing);

        if (MustStop)
        {
            DisposeLateResult(task);
        }

        ThrowIfStopped();
        await WithAllErrors(task);
        return await task;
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
    public Task Delay(TimeSpan delay) => Wait(Task.Delay(delay, TimeProvider, Token));

    private static Task<T> RunOnPool<T>(Func<Task<T>> work) => Task.Run(work);

    /// <summary>Disposes the result of an abandoned task once the task has ended, or logs the error.</summary>
    private void DisposeLateResult<T>(Task<T> task) => task.ContinueWith(ended =>
    {
        if (ended.Exception != null)
        {
            LogError(ended.Exception);
        }
        else if (ended.IsCompletedSuccessfully)
        {
            (ended.Result as IDisposable)?.Dispose();
        }
    }, TaskScheduler.Default);
#pragma warning restore RS0030

    internal void ThrowIfStopped()
    {
        if (MustStop)
        {
            throw new OperationCanceledException(Stopping.Token);
        }
    }

    private T TakeResult<T>(T result)
    {
        if (MustStop)
        {
            (result as IDisposable)?.Dispose();
        }

        ThrowIfStopped();
        return result;
    }

    internal void LogError(Exception exception) => Log.Error(nameof(Job), $"Failed on \"{Title}\": {exception}");
}
