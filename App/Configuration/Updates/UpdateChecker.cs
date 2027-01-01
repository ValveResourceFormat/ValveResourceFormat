//#define TEST_NON_LOCAL_BUILD // Pretend to have been built on a CI as a dev version

using System.Globalization;
using System.Runtime.ExceptionServices;
using System.Threading.Tasks;
using ValveResourceFormat.UI.Base;

namespace ValveResourceFormat.App.Configuration;

/// <summary>Checks for updates, and compares the found builds with the running one. UI thread only, unless a member says otherwise.</summary>
internal static class UpdateChecker
{
    /// <param name="Recorded">Settings with the recorded builds.</param>
    /// <param name="NewerBuild">Result of <see cref="UpdateBuild.FindNewer"/>.</param>
    private sealed record Comparison(AppUpdateState Recorded, UpdateBuild? NewerBuild);

    private const string JobTitle = "Check for updates";

    private static readonly TimeSpan CheckInterval = TimeSpan.FromDays(1);
    private static readonly TimeSpan FailedCheckRetryDelay = TimeSpan.FromMinutes(30);

    /// <summary>Queue of the UI thread, or null until <see cref="Start"/>.</summary>
    private static ThreadQueue? UiQueue;

    /// <summary>Owner of the jobs, or null until <see cref="Start"/>.</summary>
    private static JobOwner? Jobs;

    /// <summary>Callback that writes changed settings, or null until <see cref="Start"/>.</summary>
    private static Action? SaveSettings;

    /// <summary>Job of the newest request, or null before the first one.</summary>
    private static Job? CheckJob;

    /// <summary>Whether a call of <see cref="Check"/> with <c>asksAgain</c> has used the newest request.</summary>
    private static bool IsAskedAgain;

    private static bool HasCheckedAfterError;

    /// <summary>Last result of <see cref="NewerBuild"/>, because each frame asks for it.</summary>
    private static Comparison? LastComparison;

    /// <summary>Results of the checks since the start, and the progress of an update. Set only on the UI thread, read on any thread.</summary>
    public static UpdateState State { get; set; } = new();

    /// <summary>Whether a request waits for the answer.</summary>
    public static bool IsChecking => CheckJob != null && !CheckJob.Ended.IsCompleted;

    /// <summary>Whether an error was shown since the user has looked at the updates.</summary>
    public static bool HasNewError { get; set; }

    /// <summary>Offer of the selected channel, or null before the first answer. Any thread.</summary>
    public static UpdateOffer? Offer => Settings.Config.Update.Channel == UpdateChannel.Stable ? State.StableOffer : State.DevOffer;

    /// <summary>Whether the selected channel has a newer build, by the last successful check. Any thread.</summary>
    public static bool IsUpdateAvailable => NewerBuild?.Channel == Settings.Config.Update.Channel;

    /// <summary>Recorded build that is newer than the running one, or null. The selected channel goes first. Any thread.</summary>
    public static UpdateBuild? NewerBuild
    {
        get
        {
            if (IsLocalBuild)
            {
                return null;
            }

            var recorded = Settings.Config.Update;
            var comparison = LastComparison;

            if (comparison?.Recorded != recorded)
            {
                comparison = new Comparison(recorded, UpdateBuild.FindNewer(recorded, AppInfo.Version));
                LastComparison = comparison;
            }

            return comparison.NewerBuild;
        }
    }

    /// <summary>Comparison of the running build with the last successful check. Any thread.</summary>
    public static UpdateStatus Status
    {
        get
        {
            if (IsLocalBuild)
            {
                return UpdateStatus.LocalBuild;
            }

            if (NewerBuild is { } build)
            {
                return build.Channel == UpdateChannel.Stable ? UpdateStatus.NewerStable : UpdateStatus.NewerDev;
            }

            // A release may have come out since the recorded check
            return State.StableOffer != null ? UpdateStatus.UpToDate : UpdateStatus.Unknown;
        }
    }

    /// <summary>Whether the CI has not made this build, or makes no updates for the system. Such a build never sends a request.</summary>
    private static bool IsLocalBuild =>
#if TEST_NON_LOCAL_BUILD
        false;
#else
        // TODO: Check for updates on Linux once the app is packaged there
        AppInfo.Version.Build == 0 || OperatingSystem.IsLinux();
#endif

    /// <summary>Runs the automatic check when that is enabled and due. Other checks can run from now on. Call once after <see cref="Settings.Load"/>.</summary>
    /// <param name="uiQueue">Queue of the UI thread.</param>
    /// <param name="jobs">Owner of the jobs, which lives as long as the app.</param>
    /// <param name="saveSettings">Callback that writes changed settings.</param>
    public static void Start(ThreadQueue uiQueue, JobOwner jobs, Action saveSettings)
    {
        UiQueue = uiQueue;
        Jobs = jobs;
        SaveSettings = saveSettings;

        if (Settings.Config.Update.CheckAutomatically && !IsUpdateAvailable && IsCheckDue())
        {
            jobs.Start(JobTitle, CheckAtStartAsync);
        }
    }

