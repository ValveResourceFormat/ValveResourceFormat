using Source2Viewer.Files;
using Source2Viewer.Main;
using Source2Viewer.UI.Controls;
using Source2Viewer.UI.Core;

namespace Source2Viewer.Shell;

/// <summary>Content of the main window.</summary>
internal sealed class MainPage(App app, AppWindow window)
{
    /// <summary>Callback that builds the page to the left of the viewers, or null for none.</summary>
    public Action<Ui>? BuildPage { get; set; }

    public void Build(Ui ui)
    {
        BuildTitleBar(ui);

        using (ui.Row())
        {
            BuildPage?.Invoke(ui);

            foreach (var pictures in window.Pictures)
            {
                using (ui.Item(pictures))
                {
                    ui.Viewport("Viewer", pictures);
                }
            }
        }
    }

    private void BuildTitleBar(Ui ui)
    {
        using (ui.TitleBar())
        {
            if (ui.TitleBarLogo(AppIcons.Logo, "System menu"))
            {
                app.Platform.OpenSystemMenu(window.PlatformWindow);
            }

            ui.Space();

            if (ui.TitleBarButton(AppIcons.Discord, "Discord"))
            {
                Links.OpenUrl(app, Links.DiscordUrl);
            }

            ui.WindowButtons(window.IsMaximized);
        }
    }
}
