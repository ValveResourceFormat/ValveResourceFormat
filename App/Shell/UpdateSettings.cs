using ValveResourceFormat.App.Configuration;
using ValveResourceFormat.App.Files;
using ValveResourceFormat.App.Main;
using ValveResourceFormat.UI.Controls;
using ValveResourceFormat.UI.Core;
using ValveResourceFormat.UI.Drawing;

namespace ValveResourceFormat.App.Shell;

/// <summary>Section of the settings with the version of the app, and the updates.</summary>
internal sealed class UpdateSettings(Tab tab)
{
    private const string NewVersionName = "New version";

    /// <summary>Names in the order of <see cref="UpdateChannel"/>.</summary>
    private static readonly string[] ChannelNames = Enum.GetNames<UpdateChannel>();

    private readonly CopyButton CopyVersion = new(tab.App, tab.Jobs, "Copy version", 'V', static () => ErrorReport.DescribeSystem(AppInfo.DisplayVersion));

    private bool HasChecked;

    /// <summary>Asks for updates once for each opened tab. The check goes on when the tab closes.</summary>
    public void Check()
    {
        if (!HasChecked)
        {
            HasChecked = true;
            UpdateChecker.Check(asksAgain: true);
        }
    }

    public void Build(Ui ui)
    {
        using (ui.SettingRow("Current version", SettingKind.Text))
        {
            ui.Label(AppInfo.DisplayVersion);
        }

        BuildNewVersion(ui);

        using (ui.SettingRow("Update channel", SettingKind.Buttons))
        {
            BuildChannel(ui);
        }

        ui.SettingCheckbox("Automatically check for updates daily", Settings.ChecksForUpdates);

        using (ui.SettingBlock())
        using (ui.Row(wraps: true, hasSpacing: true))
        {
            if (ui.Button(UpdateChecker.State.ReleaseNotesText))
            {
                Links.OpenUrl(tab.App, UpdateChecker.State.ReleaseNotesUrl ?? Links.ReleaseNotesUrl);
            }

            CopyVersion.Build(ui);
            BuildInstall(ui);
        }
    }

    /// <summary>Builds the row of the latest build. Shows a button to install or restart, or else a text.</summary>
    private void BuildNewVersion(Ui ui)
    {
        var state = UpdateChecker.State;

        if (UpdateChecker.Status == UpdateStatus.LocalBuild)
        {
            BuildText(ui, ":)");
        }
        else if (state.IsInstalled)
        {
            BuildRestart(ui);
        }
        else if (state.ErrorText is { } error)
        {
            BuildText(ui, error);
        }
        else if (UpdateChecker.Offer is not { } offer)
        {
            var text = UpdateChecker.IsChecking ? "Checking for updates…" : "Not available";
            BuildText(ui, text);
        }
        else if (offer.CanInstall)
        {
            BuildDownload(ui, offer);
        }
        else
        {
            BuildText(ui, offer.ButtonText);
        }
    }

    private static void BuildText(Ui ui, string text)
    {
        using (ui.SettingRow(NewVersionName, SettingKind.Text))
        {
            ui.Label(text, wraps: true, alignment: Alignment.End);
        }
    }

    private void BuildRestart(Ui ui)
    {
        using (ui.SettingRow(NewVersionName, SettingKind.Buttons))
        {
            if (ui.Button("Restart to update", accent: ButtonAccent.Soft))
            {
                tab.App.Closing.RequestRestart(Environment.ProcessPath!);
            }
        }
    }

    private void BuildDownload(Ui ui, UpdateOffer offer)
    {
        using (ui.SettingRow(NewVersionName, SettingKind.Buttons))
        using (ui.Disable(UpdateChecker.IsChecking || UpdateChecker.State.IsInstalling))
        {
            if (ui.Button(offer.ButtonText, accent: ButtonAccent.Soft))
            {
                UpdateJobs.StartDownload(tab.App, offer);
            }
        }
    }

    private static void BuildChannel(Ui ui)
    {
        // Another channel would not change an update that is on the way
        var state = UpdateChecker.State;

        using (ui.Disable(state.IsInstalling || state.IsInstalled))
        {
            var channel = (int)Settings.UpdateChannel.Value;

            if (ui.Switcher("", ref channel, ChannelNames))
            {
                Settings.UpdateChannel.Set((UpdateChannel)channel);

                // Sends a request only when the last one has failed
                UpdateChecker.Check();
            }
        }
    }

    private void BuildInstall(Ui ui)
    {
        if (tab.App.Installation is not { } installation)
        {
            return;
        }

        using (ui.Disable(installation.IsInstalling))
        {
            if (ui.Button(installation.ButtonText))
            {
                installation.Start();
            }
        }
    }
}
