using System.Diagnostics.CodeAnalysis;
using System.IO;
using Microsoft.Extensions.Logging;
using ValveResourceFormat.IO;
using ValveResourceFormat.Renderer.SceneEnvironment;
using ValveResourceFormat.Renderer.World;
using ValveResourceFormat.ResourceTypes;
using ValveResourceFormat.Serialization.KeyValues;
using Entity = ValveResourceFormat.ResourceTypes.EntityLump.Entity;

namespace ValveResourceFormat.Renderer.Entities;

/// <summary>
/// The target of an authored entity I/O connection: a name and its type.
/// </summary>
/// <param name="Name">
/// The target name. May hold <c>*</c> and <c>?</c> wildcards, or be a <c>!</c> name that stands
/// for an entity in the firing chain.
/// </param>
/// <param name="Type">Whether the name is a targetname or a classname.</param>
public readonly record struct EntityIOTarget(string Name, EntityIOTargetType Type);

/// <summary>
/// Owns the living entities, runs them on a fixed tick, and carries the entity I/O queue.
/// </summary>
/// <remarks>
/// Entities tick at <see cref="TickInterval"/>, not once per frame. A frame runs the ticks it owes, up to
/// <see cref="MaxTicksPerFrame"/>, so a hitch cannot make simulating take longer than drawing.
/// </remarks>
public sealed class EntitySystem
{
    /// <summary>The fixed simulation tick, 64 per second.</summary>
    public const float TickInterval = 1f / 64f;

    // Unlike in game, where a zero-delay cycle hangs, a viewer must survive one in someone else's map.
    // Far above real wiring (a large jailbreak map has under two thousand connections in total and a
    // tick delivers a few dozen), so hitting it means a cycle.
    private const int MaxInputsPerTick = 100_000;

    /// <summary>The most ticks one frame may run before the leftover time is dropped.</summary>
    public const int MaxTicksPerFrame = 8;

    /// <summary>Gets the shared renderer context this world loads and logs through.</summary>
    public RendererContext RendererContext { get; }

    /// <summary>
    /// Gets the physics world of the main world group, which every trace is made against. It holds the
    /// world physics of every spawn group loaded into that group.
    /// </summary>
    public PhysicsWorld PhysicsWorld { get; } = new();

    // Other world groups, such as a 3D sky, have a physics world of their own that nothing traces
    private readonly Dictionary<string, PhysicsWorld> worldGroupPhysicsWorlds = [];

    /// <summary>Gets the physics world of a world group, creating it on first use.</summary>
    /// <param name="worldGroup">The world group, or <see langword="null"/> for the main one.</param>
    public PhysicsWorld GetPhysicsWorld(string? worldGroup)
    {
        if (worldGroup == null)
        {
            return PhysicsWorld;
        }

        if (!worldGroupPhysicsWorlds.TryGetValue(worldGroup, out var physicsWorld))
        {
            physicsWorld = new PhysicsWorld();
            worldGroupPhysicsWorlds.Add(worldGroup, physicsWorld);
        }

        return physicsWorld;
    }

    /// <summary>Gets the loader for entity models and physics.</summary>
    public IFileLoader FileLoader => RendererContext.FileLoader;

    private Dictionary<string, CurveLightStyle>? lightStyles;

    /// <summary>Gets the light styles of the game by name.</summary>
    internal IReadOnlyDictionary<string, CurveLightStyle> LightStyles => lightStyles ??= CurveLightStyle.LoadAll(FileLoader);

    /// <summary>Gets the logger for entity problems.</summary>
    public ILogger Logger => RendererContext.Logger;

    /// <summary>Gets or sets whether every delivered and unhandled input is written to the debug log.</summary>
    public static bool LogInputs { get; set; }

    /// <summary>Gets every living entity, in spawn order.</summary>
    public IReadOnlyList<BaseEntity> Entities => entities;

    internal List<SkyCameraVolume> SkyCameraVolumes { get; } = [];

    /// <summary>
    /// Gets or sets whether the world is simulated. When off the ticks stop, so nothing thinks, moves,
    /// touches or fires entity I/O. Spawned entities stay in the scene and stay drawn.
    /// </summary>
    public bool Enabled { get; set; } = true;

    /// <summary>Gets the player, once one has been spawned into this world.</summary>
    public PlayerEntity? Player { get; private set; }

    /// <summary>
    /// Gets or sets the tool visuals drawn for entities in addition to what the game shows, or
    /// <see langword="null"/> to draw none. Set before a world is loaded, as entities build their nodes when they spawn.
    /// </summary>
    public IEntityToolVisuals? ToolVisuals { get; set; }

    /// <summary>
    /// Gets the world entity at the root of the hierarchy, once a map has loaded. A trace that hits the
    /// static world reports it as the entity hit.
    /// </summary>
    public WorldEntity? World { get; private set; }

    /// <summary>Gets the current simulation time in seconds.</summary>
    public float CurrentTime { get; private set; }

    /// <summary>Rounds a time onto the nearest tick.</summary>
    /// <remarks>
    /// Rounding up to the first tick at or after the time would make a repeating 0.1s think run every 7
    /// ticks instead of 6, about a sixth slow.
    /// </remarks>
    /// <returns>The time of the nearest tick.</returns>
    public static float SnapToTick(float time) => (int)(0.5f + (time / TickInterval)) * TickInterval;

    /// <summary>Gets the number of ticks simulated so far.</summary>
    public int TickCount { get; private set; }

