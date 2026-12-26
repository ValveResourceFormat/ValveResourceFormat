using System.IO;
using System.Threading.Tasks;
using ValvePak;
using ValveResourceFormat.App.Files;
using ValveResourceFormat.App.Main;

namespace ValveResourceFormat.App.FileTypes;

/// <summary>Creates the viewer for a file.</summary>
internal static class ViewerFactory
{
    /// <summary>Opens and loads a file on the thread pool.</summary>
    /// <param name="vrfGuiContext">Context of the file.</param>
    /// <param name="entry">Entry in the package of the parent context, or null for a file on disk.</param>
    /// <exception cref="NotSupportedException">No viewer knows the type of the file.</exception>
    public static async Task<IViewer> CreateAndLoadAsync(VrfGuiContext vrfGuiContext, PackageEntry? entry)
    {
        await using var stream = Open(vrfGuiContext, entry);

        throw new NotSupportedException("This type of file can't be opened yet.");
    }

    private static Stream Open(VrfGuiContext vrfGuiContext, PackageEntry? entry)
    {
        if (entry == null)
        {
            return new FileStream(vrfGuiContext.FileName, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        }

        var parentContext = vrfGuiContext.ParentGuiContext;
        if (parentContext?.CurrentPackage == null)
        {
            throw new InvalidDataException("Parent context or package is null");
        }

        return parentContext.CurrentPackage.GetMemoryMappedStreamIfPossible(entry);
    }
}
