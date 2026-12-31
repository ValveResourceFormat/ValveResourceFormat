using ValveResourceFormat.App.Export;
using ValveResourceFormat.App.Files;
using ValveResourceFormat.App.Main;
using ValveResourceFormat.UI.Controls;
using ValveResourceFormat.UI.Core;

namespace ValveResourceFormat.App.PackageBrowser;

/// <summary>Context menu of a row in the tree and the list of a package.</summary>
internal static class PackageMenu
{
    /// <summary>Whether a row has a menu, which only files have.</summary>
    public static bool HasItems(PackageItem item) => item.File != null;

    /// <summary>Builds the open menu of a row.</summary>
    /// <param name="ui">Builder of the content.</param>
    /// <param name="tab">Tab of the package.</param>
    /// <param name="item">Item of the row.</param>
    public static void Build(Ui ui, Tab tab, PackageItem item)
    {
        using (ui.ContextMenu())
        {
            if (ExportMenu.BuildItems(ui) is { } decompile)
            {
                ExportFile.StartEntry(tab, tab.Context!, item.File!, decompile);
            }
        }
    }
}
