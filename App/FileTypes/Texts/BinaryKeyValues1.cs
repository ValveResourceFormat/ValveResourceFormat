using System.Threading;
using ValveKeyValue;
using ValveResourceFormat.App.Files;
using ValveResourceFormat.App.Main;
using ValveResourceFormat.ResourceTypes;

namespace ValveResourceFormat.App.FileTypes;

/// <summary>Viewer for KeyValues 1 in the binary form, as text.</summary>
/// <param name="content">Text of the whole file.</param>
internal sealed class BinaryKeyValues1(ViewerContent.Text content) : IViewer
{
    public static bool IsAccepted(uint magic) => magic == BinaryKV1.MAGIC;

    /// <summary>Reads the whole file and writes the text.</summary>
    /// <param name="vrfGuiContext">Context of the file.</param>
    /// <param name="cancellationToken">Token that stops the load.</param>
    public static BinaryKeyValues1 Load(VrfGuiContext vrfGuiContext, CancellationToken cancellationToken)
    {
        using var stream = vrfGuiContext.OpenFile();
        var data = KVSerializer.Create(KVSerializationFormat.KeyValues1Binary).Deserialize(stream);
        return new BinaryKeyValues1(KeyValuesText.Create(data, KVSerializationFormat.KeyValues1Text, cancellationToken));
    }

    public View CreateView(Tab tab) => content.CreateView(tab);
}
