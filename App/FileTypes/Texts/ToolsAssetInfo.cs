using System.Threading;
using ValveResourceFormat.App.Files;
using ValveResourceFormat.App.Main;

namespace ValveResourceFormat.App.FileTypes;

/// <summary>Viewer for the file in which the tools of a game keep their data about all assets, as text.</summary>
/// <param name="content">Text of the whole file.</param>
internal sealed class ToolsAssetInfo(ViewerContent.Text content) : IViewer
{
    public static bool IsAccepted(uint magic)
    {
        return magic is ValveResourceFormat.ToolsAssetInfo.ToolsAssetInfo.MAGIC or
               ValveResourceFormat.ToolsAssetInfo.ToolsAssetInfo.MAGIC2;
    }

    /// <summary>Reads the whole file and writes the text.</summary>
    /// <param name="vrfGuiContext">Context of the file.</param>
    /// <param name="cancellationToken">Token that stops the load between reading, writing and finding the lines.</param>
    public static ToolsAssetInfo Load(VrfGuiContext vrfGuiContext, CancellationToken cancellationToken)
    {
        var file = new ValveResourceFormat.ToolsAssetInfo.ToolsAssetInfo();

        using (var stream = vrfGuiContext.OpenFile())
        {
            file.Read(stream);
        }

        cancellationToken.ThrowIfCancellationRequested();
        return new ToolsAssetInfo(KeyValuesText.Create(file.ToString().AsMemory(), cancellationToken));
    }

    public View CreateView(Tab tab) => content.CreateView(tab);
}
