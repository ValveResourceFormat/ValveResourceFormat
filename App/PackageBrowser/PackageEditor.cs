using System.IO;
using System.Linq;
using System.Threading.Tasks;
using ValveResourceFormat.App.Configuration;
using ValveResourceFormat.App.Files;
using ValveResourceFormat.App.Main;
using ValveResourceFormat.App.Platform;
using ValveResourceFormat.UI.Base;

namespace ValveResourceFormat.App.PackageBrowser;

/// <summary>Opens packages in tabs that edit them. A file has one such tab at most.</summary>
internal static class PackageEditor
{
    /// <summary>Name of a new package without a source folder, which is no path on disk.</summary>
    private const string NewPackageName = "new.vpk";

    private static readonly FileType[] PackageTypes = [new("Valve Pak (*.vpk)", "vpk")];

    /// <summary>Opens an editor with a new package to the right of the selected tab.</summary>
    /// <param name="app">App that gets the tab.</param>
    /// <param name="sourceFolder">Folder on disk that gives the package the name, or null.</param>
    public static Tab OpenNew(Application app, string? sourceFolder = null)
    {
        // Empty for the root of a drive too
        var folderName = sourceFolder == null ? string.Empty : Path.GetFileName(Path.TrimEndingDirectorySeparator(sourceFolder));
        var packageName = folderName.Length > 0 ? $"{folderName}.vpk" : NewPackageName;
        var context = new VrfGuiContext(packageName, null);

        var tab = CreateTab(app, context, async (tab, job) =>
        {
            var viewer = await job.RunLong(() => PackageViewer.CreateEmpty(context, job.Token));
            return viewer.CreateView(tab);
        }, sourceFolder);
        app.ActiveTabs.Add(tab);
        return tab;
    }

    /// <summary>Lets the user choose a folder, and opens an editor with a new package of the content.</summary>
    /// <param name="app">App that gets the tab.</param>
    /// <param name="job">Job that waits for the dialog and for the empty package.</param>
    public static async Task CreateFromChosenFolderAsync(Application app, Job job)
    {
        if (await AppFileDialogs.PickFolder(app, job, "Choose which folder to pack into a VPK") is not { } folder)
        {
            return;
        }

        Settings.Change(config => config with { OpenDirectory = folder });
        await CreateFromFolderAsync(app, folder, job);
    }

    /// <summary>Opens an editor with a new package of the content of a folder.</summary>
    /// <param name="app">App that gets the tab.</param>
    /// <param name="folder">Path on disk.</param>
    /// <param name="job">Job that waits for the empty package. The files are added without the job.</param>
    public static async Task CreateFromFolderAsync(Application app, string folder, Job job)
    {
        var tab = OpenNew(app, folder);
        await job.Wait(tab.Load());
        (tab.View as PackageView)?.Changes!.AddContent(folder);
    }

    /// <summary>Lets the user choose a package, and opens an editor to the right of the selected tab.</summary>
    /// <param name="app">App that gets the tab.</param>
    /// <param name="job">Job that waits for the dialog. The tab loads without the job.</param>
    public static async Task OpenChosenAsync(Application app, Job job)
    {
        if (await AppFileDialogs.OpenFile(app, job, "Choose a VPK to edit", PackageTypes) is not { } path)
        {
            return;
        }

        AppFileDialogs.RememberOpenDirectory(path);
        await OpenAsync(app, path, job);
    }

    /// <summary>Opens an editor of a package file to the right of the selected tab, or selects the open one.</summary>
    /// <param name="app">App that gets the tab.</param>
    /// <param name="path">Path of the package on disk, or of a numbered part.</param>
    /// <param name="job">Job that searches for the file. The tab loads without the job.</param>
    public static async Task OpenAsync(Application app, string path, Job job)
    {
        var context = await LinkedFile.FindAsync(path, job);

        if (SelectOpened(app, context.FileName))
        {
            context.Dispose();
            return;
        }

        var tab = CreateTab(app, context, LoadAsync);

        // Selected again after "Cancel"
        tab.OpenedFrom = app.ActiveTab;
        app.ActiveTabs.Add(tab);
    }

    /// <summary>Puts an editor in the place of the tab of a package, or selects the open one.</summary>
    /// <param name="tab">Tab of a package on disk. Stays as it is until the editor has loaded, and after a cancel or an error.</param>
    /// <param name="job">Job of the tab.</param>
    public static async Task ReplaceAsync(Tab tab, Job job)
    {
        var app = tab.App;
        var fileName = tab.Context!.FileName;

        if (SelectOpened(app, fileName))
        {
            return;
        }

        var context = new VrfGuiContext(fileName, null);
        tab.BecomesEditor = true;

        try
        {
            var viewer = await LoadBehindCoverAsync(tab, context, job);

            if (viewer == null || !await ConfirmEditAsync(app, context, job))
            {
                return;
            }

            await WaitForAnswersAsync(app, fileName, job);

            if (app.Pane.FindList(tab) is not { } tabs)
            {
                return;
            }

            // Another tab can be selected by now
            tabs.Select(tab);

            var editor = CreateTab(app, context, (editor, _) => Task.FromResult(viewer.CreateView(editor)));

            // Closes with the new tab
            context = null;

            editor.OpenedFrom = tab.OpenedFrom;
            tabs.Add(editor);

            // Closes the tab that the job belongs to, so nothing can be awaited afterwards
            CloseOtherTabs(editor);
        }
        finally
        {
            tab.BecomesEditor = false;
            context?.Dispose();
        }
    }

