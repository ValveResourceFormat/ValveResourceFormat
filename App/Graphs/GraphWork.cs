using System.Threading.Tasks;
using ValveResourceFormat.App.Main;
using ValveResourceFormat.UI.Base;

namespace ValveResourceFormat.App.Graphs;

/// <summary>
/// Long work on one graph, which goes on in a copy while the user works with the graph. New work cancels the older one,
/// whose result is dropped. UI thread only.
/// </summary>
/// <param name="tab">Tab that owns the view.</param>
/// <param name="viewer">Viewer with the graph.</param>
internal sealed class GraphWork(Tab tab, GLGraphViewer viewer)
{
    /// <summary>Job of the work that started last, or null before the first one and after <see cref="Cancel"/>.</summary>
    private Job? Newest;

    /// <summary>Whether <see cref="Newest"/> belongs to <see cref="StartReducing"/>.</summary>
    private bool IsReduction;

    public bool IsRunning => Newest is { Ended.IsCompleted: false };

    /// <summary>Whether the task "Reduce Graph Complexity" runs.</summary>
    public bool IsReducing => IsReduction && IsRunning;

    /// <summary>Job of the layout that started last, or null for other work.</summary>
    public Job? Layout => IsReduction ? null : Newest;

    /// <summary>Whether a part of the graph was laid out alone since the last whole layout. Hidden nodes can overlap that part.</summary>
    public bool NeedsWholeLayout { get; private set; }

    /// <summary>Lays out the visible nodes, and then glides to them.</summary>
    /// <param name="isWhole">Whether all nodes are visible.</param>
    public void StartLayout(bool isWhole)
    {
        if (!isWhole)
        {
            NeedsWholeLayout = true;
        }

        IsReduction = false;
        tab.Jobs.Restart(ref Newest, "Layout", job => LayoutAsync(job, isWhole));
    }

    private async Task LayoutAsync(Job job, bool isWhole)
    {
        try
        {
            var copy = await job.Wait(viewer.CopyForLayoutAsync());
            await job.RunLong(() => copy.LayoutNodesPacked(job.Token));
            await job.Wait(viewer.TakeLayoutAsync(copy, showsAll: true));
        }
        catch (OperationCanceledException) when (viewer.Error != null)
        {
            // The tab shows the error of the viewer
            return;
        }

        if (isWhole)
        {
            NeedsWholeLayout = false;
        }
    }

    /// <summary>Starts the task that improves the places of the visible nodes without a limit of the time.</summary>
    public void StartReducing()
    {
        Newest?.Cancel();
        IsReduction = true;
        Newest = tab.App.StartTask("Reduce Graph Complexity", path: null, tab.Context, (_, job) => ReduceAsync(job)).Job;
    }

    private async Task ReduceAsync(Job job)
    {
        try
        {
            var copy = await job.Wait(viewer.CopyForLayoutAsync());

            try
            {
                await job.RunLong(() => copy.ReduceVisualComplexity(job.Token));
            }
            catch (OperationCanceledException) when (Newest == job)
            {
                // Cancelled by the user, who keeps the places reached so far
                await viewer.TakeLayoutAsync(copy, showsAll: false);
                throw;
            }

            await job.Wait(viewer.TakeLayoutAsync(copy, showsAll: false));
        }
        catch (OperationCanceledException) when (viewer.Error != null)
        {
            // The tab shows the error of the viewer
            job.Cancel();
            throw;
        }
    }

    /// <summary>Cancels the work and drops the result. The task "Reduce Graph Complexity" would go on without the tab.</summary>
    public void Cancel()
    {
        Newest?.Cancel();
        Newest = null;
    }
}
