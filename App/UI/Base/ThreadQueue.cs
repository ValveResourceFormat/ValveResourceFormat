using System.Diagnostics.CodeAnalysis;
using System.Threading;
using System.Threading.Tasks;

namespace Source2Viewer.UI.Base;

/// <summary>
/// Work for one thread, in the order in which it was posted. As the synchronization context of that thread,
/// it also takes the code behind each await there.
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

    /// <param name="wakeThread">Method that wakes a thread that sleeps somewhere else than in <see cref="Sleep"/>.</param>
    public ThreadQueue(Action? wakeThread = null)
    {
        WakeThread = wakeThread;

        // The scheduler can only be made for the context of the calling thread
        var previous = Current;
        SetSynchronizationContext(this);
        Scheduler = TaskScheduler.FromCurrentSynchronizationContext();
        SetSynchronizationContext(previous);
    }

    /// <summary>Runs the callback on the thread of this queue, or never when the queue is closed.</summary>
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

    /// <summary>Throws, because no thread waits for another one this way.</summary>
    public override void Send(SendOrPostCallback d, object? state) => throw new NotSupportedException();

    public override SynchronizationContext CreateCopy() => this;

    /// <summary>
    /// Runs the work on the thread of this queue. The task ends at once when the token is cancelled or the queue
    /// is closed, and work that has not begun by then never runs.
    /// </summary>
    public async Task<T> Run<T>(Func<T> work, CancellationToken token = default)
    {
        using var ending = CancellationTokenSource.CreateLinkedTokenSource(token, Closing.Token);
        var task = Task.Factory.StartNew(work, ending.Token, TaskCreationOptions.DenyChildAttach, Scheduler);

        return await task.WaitAsync(ending.Token).ConfigureAwait(false);
    }

    /// <summary>Makes the thread look at its queue and at everything else that it reads, such as the size of a window.</summary>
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

    /// <summary>Waits until the thread was woken since the last <see cref="RunPending"/>, or until the time is over.</summary>
    /// <param name="timeout">Longest wait in whole milliseconds, or null to wait without a limit.</param>
    public void Sleep(TimeSpan? timeout = null) => Woken.WaitOne(timeout ?? Timeout.InfiniteTimeSpan);

    /// <summary>Runs the work that was posted until now. Work that is posted meanwhile waits for the next call.</summary>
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
            // The rest still has to run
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
            // The work before may have closed the queue
            if (!Work.TryDequeue(out next))
            {
                return;
            }
        }

        next.Callback(next.State);
    }

    /// <summary>Drops the work that has not begun, and all that is posted later. Wakes the thread, so that it can end.</summary>
    public void Close()
    {
        lock (QueueLock)
        {
            IsClosed = true;
            Work.Clear();
        }

        // Cancel() would run code of others before it returns
        Closing.CancelAsync();
        Wake();
    }
}