    /// <summary>
    /// Gets how far the current frame sits between the last two simulated ticks, in [0, 1). Entities
    /// interpolate their render transform across it so movement is smooth at any framerate.
    /// </summary>
    public float InterpolationFraction => tickAccumulator / TickInterval;

    // Walked by index: thinks, inputs and touch handlers may spawn or remove entities mid-walk, and one
    // spawned mid-walk is meant to be reached
    private readonly List<BaseEntity> entities = [];
    private readonly List<BaseEntity> parented = [];

    private readonly Dictionary<string, List<BaseEntity>> entitiesByName = [];
    private static readonly List<BaseEntity> NoEntities = [];

    private readonly PriorityQueue<QueuedInput, (float FireTime, long Sequence)> inputQueue = new();
    private bool warnedAboutRunawayInputs;
    private readonly HashSet<BaseEntity> playerImpacts = [];
    private long sequence;
    private float tickAccumulator;
    private bool hasRemovedEntities;

    /// <summary>
    /// Initializes an entity world. Prefer <see cref="Renderer.EntitySystem"/> over constructing one.
    /// </summary>
    /// <param name="context">The shared renderer context entities load and log through.</param>
    /// <param name="mainScene">The scene of the entities spawned in code while no map is loaded.</param>
    public EntitySystem(RendererContext context, Scene? mainScene = null)
    {
        ArgumentNullException.ThrowIfNull(context);

        RendererContext = context;
        MainScene = mainScene;
        TempEntities = new TempEntities(this);
        SpawnGroupManager = new SpawnGroupManager(this);
    }

    /// <summary>Gets the one-shot effects that have no entity of their own, such as bullet impacts.</summary>
    public TempEntities TempEntities { get; }

    /// <summary>Gets the manager that loads, spawns and unloads the spawn groups the entities come from.</summary>
    public SpawnGroupManager SpawnGroupManager { get; }

    // The scene of the default spawn group
    internal Scene? MainScene { get; }

    /// <summary>
    /// Gets the active spawn group, set by <see cref="SpawnGroupManager.PerformActivateSpawnGroup"/>. A
    /// <c>point_template</c> set to insert into the active spawn group gives its entities to that group.
    /// The map becomes active once it has spawned, and none is active once the active one unloads.
    /// </summary>
    public SpawnGroup? ActiveSpawnGroup { get; internal set; }

    /// <summary>
    /// Gets the <c>skybox_reference</c> whose 3D sky is drawn, the last to activate, or <see langword="null"/>.
    /// </summary>
    public SkyboxReference? ActiveSkyboxReference { get; internal set; }

    /// <summary>
    /// Creates the entity for a map entity's keyvalues and puts it in the world, to be spawned with the rest of
    /// its spawn group by <see cref="SpawnEntities"/>. An unimplemented classname becomes a
    /// <see cref="GenericModelEntity"/> or <see cref="GenericEntity"/>, which only draw themselves.
    /// </summary>
    /// <param name="data">The entity's keyvalues.</param>
    /// <param name="spawnGroup">The spawn group spawning it.</param>
    /// <returns>
    /// The created entity, or <see langword="null"/> if the keyvalues name no classname or a <c>worldspawn</c>.
    /// </returns>
    internal BaseEntity? CreateEntity(Entity data, SpawnGroup spawnGroup)
    {
        var entity = EntityFactory.Create(this, new EntitySpawnInfo(data, spawnGroup));

        if (entity != null)
        {
            Add(entity);
        }

        return entity;
    }

    /// <summary>
    /// Creates an entity from keyvalues, then spawns and activates it at once in a loaded spawn group. The entity
    /// is removed with the group. As in game, the origin and angles are in the world, while the entities of a map
    /// are moved by the placement of their group.
    /// </summary>
    /// <param name="data">The entity's keyvalues.</param>
    /// <param name="spawnGroup">
    /// The spawn group the entity joins, or <see langword="null"/> for the active one. While no group is active,
    /// that is a default group in the main scene.
    /// </param>
    /// <returns>
    /// The entity, or <see langword="null"/> if the keyvalues name no classname or a <c>worldspawn</c>.
    /// </returns>
    public BaseEntity? SpawnEntity(Entity data, SpawnGroup? spawnGroup = null)
    {
        ArgumentNullException.ThrowIfNull(data);

        spawnGroup ??= SpawnGroupManager.GetActiveOrDefaultGroup();

        var owner = spawnGroup.Owner ?? spawnGroup;
        SpawnGroupManager.ThrowIfNotLoaded(owner);

        SpawnWorld(MainScene ?? owner.Scene);

        var unplaced = new SpawnGroup(spawnGroup.MapName, spawnGroup.Scene, Matrix4x4.Identity)
        {
            Owner = owner,
            NameFixup = spawnGroup.NameFixup,
            Layers = spawnGroup.Layers,
        };

        var entity = CreateEntity(data, unplaced);

        if (entity == null)
        {
            return null;
        }

        try
        {
            SpawnEntities([entity]);
        }
        catch
        {
            Remove(entity);
            throw;
        }

        return entity;
    }

