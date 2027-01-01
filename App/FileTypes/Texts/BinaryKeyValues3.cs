using System.IO;
using System.Threading;
using ValveKeyValue;
using ValveResourceFormat.App.Files;
using ValveResourceFormat.App.Main;
using ValveResourceFormat.ResourceTypes;

namespace ValveResourceFormat.App.FileTypes;

/// <summary>Viewer for KeyValues 3 in the binary form outside of a resource, as text.</summary>
/// <param name="content">Text of the whole file.</param>
internal sealed class BinaryKeyValues3(ViewerContent.Text content) : IViewer
{
    public static bool IsAccepted(uint magic) => BinaryKV3.IsBinaryKV3(magic);

    /// <summary>Reads the whole file and writes the text.</summary>
    /// <param name="vrfGuiContext">Context of the file.</param>
    /// <param name="cancellationToken">Token that stops the load.</param>
    public static BinaryKeyValues3 Load(VrfGuiContext vrfGuiContext, CancellationToken cancellationToken)
    {
        using var stream = vrfGuiContext.OpenFile();
        using var reader = new BinaryReader(stream);

        var file = new BinaryKV3(BlockType.Undefined)
        {
            Resource = null!,
            Size = (uint)stream.Length,
        };
        file.Read(reader);

        return new BinaryKeyValues3(KeyValuesText.Create(file.Data, KVSerializationFormat.KeyValues3Text, cancellationToken));
    }

    public View CreateView(Tab tab) => content.CreateView(tab);
}
