using System.IO;
using System.Threading.Tasks;
using ValveResourceFormat.App.Configuration;
using ValveResourceFormat.App.Files;
using ValveResourceFormat.App.Main;
using ValveResourceFormat.UI.Base;
using ValveResourceFormat.UI.Controls;
using ValveResourceFormat.UI.Core;
using ValveResourceFormat.UI.Text;

namespace ValveResourceFormat.App.Shell;

/// <summary>Page about the app and its version, with links and the licenses.</summary>
internal sealed class AboutView(Tab tab) : View(tab)
{
    /// <summary>Largest width of the page, in pixels at 100% scale. Keeps the logo and the buttons close to the texts in a wide window.</summary>
    private const int PageWidth = 700;

    /// <summary>Width and height of the logo, in pixels at 100% scale.</summary>
    private const int LogoSize = 96;

    /// <summary>Largest width of the dropdown with the channels, in pixels at 100% scale.</summary>
    private const int ChannelWidth = 200;

    private const string Checking = "Checking for updates…";
    private const string NotAvailable = "Not available";

    /// <summary>Text that sets the width of the download button. The end of a check must not move the button beside it.</summary>
    private const string WidestDownloadText = "Switch to dev build 00000";

    /// <summary>Names in the order of <see cref="UpdateChannel"/>.</summary>
    private static readonly string[] ChannelNames = Enum.GetNames<UpdateChannel>();

    private readonly CopyButton CopyVersion = new(tab.App, tab.Jobs, "Copy version", 'V', static () => ErrorReport.DescribeSystem(AppInfo.DisplayVersion));

    public static Tab CreateTab(Application app) => new(app, "About", AppIcons.Icons["About"], OpenAsync);

    /// <summary>Asks for updates once for each opened tab. The check goes on when the tab closes.</summary>
    private static Task<View> OpenAsync(Tab tab, Job job)
    {
        UpdateChecker.Check(asksAgain: true);
        return Task.FromResult<View>(new AboutView(tab));
    }

    public override void Build(Ui ui)
    {
        using (ui.Scroll("About page"))
        {
            ui.NextMaxWidth(PageWidth);

            using (ui.Column(hasLargeSpacing: true))
            {
                BuildProject(ui);
                BuildVersion(ui);
            }
        }
    }

    private void BuildProject(Ui ui)
    {
        using (ui.Row(wraps: true))
        {
            using (ui.Column())
            using (ui.Group(AppInfo.Name))
            {
                using (ui.Column())
                {
                    ui.Label("This is open-source software under the MIT license.", wraps: true);
                    ui.Label("This project is not affiliated with Valve Corporation.", wraps: true);
                    ui.Label("Source is a trademark and/or registered trademark of Valve Corporation.", wraps: true);
                }

                BuildLinks(ui);
            }

            using (ui.Column(hasSpacing: true))
            {
                ui.Icon(AppIcons.Icons["Logo"], LogoSize);
            }
        }
    }

    private void BuildLinks(Ui ui)
    {
        using (ui.Row(wraps: true, hasSpacing: true))
        {
            ui.NextIsMain();

            if (ui.Button("Website", accessKey: 'W'))
            {
                Links.OpenUrl(Tab.App, Links.WebsiteUrl);
            }

            if (ui.Button("GitHub", accessKey: 'G'))
            {
                Links.OpenUrl(Tab.App, Links.GitHubUrl);
            }

            if (ui.Button("Discord", accessKey: 'D'))
            {
                Links.OpenUrl(Tab.App, Links.DiscordUrl);
            }

            if (ui.Button("Licenses", accessKey: 'L'))
            {
                OpenLicenses();
            }
        }
    }

