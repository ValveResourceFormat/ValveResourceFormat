using System.Diagnostics;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace ValveResourceFormat.UI.Base;

/// <summary>
/// Starts all background work of a part of the app, such as a tab.
/// Closing the owner drops all jobs, and failed jobs are logged. UI thread only.
/// </summary>
/// <param name="timeProvider">Clock for <see cref="Job.Delay"/>, or null for the system clock.</param>
public sealed class JobOwner(TimeProvider? timeProvider = null)
{
    /// <summary>Jobs that have not ended yet.</summary>
    private readonly List<Job> Jobs = [];

    private bool IsClosed;

    /// <summary>Whether all jobs have ended.</summary>
    internal bool IsIdle => Jobs.Count == 0;

    /// <summary>Starts a job, unless the owner is closed. The method begins on the UI thread after the current code.</summary>
    /// <param name="title">Description of the work, such as "Verifying package".</param>
    /// <param name="work">Method that awaits everything through the job.</param>
    public Job Start(string title, Func<Job, Task> work)
    {
        Debug.Assert(SynchronizationContext.Current is ThreadQueue, "The awaits of a job return to the thread that starts it");

        var job = new Job(title, timeProvider ?? TimeProvider.System);

        Jobs.Add(job);
        job.Ended = RunAsync(job, work);

        if (IsClosed)
        {
            job.Drop();
        }

        return job;
    }

    /// <summary>Starts a job in place of an older one, which is dropped unless it has ended.</summary>
    /// <param name="job">Field with the older job or null, set to the new job.</param>
    /// <param name="title">Description of the work, such as "Filter".</param>
    /// <param name="work">Method that awaits everything through the job.</param>
    public void Restart(ref Job? job, string title, Func<Job, Task> work)
    {
        job?.Drop();
        job = Start(title, work);
    }

    /// <summary>Drops all jobs, and starts none from now on.</summary>
    /// <returns>Task that ends when all jobs have ended. A job of the same owner must not await the task.</returns>
    public Task CloseAsync()
    {
        IsClosed = true;

        foreach (var job in Jobs)
        {
            job.Drop();
        }

        return Task.WhenAll(Jobs.Select(static job => job.Ended));
    }

    private async Task RunAsync(Job job, Func<Job, Task> work)
    {
        try
        {
            // Don't change state in the middle of a build that starts the job
            await Task.Yield();

            job.ThrowIfStopped();
            await work(job);
        }
        catch (OperationCanceledException) when (job.IsCancelled)
        {
            // The job was cancelled, which is no error
        }
        catch (Exception e)
        {
            job.LogError(e);
        }

        Jobs.Remove(job);
    }
}
