using System.IO;
using System.Linq;
using System.Threading.Tasks;
using ValveResourceFormat.App.Configuration;
using ValveResourceFormat.App.Platform;
using ValveResourceFormat.UI.Base;

namespace ValveResourceFormat.App.Main;

/// <summary>Native file dialogs over the main window. Dialogs to open start in <see cref="AppConfig.OpenDirectory"/>, and dialogs to save in <see cref="AppConfig.SaveDirectory"/>.</summary>
internal static class AppFileDialogs
{
    /// <summary>Lets the user choose a folder. The caller remembers the folder.</summary>
    /// <param name="app">App with the main window.</param>
    /// <param name="job">Job that waits for the dialog.</param>
    /// <param name="title">Text in the title of the dialog, or null for the one of the system.</param>
    /// <returns>Full path, or null after a cancel.</returns>
    public static async Task<string?> PickFolder(Application app, Job job, string? title)
    {
        var folders = await Show(app, job, window => app.Platform.OpenFolder(window, title, Settings.Config.OpenDirectory, allowsMany: false));
        return folders.Count > 0 ? folders[0] : null;
    }

    /// <summary>Lets the user choose one or more folders. The caller remembers the first one.</summary>
    /// <returns>Full paths in the order of the dialog, or none after a cancel.</returns>
    /// <inheritdoc cref="PickFolder" path="/param"/>
    public static Task<IReadOnlyList<string>> PickFolders(Application app, Job job, string title)
        => Show(app, job, window => app.Platform.OpenFolder(window, title, Settings.Config.OpenDirectory, allowsMany: true));

    /// <summary>Lets the user choose a folder to save files in, and remembers the folder.</summary>
    /// <param name="app">App with the main window.</param>
    /// <param name="job">Job that waits for the dialog.</param>
    /// <param name="title">Text in the title of the dialog.</param>
    /// <returns>Full path, or null after a cancel.</returns>
    public static async Task<string?> PickOutputFolder(Application app, Job job, string title)
    {
        var folders = await Show(app, job, window => app.Platform.OpenFolder(window, title, Settings.Config.SaveDirectory, allowsMany: false));

        if (folders.Count == 0)
        {
            return null;
        }

        var folder = folders[0];
        Settings.Change(config => config with { SaveDirectory = folder });
        return folder;
    }

    /// <summary>Lets the user choose one file. The caller remembers the folder.</summary>
    /// <param name="app">App with the main window.</param>
    /// <param name="job">Job that waits for the dialog.</param>
    /// <param name="title">Text in the title of the dialog, or null for the one of the system.</param>
    /// <param name="types">Types to choose from, of which the first one is selected.</param>
    /// <returns>Full path, or null after a cancel.</returns>
    public static async Task<string?> OpenFile(Application app, Job job, string? title, IReadOnlyList<FileType> types)
    {
        var files = await Show(app, job, window => app.Platform.OpenFiles(window, title, types, Settings.Config.OpenDirectory, allowsMany: false));
        return files.Count > 0 ? files[0] : null;
    }

    /// <summary>Lets the user choose files to open, and remembers their folder. The window takes no input meanwhile.</summary>
    /// <param name="app">App with the main window.</param>
    /// <param name="job">Job that waits for the dialog.</param>
    /// <param name="title">Text in the title of the dialog, or null for the one of the system.</param>
    /// <param name="types">Types to choose from, of which the first one is selected. Without any, all files show.</param>
    /// <returns>Full paths in the order of the dialog, or none after a cancel.</returns>
    public static async Task<IReadOnlyList<string>> OpenFiles(Application app, Job job, string? title, IReadOnlyList<FileType> types)
    {
        var files = await Show(app, job, window => app.Platform.OpenFiles(window, title, types, Settings.Config.OpenDirectory, allowsMany: true));

        if (files.Count > 0)
        {
            RememberOpenDirectory(files[0]);
        }

        return files;
    }

