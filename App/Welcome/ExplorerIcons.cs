#if DEBUG
using System.Linq;
using ValveResourceFormat.App.Files;
using ValveResourceFormat.UI.Drawing;

namespace ValveResourceFormat.App.Welcome;

/// <summary>Rows with all <see cref="AppIcons"/>, to look at in the <see cref="Explorer"/> of debug builds.</summary>
internal static class ExplorerIcons
{
    public static ExplorerFolder CreateFolder()
    {
        var icons = CreateFolder("Icons", AppIcons.Icons);
        var extensions = CreateFolder("Extensions", AppIcons.ExtensionIcons);
        return new ExplorerFolder("Embedded Resources", AppIcons.Icons["Folder"], [icons, extensions]);
    }

    private static ExplorerFolder CreateFolder(string text, Dictionary<string, Icon> icons)
    {
        var items = icons.Select(static entry => new ExplorerItem(entry.Key, entry.Value));
        return new ExplorerFolder(text, AppIcons.Icons["Folder"], [.. items]);
    }
}
#endif
