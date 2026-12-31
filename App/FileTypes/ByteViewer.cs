using System.Globalization;
using System.IO;
using System.Threading;
using ValveResourceFormat.App.Files;
using ValveResourceFormat.App.Main;
using ValveResourceFormat.UI.Text;

namespace ValveResourceFormat.App.FileTypes;

/// <summary>Viewer for every file that no other viewer accepts.</summary>
/// <param name="bytes">Content of the file.</param>
/// <param name="document">Text of the file, or null for an empty text and for other bytes.</param>
internal sealed class ByteViewer(ReadOnlyMemory<byte> bytes, TextDocument? document) : IViewer
{
    /// <summary>Number of bytes to read between two checks for a cancel.</summary>
    private const int ChunkSize = 1 << 20;

    /// <summary>Reads the file into memory, and finds the lines of the text.</summary>
    /// <param name="vrfGuiContext">Context of the file, which other programs may change meanwhile.</param>
    /// <param name="cancellationToken">Token that stops the load.</param>
    /// <returns>Viewer of the bytes, or of a message for a file that is too large.</returns>
    public static IViewer Load(VrfGuiContext vrfGuiContext, CancellationToken cancellationToken)
    {
        using var stream = vrfGuiContext.OpenFile();

        if (stream.Length > Array.MaxLength)
        {
            return new MessageViewer(string.Create(CultureInfo.InvariantCulture, $"The file is {stream.Length:N0} bytes, which is too large to display."));
        }

        var input = Read(stream, cancellationToken);
        return new ByteViewer(input, TextDecoder.CreateDocument(input.Span, cancellationToken));
    }

    /// <summary>Reads until the end of the file, or the length at the start for a file that grows meanwhile.</summary>
    private static ReadOnlyMemory<byte> Read(Stream stream, CancellationToken cancellationToken)
    {
        var input = new byte[stream.Length];
        var length = 0;

        while (length < input.Length)
        {
            cancellationToken.ThrowIfCancellationRequested();

            var chunkSize = Math.Min(input.Length - length, ChunkSize);
            var count = stream.Read(input, length, chunkSize);

            if (count == 0)
            {
                // Another program has made the file shorter
                break;
            }

            length += count;
        }

        return input.AsMemory(0, length);
    }

    public View CreateView(Tab tab)
    {
        var view = new InnerTabsView(tab);
        view.AddContent("Hex", _ => new ViewerContent.HexDump(bytes));

        if (document != null)
        {
            var textTab = view.AddContent("Text", _ => new ViewerContent.Text(document));
            view.Select(textTab, movesFocus: false);
        }

        return view;
    }
}
