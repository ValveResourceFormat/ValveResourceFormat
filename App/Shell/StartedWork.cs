using System.Linq;
using ValveResourceFormat.App.Main;
using ValveResourceFormat.UI.Base;
using ValveResourceFormat.UI.Core;

namespace ValveResourceFormat.App.Shell;

/// <summary>Jobs that an action of automation starts. Create it right before the action. UI thread only.</summary>
internal sealed class StartedWork
{
    private readonly Application App;
    private readonly Tab Tab;

    // State before the action
    private readonly List<Job> Running;
    private readonly Dialog? Dialog;
    private readonly TabCover? Cover;

    private List<Job> Started = [];

    /// <param name="app">App with the jobs.</param>
    /// <param name="tab">Tab that the action can cover.</param>
    public StartedWork(Application app, Tab tab)
    {
        App = app;
        Tab = tab;
        Running = GetRunningJobs();
        Dialog = TopDialog;
        Cover = tab.Cover;
    }

    private Dialog? TopDialog => App.Windows[0].Content.TopDialog;

    /// <summary>Whether all jobs have ended, or wait for the next action because one asks or shows "Cancel".</summary>
    public bool HasEnded
    {
        get
        {
            var showsNewCover = Tab.Cover is { IsShown: true } && Tab.Cover != Cover;

            // Work can also close the earlier dialog and go on
            var showsNewDialog = TopDialog is { } dialog && dialog != Dialog;

            return showsNewCover || showsNewDialog || Started.TrueForAll(static job => job.Ended.IsCompleted || job.IsAsking);
        }
    }

    /// <summary>Error of the first job that has failed, or null.</summary>
    public Exception? Error => Started.Find(static job => job.Error != null)?.Error;

    /// <summary>Finds the jobs that were started. Call right after the action.</summary>
    public void Collect() => Started = [.. GetRunningJobs().Except(Running)];

    /// <summary>Lists the running jobs of the app, all tabs, their quick previews and the open dialog.</summary>
    private List<Job> GetRunningJobs()
    {
        List<Job> jobs = [.. App.Jobs.GetRunningJobs()];

        foreach (var tab in App.Pane.AllTabsAndPreviews)
        {
            jobs.AddRange(tab.Jobs.GetRunningJobs());
            jobs.AddRange(tab.Loads.GetRunningJobs());
        }

        if (TopDialog?.Jobs is { } jobsOfDialog)
        {
            jobs.AddRange(jobsOfDialog.GetRunningJobs());
        }

        return jobs;
    }
}
