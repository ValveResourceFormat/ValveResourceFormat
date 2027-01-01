using System.Threading;
using ValveResourceFormat.App.Files;
using ValveResourceFormat.App.Main;

namespace ValveResourceFormat.App.FileTypes;

/// <summary>Viewer for face expressions, as text.</summary>
/// <param name="content">Text of the whole file.</param>
internal sealed class FlexSceneFile(ViewerContent.Text content) : IViewer
{
    public static bool IsAccepted(uint magic) => magic == ValveResourceFormat.FlexSceneFile.FlexSceneFile.MAGIC;

    /// <summary>Reads the whole file and writes the text.</summary>
    /// <param name="vrfGuiContext">Context of the file.</param>
    /// <param name="cancellationToken">Token that stops the load.</param>
    public static FlexSceneFile Load(VrfGuiContext vrfGuiContext, CancellationToken cancellationToken)
    {
        using var stream = vrfGuiContext.OpenFile();
        var file = new ValveResourceFormat.FlexSceneFile.FlexSceneFile();
        file.Read(stream);
        return new FlexSceneFile(KeyValuesText.Create(file.ToString().AsMemory(), cancellationToken));
    }

    public View CreateView(Tab tab)
    {
        var view = new InnerTabsView(tab);
        view.AddContent("Text", _ => content);
        return view;
    }
}
