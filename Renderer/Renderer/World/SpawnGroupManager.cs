using System.IO;
using System.Linq;
using Microsoft.Extensions.Logging;
using ValveResourceFormat.Renderer.Entities;
using ValveResourceFormat.ResourceTypes;

namespace ValveResourceFormat.Renderer.World;

/// <summary>
/// Loads, spawns and unloads the <see cref="SpawnGroup"/>s of an <see cref="EntitySystem"/>, and tells their
/// listeners about it.
/// </summary>
/// <remarks>
/// <para>
/// Spawn groups are not part of the entity system: the engine loads them, and a server game system keeps what
/// the game needs of each. The entity system only creates and spawns their entities and holds the active group.
/// </para>
/// <para>
/// Nothing that draws knows spawn groups either. A group with <see cref="SpawnGroup.HasOwnScene"/> hands its
/// scene to the <see cref="Host"/> once it spawns, which draws the scene with the other scenes of the world
/// group. Unloading the group removes the scene from the host.
/// </para>
/// </remarks>
public sealed class SpawnGroupManager
{
    private readonly EntitySystem entitySystem;

    private readonly List<SpawnGroup> groups = [];

    // Loaded groups that have not spawned yet, which the next tick spawns
    private readonly List<SpawnGroup> pendingGroups = [];

    // Maps loaded into the scene of the map that placed them, whose geometry and collision stay in that scene
    // after their group unloads
    private readonly List<WorldLoader> placedWorlds = [];

    // Never reused while the game runs
    private int nameFixupCount;
    private int templateInstanceCount;

    internal SpawnGroupManager(EntitySystem entitySystem)
    {
        this.entitySystem = entitySystem;
    }

    /// <summary>Gets or sets the host that draws the scenes of the groups with a scene of their own.</summary>
    public ISceneHost? Host { get; set; }

    /// <summary>Gets the loaded spawn groups, in load order.</summary>
    public IReadOnlyList<SpawnGroup> Groups => groups;

    /// <summary>Gets the loaded groups drawn as scenes of their own, such as the 3D sky, in load order.</summary>
    public IEnumerable<SpawnGroup> OwnSceneGroups => groups.Where(static group => group.HasOwnScene);

    /// <summary>Finds the group with a scene of its own that draws a scene.</summary>
    /// <param name="scene">The scene to look for.</param>
    /// <returns>The first group drawn as that scene, or <see langword="null"/>.</returns>
    public SpawnGroup? FindOwnSceneGroup(Scene scene)
        => OwnSceneGroups.FirstOrDefault(group => group.Scene == scene);

    /// <summary>Finds the group an entity belongs to, which is the last loaded group listing it.</summary>
    /// <param name="entity">The entity to look for.</param>
    /// <returns>The last group listing the entity, or <see langword="null"/>.</returns>
    public SpawnGroup? FindEntityGroup(EntityLump.Entity entity)
        => groups.FindLast(group => group.Entities.Contains(entity));

    /// <summary>Finds a spawned group by the world it spawns from, comparing the names as paths.</summary>
    /// <param name="worldName">The world, such as <c>maps/stages/lms_stage1</c>.</param>
    /// <returns>The first group loaded from it, or <see langword="null"/>.</returns>
    public SpawnGroup? FindSpawnGroupByWorldName(string worldName)
        => groups.Find(group => group.IsSpawned && group.MapName.Equals(worldName, StringComparison.OrdinalIgnoreCase));

    /// <summary>
    /// Loads a spawn group as its loader described it. Nothing of it spawns until
    /// <see cref="SynchronouslySpawnGroup"/> is called, or the next tick otherwise.
    /// </summary>
    /// <param name="group">The group to load, which loads only once.</param>
    public void LoadSpawnGroup(SpawnGroup group)
    {
        ArgumentNullException.ThrowIfNull(group);

        if (group.IsLoaded || group.IsSpawned)
        {
            throw new InvalidOperationException($"Spawn group '{group.MapName}' has been loaded already.");
        }

        group.IsLoaded = true;
        groups.Add(group);
        pendingGroups.Add(group);
    }

