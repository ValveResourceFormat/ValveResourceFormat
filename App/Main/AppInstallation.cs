using System.Threading.Tasks;
using ValveResourceFormat.UI.Base;

namespace ValveResourceFormat.App.Main;

/// <summary>State and job of the install buttons in the File menu, on the welcome page and in the settings. UI thread only.</summary>
/// <param name="app">App that shows the buttons.</param>
/// <param name="install">Method that installs the app and returns the path of the new copy, or null after only registering the app.</param>
/// <param name="readReplacedVersion">Method that returns the version that the install replaces, or null for none.</param>
internal sealed class AppInstallation(Application app, Func<string?> install, Func<string?> readReplacedVersion)
{
    private const string InstallText = "Install app";

    /// <summary>Last install, or null.</summary>
    private Job? Installing;

    /// <summary>Last job of <see cref="UpdateButtonText"/>, or null.</summary>
    private Job? Reading;

    /// <summary>Text of the button, which names the installed version once <see cref="UpdateButtonText"/> has read it.</summary>
    public string ButtonText { get; private set; } = InstallText;

    /// <summary>Whether an install runs, which disables the button.</summary>
    public bool IsInstalling => Installing is { Ended.IsCompleted: false };

    /// <summary>Reads the installed version in the background.</summary>
    public void UpdateButtonText() => app.Jobs.Restart(ref Reading, "Read the installed version", async job =>
    {
        var version = await job.Run(readReplacedVersion);
        ButtonText = version == null ? InstallText : $"Replace installed version ({version})";
    });

    /// <summary>Installs the app and restarts into the installed copy, unless a dialog is open. Shows a message when the running executable was only registered.</summary>
    public void Start()
    {
        // Nothing cancels a saving job, and the app closes only after the end
        Installing = app.SavingJobs.Start("Install app", InstallAsync);
    }

    private async Task InstallAsync(Job job)
    {
        var installedPath = await job.RunLong(install);
        UpdateButtonText();

        if (app.Closing.IsClosing)
        {
            return;
        }

        if (installedPath != null)
        {
            // A restart would close an open dialog and lose the input in it
            if (app.Windows[0].Content.TakesInput)
            {
                app.Closing.RequestRestart(installedPath);
            }

            return;
        }

        // In a job of the app, because the closing app would wait for this one and the answer
        app.Jobs.Start("Show registered app", dialog =>
        {
            var message = new MessageDialog(MessageIcon.Info, "File association registered", "Registered .vpk file association as well as \"vpk:\" protocol link handling.");
            return message.Ask(app.Windows[0].Content, dialog);
        });
    }
}
