using System.Linq;
using System.Threading;
using ValveResourceFormat.App.Drawing;
using ValveResourceFormat.App.Files;
using ValveResourceFormat.Graphs;
using ValveResourceFormat.ResourceTypes;
using ValveResourceFormat.UI.Base;

namespace ValveResourceFormat.App.Graphs;

/// <summary>Viewer for the connections between entities, with a node for each entity and a wire for each connection.</summary>
/// <param name="setup">Objects of the app that the viewer needs.</param>
/// <param name="entities">Entities of a map or an entity lump, which nobody changes.</param>
internal sealed class EntityIOGraphViewer(ViewerSetup setup, IReadOnlyList<EntityLump.Entity> entities) : GLGraphViewer(setup)
{
    protected override void BuildGraph(GraphDocument document, CancellationToken cancellationToken)
    {
        // TODO: Add the icons of the entities, the legend, and the jumps to the map
        var messages = new Progress<string>(static message => Log.Debug(nameof(EntityIOGraphViewer), message));
        EntityIOGraphBuilder.Build(document, entities, progressReporter: messages);
        document.LayoutNodesPacked(cancellationToken);
    }

    /// <summary>Gets the entities of a lump and of all child lumps, such as templates. A connection can lead into a child lump.</summary>
    public static IReadOnlyList<EntityLump.Entity> CollectEntities(VrfGuiContext vrfGuiContext, EntityLump lump)
    {
        try
        {
            return [.. EntityLumpTraversal.EnumerateEntities(lump, vrfGuiContext, Matrix4x4.Identity).Select(static traversed => traversed.Entity)];
        }
        catch (Exception e)
        {
            Log.Warn(nameof(EntityIOGraphViewer), $"Failed to traverse child entity lumps of \"{lump.Name}\" in {vrfGuiContext.DisplayPath}: {e.Message}");
            return lump.GetEntities();
        }
    }
}
