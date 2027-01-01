using System.Threading;
using ValveResourceFormat.App.Files;
using ValveResourceFormat.App.Main;
using ValveResourceFormat.CompiledShader;
using ValveResourceFormat.UI.Syntax;
using ValveResourceFormat.UI.Text;

namespace ValveResourceFormat.App.FileTypes;

/// <summary>Viewer for SPIR-V in a file of its own, such as an exported one.</summary>
/// <param name="document">Decompiled code.</param>
internal sealed class SpirvBinary(TextDocument document) : IViewer
{
    /// <summary>First four bytes of SPIR-V.</summary>
    private const uint Magic = 0x07230203;

    public static bool IsAccepted(uint magic) => magic == Magic;

    /// <summary>Reads and decompiles the whole file.</summary>
    /// <param name="vrfGuiContext">Context of the file, which other programs may change meanwhile.</param>
    /// <param name="cancellationToken">Token that stops the load.</param>
    public static SpirvBinary Load(VrfGuiContext vrfGuiContext, CancellationToken cancellationToken)
    {
        using var stream = vrfGuiContext.OpenFile();
        var code = new VfxShaderFileVulkan(FileBytes.Read(stream, cancellationToken)).GetDecompiledFile();
        return new SpirvBinary(new TextDocument(new TextBlock(code.AsMemory(), SyntaxLanguage.Shader, cancellationToken)));
    }

    public View CreateView(Tab tab)
    {
        var view = new InnerTabsView(tab);
        view.AddContent("SPIR-V Cross", _ => new ViewerContent.Text(document));
        return view;
    }
}
