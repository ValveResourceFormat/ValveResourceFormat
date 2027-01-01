using System.IO;
using System.Runtime.Versioning;
using System.Threading.Tasks;
using Sigstore;
using ValveResourceFormat.App.Configuration;
using ValveResourceFormat.App.Main;
using ValveResourceFormat.UI.Base;

namespace ValveResourceFormat.App.Shell;

/// <summary>Jobs that download and install an update, and finish the last one. UI thread only.</summary>
internal static class UpdateJobs
{
    private const string DownloadedTitle = "Update downloaded";

    /// <summary>Verifier of all updates, which keeps the trust root of Sigstore in memory. Allows only one verification at a time.</summary>
    private static readonly Lazy<SigstoreVerifier> Verifier = new(static () => new SigstoreVerifier());

    /// <summary>Starts a task that downloads and installs an offered build. The user can cancel only the download.</summary>
    /// <param name="app">App that lists the task.</param>
    /// <param name="offer">Offer that can be installed. A later check doesn't change it.</param>
    public static void StartDownload(Application app, UpdateOffer offer)
    {
        var exePath = Environment.ProcessPath!;

        if (!Settings.SkipOutsideChange($"download {offer.Download?.Url} and install it over {exePath}"))
        {
            app.StartTask($"Downloading {offer.Build!.Text}", path: null, context: null, (task, job) => UpdateAsync(app, offer, exePath, task, job));
        }
    }

    private static async Task UpdateAsync(Application app, UpdateOffer offer, string exePath, AppTask task, Job job)
    {
        // Only a download that can be verified is ever offered, there is no unverified fallback
        var download = offer.Download ?? throw new InvalidOperationException("The update does not provide a verifiable download.");
        UpdateChecker.State = UpdateChecker.State with { IsInstalling = true };

        try
        {
            var update = await DownloadAsync(app, offer.Build!, download, task.Progress, job);

            task.CanCancel = false;
            task.Progress.Report("Installing…");
            var result = await InstallAsync(app, exePath, update, task);
            ShowResult(app, update, result, task);
        }
        finally
        {
            UpdateChecker.State = UpdateChecker.State with { IsInstalling = false };
        }
    }

    private static Task<DownloadedUpdate> DownloadAsync(Application app, UpdateBuild build, UpdateDownload download, WorkProgress progress, Job job)
    {
        var client = UpdateServer.DownloadClient;
        var provenance = new BuildProvenance(client, Verifier.Value);
        var installer = new UpdateInstaller(client, provenance.VerifyAsync, FindLatestOfferAsync, Path.GetTempPath());

        // The installer asks from another thread
        Task<UpdateOffer?> FindLatestOfferAsync() => app.UiQueue.Run(() => UpdateChecker.FindLatestOfferAsync(job)).Unwrap();

        return job.RunLong(() => installer.DownloadAsync(build, download, progress, progress.SetTotal, progress, job.Token));
    }

    /// <summary>Installs the update in a saving job, which nothing cancels. The app closes only after the end.</summary>
    private static async Task<InstallResult> InstallAsync(Application app, string exePath, DownloadedUpdate update, AppTask task)
    {
        Task<InstallResult>? installation = null;

        await app.SavingJobs.Start("Install update", async job =>
        {
            installation = job.RunLong(() => UpdateInstaller.Install(exePath, update));
            await Task.WhenAny(installation);

            // The entry with the error goes away with the app, and a failed save shows a dialog before
            if (task.Job.IsCancelled)
            {
                await installation;
            }
        }).Ended;

        return await installation!;
    }

    private static void ShowResult(Application app, DownloadedUpdate update, InstallResult result, AppTask task)
    {
        switch (result)
        {
            case InstallResult.Installed:
                UpdateChecker.State = UpdateChecker.State with { IsInstalled = true };
                task.Result = $"{AppInfo.Name} {update.Build.Text} has been installed";
                StartDialog("Ask to restart", job => AskToRestartAsync(app, update.Build, job));
                break;
            case InstallResult.Declined:
                task.Result = "The update was not installed";
                break;
            case InstallResult.NotReplaceable:
                task.Result = DownloadedTitle;
                StartDialog("Show downloaded update", job => ShowDownloadedAsync(app, update, job));
                break;
        }

        void StartDialog(string title, Func<Job, Task> show)
        {
            if (!task.Job.IsCancelled)
            {
                // In a job of the app, because the entry would not end before the answer
                app.Jobs.Start(title, show);
            }
        }
    }

    private static async Task ShowDownloadedAsync(Application app, DownloadedUpdate update, Job job)
    {
        var text = $"The update was downloaded and verified, but this build cannot replace itself.{Environment.NewLine}{Environment.NewLine}{update.Path}";
        await new MessageDialog(MessageIcon.Info, DownloadedTitle, text).Ask(app.Windows[0].Content, job);
    }

    private static async Task AskToRestartAsync(Application app, UpdateBuild build, Job job)
    {
        if (await new UpdateInstalledDialog(app, build).Ask(app.Windows[0].Content, job) != null)
        {
            app.Closing.RequestRestart(Environment.ProcessPath!);
        }
    }

    /// <summary>Deletes the files that an update has left beside the executable, once the window shows. Until then, the user can put the old build back.</summary>
    public static void StartCleanup(Application app) => app.Jobs.Start("Clean up after an update", async job =>
    {
        await job.Wait(app.FirstFrame);

        try
        {
            var exePath = Environment.ProcessPath!;

            if (!await job.Run(() => ExecutableSwap.HasLeftovers(exePath)) || Settings.SkipOutsideChange($"delete the files an update left beside {exePath}"))
            {
                return;
            }

            await ExecutableSwap.DeleteLeftoversAsync(exePath, job);
        }
        catch (Exception e) when (!job.IsCancelled)
        {
            Log.Error(nameof(UpdateJobs), $"Failed to clean up after an update: {e.Message}");
        }
    });

    /// <summary>Writes the uninstall entry of the installed copy again after the first frame, because an update changes the version.</summary>
    [SupportedOSPlatform("windows10.0.19041")]
    public static void StartEntryRefresh(Application app) => app.Jobs.Start("Refresh the uninstall entry", async job =>
    {
        await job.Wait(app.FirstFrame);

        try
        {
            await job.Run(AppInstaller.RefreshUninstallEntry);
        }
        catch (Exception e) when (!job.IsCancelled)
        {
            Log.Error(nameof(UpdateJobs), $"Failed to write the uninstall entry: {e.Message}");
        }
    });
}
