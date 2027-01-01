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
    /// <summary>Verifier of all updates, which keeps the trust root of Sigstore in memory. Allows only one verification at a time.</summary>
    private static readonly Lazy<SigstoreVerifier> Verifier = new(static () => new SigstoreVerifier());

    /// <summary>Downloads and installs an offered build. Closing the tab cancels the download, but not the installation after it.</summary>
    /// <param name="tab">Tab "About", which the progress covers.</param>
    /// <param name="offer">Offer to install. A later check doesn't change it.</param>
    public static void StartDownload(Tab tab, UpdateOffer offer) => tab.Jobs.Start("Download update", job => DownloadAsync(tab, offer, job));

    private static async Task DownloadAsync(Tab tab, UpdateOffer offer, Job job)
    {
        var app = tab.App;
        var exePath = Environment.ProcessPath ?? throw new InvalidOperationException("Could not determine the path of the running executable.");

        // Only a download that can be verified is ever offered, there is no unverified fallback
        if (offer is not { Build: { } build, Download: { } download })
        {
            throw new InvalidOperationException("The update does not provide a verifiable download.");
        }

        if (Settings.SkipOutsideChange($"download {download.Url} and install it over {exePath}"))
        {
            return;
        }

        DownloadedUpdate? update = null;
        UpdateChecker.State = UpdateChecker.State with { IsInstalling = true };

        try
        {
            update = await DownloadBehindCoverAsync(tab, build, download, job);
        }
        finally
        {
            if (update == null)
            {
                UpdateChecker.State = UpdateChecker.State with { IsInstalling = false };
            }
        }

        if (update != null)
        {
            // Nothing cancels a saving job, and the app closes only after the end
            app.SavingJobs.Start("Install update", install => InstallAsync(app, exePath, update, install));
        }
    }

    /// <summary>Downloads the update while the progress covers the tab.</summary>
    /// <returns>Verified update, or null after a cancel.</returns>
    private static async Task<DownloadedUpdate?> DownloadBehindCoverAsync(Tab tab, UpdateBuild build, UpdateDownload download, Job job)
    {
        var client = UpdateServer.DownloadClient;
        var provenance = new BuildProvenance(client, Verifier.Value);
        var installer = new UpdateInstaller(client, provenance.VerifyAsync, FindLatestOfferAsync, Path.GetTempPath());

        // The installer asks from another thread
        Task<UpdateOffer?> FindLatestOfferAsync() => tab.App.UiQueue.Run(() => UpdateChecker.FindLatestOfferAsync(job)).Unwrap();

        using var cover = new TabCover(tab, $"Downloading {build.Text}", job);
        var progress = cover.Progress;

        try
        {
            var update = await job.RunLong(() => installer.DownloadAsync(build, download, progress, progress.SetTotal, progress, cover.Token));

            if (!cover.IsCancelled)
            {
                return update;
            }

            // Cancelled after the end of the work
            await job.Run(update.Dispose);
        }
        catch (OperationCanceledException) when (cover.IsCancelled)
        {
            // The user has cancelled the download, which is no error
        }
        catch (Exception e) when (cover.IsCancelled)
        {
            // The verifier reports a cancel as a failure
            Log.Error(nameof(UpdateJobs), $"Failed after the download was cancelled: {e}");
        }

        return null;
    }

    private static async Task InstallAsync(Application app, string exePath, DownloadedUpdate update, Job job)
    {
        InstallResult result;

        try
        {
            result = await job.RunLong(() => UpdateInstaller.Install(exePath, update));

            if (result == InstallResult.Installed)
            {
                UpdateChecker.State = UpdateChecker.State with { InstalledText = $"{update.Build.Text} (installed)" };
            }
        }
        finally
        {
            UpdateChecker.State = UpdateChecker.State with { IsInstalling = false };
        }

        if (app.Closing.IsClosing)
        {
            return;
        }

        // In a job of the app, because the closing app would wait for this one and the answer
        if (result == InstallResult.NotReplaceable)
        {
            app.Jobs.Start("Show downloaded update", dialog => ShowDownloadedAsync(app, update, dialog));
        }
        else if (result == InstallResult.Installed)
        {
            app.Jobs.Start("Ask to restart", dialog => AskToRestartAsync(app, update.Build, dialog));
        }
    }

    private static async Task ShowDownloadedAsync(Application app, DownloadedUpdate update, Job job)
    {
        var text = $"The update was downloaded and verified, but this build cannot replace itself.{Environment.NewLine}{Environment.NewLine}{update.Path}";
        await new MessageDialog(MessageIcon.Info, "Update downloaded", text).Ask(app.Windows[0].Content, job);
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
