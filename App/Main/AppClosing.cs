using System.Diagnostics.CodeAnalysis;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using ValveResourceFormat.App.Configuration;
using ValveResourceFormat.UI.Base;

namespace ValveResourceFormat.App.Main;

/// <summary>Closes the app and the files of closed tabs. UI thread only, except for <see cref="Stopping"/>.</summary>
[SuppressMessage("Design", "CA1001:Types that own disposable fields should be disposable", Justification = "Lives as long as the process")]
internal sealed class AppClosing(Application app)
{
    private readonly CancellationTokenSource StoppingSource = new();

    /// <summary>Tabs that were closed since the end of the last frame.</summary>
    private readonly List<Tab> ClosedTabs = [];

    /// <summary>Tasks that close the files of closed tabs.</summary>
    private readonly List<Task> ClosingTasks = [];

    /// <summary>Last job of <see cref="PrepareCloseAsync"/>, or null.</summary>
    private Job? Confirming;

    /// <summary>Whether all views agreed in <see cref="Confirming"/>, and all saves have ended.</summary>
    private bool HasConfirmed;

    /// <summary>Whether <see cref="Confirming"/> closes the app when all views agree.</summary>
    private bool ClosesWhenConfirmed;

    /// <summary>Value of <see cref="RestartPath"/> when <see cref="Confirming"/> closes the app.</summary>
    private string? RestartPathWhenConfirmed;

    /// <summary>Whether <see cref="Confirming"/> waits for saves, whose errors show in dialogs.</summary>
    private bool WaitsForSaves;

    /// <summary>Whether <see cref="PrepareCloseAsync"/> runs.</summary>
    private bool IsConfirming => Confirming is { Ended.IsCompleted: false };

    /// <summary>Whether the closing asks the views or the user, who has not answered yet.</summary>
    public bool IsAsking => IsConfirming && !WaitsForSaves;

    /// <summary>Whether the app is about to close, also while the user has not agreed yet.</summary>
    public bool IsClosing => IsClosed || IsConfirming;

    /// <summary>Token that is cancelled when the app closes, for work outside of the UI thread.</summary>
    public CancellationToken Stopping => StoppingSource.Token;

    /// <summary>Whether the windows are hidden for good. The UI thread draws no more frames and ends.</summary>
    public bool IsClosed { get; private set; }

    /// <summary>Executable to start after the UI thread has ended, or null for none.</summary>
    public string? RestartPath { get; private set; }

    /// <summary>Shows the error of a failed save over an open dialog, because the closing app waits for the error.</summary>
    public void ShowSaveError(Exception error)
    {
        ErrorReport.ShowError(app, error, app.ClosingJobs);

        if (IsConfirming)
        {
            app.RestoreWindow();
        }
    }

    /// <summary>Ends the sound and the load of a removed tab, and closes the file after the frame. The last build of the frame can still return a change to the view.</summary>
    public void CloseAfterFrame(Tab tab)
    {
        tab.View?.Stop();
        _ = tab.Loads.CloseAsync();

        foreach (var preview in tab.View?.Previews ?? [])
        {
            _ = preview.Loads.CloseAsync();
        }

        ClosedTabs.Add(tab);
    }

    /// <summary>Begins to close the files of the tabs that were closed in the frame.</summary>
    public void OnFrameEnded()
    {
        ClosingTasks.RemoveAll(static task => task.IsCompleted);

        foreach (var tab in ClosedTabs)
        {
            StartClosing(tab);
        }

        ClosedTabs.Clear();
    }

    private void StartClosing(Tab tab)
    {
        ClosingTasks.Add(tab.CloseAsync());

        if (tab.Context != null)
        {
            // CloseAsync doesn't wait for this, which would keep the closed tab of a package in memory
            ClosingTasks.Add(tab.Context.DisposalCompleted);
        }
    }

    /// <summary>Closes the app for the user, unless the view of a tab refuses.</summary>
    public void RequestClose()
    {
        StartConfirming();
        ClosesWhenConfirmed = true;
    }

    /// <summary>Closes the app as <see cref="RequestClose"/>, and starts an executable. An answer that keeps the app open drops the restart too.</summary>
    /// <param name="exePath">Executable to start after the app has closed.</param>
    public void RequestRestart(string exePath)
    {
        RequestClose();
        RestartPathWhenConfirmed = exePath;
    }

    /// <summary>
    /// Asks the views of all tabs whether the session of the system may end, and saves when all agree.
    /// The background work goes on, because another program can still refuse.
    /// </summary>
    /// <returns>Whether all views agree, or the app closes already. False after an error, which could otherwise lose unsaved changes.</returns>
    public async Task<bool> PrepareSessionEndAsync()
    {
        await StartConfirming().Ended;

        return HasConfirmed || IsClosed;
    }

    /// <summary>Starts <see cref="PrepareCloseAsync"/>, or returns the job that still waits for an answer.</summary>
    private Job StartConfirming()
    {
        if (Confirming is { Ended.IsCompleted: false })
        {
            app.RestoreWindow();
            return Confirming;
        }

        HasConfirmed = false;
        ClosesWhenConfirmed = false;
        RestartPathWhenConfirmed = null;
        WaitsForSaves = false;
        Confirming = app.ClosingJobs.Start("Close app", PrepareCloseAsync);
        return Confirming;
    }