    /// <summary>
    /// Spawns and then activates a batch of entities created by <see cref="CreateEntity"/>. A spawn group
    /// does this once the groups it placed have finished.
    /// </summary>
    /// <param name="batch">The entities, in the order they were created.</param>
    internal void SpawnEntities(List<BaseEntity> batch)
    {
        // Move parents first, so every entity spawns and activates seeing the finished hierarchy
        foreach (var entity in batch)
        {
            ResolveMoveParentChain(entity);
        }

        // Shallowest in the hierarchy first, as in game, so a parent has spawned and placed itself before its
        // children spawn local to it. The game also orders each depth by class, which is not done here.
        var spawning = new HashSet<BaseEntity>(batch);

        foreach (var entity in batch)
        {
            if (entity.MoveParent == null && spawning.Remove(entity))
            {
                Spawn(entity);
            }
        }

        // By index, as a Spawn may spawn a group of its own
        for (var i = 0; i < parented.Count; i++)
        {
            if (spawning.Remove(parented[i]))
            {
                Spawn(parented[i]);
            }
        }

        foreach (var entity in batch)
        {
            if (!entity.IsRemoved)
            {
                entity.Activate();
            }
        }
    }

    private static void Spawn(BaseEntity entity)
    {
        if (entity.IsRemoved)
        {
            return;
        }

        try
        {
            entity.Spawn();
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            throw EntityException(entity.Data, entity.Classname, e);
        }
    }

    internal static InvalidDataException EntityException(Entity? data, string classname, Exception inner)
    {
        var id = data?.GetStringProperty("hammeruniqueid", string.Empty);

        return new InvalidDataException($"Failed to process entity '{classname}' (hammeruniqueid={id})", inner);
    }

    /// <summary>Puts the player into the world, replacing any already spawned.</summary>
    /// <returns>The player entity.</returns>
    public PlayerEntity SpawnPlayer(IPlayerController controller, Scene scene)
    {
        if (Player != null)
        {
            Remove(Player);
        }

        Player = new PlayerEntity(this, scene, controller);
        Player.Spawn();
        Add(Player);
        scene.Player = Player;

        return Player;
    }

    private void Add(BaseEntity entity)
    {
        entity.Owner ??= World;

        entities.Add(entity);

        if (!string.IsNullOrEmpty(entity.TargetName))
        {
            var key = NameKey(entity.TargetName);

            if (!entitiesByName.TryGetValue(key, out var named))
            {
                named = [];
                entitiesByName.Add(key, named);
            }

            named.Add(entity);
        }
    }

    // Created before the first entity of a map or of code, so it owns them all. Stays until Clear.
    internal void SpawnWorld(Scene scene)
    {
        if (World != null)
        {
            return;
        }

        World = new WorldEntity(this, scene);
        World.Spawn();
        Add(World);
    }

    private readonly Dictionary<string, EntityCreator> registeredCreators = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Adds an entity class of the application to this world, or replaces the renderer's own of that classname.
    /// Register before the map that uses it loads.
    /// </summary>
    /// <param name="classname">The classname in the keyvalues.</param>
    /// <param name="creator">Constructs the entity.</param>
    public void RegisterEntity(string classname, EntityCreator creator)
    {
        ArgumentException.ThrowIfNullOrEmpty(classname);
        ArgumentNullException.ThrowIfNull(creator);

        registeredCreators[classname] = creator;
    }

    internal bool TryGetRegisteredCreator(string classname, [NotNullWhen(true)] out EntityCreator? creator)
        => registeredCreators.TryGetValue(classname, out creator);

    /// <summary>Adds an entity built in code rather than from map keyvalues.</summary>
    public void AddEntity(BaseEntity entity) => Add(entity);

    // Lists the entity in parented behind its whole parent chain, the order children tick and draw in
    internal void ResolveMoveParentChain(BaseEntity entity)
    {
        if (entity.IsMoveParentResolved)
        {
            return;
        }

        entity.ResolveMoveParent();

        if (entity.MoveParent != null)
        {
            parented.Add(entity);
        }
    }

    /// <summary>
    /// Notify every entity a round started.
    /// </summary>
    public void StartRound()
    {
        for (var i = 0; i < entities.Count; i++)
        {
            if (!entities[i].IsRemoved)
            {
                entities[i].RoundStart();
            }
        }
    }

    /// <summary>Removes an entity from the world and its nodes from the scene.</summary>
    public void Remove(BaseEntity entity)
    {
        if (entity.IsRemoved)
        {
            return;
        }

        // Close the touch links to the removed entity before it stops existing
        for (var i = 0; i < entities.Count; i++)
        {
            entities[i].UpdateTouchLink(entity, isOverlapping: false);
        }

        entity.RemoveFromScene();
        hasRemovedEntities = true;

        if (Player == entity)
        {
            Player = null;
        }
    }

    // Tests every trigger volume against the player, opening and closing touch links as they change. Both
    // sides of a touch hear about it.
    //
    // Only the player is tested: testing every pair costs a test per trigger per entity per tick, and
    // nothing else here walks into a volume. So an entity the simulation moves into a trigger does not
    // fire it. The touch machinery is general, so this is the one place to widen.
    //
    // Runs on the tick only, because touch handlers teleport things, queue inputs against CurrentTime and
    // spawn or remove entities, which would become framerate-dependent per frame. The player moves per
    // frame, so a touch resolves up to one tick late, reading the player's live position.
    private void UpdateTouchLinks()
    {
        for (var i = 0; i < entities.Count; i++)
        {
            var entity = entities[i];

            if (!entity.IsTrigger || entity.IsRemoved || entity.Collider is not { IsEmpty: false } volume)
            {
                continue;
            }

            // Re-read per trigger: an earlier trigger in this pass may have teleported the player
            if (Player is not { IsRemoved: false } player
                || !player.TryGetTouchBounds(out var center, out var halfExtents))
            {
                return;
            }

            // Entities of the 3D sky share coordinates with the map but must not touch it
            if (entity.Scene.WorldGroup != player.Scene.WorldGroup)
            {
                continue;
            }

            // Against the volume, not its surface, so a player deep inside a big trigger still touches it.
            // Rejects on world bounds first, so a distant trigger costs one box test.
            var isOverlapping = volume.OverlapsVolume(center, halfExtents);

            entity.UpdateTouchLink(player, isOverlapping);
            player.UpdateTouchLink(entity, isOverlapping);
        }
    }

