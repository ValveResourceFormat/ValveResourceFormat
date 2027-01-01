using System.Globalization;
using System.Linq;
using ValveResourceFormat.IO;
using ValveResourceFormat.Renderer;
using ValveResourceFormat.Renderer.Editor.Collision;
using ValveResourceFormat.Renderer.Entities;
using ValveResourceFormat.Renderer.SceneNodes;
using ValveResourceFormat.Renderer.World;
using ValveResourceFormat.ResourceTypes;

namespace ValveResourceFormat.App.Viewers;

/// <summary>Describes the nodes of a map for the details. Viewer thread only.</summary>
internal static class NodeDetails
{
    /// <summary>Describes the entity of a node, or the node when it has none.</summary>
    /// <param name="node">Node to describe.</param>
    /// <param name="entitySystem">Entities that are spawned in the map.</param>
    /// <param name="entities">All entities as they are now, in a list that nobody changes.</param>
    /// <param name="fileLoader">Loader with the files of the game.</param>
    public static ObjectDescription Describe(SceneNode node, EntitySystem entitySystem, IReadOnlyList<EntityLump.Entity> entities, IFileLoader fileLoader)
        => node.EntityData is { } entity ? DescribeEntity(entity, entitySystem, entities, fileLoader) : DescribeNode(node, entitySystem, entities, fileLoader);

    /// <summary>Describes an entity, also one without a node or from before the map was played or stopped.</summary>
    /// <inheritdoc cref="Describe"/>
    public static ObjectDescription DescribeEntity(EntityLump.Entity entity, EntitySystem entitySystem, IReadOnlyList<EntityLump.Entity> entities, IFileLoader fileLoader)
    {
        var title = $"Entity: {EntityText.GetClass(entity)}";

        if (entity.FriendlyTargetName is { Length: > 0 } name)
        {
            title += $" ({name})";
        }

        if (entitySystem.SpawnGroupManager.FindEntityGroup(entity) is { } group && (group.HasOwnScene || group.WorldGroup != null))
        {
            title += GetMapSuffix(group);
        }

        if (entitySystem.FindSpawned(entity) is not BaseModelEntity { Physics: { } physics } model)
        {
            return new ObjectDescription(title, entity, entities);
        }

        var solidType = new EntityProperty("Solid Type", model.Solid.ToString());
        return new ObjectDescription(title, entity, entities, () => [solidType, .. PhysicsDetails.ReadModel(physics, fileLoader)]);
    }

    private static ObjectDescription DescribeNode(SceneNode node, EntitySystem entitySystem, IReadOnlyList<EntityLump.Entity> entities, IFileLoader fileLoader)
    {
        var title = $"{node.GetType().Name}: {node.Name}";

        if (entitySystem.SpawnGroupManager.FindOwnSceneGroup(node.Scene) is { } group)
        {
            title += GetMapSuffix(group);
        }

        var rows = new List<EntityProperty>();
        var lastRows = new List<EntityProperty>();
        AddCommonRows(lastRows, node);

        switch (node)
        {
            case SceneAggregate.Fragment fragment:
                AddFragment(rows, fragment);
                break;

            case SceneClutter clutter:
                AddClutter(rows, clutter);
                break;

            case ModelSceneNode model:
                AddModel(rows, model);
                break;

            case PhysSceneNode collision:
                AddCollision(rows, collision);

                // The callback must not keep the node
                var physics = collision.Physics;
                var collisionGroup = collision.CollisionAttributeIndex;
                return new ObjectDescription(title, Entity: null, entities, () => [.. rows, .. PhysicsDetails.ReadGroup(physics, collisionGroup, fileLoader), .. lastRows]);
        }

        return new ObjectDescription(title, Entity: null, entities, () => [.. rows, .. lastRows]);
    }

    /// <summary>Gets the end of the title for an object of another map that this one has loaded.</summary>
    private static string GetMapSuffix(SpawnGroup group)
        => group.WorldGroup != null ? " (in 3D skybox)" : $" (in {group.MapName})";