    /// <summary>Makes a loaded spawn group a child of another. Unloading the parent unloads the child.</summary>
    /// <param name="parent">The group to unload the child with.</param>
    /// <param name="child">The group to unload with the parent.</param>
    public void AddChildSpawnGroup(SpawnGroup parent, SpawnGroup child)
    {
        ThrowIfNotLoaded(parent);
        ThrowIfNotLoaded(child);

        parent.Children.Add(child);
    }

    /// <summary>Calls back once a loaded spawn group has spawned, with the entities it spawned.</summary>
    /// <param name="group">The group to wait for.</param>
    /// <param name="onFinished">Called with the entities spawned, in the order the listeners were added.</param>
    public void ListenForSpawnGroupToFinish(SpawnGroup group, Action<IReadOnlyList<BaseEntity>> onFinished)
    {
        ThrowIfNotLoaded(group);
        ArgumentNullException.ThrowIfNull(onFinished);

        group.FinishListeners.Add(onFinished);
    }

    /// <summary>
    /// Gets the group for entities spawned in code: the active one, or a default group in the main scene when none
    /// is active. The engine always has an active group, that of the map. The default one goes with the entities
    /// of the map, and the next map to load becomes the active group in its place.
    /// </summary>
    internal SpawnGroup GetActiveOrDefaultGroup()
    {
        if (entitySystem.ActiveSpawnGroup is { } active)
        {
            return active;
        }

        var group = groups.Find(static group => group.IsDefault);

        if (group == null)
        {
            var scene = entitySystem.MainScene
                ?? throw new InvalidOperationException("No spawn group is active and the entity system has no main scene.");

            // Has no world to spawn from
            group = new SpawnGroup(string.Empty, scene, Matrix4x4.Identity)
            {
                DescriptiveName = "Default",
                IsDefault = true,
                IsLoaded = true,
                IsSpawned = true,
            };

            groups.Add(group);
        }

        entitySystem.ActiveSpawnGroup = group;

        return group;
    }

    internal void ThrowIfNotLoaded(SpawnGroup group)
    {
        ArgumentNullException.ThrowIfNull(group);

        if (!group.IsLoaded || !groups.Contains(group))
        {
            throw new InvalidOperationException($"Spawn group '{group.MapName}' is not loaded into this entity system.");
        }
    }

    /// <summary>
    /// Spawns a loaded spawn group there and then, rather than on the next tick. The group gets its world first,
    /// see <see cref="AcquireWorld"/>, then its entities spawn from it.
    /// </summary>
    /// <param name="group">The group to spawn. Nothing happens if it is not loaded or has spawned.</param>
    public void SynchronouslySpawnGroup(SpawnGroup group)
    {
        ArgumentNullException.ThrowIfNull(group);

        if (!group.IsLoaded || group.IsSpawned)
        {
            return;
        }

        group.IsSpawned = true;
        pendingGroups.Remove(group);

        group.World ??= AcquireWorld(group);

        var spawned = group.World is { } world ? SpawnGroupLoader.Spawn(entitySystem, group, world) : [];

        FinishSpawnGroup(group, spawned);

        if (group.HasOwnScene && group.World != null)
        {
            Host?.AddScene(group.Scene);
        }

        if (group.Owner is { } owner)
        {
            MergeIntoOwner(group, owner);
        }
    }

