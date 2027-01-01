using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using ValvePak;
using ValveResourceFormat.App.Configuration;
using ValveResourceFormat.App.Files;
using ValveResourceFormat.App.Main;
using ValveResourceFormat.IO;
using ValveResourceFormat.UI.Base;
using ValveResourceFormat.UI.Core;

namespace ValveResourceFormat.App.PackageBrowser;

/// <summary>Commands that change the package of an editor, with their questions and messages. UI thread only.</summary>
/// <param name="tab">Tab of the editor.</param>
/// <param name="root">Top folder of the package.</param>
/// <param name="view">View that shows each change.</param>
internal sealed class PackageChanges(Tab tab, PackageFolder root, PackageView view)
{
    /// <summary>Largest number of files in a message.</summary>
    private const int LargestMessageLineCount = 10;

    /// <summary>Largest number of files in the question about those that exist.</summary>
    private const int LargestQuestionLineCount = 5;

    private const string AddingTitle = "Adding files…";

    private const string FailedTitle = "Failed to add files";

    private const string RenameFailedTitle = "Failed to rename";

    /// <summary>Whether files have changed since the package was opened. Folders without files don't count.</summary>
    public bool HasUnsavedChanges { get; private set; }

    private VrfGuiContext Context => tab.Context!;

    private EditedPackage CurrentPackage => (EditedPackage)Context.CurrentPackage!;

    private UiWindow Window => tab.App.Windows[0].Content;

    /// <summary>Path of the package for <see cref="PackageFileNames.GetFilesToPack"/>, or null for a new one.</summary>
    private string? PathOnDisk => Path.IsPathRooted(Context.FileName) ? Path.GetFullPath(Context.FileName) : null;

    /// <summary>Asks for a name, and creates a folder. The package itself has no folders without files.</summary>
    /// <param name="parent">Folder around the new one.</param>
    public void CreateFolder(PackageFolder parent) => tab.Jobs.Start("Create folder", async job =>
    {
        var name = await new PromptForm("New folder name", "Create").Ask(Window, job);

        if (string.IsNullOrEmpty(name))
        {
            return;
        }

        var path = Package.NormalizeDirectoryPath($"{parent.GetPath()}{Package.DirectorySeparatorChar}{name}");

        if (path.Length == 0)
        {
            await new MessageDialog(MessageIcon.Warning, "Failed to create folder", $"\"{name}\" is not a valid folder name.").Ask(Window, job);
            return;
        }

        view.ShowNewFolder(root.CreateFolder(path));
    });

    /// <summary>Lets the user choose files, and adds them.</summary>
    /// <param name="folder">Folder that the files go into.</param>
    public void AddFiles(PackageFolder folder) => tab.Jobs.Start("Add existing files", async job =>
    {
        var files = await AppFileDialogs.OpenFiles(tab.App, job, "Choose which files to add to the VPK", types: []);

        if (files.Count > 0)
        {
            await AddFilesAsync(folder, files, job);
        }
    });

    /// <summary>Lets the user choose folders, and adds them with everything inside.</summary>
    /// <param name="folder">Folder that gets each one as a subfolder.</param>
    public void AddFolders(PackageFolder folder) => tab.Jobs.Start("Add existing folder", async job =>
    {
        var folders = await AppFileDialogs.PickFolders(tab.App, job, "Choose which folders to add to the VPK");

        if (folders.Count > 0)
        {
            Settings.Change(config => config with { OpenDirectory = folders[0] });
            await AddFoldersAsync(folder, folders, job);
        }
    });

    /// <summary>Adds the content of a folder on disk to the top of the package.</summary>
    public void AddContent(string folderOnDisk) => tab.Jobs.Start("Create VPK from folder",
        job => AddAsync(root, token => PackageFileNames.GetFilesToPack(folderOnDisk, PathOnDisk, cancellationToken: token), job));

