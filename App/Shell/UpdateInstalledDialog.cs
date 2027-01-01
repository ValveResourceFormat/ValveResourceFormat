using ValveResourceFormat.App.Configuration;
using ValveResourceFormat.App.Main;
using ValveResourceFormat.UI.Controls;
using ValveResourceFormat.UI.Core;

namespace ValveResourceFormat.App.Shell;

/// <summary>Dialog that asks whether to restart into an installed update. The answer is true, or null for later.</summary>
/// <param name="app">App that restarts.</param>
/// <param name="build">Installed build.</param>
internal sealed class UpdateInstalledDialog(Application app, UpdateBuild build)
    : MessageDialog<bool?>(MessageIcon.Info, "Update installed", "It will be used the next time the viewer starts.")
{
    // Not over another tab, where the user may just press Enter
    public override bool CanOpen => app.ActiveTab.View is SettingsView;

    protected override string? Heading { get; } = $"{AppInfo.Name} {build.Text} has been installed";

    public override void BuildButtons(Ui ui)
    {
        if (ui.Button("Restart now", isDefault: true))
        {
            Close(true);
        }

        if (ui.Button("Later"))
        {
            Cancel();
        }
    }
}
