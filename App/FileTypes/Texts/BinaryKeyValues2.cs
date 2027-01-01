using System.IO;
using System.Text;
using System.Threading;
using Datamodel.Codecs;
using ValveResourceFormat.App.Files;
using ValveResourceFormat.App.Main;

namespace ValveResourceFormat.App.FileTypes;

/// <summary>Viewer for DMX in the text or binary form, as text.</summary>
/// <param name="content">Text of the whole file.</param>
internal sealed class BinaryKeyValues2(ViewerContent.Text content) : IViewer
{
    private const uint Magic = 0x2D2D213C; // "<!--"

    public static bool IsAccepted(uint magic, string fileName)
    {
        return magic == Magic && (fileName.EndsWith(".dmx", StringComparison.OrdinalIgnoreCase) ||
                                  fileName.EndsWith(".vmap", StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>Reads the whole file and writes the text anew.</summary>
    /// <param name="vrfGuiContext">Context of the file.</param>
    /// <param name="cancellationToken">Token that stops the load.</param>
    public static BinaryKeyValues2 Load(VrfGuiContext vrfGuiContext, CancellationToken cancellationToken)
    {
        using var stream = vrfGuiContext.OpenFile();
        using var datamodel = Datamodel.Datamodel.Load(stream, DeferredMode.Disabled);
        cancellationToken.ThrowIfCancellationRequested();

        using var output = new MemoryStream();
        datamodel.Save(output, "keyvalues2", 4);

        var text = Encoding.UTF8.GetChars(output.GetBuffer(), 0, (int)output.Length);
        return new BinaryKeyValues2(KeyValuesText.Create(text, cancellationToken));
    }

    public View CreateView(Tab tab) => content.CreateView(tab);
}
