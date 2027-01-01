using System.IO;
using System.Text;
using System.Threading;
using ValveKeyValue;
using ValveResourceFormat.App.Files;
using ValveResourceFormat.App.Main;
using ValveResourceFormat.UI.Base;

namespace ValveResourceFormat.App.FileTypes;

/// <summary>Viewer for KeyValues 3 text, which shows every character of the file, and the bytes.</summary>
/// <param name="bytes">Content of the file.</param>
/// <param name="content">Text of the file.</param>
internal sealed class TextKeyValues3(byte[] bytes, ViewerContent.Text content) : IViewer
{
    // A KV3 text file opens with its encoding and format header comment: "<!-- kv3 encoding:...".
    private const uint CommentMagic = 0x2D2D213C; // "<!--"
    private const ushort Kv3Magic = 0x6B20; // " k" of " kv3"

    public static bool IsAccepted(uint magic, ushort magicSecond) => magic == CommentMagic && magicSecond == Kv3Magic;

    /// <summary>Reads the file into memory, and finds the lines of the text.</summary>
    /// <param name="vrfGuiContext">Context of the file, which other programs may change meanwhile.</param>
    /// <param name="cancellationToken">Token that stops the load.</param>
    /// <returns>Viewer of the text, or of a message for a file that is too large.</returns>
    public static IViewer Load(VrfGuiContext vrfGuiContext, CancellationToken cancellationToken)
    {
        using var stream = vrfGuiContext.OpenFile();

        if (stream.Length > Array.MaxLength)
        {
            return MessageViewer.CreateForLargeFile(stream.Length);
        }

        var bytes = FileBytes.Read(stream, cancellationToken);

        // TODO: Show the graph of an animation graph document
        try
        {
            using var parseStream = new MemoryStream(bytes, writable: false);
            KVSerializer.Create(KVSerializationFormat.KeyValues3Text).Deserialize(parseStream);
        }
        catch (Exception e) when (!cancellationToken.IsCancellationRequested)
        {
            // The text stays viewable even when it is a KV3 dialect we cannot read yet.
            Log.Warn(nameof(TextKeyValues3), $"Failed to parse {Path.GetFileName(vrfGuiContext.FileName)}: {e.Message}");
        }

        return new TextKeyValues3(bytes, KeyValuesText.Create(Encoding.UTF8.GetChars(bytes), cancellationToken));
    }

    public View CreateView(Tab tab)
    {
        var view = new InnerTabsView(tab);
        view.AddContent("KV3", _ => content);
        view.AddContent("Hex", _ => new ViewerContent.HexDump(bytes));
        return view;
    }
}
