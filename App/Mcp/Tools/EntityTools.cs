#if DEBUG
using System.ComponentModel;
using System.ComponentModel.DataAnnotations;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using ValveResourceFormat.App.Viewers;
using ValveResourceFormat.Renderer.Entities;
using ValveResourceFormat.ResourceTypes;

namespace ValveResourceFormat.App.Mcp;

/// <summary>Tools that find, describe and control the entities of a map.</summary>
internal sealed class EntityTools(ViewerFinder viewerFinder, SceneObjects sceneObjects)
{
    [Tool("Search the entities of a map and of the spawn groups it loaded, such as its 3D sky. There is no free text 'query', and an entity must match every filter given. 'classname', 'targetname' and 'value' are case insensitive regular expressions, not wildcards: 'decal' matches anywhere, anchor with ^ and $. Returns entity ids, and 'next_offset' when more match.", Viewer = typeof(GLWorldViewer))]
    private async Task<object> FindEntities(
        [Description("Tab id. Defaults to the active tab.")] int? tab = null,
        [Description("Classname regex.")] string? classname = null,
        [Description("Targetname regex.")] string? targetname = null,
        [Description("Exact key the entity must have.")] string? key = null,
        [Description("Regex for the value of 'key', or of any key.")] string? value = null,
        [Description("True for only triggers, false for none.")] bool? trigger = null,
        [Description("True for only 3D sky entities, false for none.")] bool? sky = null,
        [Description("Only entities within 'radius' of this point.")] Vector3? near = null,
        [Description("World units from 'near'.")][Range(0, double.MaxValue)] float radius = 512f,
        [Description("Exact keys to return with each match.")] string[]? fields = null,
        [Description("An earlier 'next_offset'.")][Range(0, int.MaxValue)] int offset = 0,
        [Description("Maximum matches.")][Range(1, int.MaxValue)] int limit = 50,
        CancellationToken cancellationToken = default)
    {
        var (found, viewer) = await viewerFinder.Find<GLWorldViewer>(tab, cancellationToken).ConfigureAwait(false);

        var classnamePattern = ToolPattern.Create(classname, nameof(classname));
        var targetnamePattern = ToolPattern.Create(targetname, nameof(targetname));
        var valuePattern = ToolPattern.Create(value, nameof(value));

        // The patterns run on this thread afterwards, so that a slow one doesn't hold up drawing
        var entities = await viewerFinder.Run(found, viewer, () => ReadEntities(viewer), cancellationToken).ConfigureAwait(false);
        var matches = new List<EntityRow>();

        foreach (var entity in entities)
        {
            cancellationToken.ThrowIfCancellationRequested();

            if (sky != null && entity.IsSky != sky)
            {
                continue;
            }

            if (!ToolPattern.Matches(classnamePattern, EntityText.GetClass(entity.Data)) || !ToolPattern.Matches(targetnamePattern, entity.Data.TargetName))
            {
                continue;
            }

            if ((key != null || valuePattern != null) && !HasValue(entity.Data, key, valuePattern))
            {
                continue;
            }

            if (trigger != null && entity.IsTrigger != trigger)
            {
                continue;
            }

            if (near != null && Vector3.Distance(entity.Position, near.Value) > radius)
            {
                continue;
            }

            matches.Add(entity);
        }

        return new
        {
            Entities = matches.Skip(offset).Take(limit).Select(entity => entity.Describe(fields)).ToList(),
            Total = matches.Count,
            NextOffset = offset + limit < matches.Count ? offset + limit : (int?)null,
        };
    }

    /// <summary>Reads the state of all entities. Viewer thread only.</summary>
    private List<EntityRow> ReadEntities(GLWorldViewer viewer)
    {
        var entities = sceneObjects.GetEntities(viewer);
        var entitySystem = viewer.Renderer.EntitySystem;
        var spawned = new Dictionary<EntityLump.Entity, BaseEntity>(ReferenceEqualityComparer.Instance);

        foreach (var instance in entitySystem.Entities)
        {
            if (instance is { Data: not null, IsRemoved: false })
            {
                spawned.TryAdd(instance.Data, instance);
            }
        }

        var rows = new List<EntityRow>(entities.Count);

        for (var id = 0; id < entities.Count; id++)
        {
            rows.Add(entities.Read(id, entitySystem.SpawnGroupManager, spawned.GetValueOrDefault(entities[id].Data)));
        }

        return rows;
    }