    /// <summary>Asks the views from the first tab to the last, until one refuses. Then saves, and closes the app when <see cref="ClosesWhenConfirmed"/> is set.</summary>
    private async Task PrepareCloseAsync(Job job)
    {
        var content = app.Windows[0].Content;

        // The current job, and error dialogs that take no input from now on
        var earlierJobs = app.ClosingJobs.GetRunningJobs();

        try
        {
            content.BlockContent();

            foreach (var list in app.Pane.AllLists.ToArray())
            {
                foreach (var tab in list.Tabs.ToArray())
                {
                    if (!await list.ConfirmCloseAsync(tab, job))
                    {
                        return;
                    }
                }
            }

            if (ClosesWhenConfirmed && !await ConfirmStopTasksAsync(job))
            {
                return;
            }

            if (ClosesWhenConfirmed)
            {
                StopWork();
            }

            if (app.Platform.GetPlacement(app.Windows[0].PlatformWindow) is { } placement)
            {
                Settings.SetWindowPlacement(placement);
            }

            app.SaveSettings();
            WaitsForSaves = true;
            await WaitForSavesAsync(job, earlierJobs);
            WaitsForSaves = false;

            // The user can close the app during the saves for the end of the session
            if (ClosesWhenConfirmed && !await ConfirmStopTasksAsync(job))
            {
                return;
            }
        }
        finally
        {
            content.UnblockContent();
        }

        HasConfirmed = true;

        if (ClosesWhenConfirmed)
        {
            RestartPath = RestartPathWhenConfirmed;
            Close();
        }
    }

    /// <summary>Asks whether to cancel the running exports. Cancelled ones and tasks without a path stop without a question.</summary>
    /// <returns>Whether the app may close.</returns>
    private async Task<bool> ConfirmStopTasksAsync(Job job)
    {
        var count = app.Tasks.Count(static task => task.Path != null && !task.HasEnded && !task.Job.IsCancelled);

        if (count == 0)
        {
            return true;
        }

        var exports = count == 1 ? "1 export is" : $"{count} exports are";
        var message = $"{exports} still running and will be cancelled.";
        app.RestoreWindow();

        var question = new ConfirmDialog(MessageIcon.Warning, $"Close {AppInfo.Name}", message, "Close", isDestructive: true);
        return await question.Ask(app.Windows[0].Content, job) != null;
    }

    /// <summary>Waits until all saves have ended and the user has closed the errors of the failed ones. Has no time limit.</summary>
    /// <param name="job">Job that waits.</param>
    /// <param name="ignoredJobs">Jobs of <see cref="Application.ClosingJobs"/> to leave out.</param>
    private async Task WaitForSavesAsync(Job job, Job[] ignoredJobs)
    {
        while (true)
        {
            // A failed save starts the job of the error dialog
            var running = app.SavingJobs.GetRunningJobs().Concat(app.ClosingJobs.GetRunningJobs()).Except(ignoredJobs).FirstOrDefault();

            if (running == null)
            {
                return;
            }

            await job.Wait(running.Ended);
        }
    }

    /// <summary>Cancels all jobs but <see cref="Application.SavingJobs"/> and those that load a tab, which would look empty during the last saves.</summary>
    private void StopWork()
    {
        app.Jobs.Cancel();
        app.TaskJobs.Cancel();

        foreach (var tab in app.Pane.AllTabsAndPreviews)
        {
            tab.Jobs.Cancel();
        }

        // The last saves can take long, and files that arrive meanwhile would be lost
        app.Platform.TakeFiles(null);
    }

    /// <summary>Cancels <see cref="Stopping"/>. Call last, because the token aborts a script that called the current method.</summary>
    private void CancelStopping()
    {
        // Cancel() would run registered callbacks before returning.
        // CancelAsync() starts a task that finishes twice when the abort hits the start of the task.
        StoppingSource.CancelAfter(TimeSpan.Zero);
    }

    /// <summary>Stops the background work, and hides the windows for good without asking. The UI thread then closes the tabs and viewers, and ends.</summary>
    public void Close()
    {
        StopWork();

        foreach (var window in app.Windows)
        {
            app.Platform.HideWindow(window.PlatformWindow);
        }

        IsClosed = true;
        CancelStopping();
    }

    /// <summary>Cancels all jobs but the saves, and closes all tabs and viewers. The queue of the UI thread has to run meanwhile.</summary>
    /// <returns>Task that ends when everything is closed, also what was closed earlier.</returns>
    public async Task CloseViewsAsync()
    {
        foreach (var tab in app.Pane.AllTabs)
        {
            CloseAfterFrame(tab);
        }

        // Also closes the tabs of a frame that the closing of the app has interrupted
        OnFrameEnded();

        foreach (var viewer in app.Viewers)
        {
            ClosingTasks.Add(viewer.CloseAsync());
        }

        var saves = app.SavingJobs.GetRunningJobs().Select(static job => job.Ended);
        await Task.WhenAll([app.Jobs.CloseAsync(), app.TaskJobs.CloseAsync(), app.ClosingJobs.CloseAsync(), .. saves, .. ClosingTasks]);

        // Last, because the other work can wait for a texture
        if (app.TextureDecoder != null)
        {
            await app.TextureDecoder.CloseAsync();
        }
    }
}
