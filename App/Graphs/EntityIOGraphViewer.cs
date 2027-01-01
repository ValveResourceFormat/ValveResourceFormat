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
        // TODO: Add the icons of the entities, and the jumps to the map
        var messages = new Progress<string>(static message => Log.Debug(nameof(EntityIOGraphViewer), message));
        EntityIOGraphBuilder.Build(document, entities, progressReporter: messages);
        AddLegend(document);
        document.LayoutNodesPacked(cancellationToken);
    }

    private static void AddLegend(GraphDocument document)
    {
        var legend = document.Legend;
        legend.Add(new("Output", EntityIOGraphBuilder.OutputHue, GraphLegendKind.Wire));
        legend.Add(new("Input", EntityIOGraphBuilder.InputHue, GraphLegendKind.Wire));
        legend.Add(new("Template spawn", EntityIOGraphBuilder.TemplateSpawnHue, GraphLegendKind.DashedWire));

        // Nodes of targets that are not in the map have no entity
        var classNames = document.Nodes.Where(static node => node.Tag is EntityLump.Entity).Select(static node => node.Subtitle!);
        legend.AddRange(EntityClassHues.Legend(classNames));

        legend.Add(new("Special target", EntityIOGraphBuilder.SpecialTargetHue));
        legend.Add(new("Unresolved target", EntityIOGraphBuilder.UnresolvedTargetHue));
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
