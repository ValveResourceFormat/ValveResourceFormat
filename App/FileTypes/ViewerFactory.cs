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

        // Before resources, which are known only by a number that a sound can have in the same place
        if (AudioViewer.IsAccepted(magic, vrfGuiContext.FileName))
        {
            return AudioViewer.Load(vrfGuiContext, cancellationToken);
        }

        if (Resource.IsAccepted(magicResourceVersion))
        {
            return Resource.Load(vrfGuiContext, cancellationToken);
        }

        return ByteViewer.Load(vrfGuiContext, cancellationToken);
    }
}