    /// <summary>Records that the player hit a solid entity, for the next tick to report as a touch.</summary>
    /// <param name="entity">The entity a movement sweep hit.</param>
    public void NotePlayerImpact(BaseEntity entity) => playerImpacts.Add(entity);

    /// <summary>Notes the entity a sweep of the player hit, unless the sweep missed or hit the world.</summary>
    public void NotePlayerImpact(in Rubikon.TraceResult trace)
    {
        if (trace.HitEntity is { } entity && entity != World)
        {
            NotePlayerImpact(entity);
        }
    }

    // On the tick rather than as the player moves, so impact handlers do not run per frame
    private void DispatchPlayerImpacts()
    {
        if (playerImpacts.Count == 0)
        {
            return;
        }

        BaseEntity[] impacted = [.. playerImpacts];
        playerImpacts.Clear();

        if (Player is not { IsRemoved: false } player)
        {
            return;
        }

        foreach (var entity in impacted)
        {
            if (!entity.IsRemoved && entity.Scene.WorldGroup == player.Scene.WorldGroup)
            {
                entity.Impact(player);
            }
        }
    }

    /// <summary>
    /// Drops every entity and the collision of the loaded worlds, and resets the clock. Scene nodes are
    /// cleaned up by <see cref="Renderer.Clear"/>, which runs first.
    /// </summary>
    public void Clear()
    {
        RemoveAllEntities();
        SpawnGroupManager.ForgetPlacedWorlds();

        PhysicsWorld.Clear();
        worldGroupPhysicsWorlds.Clear();
    }

    /// <summary>
    /// Removes every entity and resets the clock, keeping the collision of the loaded worlds, so their
    /// entities can spawn again as they did when the map loaded.
    /// </summary>
    public void RemoveAllEntities()
    {
        foreach (var entity in entities)
        {
            if (!entity.IsRemoved)
            {
                entity.RemoveFromScene();
            }
        }

        entities.Clear();
        entitiesByName.Clear();
        parented.Clear();
        World = null;
        Player = null;
        ActiveSpawnGroup = null;
        ActiveSkyboxReference = null;
        SpawnGroupManager.Clear();
        inputQueue.Clear();
        playerImpacts.Clear();
        TempEntities.Clear();
        hasRemovedEntities = false;
        tickAccumulator = 0f;
        CurrentTime = 0f;
        TickCount = 0;
    }

    /// <summary>Advances the world by a frame's worth of time, running whole ticks.</summary>
    public void Update(float frameTime)
    {
        TempEntities.Update();

        if (entities.Count <= 1)
        {
            return;
        }

        using var profilerScope = new ProfilerScope("Entity System");

        if (Enabled)
        {
            tickAccumulator += frameTime;

            for (var i = 0; tickAccumulator >= TickInterval; i++)
            {
                if (i == MaxTicksPerFrame)
                {
                    // Fell too far behind to catch up; drop the backlog rather than spiral
                    tickAccumulator = 0f;
                    break;
                }

                tickAccumulator -= TickInterval;
                Tick();
            }
        }
        else
        {
            // Paused time is not owed back, and entities rest on their last tick state rather than
            // part way to the next one
            tickAccumulator = 0f;
        }

        // Entities are not scene nodes, so nothing else places their nodes. Parents first, so a child
        // follows its parent's current pose.
        foreach (var entity in entities)
        {
            if (entity.MoveParent == null)
            {
                entity.Update();
            }
        }

        foreach (var entity in parented)
        {
            entity.Update();
        }
    }

    private void Tick()
    {
        TickCount++;
        CurrentTime = TickCount * TickInterval;

        SpawnGroupManager.SpawnPendingGroups();

        foreach (var entity in entities)
        {
            entity.BeginTick();
        }

        for (var i = 0; i < entities.Count; i++)
        {
            var entity = entities[i];

            if (!entity.IsRemoved && entity.MoveParent == null)
            {
                entity.Simulate(TickInterval);
            }
        }

        // Children move in their parent frame, so they simulate after the parents they ride
        for (var i = 0; i < parented.Count; i++)
        {
            var entity = parented[i];

            if (!entity.IsRemoved)
            {
                entity.Simulate(TickInterval);
            }
        }

        if (hasRemovedEntities)
        {
            entities.RemoveAll(static entity => entity.IsRemoved);
            parented.RemoveAll(static entity => entity.IsRemoved);

            foreach (var named in entitiesByName.Values)
            {
                named.RemoveAll(static entity => entity.IsRemoved);
            }

            hasRemovedEntities = false;
        }

        UpdateTouchLinks();
        DispatchPlayerImpacts();

        // Last, after everything has moved and touched, so a touch handler's outputs land in the tick that
        // saw the touch. A think scheduled for the current time waits for the next tick.
        DispatchDueInputs();
    }

