using System.Threading.Tasks;
using ValveResourceFormat.App.Files;
using ValveResourceFormat.App.Main;
using ValveResourceFormat.App.Viewers;

namespace ValveResourceFormat.App.FileTypes;

/// <summary>Viewer for SVG files that are no resources.</summary>
/// <param name="image">Parsed file, which closes with the viewer.</param>
internal sealed class ImageVector(UntrustedSvg image) : IViewer
{
    public static bool IsAccepted(string fileName) => fileName.EndsWith(".svg", StringComparison.OrdinalIgnoreCase);

    /// <summary>Parses the whole file.</summary>
    /// <param name="vrfGuiContext">Context of the file, which other programs may change afterwards.</param>
    public static ImageVector Load(VrfGuiContext vrfGuiContext)
    {
        using var stream = vrfGuiContext.OpenFile();
#pragma warning disable CA2000 // The viewer closes the image
        return new ImageVector(new UntrustedSvg(stream));
#pragma warning restore CA2000
    }

    public View CreateView(Tab tab) => new TextureView(tab, new GLTextureViewer(tab.CreateViewerSetup(), image));

    public ValueTask DisposeAsync()
    {
        image.Dispose();
        return ValueTask.CompletedTask;
    }
}