    private static Tab CreateTab(Application app, VrfGuiContext context, Func<Tab, Job, Task<View>> load, string? sourceFolder = null)
        => new(app, TabLabel.ForEditor(context, sourceFolder), load) { Context = context, IsEditor = true };

    /// <summary>Selects the tab that edits a package or loads the editor.</summary>
    /// <returns>Whether there is one.</returns>
    private static bool SelectOpened(Application app, string fileName)
    {
        foreach (var tabs in app.Pane.AllLists)
        {
            foreach (var tab in tabs.Tabs)
            {
                var isEditor = tab.IsEditor || tab.BecomesEditor;

                // A failed load can work the next time
                if (isEditor && tab.Error == null && PackagePath.IsSameFile(tab.Context!.FileName, fileName))
                {
                    tabs.Select(tab);
                    return true;
                }
            }
        }

        return false;
    }

    /// <summary>Loads the package of a new tab. "Cancel" in the question about the signature closes the tab.</summary>
    private static async Task<View> LoadAsync(Tab tab, Job job)
    {
        var context = tab.Context!;
        var viewer = await job.RunLong(() => PackageViewer.LoadForEditor(context, job.Token));

        if (!await ConfirmEditAsync(tab.App, context, job))
        {
            tab.App.Pane.FindList(tab)!.Close(tab);
            throw new OperationCanceledException(job.Token);
        }

        await WaitForAnswersAsync(tab.App, context.FileName, job);
        tab.OpenedFrom = null;
        CloseOtherTabs(tab);
        return viewer.CreateView(tab);
    }

    /// <summary>Loads the package of an editor, and blocks the tab that shows the package meanwhile.</summary>
    /// <param name="tab">Tab of the package.</param>
    /// <param name="context">Context of the editor.</param>
    /// <param name="job">Job of the tab.</param>
    /// <returns>Loaded package, or null when the user cancels.</returns>
    private static async Task<PackageViewer?> LoadBehindCoverAsync(Tab tab, VrfGuiContext context, Job job)
    {
        using var cover = new TabCover(tab, "Loading file, please wait…", job);
        cover.Progress.Report(context.FileName);

        try
        {
            var viewer = await job.RunLong(() => PackageViewer.LoadForEditor(context, cover.Token));
            return cover.IsCancelled ? null : viewer;
        }
        catch (OperationCanceledException) when (!job.IsCancelled)
        {
            return null;
        }
    }

    /// <summary>Asks whether to edit a package with a signature, which is lost when the package is saved.</summary>
    private static async Task<bool> ConfirmEditAsync(Application app, VrfGuiContext context, Job job)
    {
        if (!context.CurrentPackage!.IsSigned)
        {
            return true;
        }

        var message = "This VPK is signed. Saving it writes it without the signature, so games that check signatures will not load it.";
        var question = new ConfirmDialog(MessageIcon.Warning, "Signed VPK", message, "Edit", isDestructive: false);
        return await question.Ask(app.Windows[0].Content, job) != null;
    }

    /// <summary>Waits until no tab that <see cref="CloseOtherTabs"/> closes asks the user. A job ends after it has used the answer.</summary>
    private static async Task WaitForAnswersAsync(Application app, string fileName, Job job)
    {
        while (FindAskingJob(app, fileName) is { } asking)
        {
            await job.Wait(asking.Ended);
        }
    }

    /// <summary>Finds the first <see cref="Tab.AskingJob"/> in the tabs and quick previews of a package, or returns null.</summary>
    private static Job? FindAskingJob(Application app, string fileName)
    {
        foreach (var tab in app.Pane.AllTabsAndPreviews)
        {
            if (IsOfPackage(tab, fileName) && tab.AskingJob is { } asking)
            {
                return asking;
            }
        }

        return null;
    }

    /// <summary>Whether a tab shows a package or a file inside. False for an editor.</summary>
    private static bool IsOfPackage(Tab tab, string fileName) => tab.File is { } file && PackagePath.IsSameFile(file.RootContext.FileName, fileName);

    /// <summary>Closes the other tabs of the package, and those of all files inside, without asking.</summary>
    private static void CloseOtherTabs(Tab editor)
    {
        var pane = editor.App.Pane;
        var fileName = editor.Context!.FileName;

        foreach (var tab in pane.AllTabs.ToArray())
        {
            if (IsOfPackage(tab, fileName))
            {
                pane.FindList(tab)!.Close(tab, kept: editor);
            }
        }
    }
}
