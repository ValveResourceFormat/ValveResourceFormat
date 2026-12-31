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
        var package = vrfGuiContext.OpenPackage();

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

    public View CreateView(Tab tab) => new PackageView(tab, root);
}
