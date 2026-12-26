using System.Diagnostics.CodeAnalysis;
using System.Threading;
using System.Threading.Tasks;

namespace ValveResourceFormat.UI.Base;

/// <summary>
/// Work queue of one thread, in the order of posting.
/// Also the synchronization context of the thread, so code after an await returns to the same thread.
/// </summary>
[SuppressMessage("Design", "CA1001:Types that own disposable fields should be disposable", Justification = "Any thread may still call a closed queue")]
public sealed class ThreadQueue : SynchronizationContext
{
    private readonly Lock QueueLock = new();
    private readonly Queue<(SendOrPostCallback Callback, object? State)> Work = new();
    private readonly CancellationTokenSource Closing = new();
    private readonly TaskScheduler Scheduler;
    private readonly Action? WakeThread;
    private readonly AutoResetEvent Woken = new(false);
    private bool IsWoken;
    private bool IsClosed;

    /// <summary>Token that is cancelled when the queue closes.</summary>
    public CancellationToken ClosingToken => Closing.Token;

    /// <param name="wakeThread">Callback that wakes a thread sleeping outside of <see cref="Sleep"/>.</param>
    public ThreadQueue(Action? wakeThread = null)
    {
        WakeThread = wakeThread;

        // A scheduler can only be created for the current context
        var previous = Current;
        SetSynchronizationContext(this);
        Scheduler = TaskScheduler.FromCurrentSynchronizationContext();
        SetSynchronizationContext(previous);
    }

    /// <summary>Queues the callback for the thread, or drops the callback when the queue is closed.</summary>
    public override void Post(SendOrPostCallback d, object? state)
    {
        lock (QueueLock)
        {
            if (IsClosed)
            {
                return;
            }

            Work.Enqueue((d, state));
        }

        Wake();
    }

    /// <summary>Not supported, so that no thread blocks on another one.</summary>
    public override void Send(SendOrPostCallback d, object? state) => throw new NotSupportedException();

    public override SynchronizationContext CreateCopy() => this;

    /// <summary>
    /// Runs the work on the thread of the queue. Cancelling the token or closing the queue ends the task at once.
    /// Work that has not started by then never runs.
    /// </summary>
    public async Task<T> Run<T>(Func<T> work, CancellationToken token = default)
    {
        using var ending = CancellationTokenSource.CreateLinkedTokenSource(token, Closing.Token);
        var task = Task.Factory.StartNew(work, ending.Token, TaskCreationOptions.DenyChildAttach, Scheduler);

        return await task.WaitAsync(ending.Token).ConfigureAwait(false);
    }

    /// <summary>Wakes the thread to run posted work, or to read changed state such as the size of a window.</summary>
    public void Wake()
    {
        lock (QueueLock)
        {
            if (IsWoken)
            {
                return;
            }

            IsWoken = true;
        }

        Woken.Set();
        WakeThread?.Invoke();
    }

    /// <summary>Waits until the thread was woken since the last <see cref="RunPending"/>, or until the timeout.</summary>
    /// <param name="timeout">Longest wait in whole milliseconds, or null to wait without a limit.</param>
    public void Sleep(TimeSpan? timeout = null) => Woken.WaitOne(timeout ?? Timeout.InfiniteTimeSpan);

    /// <summary>Runs all work posted before the call. Work posted meanwhile waits for the next call.</summary>
    /// <returns>Whether there was any work.</returns>
    public bool RunPending()
    {
        int count;

        lock (QueueLock)
        {
            IsWoken = false;
            count = Work.Count;
        }

        var hasWork = count > 0;

        try
        {
            for (; count > 0; count--)
            {
                RunNext();
            }
        }
        catch
        {
            // Run the remaining work in the next call
            Wake();
            throw;
        }

        return hasWork;
    }

    private void RunNext()
    {
        (SendOrPostCallback Callback, object? State) next;

        lock (QueueLock)
        {
            // Earlier work may have closed the queue
            if (!Work.TryDequeue(out next))
            {
                return;
            }
        }

        next.Callback(next.State);
    }

    /// <summary>Drops all queued and later work, and wakes the thread so that the thread can end.</summary>
    public void Close()
    {
        lock (QueueLock)
        {
            IsClosed = true;
            Work.Clear();
        }

        // Cancel() would run registered callbacks before returning
        Closing.CancelAsync();
        Wake();
    }
}