    /// <summary>Adds files on disk under their own names.</summary>
    /// <param name="folder">Folder that the files go into.</param>
    /// <param name="files">Paths on disk.</param>
    /// <param name="job">Job of the tab.</param>
    public Task AddFilesAsync(PackageFolder folder, IReadOnlyList<string> files, Job job)
        => AddAsync(folder, _ => [.. files.Select(static file => (file, Path.GetFileName(file)))], job);

    /// <summary>Adds folders on disk with everything inside. The root of a drive has no name, so only the content is added.</summary>
    /// <param name="folder">Folder that gets each one as a subfolder.</param>
    /// <param name="folders">Paths on disk.</param>
    /// <param name="job">Job of the tab.</param>
    public Task AddFoldersAsync(PackageFolder folder, IReadOnlyList<string> folders, Job job)
    {
        return AddAsync(folder, ListFiles, job);

        List<(string PathOnDisk, string EntryPath)> ListFiles(CancellationToken cancellationToken)
        {
            var files = new List<(string PathOnDisk, string EntryPath)>();

            foreach (var folderOnDisk in folders)
            {
                var name = Path.GetFileName(Path.TrimEndingDirectorySeparator(folderOnDisk));
                files.AddRange(PackageFileNames.GetFilesToPack(folderOnDisk, PathOnDisk, $"{name}/", cancellationToken));
            }

            return files;
        }
    }

    /// <summary>Checks the files, asks before any gets replaced, and adds them behind a cover. Only the last step changes the package.</summary>
    /// <param name="folder">Folder that the files go into.</param>
    /// <param name="listFiles">Method that lists the path on disk and in the folder of each file, in the background.</param>
    /// <param name="job">Job of the tab.</param>
    private async Task AddAsync(PackageFolder folder, Func<CancellationToken, List<(string PathOnDisk, string EntryPath)>> listFiles, Job job)
    {
        var addition = new FileAddition(CurrentPackage, root);
        var folderPath = folder.GetPath();

        if (!await ListFilesAsync(addition, folderPath, listFiles, job))
        {
            return;
        }

        if (addition.InvalidFiles.Count > 0)
        {
            await ShowMessageAsync(MessageIcon.Warning, FailedTitle, $"Nothing was added:\n{ListLines(addition.InvalidFiles, LargestMessageLineCount)}", job);
            return;
        }

        if (addition.IsEmpty)
        {
            await ShowMessageAsync(MessageIcon.Info, "No files added", "Nothing was added, there are no files to add.", job);
            return;
        }

        var replaces = true;

        if (addition.ExistingFiles.Count > 0)
        {
            if (await AskToReplaceAsync(addition.ExistingFiles, job) is not { } answer)
            {
                return;
            }

            replaces = answer;
        }

        if (!replaces && addition.HasOnlyExistingFiles)
        {
            return;
        }

        string? sizeError;

        try
        {
            using var cover = new TabCover(tab, AddingTitle, job);
            sizeError = await job.RunLong(() => addition.GetSizeError(replaces));

            if (sizeError == null)
            {
                await job.RunLong(() => addition.Add(replaces, cover.Progress, cover.Token));
            }
        }
        finally
        {
            if (!job.IsCancelled)
            {
                await ShowAddedAsync(addition, folder, folderPath, job);
            }
        }

        if (sizeError != null)
        {
            await ShowMessageAsync(MessageIcon.Warning, FailedTitle, sizeError, job);
        }
    }

    /// <summary>Lists the files to add, and checks their paths behind a cover.</summary>
    /// <returns>False after "Cancel".</returns>
    private async Task<bool> ListFilesAsync(FileAddition addition, string folderPath, Func<CancellationToken, List<(string PathOnDisk, string EntryPath)>> listFiles, Job job)
    {
        using var cover = new TabCover(tab, AddingTitle, job);

        try
        {
            await job.RunLong(() => addition.SetFiles(listFiles(cover.Token), folderPath));
            return !cover.IsCancelled;
        }
        catch (OperationCanceledException) when (!job.IsCancelled)
        {
            return false;
        }
    }

