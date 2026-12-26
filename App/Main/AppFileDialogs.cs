using System.IO;
using System.Threading.Tasks;
using ValveResourceFormat.App.Configuration;
using ValveResourceFormat.App.Platform;
using ValveResourceFormat.UI.Base;

namespace ValveResourceFormat.App.Main;

/// <summary>Native file dialogs over the main window, which remember the last folder.</summary>
internal static class AppFileDialogs
{
    /// <summary>Lets the user choose files to open. The window takes no input meanwhile.</summary>
    /// <param name="app">App with the main window.</param>
    /// <param name="job">Job that waits for the dialog.</param>
    /// <param name="types">Types to choose from, of which the first one is selected.</param>
    /// <returns>Full paths in the order of the dialog, or none after a cancel.</returns>
    public static async Task<IReadOnlyList<string>> OpenFiles(Application app, Job job, IReadOnlyList<FileType> types)
    {
        var window = app.Windows[0];
        window.Content.IsBlocked = true;

        try
        {
            var files = await job.Wait(app.Platform.OpenFiles(window.PlatformWindow, types, Settings.Config.OpenDirectory));

            if (files.Count > 0)
            {
                RememberOpenDirectory(files[0]);
            }

            return files;
        }
        finally
        {
            window.Content.IsBlocked = false;
        }
    }

    /// <summary>Makes the next dialog start in the folder of a file.</summary>
    public static void RememberOpenDirectory(string file)
    {
        if (Path.GetDirectoryName(file) is { Length: > 0 } directory)
        {
            Settings.Change(config => config with { OpenDirectory = directory });
        }
    }
}
