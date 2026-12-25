using System.Diagnostics.CodeAnalysis;
using System.Threading;
using System.Threading.Tasks;

namespace Source2Viewer.UI.Base;

/// <summary>
/// Work in the background, written as a method on the UI thread that awaits everything through its job.
/// These awaits throw an <see cref="OperationCanceledException"/> once the job was cancelled, also when their
/// result was there already. Belongs to the UI thread, but any thread may read <see cref="Token"/> and <see cref="IsCancelled"/>.
/// </summary>
[SuppressMessage("Design", "CA1001:Types that own disposable fields should be disposable", Justification = "A task that the job has left may still use its token")]
public sealed class Job
{
    private readonly TimeProvider TimeProvider;

    private CancellationTokenSource Stopping = new();
    private bool IsCancelRequested;
    private bool IsDropRequested;

    /// <summary>Whether only <see cref="Drop"/> still ends the job, because <see cref="RunAndKeep"/> has returned.</summary>
    private bool KeepsResult;

    private volatile bool WasCancelled;

    /// <summary>What the job does, such as "Verifying package".</summary>
    public string Title { get; }

    /// <summary>
    /// Whether the job was cancelled or dropped before it ended. It stays true when the job goes on with what
    /// <see cref="RunAndKeep"/> has found.
    /// </summary>
    public bool IsCancelled => WasCancelled;

    /// <summary>
    /// Whether the job can be cancelled. While it can't, no await throws because of a cancel.
    /// One that comes meanwhile counts once this is true again.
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

    /// <summary>Task that ends when the method of the job has ended. It never fails.</summary>
    internal Task Ended { get; set; } = Task.CompletedTask;

    private bool MustStop => CanCancel && (IsCancelRequested || IsDropRequested);

    internal Job(string title, TimeProvider timeProvider)
    {
        Title = title;
        TimeProvider = timeProvider;
    }

    /// <summary>
    /// Cancels the job for the user, who still gets what <see cref="RunAndKeep"/> has found. Does nothing once that has returned.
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

    /// <summary>Cancels the job because nobody wants its result any more.</summary>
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

            // Cancel() would run code of the job before it returns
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
    /// Runs the work on the thread pool. After a cancel it throws only once the work has stopped,
    /// because the job may then close what the work reads. A late result is disposed.
    /// </summary>
    public async Task<T> Run<T>(Func<Task<T>> work)
    {
        ThrowIfStopped();

        var task = RunOnPool(work);
        await WithAllErrors(task);
        return TakeResult(await task);
    }

    /// <summary>
    /// Runs work that returns what it has found so far when <see cref="Token"/> is cancelled. The job goes on with that
    /// after <see cref="Cancel"/>, and from then on only <see cref="Drop"/> ends the job.
    /// </summary>
    public async Task<T> RunAndKeep<T>(Func<T> work)
    {
        ThrowIfStopped();
        var result = await RunOnPool(() => Task.FromResult(work()));

        KeepsResult = true;

        if (IsCancelRequested && !IsDropRequested)
        {
            // The job goes on, with a token that is not cancelled yet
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
    /// Waits for something that isn't work of this job, such as the answer of a dialog. After a cancel it throws at once.
    /// The task goes on then, and its late result is disposed.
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
    /// Waits for a task, and throws an <see cref="AggregateException"/> when it has several errors, such as that of
    /// <see cref="Task.WhenAll(Task[])"/>. An await throws only the first one.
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
    /// <summary>Waits for this time. After a cancel it throws at once.</summary>
    public Task Delay(TimeSpan delay) => Wait(Task.Delay(delay, TimeProvider, Token));

    private static Task<T> RunOnPool<T>(Func<Task<T>> work) => Task.Run(work);

    /// <summary>Disposes the result of a task that the job has left, once it is there, or logs its error.</summary>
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