    /// <summary>
    /// Sweeps an axis-aligned box against every solid entity, narrowing <paramref name="result"/> to the
    /// nearest hit.
    /// </summary>
    /// <returns><see langword="true"/> when an entity produced the nearest hit.</returns>
    public bool TraceAABB(Vector3 from, Vector3 to, Vector3 halfExtents, bool detectStartSolid, ref Rubikon.TraceResult result)
    {
        var hitEntity = false;

        // Shrunk so only real penetration counts as inside: resting contact at the keep-away gap,
        // noise included, stays on the ordinary solid path
        var insideExtents = halfExtents - new Vector3(Rubikon.SurfaceEpsilon / 2f);

        foreach (var entity in entities)
        {
            if (!entity.IsCollidable || !entity.Collider!.MightHit(from, to, halfExtents))
            {
                continue;
            }

            // A hull inside this entity cannot be swept (the SAT sweep is meaningless from an overlapping
            // start). A move ending fully outside steps out freely, anything else stops where it stands.
            // So escape is always possible, crossing the interior never is, and a pusher never leaves the
            // player deep inside it.
            if (entity.Collider.OverlapsVolume(from, insideExtents))
            {
                if (!entity.Collider.OverlapsVolume(to, insideExtents))
                {
                    continue;
                }

                var move = to - from;
                var normal = MathUtils.SafeNormalize(-move, Vector3.UnitZ, 1e-12f);

                var blocked = new Rubikon.TraceResult(true, from, normal, 0f, -1)
                {
                    StartSolid = detectStartSolid,
                    ContactPoint = from,
                    HitEntity = entity,
                };

                hitEntity |= result.MinimizeWith(blocked);
                continue;
            }

            var entityTrace = entity.Collider.TraceAABB(from, to, halfExtents, detectStartSolid);
            entityTrace.HitEntity = entity;

            hitEntity |= result.MinimizeWith(entityTrace);
        }

        return hitEntity;
    }

