#if DEBUG
using System.IO;
using System.Linq;
using System.Reflection;
using ValvePak;
using ValveResourceFormat.App.Files;
using ValveResourceFormat.App.Main;
using ValveResourceFormat.IO;
using ValveResourceFormat.UI.Drawing;

namespace ValveResourceFormat.App.Welcome;

/// <summary>Rows with the compiled files inside of the executable and all <see cref="AppIcons"/>, for the <see cref="Explorer"/> of debug builds.</summary>
internal static class EmbeddedResources
{
    /// <summary>Start of a path in the <see cref="Explorer"/>, in front of the name of the resource.</summary>
    private const string Prefix = "vrf_embedded:";

    private static readonly Assembly Assembly = typeof(EmbeddedResources).Assembly;

    public static ExplorerFolder CreateFolder()
    {
        var files = Assembly.GetManifestResourceNames()
            .Where(static name => name.EndsWith(GameFileLoader.CompiledFileSuffix, StringComparison.Ordinal))
            .Select(CreateFile);
        var icons = CreateFolder("Icons", AppIcons.Icons);
        var extensions = CreateFolder("Extensions", AppIcons.ExtensionIcons);
        return new ExplorerFolder("Embedded Resources", AppIcons.Icons["Folder"], [.. files, icons, extensions]);
    }

    private static ExplorerItem CreateFile(string name)
    {
        var extension = Path.GetExtension(name).TrimStart('.');
        return new ExplorerItem(name, AppIcons.ForExtension(extension)) { FullPath = Prefix + name };
    }

    private static ExplorerFolder CreateFolder(string text, Dictionary<string, Icon> icons)
    {
        var items = icons.Select(static entry => new ExplorerItem(entry.Key, entry.Value));
        return new ExplorerFolder(text, AppIcons.Icons["Folder"], [.. items]);
    }

    /// <summary>Opens an embedded file in a new tab, as if it was in a package.</summary>
    /// <param name="tab">Tab with the <see cref="Explorer"/>.</param>
    /// <param name="path">Path in the <see cref="Explorer"/>.</param>
    /// <returns>False when there is no embedded file with this path.</returns>
    public static bool TryOpen(Tab tab, string path)
    {
        if (!path.StartsWith(Prefix, StringComparison.Ordinal))
        {
            return false;
        }

        var name = path[Prefix.Length..];
        using var stream = Assembly.GetManifestResourceStream(name);

        if (stream == null)
        {
            return false;
        }

        var package = new Package();
        var file = package.AddFile(name, stream);

        // Undo the lower case of AddFile
        file.FileName = Path.GetFileNameWithoutExtension(name);

        // The package closes with the tab
        using var packageContext = new VrfGuiContext("vrf_embedded.vpk", null) { CurrentPackage = package };
        tab.App.Open(new VrfGuiContext(file, packageContext), openedFrom: tab);
        return true;
    }
}
#endif