    /// <summary>
    /// Gives a group the world it spawns from, the one place that decides whether a world loads. As in the engine,
    /// a group naming an entity lump shares the loaded world of that name in its world group, and one spawning a
    /// whole map loads a world of its own.
    /// </summary>
    /// <remarks>
    /// The engine loads the world of a lump group when none is loaded; the viewer only spawns lumps of worlds it
    /// shows. A whole map that an earlier group left in the same scene at the same place is spawned from again
    /// instead of loading twice, as when the entities of the map spawn again. A world loaded here has its lighting;
    /// its meshes and collision follow its entities, see <see cref="WorldLoader.LoadAfterEntities"/>.
    /// </remarks>
    /// <returns>The world, or <see langword="null"/> when there is none to spawn from.</returns>
    private WorldLoader? AcquireWorld(SpawnGroup group)
    {
        if (group.EntityLumpName != null)
        {
            var loaded = FindLoadedWorld(group.WorldGroup, group.MapName);

            if (loaded == null)
            {
                entitySystem.Logger.LogWarning("Spawn group '{DescriptiveName}' found no loaded world named '{MapName}'", group.DescriptiveName, group.MapName);
            }

            return loaded;
        }

        if (placedWorlds.Find(world => world.Scene == group.Scene && world.RootTransform == group.Transform
            && world.MapName.Equals(group.MapName, StringComparison.OrdinalIgnoreCase)) is { } placed)
        {
            return placed;
        }

        var loadedWorld = LoadWorld(group);

        if (loadedWorld is { OwnsScene: false })
        {
            placedWorlds.Add(loadedWorld);
        }

        return loadedWorld;
    }

    // Loads the map of a group at the group's transform. A group with a scene of its own keeps the map package
    // mounted until it unloads, even when the map failed to load.
    private WorldLoader? LoadWorld(SpawnGroup group)
    {
        var fileLoader = entitySystem.RendererContext.FileLoader;

        if (group.MountedMapPackage == null)
        {
            var mapPackage = $"{group.MapName}.vpk";

            if (!fileLoader.TryMountMapPackage(mapPackage))
            {
                return null;
            }

            group.MountedMapPackage = mapPackage;
        }

        WorldLoader? world = null;

        try
        {
            world = WorldLoader.LoadSpawnGroupWorld($"{group.MapName}.vmap", group.Scene, entitySystem, group.Transform, ownsScene: group.HasOwnScene);
        }
        catch (FileNotFoundException e)
        {
            entitySystem.Logger.LogWarning("Not loading '{MapName}': {Message}", group.MapName, e.Message);
        }

        // A prefab joins the scene of the map that placed it and needs no map package once loaded
        if (!group.HasOwnScene)
        {
            fileLoader.UnmountMapPackage(group.MountedMapPackage);
            group.MountedMapPackage = null;
        }

        return world;
    }

    // Once a group whose entities joined an owner has spawned, the owner takes over its child groups and the
    // group unloads, as nothing is left in it. Without this every point_template instance would stay loaded with the world.
    private void MergeIntoOwner(SpawnGroup group, SpawnGroup owner)
    {
        owner.Children.AddRange(group.Children);
        group.Children.Clear();

        UnloadSpawnGroup(group);
    }

    // Called once a group's entities have spawned and activated
    private static void FinishSpawnGroup(SpawnGroup group, IReadOnlyList<BaseEntity> spawned)
    {
        // A listener may load groups of its own, which listen for themselves
        var listeners = group.FinishListeners.ToArray();
        group.FinishListeners.Clear();

        foreach (var listener in listeners)
        {
            listener(spawned);
        }
    }

    // A group loaded asynchronously spawns on the tick after it loads
    internal void SpawnPendingGroups()
    {
        if (pendingGroups.Count == 0)
        {
            return;
        }

        foreach (var group in pendingGroups.ToArray())
        {
            SynchronouslySpawnGroup(group);
        }
    }

    /// <summary>
    /// Makes a loaded spawn group the active one. A <c>point_template</c> set to insert into the active group
    /// adds its entities to that group.
    /// </summary>
    /// <param name="group">The group to activate.</param>
    public void PerformActivateSpawnGroup(SpawnGroup group)
    {
        ThrowIfNotLoaded(group);

        entitySystem.ActiveSpawnGroup = group;
    }

