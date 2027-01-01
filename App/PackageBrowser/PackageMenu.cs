using System.Linq;
using ValvePak;
using ValveResourceFormat.App.Configuration;
using ValveResourceFormat.App.Export;
using ValveResourceFormat.App.Files;
using ValveResourceFormat.App.Main;
using ValveResourceFormat.IO;
using ValveResourceFormat.UI.Base;
using ValveResourceFormat.UI.Controls;
using ValveResourceFormat.UI.Core;

namespace ValveResourceFormat.App.PackageBrowser;

/// <summary>Context menu of a row in the tree and the list of a package.</summary>
internal sealed class PackageMenu(Tab tab)
{
    private Job? CopyJob;

    /// <summary>Builds the open menu of a row, with the items for a file, a folder or the package.</summary>
    /// <param name="ui">Builder of the content.</param>
    /// <param name="view">View of the package.</param>
    /// <param name="menu">Clicked row, and the rows for the commands.</param>
    public void Build(Ui ui, PackageView view, RowMenu<PackageItem> menu)
    {
        var isPackage = menu.Item.Folder is { IsPackage: true };

        using (ui.ContextMenu())
        {
            if (ExportMenu.BuildItems(ui) is { } decompile)
            {
                Export(tab, menu.Items, decompile);
            }

            ui.MenuSeparator();

            if (!isPackage && ui.MenuItem("Copy name", AppIcons.Icons["CopyName"]))
            {
                CopyLines(menu.Items.Select(static item => item.GetPath()));
            }

            if (ui.MenuItem("Copy URL", AppIcons.Icons["CopyURL"]))
            {
                var packageLink = tab.Context!.GetVpkLink();
                CopyLines(menu.Items.Select(item => VpkLink.Append(packageLink, item.GetPath())));
            }

            if (menu.Item.File != null && ui.MenuItem("Add to bookmarks", AppIcons.Icons["BookmarksAdd"]))
            {
                AddBookmarks(menu.Items);
            }

            ui.MenuSeparator();

            if (menu.Item.File is { } file)
            {
                BuildFileItems(ui, file, menu.Items);
            }
            else if (isPackage)
            {
                BuildPackageItems(ui, view);
            }
            else if (menu.Items is [{ Folder: { } folder }] && ui.MenuItem("Search in folder", AppIcons.Icons["Find"]))
            {
                view.SearchBar.SearchInFolder(folder);
            }
        }
    }

    private void BuildFileItems(Ui ui, PackageEntry file, PackageItem[] items)
    {
        if (ui.MenuItem("Open without viewer", AppIcons.Icons["OpenWithoutViewer"]))
        {
            tab.App.Open(new VrfGuiContext(file, tab.Context!), openedFrom: tab, isWithoutViewer: true);
        }

        var hasFolder = Array.Exists(items, static item => item.Folder != null);

        if (!hasFolder && ui.MenuItem("Open with default app", AppIcons.Icons["OpenWithDefaultApp"]))
        {
            DefaultApp.Open(tab, Array.ConvertAll(items, static item => item.File!));
        }

        if (ui.MenuItem("View asset info", AppIcons.Icons["Info"]))
        {
            AssetInfoView.Open(tab, file);
        }
    }

    private void BuildPackageItems(Ui ui, PackageView view)
    {
        if (ui.MenuItem("View package metadata", AppIcons.Icons["VPKMetadata"]))
        {
            PackageMetadata.Open(tab);
        }

        if (ui.MenuItem("Verify package contents", AppIcons.Icons["VPKVerifyContent"]))
        {
            PackageVerification.Start(tab);
        }

        if (view.CanRecoverFiles)
        {
            using (ui.Disable(view.IsRecovering))
            {
                if (ui.MenuItem("Recover deleted files", AppIcons.Icons["Recover"]))
                {
                    view.RecoverFiles();
                }
            }
        }

        // A package inside of another one is no file on disk
        if (tab.Context!.ParentGuiContext == null && ui.MenuItem("Edit this VPK", AppIcons.Icons["VPKEdit"]))
        {
            tab.Jobs.Start("Edit VPK", job => PackageEditor.ReplaceAsync(tab, job));
        }
    }

    /// <summary>Exports the files of rows, after the dialogs for it.</summary>
    /// <param name="tab">Tab of the package.</param>
    /// <param name="items">Files and folders.</param>
    /// <param name="decompile">Whether to decompile the files, instead of copying them.</param>
    public static void Export(Tab tab, PackageItem[] items, bool decompile)
    {
        if (items is [{ File: { } file }])
        {
            ExportFile.StartEntry(tab, tab.Context!, file, decompile);
            return;
        }

        ExportFolder.Start(tab, items.SelectMany(ListFiles), decompile);
    }

    private static IEnumerable<PackageEntry> ListFiles(PackageItem item) => item.File != null ? [item.File] : item.Folder!.EnumerateFiles();

    /// <summary>Copies lines that are created in the background, because a search can find hundreds of thousands of files. An empty text copies nothing.</summary>
    private void CopyLines(IEnumerable<string> lines) => tab.Jobs.Restart(ref CopyJob, "Copy", async job =>
    {
        var text = await job.Run(() => string.Join(Environment.NewLine, lines));

        // The row for the recovered files has no path
        if (text.Length > 0)
        {
            await job.Wait(tab.App.Platform.SetClipboardText(text));
        }
    });

    /// <summary>Bookmarks the files among the items. Does nothing in a package that isn't on disk.</summary>
    private void AddBookmarks(PackageItem[] items)
    {
        if (tab.Context!.GetLocalVpkLink() is not { } packageLink)
        {
            return;
        }

        tab.Jobs.Start("Add to bookmarks", async job =>
        {
            var files = items.Where(static item => item.File != null);
            var links = await job.Run(() => files.Select(file => VpkLink.Append(packageLink, file.GetPath())).ToArray());
            Settings.AddBookmarks(links);
            tab.App.SaveSettings();
        });
    }
}
