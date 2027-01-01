using System.Threading.Tasks;
using ValveResourceFormat.App.Configuration;
using ValveResourceFormat.App.Files;
using ValveResourceFormat.App.Main;
using ValveResourceFormat.UI.Controls;
using ValveResourceFormat.UI.Core;
using ValveResourceFormat.UI.Drawing;

namespace ValveResourceFormat.App.Welcome;

/// <summary>Page of the first start: a few texts about the app and links to get help, beside the explorer.</summary>
internal sealed class WelcomeView(Tab tab, Explorer explorer) : View(tab)
{
    // Sizes in pixels at 100% scale
    private const int LargestTextWidth = 500;
    private const int SmallestSideWidth = 150;
    private const int LogoSize = 48;

    private readonly ExplorerView ExplorerView = new(tab, explorer, explorer.WelcomePlace);

    /// <summary>Part of the page that the texts take, from 0 to 1.</summary>
    private double TextShare = 0.5;

    public static Tab CreateTab(Application app, Explorer explorer) => new(app, "Welcome", AppIcons.Icons["WelcomeScreen"], (tab, _) =>
    {
        explorer.StartScan();
        return Task.FromResult<View>(new WelcomeView(tab, explorer));
    });

    public override void Build(Ui ui)
    {
        using (ui.Split())
        {
            using (ui.PanelWithShare("Welcome texts", ref TextShare, SmallestSideWidth))
            {
                BuildTexts(ui);
            }

            using (ui.SplitRest())
            {
                ExplorerView.Build(ui);
            }
        }
    }

    public override async ValueTask DisposeAsync()
    {
        await ExplorerView.DisposeAsync();
        await base.DisposeAsync();
    }

    private void BuildTexts(Ui ui)
    {
        using (ui.Scroll("Welcome page", isCentered: true))
        {
            ui.NextMaxWidth(LargestTextWidth);

            using (ui.Column(hasLargeSpacing: true))
            {
                BuildHeader(ui);

                using (ui.Section("Explorer"))
                {
                    ui.Label("Your installed Steam games, recent files and bookmarks are in the Explorer on the right. Right-click a file to bookmark it.", wraps: true);
                }

                using (ui.Section("Updates"))
                {
                    ui.Label("Updates are checked daily. Change this in the settings.", wraps: true);
                }

                if (Tab.App.Installation is { } installation)
                {
                    BuildInstall(ui, installation);
                }

                using (ui.Section("Having issues?"))
                {
                    ui.Label("Ask the community or report a bug.", wraps: true);
                    BuildLinks(ui);
                }
            }
        }
    }

    private static void BuildInstall(Ui ui, AppInstallation installation)
    {
        using (ui.Section("Install"))
        {
            ui.Label("Adds a Start menu shortcut and opens .vpk files and vpk: links in Source 2 Viewer.", wraps: true);

            using (ui.Disable(installation.IsInstalling))
            {
                if (ui.Button(installation.ButtonText, wraps: true, accent: ButtonAccent.Strong))
                {
                    installation.Start();
                }
            }
        }
    }

    private static void BuildHeader(Ui ui)
    {
        using (ui.Row(wraps: true, hasSpacing: true))
        {
            ui.Icon(AppIcons.Icons["Logo"], LogoSize);

            using (ui.Column())
            {
                ui.Label(AppInfo.Name, TextSize.Heading, wraps: true, isBold: true);
                ui.Label(AppInfo.DisplayVersion, wraps: true);
            }
        }
    }

    private void BuildLinks(Ui ui)
    {
        using (ui.Row(wraps: true, hasSpacing: true))
        {
            if (ui.Link("Join Discord"))
            {
                Links.OpenUrl(Tab.App, Links.DiscordUrl);
            }

            if (ui.Link("Report on GitHub"))
            {
                Links.OpenUrl(Tab.App, Links.IssuesUrl);
            }
        }
    }
}
