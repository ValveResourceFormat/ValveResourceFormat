using System.IO;
using System.Threading.Tasks;
using ValveResourceFormat.App.Files;
using ValveResourceFormat.App.Main;
using ValveResourceFormat.UI.Base;
using ValveResourceFormat.UI.Controls;
using ValveResourceFormat.UI.Core;
using ValveResourceFormat.UI.Text;

namespace ValveResourceFormat.App.Shell;

/// <summary>Section of the settings about the app, with links and the licenses.</summary>
internal sealed class AboutSettings(Tab tab)
{
    /// <summary>Width and height of the logo, in pixels at 100% scale.</summary>
    private const int LogoSize = 64;

    public void Build(Ui ui)
    {
        using (ui.SettingBlock())
        using (ui.Row(hasLargeSpacing: true))
        {
            ui.Icon(AppIcons.Icons["Logo"], LogoSize);

            using (ui.Column())
            {
                ui.Label("This is open-source software under the MIT license.", wraps: true);
                ui.Label("This project is not affiliated with Valve Corporation.", wraps: true);
                ui.Label("Source is a trademark and/or registered trademark of Valve Corporation.", wraps: true);
            }
        }

        BuildLinks(ui);
    }

    private void BuildLinks(Ui ui)
    {
        using (ui.SettingBlock())
        using (ui.Row(wraps: true, hasSpacing: true))
        {
            if (ui.Button("Website", accessKey: 'W'))
            {
                Links.OpenUrl(tab.App, Links.WebsiteUrl);
            }

            if (ui.Button("GitHub", accessKey: 'G'))
            {
                Links.OpenUrl(tab.App, Links.GitHubUrl);
            }

            if (ui.Button("Discord", accessKey: 'D'))
            {
                Links.OpenUrl(tab.App, Links.DiscordUrl);
            }

            if (ui.Button("Licenses", accessKey: 'L'))
            {
                OpenLicenses();
            }
        }
    }

    /// <summary>Selects the tab with the licenses, or opens a new one. Closing the licenses selects the settings again.</summary>
    private void OpenLicenses()
    {
        var licenses = new Tab(tab.App, "Third-party licenses", AppIcons.ForExtension("txt"), LoadLicensesAsync);
        tab.App.OpenPage(licenses, tab.App.ActiveTabs).OpenedFrom = tab;
    }

    private static async Task<View> LoadLicensesAsync(Tab tab, Job job) => new TextView(tab, await job.Run(ReadLicenses));

    private static TextDocument ReadLicenses()
    {
        using var stream = typeof(AboutSettings).Assembly.GetManifestResourceStream("ValveResourceFormat.App.THIRD_PARTY_NOTICES.txt")!;
        using var reader = new StreamReader(stream);
        return new TextDocument(new TextBlock(reader.ReadToEnd().AsMemory()));
    }
}
