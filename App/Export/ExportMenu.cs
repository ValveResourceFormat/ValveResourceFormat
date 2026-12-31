using ValveResourceFormat.App.Files;
using ValveResourceFormat.UI.Controls;
using ValveResourceFormat.UI.Core;

namespace ValveResourceFormat.App.Export;

/// <summary>Items of the exports, for the context menus of tabs and files.</summary>
internal static class ExportMenu
{
    /// <summary>Builds the items inside of an open menu.</summary>
    /// <returns>Whether the chosen export decompiles, or null without a choice.</returns>
    public static bool? BuildItems(Ui ui)
    {
        bool? decompile = null;

        if (ui.MenuItem("Export as is", AppIcons.Icons["Export"]))
        {
            decompile = false;
        }

        if (ui.MenuItem("Decompile & export", AppIcons.Icons["Decompile"]))
        {
            decompile = true;
        }

        return decompile;
    }
}
