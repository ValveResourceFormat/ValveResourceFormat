#if DEBUG
using ValveResourceFormat.App.Viewers;
using ValveResourceFormat.Renderer.Entities;
using ValveResourceFormat.Renderer.World;
using ValveResourceFormat.ResourceTypes;

namespace ValveResourceFormat.App.Mcp;

/// <summary>
/// Entities of a map and of the spawn groups loaded with it, such as the 3D sky. The id of an entity is the index here.
/// Viewer thread only.
/// </summary>
internal sealed class EntityTable
{
    private readonly List<(EntityLump.Entity Data, SpawnGroup? Group)> Entities = [];
    private readonly Dictionary<EntityLump.Entity, int> Ids = new(ReferenceEqualityComparer.Instance);

    public int Count => Entities.Count;

    /// <summary>Gets an entity, and the spawn group with a separate scene that it belongs to, or null for the map.</summary>
    /// <exception cref="ToolException">No entity has the id.</exception>
    public (EntityLump.Entity Data, SpawnGroup? Group) this[int id]
    {
        get
        {
            if (id < 0 || id >= Entities.Count)
            {
                throw new ToolException($"No entity with id {id}. find_entities lists the entities.");
            }

            return Entities[id];
        }
    }

    /// <summary>Gets the id of an entity, or null for none. The viewer creates some without an id, such as the player.</summary>
    public int? IdOf(EntityLump.Entity? entity)
    {
        if (entity != null && Ids.TryGetValue(entity, out var id))
        {
            return id;
        }

        return null;
    }

    /// <summary>Reads the state of an entity.</summary>
    /// <param name="id">Index in this table.</param>
    /// <param name="groups">Spawn groups of the map.</param>
    /// <param name="spawned">Entity that it spawned as, or null.</param>
    public EntityRow Read(int id, SpawnGroupManager groups, BaseEntity? spawned)
    {
        var (data, group) = this[id];
        var placement = group;

        // An entity that never spawned is placed by the last group that lists it, such as a prefab
        if (placement == null && spawned == null)
        {
            placement = groups.FindEntityGroup(data);
        }

        var position = EntitySystem.GetViewerOrigin(data, placement, spawned);
        var isTrigger = spawned?.IsTrigger == true || EntityText.GetClass(data).StartsWith("trigger_", StringComparison.OrdinalIgnoreCase);

        return new EntityRow(id, data, group?.MapName, group?.WorldGroup != null, position, isTrigger);
    }

    /// <summary>Adds what has loaded since the last call. The entities of the map come first.</summary>
    /// <param name="viewer">Viewer of the map, always the same one.</param>
    public void Update(GLWorldViewer viewer)
    {
        var mapEntities = viewer.GetEntities();

        // Play and Stop parse the entities again, in the same order, so the ids stay the same
        if (mapEntities.Count > 0 && !Ids.ContainsKey(mapEntities[0]))
        {
            Entities.Clear();
            Ids.Clear();
        }

        Add(mapEntities, null);

        foreach (var group in viewer.Renderer.EntitySystem.SpawnGroupManager.OwnSceneGroups)
        {
            Add(group.Entities, group);
        }
    }

    private void Add(IReadOnlyList<EntityLump.Entity> entities, SpawnGroup? group)
    {
        foreach (var entity in entities)
        {
            if (Ids.TryAdd(entity, Entities.Count))
            {
                Entities.Add((entity, group));
            }
        }
    }
}
#endif