    /// <summary>
    /// Unloads a spawn group: its children first, then every entity it owns, then its scene and collision when
    /// it has a scene of its own.
    /// </summary>
    /// <param name="group">The group to unload. Nothing happens if it is not loaded.</param>
    public void UnloadSpawnGroup(SpawnGroup group)
    {
        ArgumentNullException.ThrowIfNull(group);

        if (!group.IsLoaded)
        {
            return;
        }

        group.IsLoaded = false;
        group.FinishListeners.Clear();
        pendingGroups.Remove(group);

        for (var i = group.Children.Count - 1; i >= 0; i--)
        {
            UnloadSpawnGroup(group.Children[i]);
        }

        group.Children.Clear();

        // The entities of a group with an owner belong to the owner
        if (group.Owner == null)
        {
            var entities = entitySystem.Entities;

            for (var i = 0; i < entities.Count; i++)
            {
                if (entities[i].SpawnGroup == group)
                {
                    entitySystem.Remove(entities[i]);
                }
            }
        }

        groups.Remove(group);

        // The engine keeps a stale handle instead
        if (entitySystem.ActiveSpawnGroup == group)
        {
            entitySystem.ActiveSpawnGroup = null;
        }

        ReleaseOwnScene(group);
    }

    // Removes the scene from the host when the group handed it over on spawning, or disposes the scene when the
    // group failed to spawn. Also unmounts the map package mounted for the group
    private void ReleaseOwnScene(SpawnGroup group)
    {
        if (!group.HasOwnScene)
        {
            return;
        }

        // The prefabs it placed go with its scene
        placedWorlds.RemoveAll(world => world.Scene == group.Scene);

        if (group.World != null)
        {
            // Only the group's own collision; the world group keeps its physics world
            entitySystem.GetPhysicsWorld(group.WorldGroup).Remove(group.Scene);
            Host?.RemoveScene(group.Scene);
        }
        else
        {
            group.Scene.Dispose();
        }

        if (group.MountedMapPackage is { } mapPackage)
        {
            entitySystem.RendererContext.FileLoader.UnmountMapPackage(mapPackage);
            group.MountedMapPackage = null;
        }
    }

    // Forgets every group once their entities are gone, releasing the scenes of their own
    internal void Clear()
    {
        foreach (var group in groups)
        {
            group.IsLoaded = false;
            ReleaseOwnScene(group);
        }

        groups.Clear();
        pendingGroups.Clear();
        nameFixupCount = 0;
        templateInstanceCount = 0;
    }

    // Forgets the maps left in scenes once the scenes are emptied and the collision is dropped
    internal void ForgetPlacedWorlds() => placedWorlds.Clear();

    // Number for the next placed map that prefixes its entity names
    internal int NextNameFixupIndex() => ++nameFixupCount;

    // Number for the next point_template instance that suffixes its entity names. The engine never resets its
    // counter; this one restarts with the world, so the names repeat when the world spawns again.
    internal int NextTemplateInstanceIndex() => ++templateInstanceCount;

    // A map placed more than once in a world group is found as the first one loaded
    internal WorldLoader? FindLoadedWorld(string? worldGroup, string mapName)
        => FindLoadedWorld(world => world.Scene.WorldGroup == worldGroup && world.MapName.Equals(mapName, StringComparison.OrdinalIgnoreCase));

    // A template's world is found by name alone, in any world group
    internal EntityLump? GetEntityLumpForTemplate(string worldName, string lumpName)
        => FindLoadedWorld(world => world.MapName.Equals(worldName, StringComparison.OrdinalIgnoreCase))?.FindEntityLump(lumpName);

    // Searches the worlds loaded by groups that spawn a whole map, not by groups that spawn a lump
    private WorldLoader? FindLoadedWorld(Predicate<WorldLoader> match)
    {
        foreach (var group in groups)
        {
            if (group is { EntityLumpName: null, World: { } world } && match(world))
            {
                return world;
            }
        }

        return null;
    }
}
