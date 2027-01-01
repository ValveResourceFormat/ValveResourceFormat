using System.Buffers.Binary;
using System.Threading;
using System.Threading.Tasks;
using ValveResourceFormat.App.Files;
using ValveResourceFormat.App.Main;
using ValveResourceFormat.App.PackageBrowser;
using ValveResourceFormat.UI.Base;

namespace ValveResourceFormat.App.FileTypes;

/// <summary>Picks the viewer for a file.</summary>
internal static class ViewerFactory
{
    /// <summary>Opens and loads a file. Call in <see cref="Job.RunLong"/>.</summary>
    /// <param name="vrfGuiContext">Context of the file.</param>
    /// <param name="cancellationToken">Token that stops the load.</param>
    public static async Task<IViewer> CreateAndLoadAsync(VrfGuiContext vrfGuiContext, CancellationToken cancellationToken)
    {
        // Empty for a file that is shorter
        var magicData = new byte[6];

        await using (var stream = vrfGuiContext.OpenFile())
        {
            if (stream.Length >= magicData.Length)
            {
                stream.ReadExactly(magicData);
            }
        }

        var magic = BinaryPrimitives.ReadUInt32LittleEndian(magicData);
        var magicResourceVersion = BinaryPrimitives.ReadUInt16LittleEndian(magicData.AsSpan(4));

        if (PackageViewer.IsAccepted(magic))
        {
            return PackageViewer.Load(vrfGuiContext, cancellationToken);
        }

        if (CompiledShader.IsAccepted(magic))
        {
            return CompiledShader.Load(vrfGuiContext, cancellationToken);
        }

        if (ClosedCaptions.IsAccepted(magic))
        {
            return ClosedCaptions.Load(vrfGuiContext);
        }

        if (ToolsAssetInfo.IsAccepted(magic))
        {
            return ToolsAssetInfo.Load(vrfGuiContext, cancellationToken);
        }

        if (FlexSceneFile.IsAccepted(magic))
        {
            return FlexSceneFile.Load(vrfGuiContext, cancellationToken);
        }

        // TODO: Add the viewers for navigation meshes and navigation spaces
        if (BinaryKeyValues3.IsAccepted(magic))
        {
            return BinaryKeyValues3.Load(vrfGuiContext, cancellationToken);
        }

        if (BinaryKeyValues2.IsAccepted(magic, vrfGuiContext.FileName))
        {
            return BinaryKeyValues2.Load(vrfGuiContext, cancellationToken);
        }

        if (BinaryKeyValues1.IsAccepted(magic))
        {
            return BinaryKeyValues1.Load(vrfGuiContext, cancellationToken);
        }

        // Before resources, which are known only by a number that a sound can have in the same place
        if (AudioViewer.IsAccepted(magic, vrfGuiContext.FileName))
        {
            return AudioViewer.Load(vrfGuiContext, cancellationToken);
        }

        if (Resource.IsAccepted(magicResourceVersion))
        {
            return Resource.Load(vrfGuiContext, cancellationToken);
        }

        if (Image.IsAccepted(magic))
        {
            return Image.Load(vrfGuiContext);
        }

        if (ImageVector.IsAccepted(vrfGuiContext.FileName))
        {
            return ImageVector.Load(vrfGuiContext);
        }

        if (SpirvBinary.IsAccepted(magic))
        {
            return SpirvBinary.Load(vrfGuiContext, cancellationToken);
        }

        if (TextKeyValues3.IsAccepted(magic, magicResourceVersion))
        {
            return TextKeyValues3.Load(vrfGuiContext, cancellationToken);
        }

        return ByteViewer.Load(vrfGuiContext, cancellationToken);
    }
}
