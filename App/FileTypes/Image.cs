using System.IO;
using System.Threading.Tasks;
using SkiaSharp;
using ValveResourceFormat.App.Files;
using ValveResourceFormat.App.Main;
using ValveResourceFormat.App.Viewers;

namespace ValveResourceFormat.App.FileTypes;

/// <summary>Viewer for PNG, JPG and GIF files that are no resources. Shows the first frame of an animation.</summary>
/// <param name="bitmap">Whole image, so that the file is not held open. The texture viewer disposes the pixels after the upload.</param>
internal sealed class Image(SKBitmap bitmap) : IViewer
{
    public static bool IsAccepted(uint magic)
    {
        return magic == 0x474E5089 || /* png */
               magic << 8 == 0xFFD8FF00 || /* jpg */
               magic << 8 == 0x46494700; /* gif */
    }

    /// <summary>Decodes the whole file.</summary>
    /// <param name="vrfGuiContext">Context of the file, which other programs may change afterwards.</param>
    public static Image Load(VrfGuiContext vrfGuiContext)
    {
        using var stream = vrfGuiContext.OpenFile();
        using var codec = SKCodec.Create(stream) ?? throw new InvalidDataException("Failed to decode image");

        // A gray image would get a single channel
        var info = codec.Info.WithColorType(SKColorType.Bgra8888).WithAlphaType(SKAlphaType.Unpremul);
        return new Image(SKBitmap.Decode(codec, info));
    }

    public View CreateView(Tab tab) => new TextureView(tab, new GLTextureViewer(tab.CreateViewerSetup(), bitmap));

    public ValueTask DisposeAsync()
    {
        bitmap.Dispose();
        return ValueTask.CompletedTask;
    }
}
