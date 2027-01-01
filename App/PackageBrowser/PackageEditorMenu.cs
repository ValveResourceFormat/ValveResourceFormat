using ValveResourceFormat.App.Export;
using ValveResourceFormat.App.Files;
using ValveResourceFormat.App.Main;
using ValveResourceFormat.UI.Controls;
using ValveResourceFormat.UI.Core;

namespace ValveResourceFormat.App.PackageBrowser;

/// <summary>Context menu of the rows in an editor of a package, and of empty space in the list.</summary>
internal static class PackageEditorMenu
{
    /// <summary>Builds the open menu, with the items for a file, a folder or the package.</summary>
    /// <param name="ui">Builder of the content.</param>
    /// <param name="tab">Tab of the package.</param>
    /// <param name="changes">Commands that change the package.</param>
    /// <param name="menu">Clicked row or shown folder, and the rows for the commands.</param>
    public static void Build(Ui ui, Tab tab, PackageChanges changes, RowMenu<PackageItem> menu)
    {
        using (ui.ContextMenu())
        {
            if (menu.Item.Folder is { } folder)
            {
                BuildFolderItems(ui, changes, folder);
            }

            // The package itself and the row that leads to the parent stay
            if (!menu.IsOnEmptySpace && menu.Item is { IsParent: false, Folder: not { IsPackage: true } })
            {
                BuildRowItems(ui, changes, menu);
            }

            ui.MenuSeparator();

            if (!menu.IsOnEmptySpace && ExportMenu.BuildItems(ui) is { } decompile)
            {
                PackageMenu.Export(tab, menu.Items, decompile);
            }
        }
    }

    private static void BuildFolderItems(Ui ui, PackageChanges changes, PackageFolder folder)
    {
        if (ui.MenuItem("Create folder", AppIcons.Icons["FolderCreate"]))
        {
            changes.CreateFolder(folder);
        }

        if (ui.MenuItem("Add existing folder", AppIcons.Icons["FolderAdd"], accessKey: 'A'))
        {
            changes.AddFolders(folder);
        }

        if (ui.MenuItem("Add existing files", AppIcons.Icons["FileAdd"], accessKey: 'F'))
        {
            changes.AddFiles(folder);
        }
    }

    private static void BuildRowItems(Ui ui, PackageChanges changes, RowMenu<PackageItem> menu)
    {
        if (menu.Items.Length == 1 && ui.MenuItem("Rename", AppIcons.Icons["VPKRename"], accessKey: 'N'))
        {
            changes.Rename(menu.Item);
        }

        bool isRemoved;

        if (menu.Item.File != null)
        {
            isRemoved = ui.MenuItem("Remove this file", AppIcons.Icons["FileRemove"], accessKey: 'R');
        }
        else
        {
            isRemoved = ui.MenuItem("Remove this folder", AppIcons.Icons["FolderRemove"], accessKey: 'R');
        }

        if (isRemoved)
        {
            changes.Remove(menu.Items);
        }
    }
}
