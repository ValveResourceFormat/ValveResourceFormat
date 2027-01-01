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
    /// <summary>Reads the file into memory, and finds the lines of the text.</summary>
    /// <param name="vrfGuiContext">Context of the file, which other programs may change meanwhile.</param>
    /// <param name="cancellationToken">Token that stops the load.</param>
    /// <returns>Viewer of the bytes, or of a message for a file that is too large.</returns>
    public static IViewer Load(VrfGuiContext vrfGuiContext, CancellationToken cancellationToken)
    {
        using var stream = vrfGuiContext.OpenFile();

        if (stream.Length > Array.MaxLength)
        {
            return MessageViewer.CreateForLargeFile(stream.Length);
        }

        var input = FileBytes.Read(stream, cancellationToken);
        return new ByteViewer(input, TextDecoder.CreateDocument(input, cancellationToken));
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