    /// <summary>Whether an entity has a matching value.</summary>
    /// <param name="entity">Entity to search.</param>
    /// <param name="key">Key of the value, or null for any.</param>
    /// <param name="valuePattern">Pattern for the text of the value, or null for any.</param>
    private static bool HasValue(EntityLump.Entity entity, string? key, Regex? valuePattern)
    {
        foreach (var (name, value) in entity.Properties)
        {
            if (key != null && !name.Equals(key, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            if (valuePattern == null || valuePattern.IsMatch(EntityText.GetValue(value)))
            {
                return true;
            }
        }

        return false;
    }

    [Tool("Describe one entity: keyvalues, outputs, where it renders, the class it spawned as with its live state, and the ids of its scene nodes by node type.", Viewer = typeof(GLWorldViewer))]
    private async Task<object> GetEntity(
        [Description("Tab id. Defaults to the active tab.")] int? tab,
        [Description("Entity id.")] int id,
        [Description("Describe each node (name, layers, materials, bounds, why it is hidden) instead of listing ids.")] bool nodes = false,
        [Description("Case insensitive regex for the keys of the keyvalues to return. Omit for all.")] string? keys = null,
        CancellationToken cancellationToken = default)
    {
        var (found, viewer) = await viewerFinder.Find<GLWorldViewer>(tab, cancellationToken).ConfigureAwait(false);
        var keysPattern = ToolPattern.Create(keys, nameof(keys));

        var (entity, spawned, describedNodes) = await viewerFinder.Run(found, viewer, () =>
        {
            var entities = sceneObjects.GetEntities(viewer);
            var entitySystem = viewer.Renderer.EntitySystem;
            var data = entities[id].Data;
            var instance = entitySystem.FindSpawned(data);
            var row = entities.Read(id, entitySystem.SpawnGroupManager, instance);

            return (row, instance == null ? null : DescribeSpawned(instance), DescribeNodes(viewer, data, nodes));
        }, cancellationToken).ConfigureAwait(false);

        return new
        {
            Classname = EntityText.GetClass(entity.Data),
            Targetname = entity.Data.TargetName,
            entity.SpawnGroup,
            Sky = McpJson.Flag(entity.IsSky),
            entity.Position,
            Keyvalues = entity.GetValues(key => !IsNameKey(key) && ToolPattern.Matches(keysPattern, key)),
            Outputs = entity.Data.Connections?.ConvertAll(DescribeConnection),
            Spawned = spawned,
            Nodes = describedNodes,
        };
    }

    /// <summary>Whether the key is classname or targetname, which the reply names separately.</summary>
    private static bool IsNameKey(string key)
        => key.Equals("classname", StringComparison.OrdinalIgnoreCase) || key.Equals("targetname", StringComparison.OrdinalIgnoreCase);

    private static object DescribeSpawned(BaseEntity entity) => new
    {
        Class = entity.GetType().Name,
        entity.Angles,
        Velocity = entity.Velocity == Vector3.Zero ? (Vector3?)null : entity.Velocity,
        NotDrawn = McpJson.Flag(!entity.IsDrawn),
        Trigger = McpJson.Flag(entity.IsTrigger),
    };

    /// <summary>Describes the nodes of an entity, or returns null without any. Viewer thread only.</summary>
    /// <param name="viewer">Viewer of the map.</param>
    /// <param name="entity">Entity with the nodes.</param>
    /// <param name="withDetails">Whether to describe each node. Otherwise only the ids by type.</param>
    private object? DescribeNodes(GLWorldViewer viewer, EntityLump.Entity entity, bool withDetails)
    {
        var nodes = viewer.Renderer.Scenes
            .SelectMany(static scene => scene.AllNodes)
            .Where(node => ReferenceEquals(node.EntityData, entity))
            .ToList();

        if (nodes.Count == 0)
        {
            return null;
        }

        if (!withDetails)
        {
            return sceneObjects.GetIdsByType(nodes);
        }

        return nodes.ConvertAll(node => sceneObjects.DescribeNode(viewer, entities: null, node));
    }

    /// <summary>Describes a connection without the defaults: no parameter, no delay, and no limit of times.</summary>
    private static object DescribeConnection(EntityLump.Connection connection) => new
    {
        Output = connection.OutputName,
        Target = connection.TargetName,
        Input = connection.InputName,
        Parameter = connection.OverrideParam,
        Delay = connection.Delay == 0f ? (float?)null : connection.Delay,
        TimesToFire = McpJson.Positive(connection.TimesToFire),
    };

    [Tool("Queue an input for one entity of a playing world, with the player as activator. It is delivered while time runs, so step next. get_log at level debug with include 'Entity Input|unhandled input' shows the deliveries.", Viewer = typeof(GLWorldViewer))]
    private async Task<object> FireInput(
        [Description("Tab id. Defaults to the active tab.")] int? tab,
        [Description("Entity id.")] int id,
        [Description("Input name, such as Trigger.")] string input,
        [Description("Input parameter.")] string? parameter = null,
        [Description("Seconds before delivery.")][Range(0, double.MaxValue)] float delay = 0f,
        CancellationToken cancellationToken = default)
    {
        var (found, viewer) = await viewerFinder.Find<GLWorldViewer>(tab, cancellationToken).ConfigureAwait(false);

        return await viewerFinder.Run<object>(found, viewer, () =>
        {
            var instance = FindLiveEntity(viewer, id);
            var entitySystem = viewer.Renderer.EntitySystem;
            entitySystem.QueueInput(instance, input, parameter, activator: entitySystem.Player, delay: delay);
            return new { Fired = true };
        }, cancellationToken).ConfigureAwait(false);
    }

    [Tool("Fire an output of one entity of a playing world, with the player as activator. Use it for what the viewer does not simulate, such as a trigger touch or an NPC event. Step and read the log as for fire_input.", Viewer = typeof(GLWorldViewer))]
    private async Task<object> FireOutput(
        [Description("Tab id. Defaults to the active tab.")] int? tab,
        [Description("Entity id.")] int id,
        [Description("Output name from get_entity, such as OnTrigger.")] string output,
        [Description("Value for connections without their own parameter.")] string? value = null,
        CancellationToken cancellationToken = default)
    {
        var (found, viewer) = await viewerFinder.Find<GLWorldViewer>(tab, cancellationToken).ConfigureAwait(false);

        return await viewerFinder.Run<object>(found, viewer, () =>
        {
            var instance = FindLiveEntity(viewer, id);

            if (instance.Data?.Connections?.Exists(connection => connection.OutputName.Equals(output, StringComparison.OrdinalIgnoreCase)) != true)
            {
                throw new ToolException($"Entity {id} has no connections on {output}.");
            }

            var entitySystem = viewer.Renderer.EntitySystem;
            entitySystem.TriggerOutput(instance, output, entitySystem.Player, value);
            return new { Fired = true };
        }, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Finds an entity that lives in a playing map. Viewer thread only.</summary>
    /// <exception cref="ToolException">The map does not play, or the entity does not live.</exception>
    private BaseEntity FindLiveEntity(GLWorldViewer viewer, int id)
    {
        if (viewer.Simulation is not { IsPlaying: true })
        {
            throw new ToolException("The world is not playing. Set simulation to playing first.");
        }

        var data = sceneObjects.GetEntities(viewer)[id].Data;

        return viewer.Renderer.EntitySystem.FindSpawned(data) ?? throw new ToolException($"Entity {id} has no live instance.");
    }
}
#endif