    private void BuildVersion(Ui ui)
    {
        using (ui.Group("Version"))
        {
            using (ui.Form())
            {
                using (ui.Row("Current version:"))
                {
                    ui.Label(AppInfo.DisplayVersion);
                    ui.Space();
                    CopyVersion.Build(ui);
                }

                using (ui.Row("New version:"))
                {
                    ui.Label(DescribeNewVersion());
                }
            }

            using (ui.Row(wraps: true, hasSpacing: true))
            {
                BuildDownload(ui);

                if (ui.Button(UpdateChecker.State.ReleaseNotesText))
                {
                    Links.OpenUrl(Tab.App, UpdateChecker.State.ReleaseNotesUrl ?? Links.ReleaseNotesUrl);
                }
            }

            using (ui.Row(wraps: true, hasSpacing: true))
            {
                ui.Checkbox("Automatically check for updates daily", Settings.ChecksForUpdates);
                ui.Space();
                BuildChannel(ui);
            }
        }
    }

    /// <summary>Describes the latest build of the selected channel, or why there is none. An earlier result stays during a check.</summary>
    private static string DescribeNewVersion()
    {
        var state = UpdateChecker.State;

        if (UpdateChecker.Status == UpdateStatus.LocalBuild)
        {
            return ":)";
        }

        if (state.InstalledText != null)
        {
            return state.InstalledText;
        }

        if (state.ErrorText != null)
        {
            return state.ErrorText;
        }

        if (UpdateChecker.Offer is { } offer)
        {
            return offer.Build?.Text ?? NotAvailable;
        }

        return UpdateChecker.IsChecking ? Checking : NotAvailable;
    }

    private void BuildDownload(Ui ui)
    {
        var state = UpdateChecker.State;

        if (state.InstalledText != null)
        {
            if (ui.Button("Restart to update", widestText: WidestDownloadText))
            {
                Tab.App.Closing.RequestRestart(Environment.ProcessPath!);
            }

            return;
        }

        var offer = UpdateChecker.Offer;
        var text = NotAvailable;
        var canInstall = false;

        if (UpdateChecker.Status == UpdateStatus.LocalBuild)
        {
            text = "Up to date";
        }
        else if (UpdateChecker.IsChecking)
        {
            text = Checking;
        }
        else if (state.Error == null && offer != null)
        {
            text = offer.ButtonText;
            canInstall = offer.CanInstall;
        }

        using (ui.Disable(!canInstall || state.IsInstalling))
        {
            if (ui.Button(text, widestText: WidestDownloadText))
            {
                UpdateJobs.StartDownload(Tab, offer!);
            }
        }
    }

    private static void BuildChannel(Ui ui)
    {
        // Another channel would not change an update that is on the way
        var state = UpdateChecker.State;

        using (ui.Row("Update channel:"))
        using (ui.Disable(state.IsInstalling || state.InstalledText != null))
        {
            var channel = (int)Settings.UpdateChannel.Value;
            ui.NextMaxWidth(ChannelWidth);

            if (ui.Dropdown("", ref channel, ChannelNames))
            {
                Settings.UpdateChannel.Set((UpdateChannel)channel);

                // Sends a request only when the last one has failed
                UpdateChecker.Check();
            }
        }
    }

    /// <summary>Selects the tab with the licenses, or opens a new one. Closing the licenses selects "About" again.</summary>
    private void OpenLicenses()
    {
        var licenses = new Tab(Tab.App, "Third-party licenses", AppIcons.ForExtension("txt"), LoadLicensesAsync);
        Tab.App.OpenPage(licenses, Tab.App.ActiveTabs).OpenedFrom = Tab;
    }

    private static async Task<View> LoadLicensesAsync(Tab tab, Job job) => new TextView(tab, await job.Run(ReadLicenses));

    private static TextDocument ReadLicenses()
    {
        using var stream = typeof(AboutView).Assembly.GetManifestResourceStream("ValveResourceFormat.App.THIRD_PARTY_NOTICES.txt")!;
        using var reader = new StreamReader(stream);
        return new TextDocument(new TextBlock(reader.ReadToEnd().AsMemory()));
    }
}
