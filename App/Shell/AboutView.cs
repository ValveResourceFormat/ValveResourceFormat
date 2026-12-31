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

    private readonly CopyButton CopyVersion = new(tab.App, tab.Jobs, "Copy version", 'V', static () => ErrorReport.DescribeSystem(AppInfo.DisplayVersion));

    public static Tab CreateTab(Application app)
        => new(app, "About", AppIcons.Icons["About"], static (tab, _) => Task.FromResult<View>(new AboutView(tab)));

    public override void Build(Ui ui)
    {
        using (ui.Scroll("About page"))
        {
            ui.NextMaxWidth(PageWidth);

            using (ui.Column(hasSpacing: true))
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
            using (ui.Row(wraps: true, hasSpacing: true))
            {
                ui.Label("Current version:");
                ui.Label(AppInfo.DisplayVersion);
                ui.Space();
                CopyVersion.Build(ui);
            }

            if (ui.Button("View release notes"))
            {
                Links.OpenUrl(Tab.App, Links.ReleaseNotesUrl);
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
