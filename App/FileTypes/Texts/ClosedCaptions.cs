using ValveResourceFormat.App.Files;
using ValveResourceFormat.App.Main;
using ValveResourceFormat.ClosedCaptions;
using ValveResourceFormat.UI.Controls;

namespace ValveResourceFormat.App.FileTypes;

/// <summary>Viewer for closed captions, as a table and as text.</summary>
/// <param name="file">Content of the file, which stays in memory for both tabs.</param>
internal sealed class ClosedCaptions(ValveResourceFormat.ClosedCaptions.ClosedCaptions file) : IViewer
{
    private static readonly TableColumn<ClosedCaption>[] Columns =
    [
        TableColumn.CreateNumber<ClosedCaption>("Hash", static caption => caption.Hash, 10),
        TableColumn.CreateNumber<ClosedCaption>("HashText", static caption => caption.HashText, 10),
        TableColumn.CreateNumber<ClosedCaption>("Blocknum", static caption => caption.Blocknum, 10),
        TableColumn.CreateNumber<ClosedCaption>("Offset", static caption => caption.Offset, 5),
        TableColumn.CreateNumber<ClosedCaption>("Length", static caption => caption.Length, 5),
        new("Text", static (caption, ref text) => text.AppendFormatted(caption.Text)),
    ];

    public static bool IsAccepted(uint magic) => magic == ValveResourceFormat.ClosedCaptions.ClosedCaptions.MAGIC;

    /// <summary>Reads all captions.</summary>
    /// <param name="vrfGuiContext">Context of the file.</param>
    public static ClosedCaptions Load(VrfGuiContext vrfGuiContext)
    {
        using var stream = vrfGuiContext.OpenFile();
        var file = new ValveResourceFormat.ClosedCaptions.ClosedCaptions();
        file.Read(vrfGuiContext.FileName, stream);
        return new ClosedCaptions(file);
    }

    public View CreateView(Tab tab)
    {
        var view = new InnerTabsView(tab);
        view.AddContent("Captions", _ => new ViewerContent.Table<ClosedCaption>([.. file.Captions], Columns));
        view.AddContent("Text", cancellationToken => KeyValuesText.Create(file.ToString().AsMemory(), cancellationToken));
        return view;
    }
}