    /// <returns>True for "Replace", false for "Skip", and null after a cancel.</returns>
    private async Task<bool?> AskToReplaceAsync(List<string> files, Job job)
    {
        var count = files.Count == 1 ? "1 existing file" : string.Create(CultureInfo.InvariantCulture, $"{files.Count} existing files");
        var message = ListLines(files, LargestQuestionLineCount);

        return await new ChoiceDialog(MessageIcon.Warning, "Files already exist", $"Replace {count}?", message, "Replace", "Skip", isFirstDefault: false).Ask(Window, job);
    }

    /// <summary>Shows the files that were added, and then lists those that could not be added.</summary>
    /// <param name="addition">Files after the work, which an error can have ended.</param>
    /// <param name="folder">Folder that the files went into.</param>
    /// <param name="folderPath">Path of the folder in the package.</param>
    /// <param name="job">Job of the tab.</param>
    private async Task ShowAddedAsync(FileAddition addition, PackageFolder folder, string folderPath, Job job)
    {
        if (addition.AddedFiles.Count > 0)
        {
            MarkUnsaved();

            // Paths are stored in lower case, so the files never go into a folder with capital letters
            var opened = FolderRename.IsNormalized(folderPath) ? folder : null;
            view.ShowChange(addition.ReplacedFiles, removed: [], opened);
        }

        if (addition.FailedFiles.Count > 0)
        {
            var count = DeletedFileScan.FormatCount(addition.FailedFiles.Count);
            await ShowMessageAsync(MessageIcon.Error, FailedTitle, $"Failed to add {count}:\n{ListLines(addition.FailedFiles, LargestMessageLineCount)}", job);
        }
    }

    /// <summary>Asks for a new name of a file or folder, which stays in the same folder.</summary>
    /// <param name="item">File or folder. Not the top folder.</param>
    public void Rename(PackageItem item) => tab.Jobs.Start("Rename", async job =>
    {
        var oldName = item.File?.GetFileName() ?? item.Folder!.Name;
        var name = await new PromptForm("New name", "Rename", oldName).Ask(Window, job);

        if (string.IsNullOrEmpty(name) || name == oldName)
        {
            return;
        }

        if (name is "." or ".." || name.AsSpan().ContainsAny(Package.DirectorySeparatorChar, '\\'))
        {
            await ShowMessageAsync(MessageIcon.Warning, RenameFailedTitle, $"\"{name}\" is not a valid name.", job);
            return;
        }

        var error = item.File != null ? RenameFile(item.File, name) : await RenameFolderAsync(item.Folder!, name, job);

        if (error != null)
        {
            await ShowMessageAsync(MessageIcon.Warning, RenameFailedTitle, error, job);
        }
    });

    /// <returns>Message for the user when the file can't have the name, or null.</returns>
    private string? RenameFile(PackageEntry file, string name)
    {
        // Another change can have removed the file, whose row still showed
        if (root.FindFolder(file) is not { } folder)
        {
            return null;
        }

        var newPath = $"{new PackageItem(folder).GetPath()}{name}";

        // MoveFile refuses an invalid path, with a message
        if (Package.TryParseEntryPath(newPath, out var path))
        {
            if (path == file.GetFullPath())
            {
                return null;
            }

            if (CurrentPackage.Find(path) is { } existing && existing != file)
            {
                return $"\"{existing.GetFullPath()}\" already exists.";
            }
        }

        try
        {
            CurrentPackage.MoveFile(file, newPath);
        }
        catch (ArgumentException e)
        {
            return e.Message;
        }

        root.MoveFile(file, folder);
        MarkUnsaved();
        view.ShowChange(replaced: [], removed: [], opened: null);
        return null;
    }