    /// <summary>Gets whether an axis-aligned box overlaps any solid entity where it stands.</summary>
    public bool OverlapsSolidEntity(Vector3 center, Vector3 halfExtents)
    {
        foreach (var entity in entities)
        {
            if (entity.IsCollidable && entity.Collider!.OverlapsVolume(center, halfExtents))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Traces a ray against every solid entity, narrowing <paramref name="result"/> to the nearest hit.
    /// </summary>
    /// <returns><see langword="true"/> when an entity produced the nearest hit.</returns>
    public bool TraceRay(Vector3 from, Vector3 to, string collisionName, ref Rubikon.TraceResult result)
    {
        var hitEntity = false;

        foreach (var entity in entities)
        {
            if (!entity.IsCollidable)
            {
                continue;
            }

            var entityTrace = entity.Collider!.TraceRay(from, to, collisionName);
            entityTrace.HitEntity = entity;

            hitEntity |= result.MinimizeWith(entityTrace);
        }

        return hitEntity;
    }

    /// <summary>Finds where a ray enters water that it is still under at its end.</summary>
    /// <param name="from">Where the ray starts, above the water.</param>
    /// <param name="to">Where the ray ends.</param>
    /// <param name="surface">The point on the water surface the ray goes in at.</param>
    /// <returns><see langword="true"/> when the ray ends under water.</returns>
    public bool TraceWaterSurface(Vector3 from, Vector3 to, out Vector3 surface)
    {
        surface = default;

        var nearest = new Rubikon.TraceResult();

        foreach (var entity in entities)
        {
            if (entity is FuncWater { IsRemoved: false, IsInQueryWorld: true, Collider: { IsEmpty: false } collider })
            {
                nearest.MinimizeWith(TraceWater(collider, from, to));
            }
        }

        var direction = to - from;

        // The first surface met has to face the ray, or the ray started under water
        if (!nearest.Hit || Vector3.Dot(nearest.HitNormal, direction) >= 0f)
        {
            return false;
        }

        // Tested a little short of the end, which sits right on whatever stopped the ray
        direction = Vector3.Normalize(direction);
        var depth = Vector3.Distance(nearest.HitPosition, to);
        var end = to - direction * MathF.Min(WaterSurfaceSkin, depth * 0.5f);
        var inside = nearest.HitPosition + direction * MathF.Min(WaterSurfaceSkin, depth * 0.25f);

        foreach (var entity in entities)
        {
            if (entity is FuncWater { IsRemoved: false, IsInQueryWorld: true, Collider: { IsEmpty: false } collider } && IsUnderWater(collider))
            {
                surface = nearest.HitPosition;
                return true;
            }
        }

        return false;

        // A volume made of meshes has no inside to ask about, so there the ray must not come back out of it
        bool IsUnderWater(EntityCollider collider)
            => collider.ContainsPoint(end)
                || (collider.Shape.Meshes.Length > 0 && TraceWater(collider, from, inside).Hit && !TraceWater(collider, inside, end).Hit);

        // Not every water volume is tagged as water; some are plain untagged geometry
        static Rubikon.TraceResult TraceWater(EntityCollider collider, Vector3 from, Vector3 to)
        {
            var trace = collider.TraceRay(from, to, Rubikon.WaterCollisionName);
            trace.MinimizeWith(collider.TraceRay(from, to, Rubikon.DefaultGeometry));

            return trace;
        }
    }

    private const float WaterSurfaceSkin = 0.25f;

    /// <summary>Finds the live entity spawned from a map entity.</summary>
    /// <param name="data">The map entity to look for.</param>
    /// <returns>The first entity that is not removed and spawned from it, or <see langword="null"/>.</returns>
    public BaseEntity? FindSpawned(Entity data)
    {
        foreach (var entity in entities)
        {
            if (!entity.IsRemoved && entity.Data == data)
            {
                return entity;
            }
        }

        return null;
    }

    /// <summary>Gets where a map entity is, in the world the viewer draws.</summary>
    /// <param name="data">The map entity to locate.</param>
    /// <returns>The origin of the entity spawned from it, or its keyvalue origin when none is.</returns>
    public Vector3 GetViewerOrigin(Entity data)
    {
        var spawned = FindSpawned(data);
        var group = spawned == null ? SpawnGroupManager.FindEntityGroup(data) : null;

        return GetViewerOrigin(data, group, spawned);
    }

    /// <summary>Gets where a map entity is, in the world the viewer draws, from its group and spawned entity.</summary>
    /// <param name="data">The map entity to locate.</param>
    /// <param name="group">The group that lists the entity, or <see langword="null"/>.</param>
    /// <param name="spawned">The live entity spawned from it, or <see langword="null"/>.</param>
    /// <returns>The origin of the spawned entity, or the keyvalue origin placed by the group.</returns>
    public static Vector3 GetViewerOrigin(Entity data, SpawnGroup? group, BaseEntity? spawned)
    {
        if (spawned != null)
        {
            return Vector3.Transform(spawned.WorldOrigin, spawned.Scene.ToViewerWorld);
        }

        var origin = data.GetVector3Property("origin");

        if (group == null)
        {
            return origin;
        }

        return group.EntityOriginToWorld(origin);
    }

    /// <summary>Finds the nearest usable entity along a ray, for the player's <c>+use</c>.</summary>
    /// <returns>The nearest usable entity in reach, or <see langword="null"/> when there is none.</returns>
    public BaseEntity? FindUseTarget(Vector3 from, Vector3 to)
    {
        // Seeded with the world, so a wall between the player and a button wins the trace
        var nearest = PhysicsWorld.TraceRay(from, to, Rubikon.Cs2PlayerCollisionFilter);
        BaseEntity? target = null;

        foreach (var entity in entities)
        {
            if (entity.IsRemoved
                || !entity.IsInQueryWorld
                || (entity.ObjectCaps & EntityCapability.UsableMask) == 0
                || entity.Collider is not { IsEmpty: false } collider)
            {
                continue;
            }

            if (nearest.MinimizeWith(collider.TraceRay(from, to, Rubikon.Cs2PlayerCollisionFilter)))
            {
                target = entity;
            }
        }

        return target;
    }

    /// <summary>Fires an entity I/O input at one entity after a delay in seconds.</summary>
    public void QueueInput(BaseEntity target, string inputName, string? parameter = null,
        BaseEntity? activator = null, BaseEntity? caller = null, float delay = 0f)
    {
        var fireTime = CurrentTime + MathF.Max(delay, 0f);

        Enqueue(new QueuedInput(target, null, inputName, parameter, activator, caller, fireTime, sequence++));
    }

    /// <summary>
    /// Fires an entity I/O input at every entity whose targetname matches, or failing that classname,
    /// <c>*</c> and <c>?</c> wildcards included, after a delay in seconds.
    /// </summary>
    public void QueueInputByTargetName(string targetName, string inputName, string? parameter = null,
        BaseEntity? activator = null, BaseEntity? caller = null, float delay = 0f)
    {
        var target = new EntityIOTarget(targetName, EntityIOTargetType.EntityNameOrClassName);
        var fireTime = CurrentTime + MathF.Max(delay, 0f);

        Enqueue(new QueuedInput(null, target, inputName, parameter, activator, caller, fireTime, sequence++));
    }

    private void QueueInputByTarget(EntityIOTarget target, string inputName, string? parameter,
        BaseEntity? activator, BaseEntity? caller, float delay)
    {
        var fireTime = CurrentTime + MathF.Max(delay, 0f);

        Enqueue(new QueuedInput(null, target, inputName, parameter, activator, caller, fireTime, sequence++));
    }

    /// <summary>
    /// Drops the unfired inputs an entity queued itself. An input another entity aimed at it is that
    /// entity's to cancel.
    /// </summary>
    public void CancelQueuedInputsFrom(BaseEntity caller)
    {
        var hasInputFromCaller = false;

        foreach (var (input, _) in inputQueue.UnorderedItems)
        {
            if (input.Caller == caller)
            {
                hasInputFromCaller = true;
                break;
            }
        }

        if (!hasInputFromCaller)
        {
            return;
        }

        var kept = new List<(QueuedInput Input, (float FireTime, long Sequence) Priority)>(inputQueue.Count);

        foreach (var item in inputQueue.UnorderedItems)
        {
            if (item.Element.Caller != caller)
            {
                kept.Add(item);
            }
        }

        inputQueue.Clear();
        inputQueue.EnqueueRange(kept);
    }

    // Fire order, ties by queue order
    private void Enqueue(QueuedInput input)
        => inputQueue.Enqueue(input, (input.FireTime, input.Sequence));

    /// <summary>
    /// Fires an entity's authored output on every connection with that name. The value is what the output
    /// reports, and a connection's own parameter overrides it. The caller defaults to
    /// <paramref name="source"/>. A few outputs instead pass on the caller of the input that fired them.
    /// </summary>
    public void TriggerOutput(BaseEntity source, string outputName, BaseEntity? activator = null, string? value = null,
        BaseEntity? caller = null)
    {
        foreach (var connection in GetLiveConnections(source, outputName))
        {
            QueueInputByTarget(ConnectionTarget(connection, source.NameFixup),
                connection.InputName, ConnectionParameter(connection, source.NameFixup, value), activator, caller ?? source, connection.Delay);

            // Used up when queued, so an input that is cancelled or still waiting on its delay counts too
            if (connection.TimesToFire > 0)
            {
                source.CountFired(connection);
            }
        }
    }

    /// <summary>
    /// The connections of an output that can still fire, leaving out the ones whose limited count
    /// (Hammer's "fire once only") is used up.
    /// </summary>
    internal static IEnumerable<EntityLump.Connection> GetLiveConnections(BaseEntity source, string outputName)
    {
        if (source.Data?.Connections == null)
        {
            yield break;
        }

        // Connections of one output fire in reverse lump order, so equal delays deliver last authored first
        for (var i = source.Data.Connections.Count - 1; i >= 0; i--)
        {
            var connection = source.Data.Connections[i];

            if (connection.OutputName.Equals(outputName, StringComparison.OrdinalIgnoreCase)
                && (connection.TimesToFire <= 0 || source.FiredCount(connection) < connection.TimesToFire))
            {
                yield return connection;
            }
        }
    }

    /// <summary>Fires one authored connection on its own, for triggering map logic by hand.</summary>
    /// <param name="connection">The connection to fire.</param>
    /// <param name="activator">The entity that started the chain, usually the player.</param>
    public void QueueConnection(EntityLump.Connection connection, BaseEntity? activator = null)
    {
        ArgumentNullException.ThrowIfNull(connection);

        var source = FindSpawned(connection.SourceEntity);
        var nameFixup = source?.NameFixup ?? EntityNameFixup.None;

        QueueInputByTarget(ConnectionTarget(connection, nameFixup),
            connection.InputName, ConnectionParameter(connection, nameFixup, null), activator, source, 0f);
    }

    // The connection's target name with the source entity's name fixup applied
    internal static EntityIOTarget ConnectionTarget(EntityLump.Connection connection, EntityNameFixup nameFixup)
        => new(nameFixup.Apply(connection.TargetName), connection.TargetType);

    // A connection's own parameter replaces the output's value, and gets the name fixup too
    private static string? ConnectionParameter(EntityLump.Connection connection, EntityNameFixup nameFixup, string? value)
        => string.IsNullOrEmpty(connection.OverrideParam) || connection.OverrideParam == "(null)"
            ? value
            : nameFixup.Apply(connection.OverrideParam);

    /// <summary>Finds every entity whose targetname matches, in any world group.</summary>
    public IEnumerable<BaseEntity> FindAllByTargetName(string pattern)
    {
        foreach (var entity in NameCandidates(pattern))
        {
            if (Matches(entity, pattern))
            {
                yield return entity;
            }
        }
    }

    /// <summary>Finds the first entity whose targetname matches, in any world group.</summary>
    public BaseEntity? FindByTargetName(string pattern)
    {
        foreach (var entity in FindAllByTargetName(pattern))
        {
            return entity;
        }

        return null;
    }

    /// <summary>
    /// Finds every entity in the world group of <paramref name="scene"/> whose targetname matches. Used
    /// for <c>parentname</c> only; every other name is found in any world group.
    /// </summary>
    public IEnumerable<BaseEntity> FindAllByTargetNameInWorldGroup(string pattern, Scene scene)
    {
        ArgumentNullException.ThrowIfNull(scene);

        foreach (var entity in NameCandidates(pattern))
        {
            if (entity.Scene.WorldGroup == scene.WorldGroup && Matches(entity, pattern))
            {
                yield return entity;
            }
        }
    }

    internal static bool Matches(BaseEntity entity, string pattern)
        => !entity.IsRemoved
        && entity.TargetName != null
        && EntityLump.EntityNameMatches(pattern, entity.TargetName);

    /// <summary>
    /// The entities a pattern can match: every entity for a wildcard pattern, otherwise only the ones with
    /// that name. Candidates still have to pass <see cref="Matches"/>.
    /// </summary>
    private List<BaseEntity> NameCandidates(string pattern)
    {
        if (pattern.Contains('*', StringComparison.Ordinal))
        {
            return entities;
        }

        return entitiesByName.TryGetValue(NameKey(pattern), out var named) ? named : NoEntities;
    }

    /// <summary>Uppercases the ASCII letters of a name, for case-insensitive lookup of names without wildcards.</summary>
    private static string NameKey(string name)
        => string.Create(name.Length, name, static (key, name) =>
        {
            for (var i = 0; i < key.Length; i++)
            {
                key[i] = EntityLump.ToUpperAscii(name[i]);
            }
        });

    // Delivers everything the clock has reached, and everything those deliveries queue for now.
    // Restarting from the head of the queue after each event lets a chain of zero-delay connections finish
    // in the tick that started it; one snapshot would spread an N-hop relay chain over N ticks.
    private void DispatchDueInputs()
    {
        // See MaxInputsPerTick
        var budget = MaxInputsPerTick;

        while (inputQueue.TryPeek(out _, out var priority) && priority.FireTime <= CurrentTime)
        {
            var input = inputQueue.Dequeue();

            if (--budget < 0)
            {
                if (!warnedAboutRunawayInputs)
                {
                    warnedAboutRunawayInputs = true;
                    Logger.LogWarning("Entity I/O ran away: more than {Limit} inputs in one tick, dropping the rest", MaxInputsPerTick);
                }

                inputQueue.Clear();
                return;
            }

            Deliver(input);
        }
    }

    // The target is resolved here, not when queued, so a delayed input reaches whatever holds the name at
    // delivery, including an entity that spawned during the delay.
    private void Deliver(QueuedInput input)
    {
        var data = new EntityInputData
        {
            Parameter = input.Parameter,
            Activator = input.Activator,
            Caller = input.Caller,
        };

        if (input.Target is { } bound)
        {
            if (bound.IsRemoved)
            {
                LogUnhandled(input, bound.TargetName, "target entity not found");
            }
            else
            {
                DeliverTo(bound, input, data);
            }

            return;
        }

        if (input.NamedTarget is not { } target)
        {
            return;
        }

        // Copied to a new list, not a shared buffer: a handler may spawn or remove entities or
        // deliver further inputs, which would disturb a walk over state the nested delivery also uses
        var targets = new List<BaseEntity>();

        targets.AddRange(FindTargets(target, input.Activator, input.Caller));

        if (targets.Count == 0)
        {
            LogUnhandled(input, target.Name, "target entity not found");
        }

        foreach (var entity in targets)
        {
            if (!entity.IsRemoved)
            {
                DeliverTo(entity, input, data);
            }
        }
    }

    private void DeliverTo(BaseEntity entity, QueuedInput input, EntityInputData data)
    {
        if (!entity.AcceptInput(input.InputName, data))
        {
            LogUnhandled(input, entity.TargetName, "target input not found");
            return;
        }

        if (!LogInputs)
        {
            return;
        }

        Logger.LogDebug("Entity Input #{Sequence} ({Time:F3}): \"{TargetName}\"[{Classname}].{InputName}({Parameter}) <- Caller \"{CallerName}\"[{CallerClassname}]",
            input.Sequence, CurrentTime, entity.TargetName, entity.Classname, input.InputName, input.Parameter, input.Caller?.TargetName, input.Caller?.Classname);
    }

    private void LogUnhandled(QueuedInput input, string? targetName, string reason)
    {
        if (!LogInputs)
        {
            return;
        }

        Logger.LogDebug("unhandled input #{Sequence}: ({InputName}) -> ({TargetName}), from ({CallerClassname},{CallerName}); {Reason}",
            input.Sequence, input.InputName, targetName, input.Caller?.Classname, input.Caller?.TargetName, reason);
    }

    private static bool IsProceduralName(string targetName, string proceduralName)
        => targetName.Equals(proceduralName, StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Resolves the target of an authored connection: <c>!</c> names for an entity in the firing chain,
    /// then names and classnames.
    /// </summary>
    /// <returns>The entities the target stands for, which may be none.</returns>
    public IEnumerable<BaseEntity> FindTargets(EntityIOTarget target, BaseEntity? activator = null, BaseEntity? caller = null)
    {
        // Both the target type and the name can name the chain; the name is the older spelling
        if (target.Type is EntityIOTargetType.SpecialActivator or EntityIOTargetType.SpecialCaller
            || (target.Name.Length > 0 && target.Name[0] == '!'))
        {
            // Matched case-insensitively
            var resolved = target.Type switch
            {
                EntityIOTargetType.SpecialActivator => activator,
                EntityIOTargetType.SpecialCaller => caller,
                _ when IsProceduralName(target.Name, "!activator") => activator,
                _ when IsProceduralName(target.Name, "!caller") => caller,
                _ when IsProceduralName(target.Name, "!self") => caller,
                _ when IsProceduralName(target.Name, "!player") => Player,
                _ => null,
            };

            if (resolved != null)
            {
                yield return resolved;
            }

            yield break;
        }

        if (string.IsNullOrEmpty(target.Name))
        {
            yield break;
        }

        // The other target types need more than map data (class inheritance, components, handles) and
        // match nothing rather than guess
        var byName = target.Type is EntityIOTargetType.EntityName or EntityIOTargetType.EntityNameOrClassName;
        var byClass = target.Type is EntityIOTargetType.ClassName or EntityIOTargetType.EntityNameOrClassName;

        if (!byName && !byClass)
        {
            yield break;
        }

        var matchedName = false;

        if (byName)
        {
            foreach (var entity in NameCandidates(target.Name))
            {
                if (Matches(entity, target.Name))
                {
                    matchedName = true;
                    yield return entity;
                }
            }
        }

        // The combined type falls back to the classname when no name matches
        if (!byClass || matchedName)
        {
            yield break;
        }

        foreach (var entity in entities)
        {
            if (!entity.IsRemoved && EntityLump.EntityNameMatches(target.Name, entity.Classname))
            {
                yield return entity;
            }
        }
    }

    private readonly record struct QueuedInput(
        BaseEntity? Target,
        EntityIOTarget? NamedTarget,
        string InputName,
        string? Parameter,
        BaseEntity? Activator,
        BaseEntity? Caller,
        float FireTime,
        long Sequence);
}