    private static void AddFragment(List<EntityProperty> rows, SceneAggregate.Fragment fragment)
    {
        var drawCall = fragment.DrawCall;
        var triangles = drawCall.IndexCount / 3;
        var clusters = drawCall.NumMeshlets;

        AddMaterial(rows, drawCall);
        AddFile(rows, "Aggregate Model", fragment.Name);

        if (clusters > 0)
        {
            Add(rows, "Triangles / Clusters / Per Cluster", string.Create(CultureInfo.InvariantCulture, $"{triangles} / {clusters} / {triangles / clusters}"));
        }
        else
        {
            Add(rows, "Triangles", string.Create(CultureInfo.InvariantCulture, $"{triangles}"));
        }

        Add(rows, "Model Tint", FormatTint(drawCall.TintColor));
        Add(rows, "Model Alpha", FormatAlpha(drawCall.TintColor.W));

        if (fragment.TintAlpha != Vector4.One)
        {
            Add(rows, "Instance Tint", FormatTint(fragment.TintAlpha));
            Add(rows, "Final Tint", FormatTint(drawCall.TintColor * fragment.TintAlpha));
        }
    }

    private static void AddClutter(List<EntityProperty> rows, SceneClutter clutter)
    {
        var drawCalls = clutter.RenderMesh.DrawCallsOpaque;
        var triangles = drawCalls.Sum(static drawCall => drawCall.IndexCount / 3);
        var instances = clutter.InstanceTransforms.Count;

        AddFile(rows, "Clutter Model", clutter.Name);

        foreach (var drawCall in drawCalls)
        {
            AddMaterial(rows, drawCall);
        }

        Add(rows, "Instances", string.Create(CultureInfo.InvariantCulture, $"{instances}"));
        Add(rows, "Triangles", string.Create(CultureInfo.InvariantCulture, $"{(long)triangles * instances}"));
        Add(rows, "Triangles Per Instance", string.Create(CultureInfo.InvariantCulture, $"{triangles}"));
        Add(rows, "Instance Tint", FormatTint(clutter.TintAlpha));
        Add(rows, "Begin Cull Size", string.Create(CultureInfo.InvariantCulture, $"{clutter.BeginCullSize:G6}"));
        Add(rows, "End Cull Size", string.Create(CultureInfo.InvariantCulture, $"{clutter.EndCullSize:G6}"));
    }

    private static void AddModel(List<EntityProperty> rows, ModelSceneNode model)
    {
        AddFile(rows, "Model", model.Name);
        Add(rows, "Model Tint", FormatTint(model.TintAlpha));
        Add(rows, "Model Alpha", FormatAlpha(model.Alpha));

        if (model.LightingOrigin is { } origin)
        {
            Add(rows, "Custom Lighting Origin", string.Create(CultureInfo.InvariantCulture, $"{origin.X:F2} {origin.Y:F2} {origin.Z:F2}"));
        }
    }

    /// <summary>Adds the file and the labels. <see cref="PhysicsDetails"/> has the rows of the group.</summary>
    private static void AddCollision(List<EntityProperty> rows, PhysSceneNode collision)
    {
        if (collision.Name != null)
        {
            AddFile(rows, "Physics File", collision.Name);
        }

        Add(rows, "Collision", string.Join(", ", collision.CollisionLabels));
    }

    /// <summary>Adds the rows that every node has at the end.</summary>
    private static void AddCommonRows(List<EntityProperty> rows, SceneNode node)
    {
        var handshakes = node.LightingCache?.Handshakes ?? default;

        if (handshakes.HasCubeMap)
        {
            Add(rows, "Cubemap Handshake", string.Create(CultureInfo.InvariantCulture, $"{handshakes.CubeMap}"));
        }

        if (handshakes.HasLightProbeVolume)
        {
            Add(rows, "Light Probe Handshake", string.Create(CultureInfo.InvariantCulture, $"{handshakes.LightProbeVolume}"));
        }

        Add(rows, "Flags", node.Flags.ToString());
        Add(rows, "Layers", string.Join(", ", node.Layers.Select(static layer => layer.Name)));
    }

    private static void AddMaterial(List<EntityProperty> rows, DrawCall drawCall)
    {
        var material = drawCall.Material.Material;
        Add(rows, "Shader", material.ShaderName);
        AddFile(rows, "Material", material.Name);
    }

    private static void Add(List<EntityProperty> rows, string name, string? value) => rows.Add(new EntityProperty(name, value ?? string.Empty));

    /// <summary>Adds a row that leads to a file.</summary>
    private static void AddFile(List<EntityProperty> rows, string name, string? path) => rows.Add(new EntityProperty(name, path ?? string.Empty, PropertyLink.File));

    /// <summary>Formats red, green and blue from 0 to 255, or higher for a brighter color.</summary>
    private static string FormatTint(Vector4 tint)
    {
        tint *= 255f;
        return string.Create(CultureInfo.InvariantCulture, $"{tint.X:F0} {tint.Y:F0} {tint.Z:F0}");
    }

    private static string FormatAlpha(float alpha) => alpha.ToString("F6", CultureInfo.InvariantCulture);
}