    /// <summary>
    /// Lets the user choose where to save a file, and remembers the folder. The name always ends in the extension of the chosen type.
    /// Asks before a file is replaced, unless the native dialog has asked about the same name.
    /// </summary>
    /// <param name="app">App with the main window.</param>
    /// <param name="job">Job that waits for the dialog.</param>
    /// <param name="title">Text in the title of the dialog.</param>
    /// <param name="suggestedName">Name in the field, with the extension of the first type.</param>
    /// <param name="types">Types to choose from, of which the first one is selected.</param>
    /// <returns>Full path and the chosen type, or null after a cancel.</returns>
    public static async Task<FileToSave?> SaveFile(Application app, Job job, string title, string suggestedName, IReadOnlyList<FileType> types)
    {
        var chosen = await Show(app, job, window => app.Platform.SaveFile(window, title, suggestedName, types, Settings.Config.SaveDirectory));

        if (chosen == null)
        {
            return null;
        }

        var file = CompleteName(chosen.Value, suggestedName, types);
        var hasOtherName = file.Path != chosen.Value.Path;

        if (hasOtherName && await job.Run(() => File.Exists(file.Path)) && !await ConfirmReplace(app, job, file.Path))
        {
            return null;
        }

        if (Path.GetDirectoryName(file.Path) is { Length: > 0 } directory)
        {
            Settings.Change(config => config with { SaveDirectory = directory });
        }

        return file;
    }

    /// <summary>Makes the name end in the extension of the chosen type. An unknown type follows from the extension in the name, else the first type counts.</summary>
    /// <param name="chosen">Choice of the user.</param>
    /// <param name="suggestedName">Name at the start of the dialog. Another type replaces the extension, unless the user has changed that.</param>
    /// <param name="types">Types of the dialog.</param>
    internal static FileToSave CompleteName(ChosenFile chosen, string suggestedName, IReadOnlyList<FileType> types)
    {
        var path = chosen.Path;
        var type = chosen.TypeIndex is { } index ? types[index] : FindType(path, types);

        if (type.Extensions == FileType.AllFiles || HasExtension(path, type))
        {
            return new FileToSave(path, type);
        }

        var extension = type.Extensions.Split(';')[0];
        var hasSuggestedExtension = Path.GetExtension(path).Equals(Path.GetExtension(suggestedName), StringComparison.OrdinalIgnoreCase);
        var completed = hasSuggestedExtension ? Path.ChangeExtension(path, extension) : $"{path}.{extension}";
        return new FileToSave(completed, type);
    }

    private static FileType FindType(string path, IReadOnlyList<FileType> types)
    {
        foreach (var type in types)
        {
            if (HasExtension(path, type))
            {
                return type;
            }
        }

        return types[0];
    }

    private static bool HasExtension(string path, FileType type)
        => type.Extensions.Split(';').Contains(Path.GetExtension(path).TrimStart('.'), StringComparer.OrdinalIgnoreCase);

    private static async Task<bool> ConfirmReplace(Application app, Job job, string path)
    {
        var message = $"{Path.GetFileName(path)} already exists.{Environment.NewLine}Do you want to replace it?";
        var question = new ConfirmDialog(MessageIcon.Warning, "Confirm Save As", message, "Replace", isDestructive: true);

        return await question.Ask(app.Windows[0].Content, job) != null;
    }

    /// <summary>Opens a dialog once no other one is open, and blocks the input of the main window until the end.</summary>
    private static async Task<T> Show<T>(Application app, Job job, Func<PlatformWindow, Task<T>> open)
    {
        var window = app.Windows[0];
        job.IsAsking = true;

        // Without job.Wait, which throws after a cancel also when it got the slot
        await app.FileDialogSlot.WaitAsync(job.Token);

        try
        {
            job.Token.ThrowIfCancellationRequested();
            window.Content.HasNativeDialog = true;
            return await job.Wait(open(window.PlatformWindow));
        }
        finally
        {
            job.IsAsking = false;
            window.Content.HasNativeDialog = false;
            app.FileDialogSlot.Release();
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
