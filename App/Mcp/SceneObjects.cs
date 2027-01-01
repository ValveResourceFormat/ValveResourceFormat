#if DEBUG
using System.Linq;
using System.Runtime.CompilerServices;
using ValveResourceFormat.App.Viewers;
using ValveResourceFormat.Renderer;
using ValveResourceFormat.Renderer.Editor.Collision;
using ValveResourceFormat.Renderer.SceneNodes;
using ValveResourceFormat.Renderer.World;

namespace ValveResourceFormat.App.Mcp;

/// <summary>Ids and descriptions of the entities and scene nodes, for all tools that take or return them. Viewer thread only.</summary>
internal sealed class SceneObjects
{
    private readonly ConditionalWeakTable<GLWorldViewer, EntityTable> EntityTables = [];

    // A scene numbers its nodes by their place in its lists, which shifts as nodes come and go
    private readonly IdRegistry<SceneNode> NodeIds = new();

    /// <summary>Gets the entities of a map.</summary>
    /// <exception cref="ToolException">The viewer shows a single world node.</exception>
    public EntityTable GetEntities(GLWorldViewer viewer)
        => FindEntities(viewer) ?? throw new ToolException("This tab shows world geometry without a map, so it has no entities.");

    /// <summary>Gets the entities of a map, or null for a viewer without one.</summary>
    public EntityTable? FindEntities(GLSceneViewer viewer)
    {
        if (viewer is not GLWorldViewer { Map: not null } world)
        {
            return null;
        }

        var entities = EntityTables.GetOrCreateValue(world);
        entities.Update(world);
        return entities;
    }

    public int IdOf(SceneNode node) => NodeIds.IdOf(node);

    /// <summary>Gets a node of a viewer by id.</summary>
    /// <exception cref="ToolException">No node of the viewer has the id.</exception>
    public SceneNode FindNode(GLSceneViewer viewer, int id)
    {
        var node = NodeIds.Find(id);

        if (node == null || !viewer.Renderer.Scenes.Contains(node.Scene) || !node.Scene.AllNodes.Contains(node))
        {
            throw new ToolException($"No node with id {id} in this tab. An id lasts until its node leaves the scene.");
        }

        return node;
    }

    /// <summary>Gets the ids of nodes by the type of node.</summary>
    public SortedDictionary<string, List<int>> GetIdsByType(List<SceneNode> nodes)
    {
        var idsByType = new SortedDictionary<string, List<int>>(StringComparer.Ordinal);

        foreach (var node in nodes)
        {
            var type = GetTypeName(node);

            if (!idsByType.TryGetValue(type, out var ids))
            {
                ids = [];
                idsByType[type] = ids;
            }

            ids.Add(IdOf(node));
        }

        return idsByType;
    }

    private static string GetTypeName(SceneNode node) => node.GetType().Name.Replace("SceneNode", string.Empty, StringComparison.Ordinal);

    public static SpawnGroup? FindSpawnGroup(GLSceneViewer viewer, Scene scene)
        => viewer.Renderer.EntitySystem.SpawnGroupManager.FindOwnSceneGroup(scene);

    /// <summary>Describes a node for a reply.</summary>
    /// <param name="viewer">Viewer with the node.</param>
    /// <param name="entities">Entities of the map for the id of the entity, or null to leave it out.</param>
    /// <param name="node">Node to describe.</param>
    public object DescribeNode(GLSceneViewer viewer, EntityTable? entities, SceneNode node)
    {
        var bounds = node.BoundingBox.Transform(node.Scene.ToViewerWorld);
        var group = FindSpawnGroup(viewer, node.Scene);

        return new
        {
            Id = IdOf(node),
            Type = GetTypeName(node),
            node.Name,
            Entity = entities?.IdOf(node.EntityData),
            Layers = node.Layers.Select(static layer => layer.Name).ToArray(),
            Collision = (node as PhysSceneNode)?.CollisionLabels,
            SpawnGroup = group?.MapName,
            Sky = McpJson.Flag(group?.WorldGroup != null),
            Hidden = GetHiddenReason(node),
            Materials = GetMaterials(node),
            bounds.Center,
            bounds.Size,
        };
    }

    /// <summary>Gets why a node is not drawn, or null when it is.</summary>
    private static string? GetHiddenReason(SceneNode node)
    {
        if (!node.Visible)
        {
            return "not_drawn";
        }

        if (node is PhysSceneNode { Enabled: false })
        {
            return "physics_group_off";
        }

        return node.LayerEnabled ? null : "layer_off";
    }

    private static string[]? GetMaterials(SceneNode node) => node switch
    {
        MeshCollectionNode meshes => [.. meshes.RenderableMeshes.SelectMany(static mesh => mesh.DrawCalls).Select(static draw => draw.Material.Material.Name).Distinct()],
        SceneAggregate.Fragment fragment => [fragment.DrawCall.Material.Material.Name],
        _ => null,
    };

    /// <summary>Describes the mesh that was hit, or returns null for a node without meshes.</summary>
    /// <param name="node">Node with the mesh.</param>
    /// <param name="meshId">Value of <see cref="PickingTexture.PixelInfo.MeshId"/>.</param>
    public static object? DescribeMesh(SceneNode node, uint meshId)
    {
        if (node is SceneAggregate.Fragment fragment)
        {
            var material = fragment.DrawCall.Material.Material;

            return new
            {
                Index = meshId,
                Materials = new[] { material.Name },
                Shaders = new[] { material.ShaderName },
            };
        }

        if (node is not MeshCollectionNode meshes || meshes.RenderableMeshes.FirstOrDefault(mesh => mesh.MeshIndex == meshId) is not { } hit)
        {
            return null;
        }

        return new
        {
            Index = meshId,
            hit.Name,
            Materials = hit.DrawCalls.Select(static draw => draw.Material.Material.Name).Distinct().ToArray(),
            Shaders = hit.DrawCalls.Select(static draw => draw.Material.Material.ShaderName).Distinct().ToArray(),
        };
    }
}
#endif
