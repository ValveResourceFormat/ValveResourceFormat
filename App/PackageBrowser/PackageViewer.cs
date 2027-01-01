using System.IO;
using System.Linq;
using System.Threading;
using ValvePak;
using ValveResourceFormat.App.Files;
using ValveResourceFormat.App.Main;

namespace ValveResourceFormat.App.PackageBrowser;

/// <summary>Opened package. The context of the tab closes the package.</summary>
/// <param name="root">Top folder, which has the name that the tree shows for the package.</param>
internal sealed class PackageViewer(PackageFolder root) : IViewer
{
    public static bool IsAccepted(uint magic)
    {
        return magic == Package.MAGIC;
    }

    /// <summary>Opens the package in the context, and reads the folders. Mounts the game of a package on disk before.</summary>
    /// <param name="vrfGuiContext">Context of the package.</param>
    /// <param name="cancellationToken">Token that stops the load.</param>
    public static PackageViewer Load(VrfGuiContext vrfGuiContext, CancellationToken cancellationToken)
    {
        vrfGuiContext.MountGameAndSearchPaths(cancellationToken);
        return Create(vrfGuiContext, vrfGuiContext.OpenPackage());
    }

    /// <summary>Opens a package on disk in the context of an editor, and reads the folders. Mounts the game before.</summary>
    /// <inheritdoc cref="Load" path="/param"/>
    public static PackageViewer LoadForEditor(VrfGuiContext vrfGuiContext, CancellationToken cancellationToken)
    {
        vrfGuiContext.MountGameAndSearchPaths(cancellationToken);
        var package = EditedPackage.Open(vrfGuiContext.FileName);
        vrfGuiContext.CurrentPackage = package;
        return Create(vrfGuiContext, package);
    }

    /// <summary>Reads the folders of a package.</summary>
    private static PackageViewer Create(VrfGuiContext vrfGuiContext, Package package)
    {
        var fullFilePath = vrfGuiContext.FileName.AsSpan();
        var fileName = Path.GetFileName(fullFilePath);
        var parentFolder = Path.GetFileName(Path.GetDirectoryName(fullFilePath));
        var name = parentFolder.Length > 0 ? $"{parentFolder}/{fileName}" : fileName.ToString();

        var root = new PackageFolder(name, null);

        foreach (var file in package.Entries?.Values.SelectMany(static entries => entries) ?? [])
        {
            root.AddFile(file);
        }

        root.Sort();
        return new PackageViewer(root);
    }

    /// <summary>Creates a new package for an editor in the context, and mounts the search paths of the settings.</summary>
    /// <param name="vrfGuiContext">Context with the name of the package, which is no path on disk.</param>
    /// <param name="cancellationToken">Token that stops the load.</param>
    public static PackageViewer CreateEmpty(VrfGuiContext vrfGuiContext, CancellationToken cancellationToken)
    {
        vrfGuiContext.MountGameAndSearchPaths(cancellationToken);
        vrfGuiContext.CurrentPackage = new EditedPackage();

        return new PackageViewer(new PackageFolder(vrfGuiContext.FileName, null));
    }

    public View CreateView(Tab tab) => new PackageView(tab, root);
}
