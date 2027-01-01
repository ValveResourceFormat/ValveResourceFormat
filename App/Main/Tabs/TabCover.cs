using System.Threading;
using ValveResourceFormat.UI.Base;
using ValveResourceFormat.UI.Controls;
using ValveResourceFormat.UI.Core;

namespace ValveResourceFormat.App.Main;

/// <summary>
/// Blocks the content of a tab while work of a job runs, and shows the progress with "Cancel".
/// "Cancel" and Escape stop only the work, and the job goes on. Dispose after the work has stopped.
/// UI thread only, except for <see cref="Progress"/> and <see cref="Token"/>.
/// </summary>
internal sealed class TabCover : IDisposable
{
    private readonly Tab Tab;
    private readonly CancellationTokenSource Stopping;

    /// <summary>Page with "Cancel", which gets the focus from the content.</summary>
    private readonly Page Page = new();

    private BuildDelay Delay;

    public WorkProgress Progress { get; }

    /// <summary>Token that tells the work to stop, also after a cancel of the job.</summary>
    public CancellationToken Token { get; }

    /// <summary>Whether the progress shows, and not only blocks the content.</summary>
    public bool IsShown { get; private set; }

    /// <summary>Whether the user or the job has cancelled the work.</summary>
    public bool IsCancelled => Token.IsCancellationRequested;

    /// <param name="tab">Tab to block.</param>
    /// <param name="title">Description of the work, such as "Searching file contents…".</param>
    /// <param name="job">Job that runs the work.</param>
    public TabCover(Tab tab, string title, Job job)
    {
        Tab = tab;
        Progress = new WorkProgress(title);
        Stopping = CancellationTokenSource.CreateLinkedTokenSource(job.Token);
        Token = Stopping.Token;
        tab.Cover = this;
    }

    /// <summary>Builds the progress above the content, after the usual delay.</summary>
    public void Build(Ui ui)
    {
        // Outside of the page, so that the key works before the button shows
        if (ui.Shortcut(new(Key.Escape)))
        {
            Cancel();
        }

        ui.NextIsMain();

        using (ui.Page(Page))
        {
            IsShown = Delay.HasPassed(ui);

            if (!IsShown)
            {
                return;
            }

            Progress.Update(ui);

            using (ui.Cover("Progress"))
            {
                ui.TaskStatus(Progress.Heading, path: null, Progress.Part, Progress.Step);
                BuildCancelButton(ui);
            }
        }
    }

    private void BuildCancelButton(Ui ui)
    {
        var text = IsCancelled ? "Cancelling…" : "Cancel";

        using (ui.Row())
        using (ui.Disable(IsCancelled))
        {
            ui.Space();
            ui.NextIsMain();

            if (ui.Button(text))
            {
                Cancel();
            }
        }
    }

    // Cancel() would run registered callbacks before returning
    private void Cancel() => Stopping.CancelAsync();

    public void Dispose()
    {
        Page.LeaveFocus();
        Tab.Cover = null;
        Stopping.Dispose();
    }
}
