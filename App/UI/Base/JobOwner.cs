using System.Diagnostics;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace Source2Viewer.UI.Base;

/// <summary>
/// The one way to start background work. Whatever the work belongs to, such as a tab, has an owner,
/// which drops its jobs when it closes and logs their errors. Belongs to the UI thread.
/// </summary>
/// <param name="timeProvider">Clock for <see cref="Job.Delay"/>, or null for that of the system.</param>
public sealed class JobOwner(TimeProvider? timeProvider = null)
{
    /// <summary>Jobs that have not ended yet.</summary>
    private readonly List<Job> Jobs = [];

    private bool IsClosed;

    /// <summary>
    /// Starts a job. Its method begins on the UI thread after the code that runs there now, or never when the owner is closed.
    /// </summary>
    /// <param name="title">What the job does, such as "Verifying package".</param>
    /// <param name="work">Method of the job, which awaits everything through it.</param>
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
    /// <param name="job">Field with the older job, or null. It gets the new one.</param>
    /// <param name="title">What the job does, such as "Filter".</param>
    /// <param name="work">Method of the job, which awaits everything through it.</param>
    public void Restart(ref Job? job, string title, Func<Job, Task> work)
    {
        job?.Drop();
        job = Start(title, work);
    }

    /// <summary>Drops all jobs, and starts none from now on.</summary>
    /// <returns>Task that ends when all jobs have ended. No job of this owner may await it.</returns>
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
            // A build that starts a job must not see changes of it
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