    /// <summary>Whether the time of the next automatic check has come. An empty or damaged time counts as now.</summary>
    private static bool IsCheckDue()
    {
        var hasTime = DateTime.TryParseExact(Settings.Config.Update.NextCheck, "s", CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var nextCheck);
        return !hasTime || DateTime.UtcNow >= nextCheck;
    }

    private static async Task CheckAtStartAsync(Job job)
    {
        var now = DateTime.UtcNow;
        Check();
        await WaitForCheckAsync(job);

        var nextCheck = now + (State.Error == null ? CheckInterval : FailedCheckRetryDelay);
        var text = nextCheck.ToString("s", CultureInfo.InvariantCulture);

        Settings.Change(config => config with { Update = config.Update with { NextCheck = text } });
        SaveSettings!();
    }

    private static async Task WaitForCheckAsync(Job job)
    {
        // Another request can replace the running one
        while (IsChecking)
        {
            await job.Wait(CheckJob!.Ended);
        }
    }

    /// <summary>Asks for the latest builds again, and waits for the answer.</summary>
    /// <returns>Offer of the selected channel.</returns>
    /// <exception cref="Exception">The error of the request.</exception>
    public static async Task<UpdateOffer?> FindLatestOfferAsync(Job job)
    {
        Check(asksAgain: true);
        await WaitForCheckAsync(job);

        if (State.Error != null)
        {
            // Keeps the call stack of the request
            ExceptionDispatchInfo.Throw(State.Error);
        }

        return Offer;
    }

    /// <summary>
    /// Checks for updates in the background, and shows the result in <see cref="State"/>.
    /// An earlier answer of this run counts, unless <paramref name="asksAgain"/> is set. Does nothing once an update is installed.
    /// </summary>
    /// <param name="asksAgain">Whether the user wants to know the latest builds.</param>
    public static void Check(bool asksAgain = false)
    {
        if (IsLocalBuild || State.InstalledText != null)
        {
            return;
        }

        // A running request is as good as a new one, unless the user asks once more because it hangs
        if (IsChecking && !(asksAgain && IsAskedAgain))
        {
            IsAskedAgain |= asksAgain;
            return;
        }

        var hasAnswer = State.StableOffer != null && State.Error == null;

        if (hasAnswer && !asksAgain)
        {
            return;
        }

        IsAskedAgain = asksAgain;
        State = State with { Error = null, ErrorText = null };
        Jobs!.Restart(ref CheckJob, JobTitle, RequestAsync);
    }

    /// <summary>Sets <see cref="HasNewError"/>. The first error also starts a check when automatic ones are enabled. Any thread.</summary>
    public static void OnErrorShown() => UiQueue?.Post(TakeError);

    private static void TakeError()
    {
        HasNewError = true;

        if (!HasCheckedAfterError && Settings.Config.Update.CheckAutomatically)
        {
            HasCheckedAfterError = true;
            Check();
        }
    }

    /// <summary>Sends a request, and applies the answer. An error is only logged and shown in <see cref="State"/>.</summary>
    private static async Task RequestAsync(Job job)
    {
        UpdateManifest? manifest;

        try
        {
            manifest = await job.Run(() => UpdateServer.GetManifestAsync(job.Token));
        }
        catch (Exception e) when (!job.IsCancelled)
        {
            var text = $"Failed to check for updates: {e.Message}";
            Log.Error(nameof(UpdateChecker), text);
            State = State with { Error = e, ErrorText = text };
            return;
        }

        if (manifest != null)
        {
            Apply(manifest);
            SaveSettings!();
        }
    }

    /// <summary>Shows the builds of an answer in <see cref="State"/>, and records them in the settings.</summary>
    internal static void Apply(UpdateManifest manifest)
    {
        State = State with
        {
            StableOffer = UpdateOffer.Create(manifest, UpdateChannel.Stable, AppInfo.Version, AppInfo.BuildChannel),
            DevOffer = UpdateOffer.Create(manifest, UpdateChannel.Dev, AppInfo.Version, AppInfo.BuildChannel),
        };

        var stable = manifest.Stable;

        if (!string.IsNullOrEmpty(stable?.ReleaseNotesUrl))
        {
            State = State with { ReleaseNotesUrl = stable.ReleaseNotesUrl, ReleaseNotesText = $"View release notes for {stable.Version}" };
        }

        // The next start knows of the builds without a request
        Settings.Change(config => config with { Update = Record(config.Update, manifest) });
    }

    /// <summary>Records the latest builds. A channel that is missing in the answer keeps the old one.</summary>
    private static AppUpdateState Record(AppUpdateState recorded, UpdateManifest manifest)
    {
        if (!string.IsNullOrEmpty(manifest.Stable?.Version))
        {
            recorded = recorded with { LatestStableVersion = manifest.Stable.Version };
        }

        if (manifest.Dev is { BuildNumber: > 0 })
        {
            recorded = recorded with { LatestDevBuild = manifest.Dev.BuildNumber };
        }

        return recorded;
    }
}