    /// <summary>Renames a folder behind a cover. Asks before the content goes into another folder with the name.</summary>
    /// <returns>Message for the user when nothing has changed, or null.</returns>
    private async Task<string?> RenameFolderAsync(PackageFolder folder, string name, Job job)
    {
        var newPath = $"{new PackageItem(folder.Parent!).GetPath()}{name}";
        var rename = new FolderRename(CurrentPackage, root, folder, newPath);

        if (rename.Path.Length == 0)
        {
            return $"\"{newPath}\" is not a valid folder.";
        }

        if (rename.Path == folder.GetPath())
        {
            return null;
        }

        if (root.FindFolder(rename.Path) is { } existing)
        {
            if (await RunCoveredAsync(rename.GetError, job) is { } conflict)
            {
                return conflict;
            }

            var message = $"\"{existing.Name}\" already exists. Merge the folders?";

            if (await new ConfirmDialog(MessageIcon.Question, "Rename folder", message, "Merge", isDestructive: false).Ask(Window, job) == null)
            {
                return null;
            }
        }

        // Another change can have removed the folder during the questions
        if (folder.IsRemoved)
        {
            return null;
        }

        if (await RunCoveredAsync(rename.Apply, job) is { } error)
        {
            return error;
        }

        if (rename.HasFiles)
        {
            MarkUnsaved();
        }

        view.ShowChange(replaced: [], removed: [], opened: null);
        return null;
    }

    /// <summary>Removes files, and folders with everything inside, without a question. Then names the folders that the package can't find.</summary>
    /// <param name="items">Files and folders of the same folder or of a search. Without the top folder.</param>
    public void Remove(PackageItem[] items) => tab.Jobs.Start("Remove", async job =>
    {
        var files = new HashSet<PackageEntry>();
        var folders = new List<PackageFolder>();
        var refused = new List<string>();

        foreach (var item in items)
        {
            if (item.File != null)
            {
                files.Add(item.File);
                continue;
            }

            var folder = item.Folder!;

            if (FolderRename.GetPathError(folder, "deleted") is { } error)
            {
                refused.Add(error);
            }
            else if (!folder.IsRemoved)
            {
                folders.Add(folder);
            }
        }

        var removed = await RunCoveredAsync(() =>
        {
            files.UnionWith(folders.SelectMany(static folder => folder.EnumerateFiles()));
            var removed = CurrentPackage.RemoveFiles(files);
            root.ChangeFiles(removed, added: []);
            root.RemoveFolders(folders);
            return removed;
        }, job);

        if (removed.Count > 0)
        {
            MarkUnsaved();
        }

        view.ShowChange(replaced: [], removed, opened: null);

        if (refused.Count > 0)
        {
            await ShowMessageAsync(MessageIcon.Warning, "Failed to delete", string.Join('\n', refused), job);
        }
    });

    /// <summary>Runs work of less than a second in the background, while a cover without "Cancel" blocks the tab.</summary>
    private async Task<T> RunCoveredAsync<T>(Func<T> work, Job job)
    {
        using var cover = new TabCover(tab, title: null);
        return await job.RunLong(work);
    }

    private Task<bool?> ShowMessageAsync(MessageIcon icon, string title, string message, Job job) => new MessageDialog(icon, title, message).Ask(Window, job);

    /// <summary>Joins the first lines, and counts the rest in one more line.</summary>
    private static string ListLines(List<string> lines, int largestCount)
    {
        if (lines.Count <= largestCount)
        {
            return string.Join('\n', lines);
        }

        var shown = string.Join('\n', lines.Take(largestCount));
        return string.Create(CultureInfo.InvariantCulture, $"{shown}\nand {lines.Count - largestCount} more");
    }

    private void MarkUnsaved()
    {
        if (!HasUnsavedChanges)
        {
            HasUnsavedChanges = true;
            tab.MarkUnsaved();
        }
    }
}
