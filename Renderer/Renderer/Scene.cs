using System.Collections.Immutable;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Threading;
using Microsoft.Extensions.Logging;
using ValveResourceFormat.Blocks;
using ValveResourceFormat.Renderer.Decals;
using ValveResourceFormat.Renderer.Entities;
using ValveResourceFormat.Renderer.Particles;
using ValveResourceFormat.Renderer.SceneEnvironment;
using ValveResourceFormat.Renderer.SceneNodes;
using ValveResourceFormat.Renderer.World;
using ValveResourceFormat.ResourceTypes;

namespace ValveResourceFormat.Renderer
{
    /// <summary>
    /// Container for scene nodes with spatial partitioning, lighting, and render state management.
    /// </summary>
    public class Scene : IDisposable
    {
        /// <summary>Which pass of the frame an update belongs to.</summary>
        public enum UpdatePhase
        {
            /// <summary>One node at a time, in scene order.</summary>
            Place,

            /// <summary>Across the thread pool. Touch only the node's own state.</summary>
            Simulate,

            /// <summary>Finish work done on simulate. Back on the calling thread.</summary>
            Act,
        }

        /// <summary>
        /// Context data passed to scene nodes during per-frame update.
        /// </summary>
        public readonly struct UpdateContext
        {
            /// <summary>Gets which pass of the frame this update is.</summary>
            public UpdatePhase Phase { get; init; }

            /// <summary>Gets the camera used for view-dependent node updates.</summary>
            public required Camera Camera { get; init; }

            /// <summary>Gets the text renderer available for nodes that need to draw labels.</summary>
            public required TextRenderer TextRenderer { get; init; }

            /// <summary>Gets the elapsed time in seconds since the last update.</summary>
            public required float Timestep { get; init; }

            /// <summary> Gets the renderer's total elapsed time in seconds.</summary>
            public float Uptime { get; init; }
        }

        /// <summary>
        /// Context data passed to scene nodes and renderers during draw calls.
        /// </summary>
        public struct RenderContext
        {
            /// <summary>Gets or sets the scene being rendered.</summary>
            public required Scene Scene { get; set; }

            /// <summary>Gets or sets the per-view state of the scene being drawn.</summary>
            public SceneViewState? View { get; set; }

            /// <summary>Gets or sets the camera providing view and projection matrices.</summary>
            public required Camera Camera { get; set; }

            /// <summary>Gets or sets the framebuffer that is the render target.</summary>
            public required Framebuffer Framebuffer { get; set; }

            /// <summary>Gets or sets the current render pass being executed.</summary>
            public RenderPass RenderPass { get; set; }

            /// <summary>Gets or sets which layer the pass is drawing into.</summary>
            public RenderLayer Layer { get; set; }

            /// <summary>Gets or sets an optional shader that overrides per-material shaders for this pass.</summary>
            public Shader? ReplacementShader { get; set; }

            /// <summary>Gets or sets the fallback depth only shader, set for the passes that only lay down depth.</summary>
            public Shader? DepthOnlyShader { get; set; }

            /// <summary>Gets or sets the fallback counting shader, set for the pass that counts quad overdraw.</summary>
            public Shader? OverdrawShader { get; set; }

            /// <summary>
            /// Gets or sets whether the renderer draws the fills of shapes with <see cref="ShapeSceneNode.HasOrderIndependentFill"/>
            /// with order independent transparency after the translucent layer, so they skip them in it.
            /// </summary>
            internal bool OrderIndependentTranslucency { get; set; }

            /// <summary>Gets the list of scene-level textures bound to reserved texture slots.</summary>
            public required List<(ReservedTextureSlots Slot, string Name, RenderTexture Texture)> Textures { get; init; }
        }

        /// <summary>Gets the render attribute overrides applied to all draw calls in this scene.</summary>
        public Dictionary<string, byte> RenderAttributes { get; } = [];

        /// <summary>Gets the world lighting information including light probes, environment maps, and dynamic lights.</summary>
        public WorldLightingInfo LightingInfo { get; }

        /// <summary>Gets or sets the player in this scene, if there is one.</summary>
        public PlayerEntity? Player { get; set; }

        internal ParticleScenePlayer ParticlePlayer => field ??= new(this);

        /// <summary>Gets the light styles of the game by name, loaded on first use.</summary>
        internal IReadOnlyDictionary<string, CurveLightStyle> LightStyles => field ??= CurveLightStyle.LoadAll(RendererContext.FileLoader);

        /// <summary>Gets or sets the fog parameters for this scene.</summary>
        public WorldFogInfo FogInfo { get; set; } = new();

        /// <summary>Gets or sets the post-processing parameters for this scene.</summary>
        public WorldPostProcessInfo PostProcessInfo { get; set; } = new();

        /// <summary>Gets or sets the 2D sky the map's sky entities provide, or <see langword="null"/> when it has none.</summary>
        public SceneSkybox2D? Skybox2D { get; set; }

        /// <summary>Gets the world group this scene belongs to, such as <c>skyboxWorldGroup0</c>, or <see langword="null"/> for the main world.</summary>
        public string? WorldGroup { get; init; }

        /// <summary>
        /// Scale of the editor markers drawn next to entities in this scene. A 3D sky is magnified by the
        /// camera that draws it, so the markers in it shrink to appear at their normal size.
        /// </summary>
        internal float MarkerScale { get; set; } = 1f;

        /// <summary>Transform from this scene's space to the world space of the main camera. Identity, except for a 3D sky.</summary>
        public Matrix4x4 ToViewerWorld { get; internal set; } = Matrix4x4.Identity;

        /// <summary>Gets or sets the voxel visibility data.</summary>
        public IWorldVisibility? VoxelVisibility
        {
            get;
            set
            {
                field = value;
                StaticSet.Dirty = true;
            }
        }

        /// <summary>Gets or sets the transform from scene space into the space <see cref="VoxelVisibility"/> was compiled in.</summary>
        public Matrix4x4 WorldToVisibility
        {
            get;
            set
            {
                field = value;
                StaticSet.Dirty = true;
            }
        } = Matrix4x4.Identity;

        /// <summary>Gets the <c>info_visibility_box</c> volumes spawned in this scene.</summary>
        public VisibilityBoxSet VisibilityBoxes { get; } = new();

        private UniformBuffer<LightingConstants>? lightingBuffer;
        private UniformBuffer<EnvMapArray>? envMapBuffer;
        private UniformBuffer<LightProbeVolumeArray>? lpvBuffer;

        internal UniformBuffer<FrustumPlanesGpu>? FrustumBuffer { get; private set; }

        /// <summary>Gets or sets the GPU buffer each draw reads at its base instance (tint, transform index, skinning).</summary>
        public StorageBuffer? InstanceBufferGpu { get; set; }

        /// <summary>Gets or sets the GPU buffer containing world-space transform matrices for all scene nodes.</summary>
        public StorageBuffer? TransformBufferGpu { get; set; }

        /// <summary>Gets or sets the GPU buffer containing per-draw-call bounding boxes for indirect culling.</summary>
        public StorageBuffer? DrawBoundsGpu { get; set; }

        /// <summary>Gets or sets the GPU buffer containing per-meshlet cull info (bounds and cone data).</summary>
        public StorageBuffer? MeshletDataGpu { get; set; }

        /// <summary>Gets or sets the GPU buffer mapping each aggregate indirect draw command to the meshlet it draws.</summary>
        public StorageBuffer? CommandMeshletsGpu { get; set; }

        /// <summary>Gets or sets the GPU buffer holding per-object LOD masks and setup indices.</summary>
        public StorageBuffer? ObjectLodGpu { get; set; }

        /// <summary>Gets or sets the GPU buffer holding one mask per LOD setup in the scene, with the bit of the level that setup selected this frame set.</summary>
        public StorageBuffer? ActiveLodBitsGpu { get; set; }

        /// <summary>Gets or sets the GPU buffer containing compaction request descriptors (count and start index per aggregate).</summary>
        public StorageBuffer? CompactionRequestsGpu { get; set; }

        /// <summary>Gets the total number of meshlets across all indirect-draw-capable aggregates in the scene.</summary>
        public int SceneMeshletCount { get; private set; }

        internal DrawElementsIndirectCommand[]? IndirectDrawTemplate { get; private set; }

        internal uint[]? CompactedCountsTemplate { get; private set; }

        internal int IndirectLayoutVersion { get; private set; }

        /// <summary>Gets the debug views of this scene's baked lighting.</summary>
        public SceneLightingDebug LightingDebug { get; }

        internal int SpatialSetVersion { get; private set; }

        internal Shader? FrustumCullShader { get; private set; }
        internal Shader? CompactionShader { get; private set; }

        /// <summary>Gets the GPU thinning of the scene's clutter, or <see langword="null"/> when it has none.</summary>
        internal ClutterCuller? ClutterCuller { get; private set; }

        internal LightBinner? ShadingLightBinner { get; set; }

        /// <summary>Gets the renderer context providing shared GPU resources and shader loading.</summary>
        public RendererContext RendererContext { get; }

        /// <summary>Gets the flat spatial set holding static scene nodes.</summary>
        public SpatialNodeSet StaticSet { get; } = new();

        /// <summary>
        /// Gets the static fragments that only draw through the indirect draws of their aggregate, which the GPU
        /// culls. Rebuilt with <see cref="StaticSet"/>, and holds none of its nodes.
        /// </summary>
        internal SpatialNodeSet IndirectFragmentSet { get; } = new();

        /// <summary>Gets the flat spatial set holding dynamic scene nodes.</summary>
        public SpatialNodeSet DynamicSet { get; } = new();

        /// <summary>Gets the rendering toggles.</summary>
        public RenderSettings Settings { get; internal set; } = new();

        /// <summary>Gets or sets the occlusion debug renderer, or <see langword="null"/> if not initialized.</summary>
        public OcclusionDebugRenderer? OcclusionDebug { get; set; }

        internal bool DrawMeshletsIndirect { get; private set; }
        internal bool CompactMeshletDraws { get; private set; }

        /// <summary>Gets all static and dynamic scene nodes in the order they were added.</summary>
        public IEnumerable<SceneNode> AllNodes => staticNodes.Concat(dynamicNodes);

        private readonly List<SceneNode> staticNodes = [];
        private readonly List<SceneNode> dynamicNodes = [];

        private readonly List<SceneNode> staticNodesToUpdate = [];

        // Lights of each partition in the order they were added, so per frame light passes skip the other nodes
        private readonly List<SceneLight> staticLights = [];
        private readonly List<SceneLight> dynamicLights = [];

        internal IReadOnlyList<SceneLight> StaticLights => staticLights;

        internal IReadOnlyList<SceneLight> DynamicLights => dynamicLights;

        internal int NodeCount => staticNodes.Count + dynamicNodes.Count;

        internal int ObjectEntryCount => instanceRanges.End;

        private readonly ParallelDispatch simulationDispatch = new();
        private SimulationWork? simulationWork;

        // Passes over every dynamic node that are a few stores each, so claimed in large chunks
        private readonly ParallelDispatch dynamicNodeDispatch = new(chunkSize: 256);
        private LightingRebindWork? lightingRebindWork;

        // Most roots place in well under a microsecond, so they are claimed in chunks that keep the claims uncontended
        private readonly ParallelDispatch placementDispatch = new(chunkSize: 64);
        private PlacementWork? placementWork;

        // Models whose animation crossed sound events while placed, played once placement is done
        private readonly List<ModelSceneNode> eventSoundNodes = [];

        private readonly List<(SceneNode Node, bool Dynamic)> pendingAdds = [];
        private readonly Dictionary<SceneNode, bool> pendingRemovals = [];
        private bool updating;

        // Every node on one of these is hidden, and any other layer is enabled
        private readonly HashSet<WorldLayer> disabledLayers = [];
        private InstanceDataStandard[]? instanceDataCpu;
        private ObjectLodInfo[]? lodDataCpu;
        private List<OpenTK.Mathematics.Matrix3x4>? transformDataCpu;

        // Entries changed since the last upload of each CPU copy
        private readonly DirtyBlocks instanceDirty = new();
        private readonly DirtyBlocks transformDirty = new();

        private readonly List<SceneAggregate> lodAggregates = [];
        private uint[] activeLodBits = [];

        // Runs of a node's entry and its draw entries, and of a node's transform and its bones or instances
        private readonly RangeAllocator instanceRanges = new();
        private readonly RangeAllocator transformRanges = new();

        // Node holding each instance entry, by id, so writes from a node that no longer holds one are dropped
        private SceneNode?[] nodesById = [];

        // Nodes added since they were last laid out, which get their entries at the next update
        private readonly List<SceneNode> nodesToLayOut = [];

        // Mesh nodes with a morph composite, whose atlas rect can move any frame
        private readonly List<MeshCollectionNode> morphNodes = [];

        // Bound probes in precedence order: most indoor first, then smallest, so the first volume
        // containing a point is the best one
        private List<SceneLightProbe>? boundLightProbes;

        /// <summary>
        /// Initializes a new scene with the given renderer context, with empty spatial sets.
        /// </summary>
        /// <param name="context">The renderer context providing shared GPU resources.</param>
        public Scene(RendererContext context)
        {
            RendererContext = context;

            var gameInfo = context.FileLoader.GameInfo;

            var defaultExposure = new ExposureSettings();
            PostProcessInfo.DefaultExposureSettings = defaultExposure with
            {
                ExposureMin = gameInfo.DefaultAutoExposureMin ?? defaultExposure.ExposureMin,
                ExposureMax = gameInfo.DefaultAutoExposureMax ?? defaultExposure.ExposureMax,
            };

            LightingInfo = new(this);
            ProjectedDecals = new(this);
            ParticleCollision = new(this);
            LightingDebug = new(this);
        }

        /// <summary>
        /// Gets or sets the physics world holding this scene's collision, which particle systems in the
        /// scene trace against. Null when the scene has no world of its own.
        /// </summary>
        public PhysicsWorld? PhysicsWorld { get; set; }

        /// <summary>Gets the collision every particle system in the scene traces against.</summary>
        internal ParticleSceneCollision ParticleCollision { get; }

        /// <summary>Gets the decals projected onto the scene's depth, such as bullet impacts.</summary>
        public ProjectedDecalSystem ProjectedDecals { get; }

        /// <summary>
        /// Performs one-time GPU setup: builds acceleration structures, allocates buffers, computes light probe and environment map bindings, and loads internal shaders.
        /// </summary>
        public void Initialize()
        {
            // Node ids come from the layout, and the spatial sets and indirect draws bake them
            CreateInstanceTransformBuffers();
            UpdateSpatialSets();
            CreateBuffers();
            CalculateLightProbeBindings();
            CalculateEnvironmentMaps();
            WriteLightingEntries();

            UpdateBuffers();

            FrustumCullShader = RendererContext.ShaderLoader.LoadShader("frustum_cull");
            CompactionShader = RendererContext.ShaderLoader.LoadShader("compact_indirect_draws");
        }

        /// <summary>
        /// Adds a node to the scene, placing it in either the static or dynamic partition.
        /// </summary>
        /// <remarks>
        /// Called while the scene is updating, such as from a node's own update, the node joins after the
        /// update and is first updated and drawn on the next frame. Adding a node removed during the same
        /// update keeps it in the scene instead.
        /// </remarks>
        /// <param name="node">The node to add.</param>
        /// <param name="dynamic">When <see langword="true"/>, the node is placed in <see cref="DynamicSet"/>; otherwise in <see cref="StaticSet"/>.</param>
        public void Add(SceneNode node, bool dynamic)
        {
            if (updating)
            {
                if (!pendingRemovals.Remove(node))
                {
                    pendingAdds.Add((node, dynamic));
                }

                return;
            }

            // A node on no layer keeps the state it was given
            if (node.Layers.Length > 0)
            {
                node.LayerEnabled = AreLayersEnabled(node.Layers);
            }

            node.IsDynamic = dynamic;
            nodesToLayOut.Add(node);

            if (dynamic)
            {
                dynamicNodes.Add(node);
                DynamicSet.Dirty = true;
            }
            else
            {
                staticNodes.Add(node);
                StaticSet.Dirty = true;

                if (node is not SceneAggregate.Fragment)
                {
                    staticNodesToUpdate.Add(node);
                }
            }

            if (node is SceneLight light)
            {
                var lights = dynamic ? dynamicLights : staticLights;
                lights.Add(light);
            }
        }

        /// <summary>
        /// Removes a node from the scene's static or dynamic partition.
        /// </summary>
        /// <remarks>
        /// Called while the scene is updating, the node is no longer updated from then on and leaves before
        /// the frame draws, so it may be deleted right away.
        /// </remarks>
        /// <param name="node">The node to remove.</param>
        /// <param name="dynamic">When <see langword="true"/>, removes from the dynamic partition; otherwise the static partition.</param>
        /// <returns>Whether the node was in the partition, or is leaving it when the scene is updating.</returns>
        public bool Remove(SceneNode node, bool dynamic)
        {
            if (updating)
            {
                var pendingAdd = pendingAdds.FindIndex(pending => pending.Node == node);

                if (pendingAdd >= 0)
                {
                    pendingAdds.RemoveAt(pendingAdd);
                }
                else
                {
                    pendingRemovals[node] = dynamic;
                }

                return true;
            }

            node.DetachFromParent();

            if (IsLaidOut(node))
            {
                FreeLayout(node);
            }
            else
            {
                nodesToLayOut.Remove(node);
            }

            if (node is SceneLight light)
            {
                var lights = dynamic ? dynamicLights : staticLights;
                lights.Remove(light);
            }

            if (dynamic)
            {
                DynamicSet.Dirty = true;
                return dynamicNodes.Remove(node);
            }

            StaticSet.Dirty = true;
            staticNodesToUpdate.Remove(node);
            return staticNodes.Remove(node);
        }

        /// <summary>Whether <paramref name="node"/> was removed during the update in progress, and so is no longer updated.</summary>
        internal bool IsPendingRemoval(SceneNode node) => pendingRemovals.Count > 0 && pendingRemovals.ContainsKey(node);

        /// <summary>Indicates which spatial partition a scene node belongs to.</summary>
        public enum NodeType
        {
            /// <summary>The node ID is not present in any partition.</summary>
            Unknown,

            /// <summary>The node resides in the static spatial partition.</summary>
            Static,

            /// <summary>The node resides in the dynamic spatial partition.</summary>
            Dynamic,
        }

        /// <summary>
        /// Resolves a scene-unique node ID to its partition type and local list index.
        /// </summary>
        /// <param name="id">The scene-unique node ID, which the scene gives a node when it lays it out.</param>
        /// <returns>The node type and local index, or <c>(Unknown, -1)</c> if the ID is not found.</returns>
        public (NodeType Type, int LocalId) GetNodeTypeById(uint id)
        {
            if (Find(id) is not { } node)
            {
                return (NodeType.Unknown, -1);
            }

            return node.IsDynamic
                ? (NodeType.Dynamic, dynamicNodes.IndexOf(node))
                : (NodeType.Static, staticNodes.IndexOf(node));
        }

        /// <summary>
        /// Removes all nodes from the scene, also disposes loaded materials and gpu mesh buffers.
        /// </summary>
        public void Clear()
        {
            DeleteNodes();

            RendererContext.MaterialLoader.Clear();
            RendererContext.MeshBufferCache.Clear();
        }

        /// <summary>Removes and deletes every node and the 2D sky, keeping shared materials and mesh buffers loaded.</summary>
        /// <remarks>
        /// The partitions are emptied before any node is deleted, so a node that removes and deletes nodes it
        /// owns finds them already gone from the scene and leaves their deletion to it.
        /// </remarks>
        public void DeleteNodes()
        {
            LightingDebug.Clear();

            SceneNode[] nodes = [.. dynamicNodes, .. staticNodes];

            dynamicNodes.Clear();
            staticNodes.Clear();
            staticNodesToUpdate.Clear();
            dynamicLights.Clear();
            staticLights.Clear();

            foreach (var node in nodes)
            {
                node.Delete();
            }

            StaticSet.Clear();
            DynamicSet.Clear();

            Skybox2D?.Delete();
            Skybox2D = null;
            ProjectedDecals.Clear();
        }

        /// <summary>
        /// Clears the state that entities registered in the scene, once they are removed: the
        /// environment maps and light probe volumes, post processing and decals.
        /// </summary>
        internal void ClearEntityState()
        {
            LightingDebug.Clear();
            LightingInfo.ClearVolumes();
            PostProcessInfo.Clear();
            ProjectedDecals.Clear();
        }

        /// <summary>
        /// Binds every node to the light probe volumes and environment maps again, once the entities that
        /// register them have spawned again.
        /// </summary>
        public void RebindLighting()
        {
            foreach (var node in AllNodes)
            {
                if (node.LightingCache is { } lightingCache)
                {
                    lightingCache.LightProbe = null;
                    lightingCache.EnvMapIndex = 0u;
                }
            }

            UpdateSpatialSets();
            CalculateLightProbeBindings();
            CalculateEnvironmentMaps();
            UpdateBuffers();

            // The bindings reach the shaders through each node's entry, written when the nodes are laid out
            DynamicSet.Dirty = true;
        }

        /// <summary>
        /// Finds a scene node by its scene-unique ID.
        /// </summary>
        /// <param name="id">The node ID to look up.</param>
        /// <returns>The matching <see cref="SceneNode"/>, or <see langword="null"/> if not found.</returns>
        public SceneNode? Find(uint id)
        {
            if (id >= (uint)nodesById.Length)
            {
                return null;
            }

            return nodesById[id];
        }

        /// <summary>
        /// An entity can have several nodes, such as its model and the collision hulls drawn for it.
        /// Returns the entity's <c>RootNode</c> instead of the node that was added to the scene first.
        /// </summary>
        private static SceneNode? PreferRootNode(SceneNode? node) => node?.EntityInstance?.RootNode ?? node;

        /// <summary>
        /// Finds the scene node of the given entity: the node a spawned entity is drawn as, otherwise the
        /// first node carrying its data.
        /// </summary>
        /// <param name="entity">The entity to search for.</param>
        /// <returns>The matching <see cref="SceneNode"/>, or <see langword="null"/> if not found.</returns>
        public SceneNode? Find(EntityLump.Entity entity)
        {
            bool IsMatchingEntity(SceneNode node) => node.EntityData == entity;

            return PreferRootNode(staticNodes.Find(IsMatchingEntity) ?? dynamicNodes.Find(IsMatchingEntity));
        }

        /// <summary>
        /// Finds the first scene node whose entity data contains a property with the given key and value.
        /// </summary>
        /// <param name="keyToFind">The entity property key to match.</param>
        /// <param name="valueToFind">The expected string value (case-insensitive).</param>
        /// <returns>The matching <see cref="SceneNode"/>, or <see langword="null"/> if not found.</returns>
        public SceneNode? FindNodeByKeyValue(string keyToFind, string valueToFind)
        {
            bool IsMatchingEntity(SceneNode node)
            {
                if (node.EntityData == null)
                {
                    return false;
                }

                return node.EntityData.TryGetValue(keyToFind, out var value)
                    && value.ValueType == ValveKeyValue.KVValueType.String
                    && valueToFind.Equals((string)value, StringComparison.OrdinalIgnoreCase);
            }

            return PreferRootNode(staticNodes.Find(IsMatchingEntity) ?? dynamicNodes.Find(IsMatchingEntity));
        }

        /// <summary>
        /// Finds the first scene node whose entity name matches with the given pattern.
        /// </summary>
        /// <param name="pattern">Targetname to match against, may contain wildcards: `*` and `?` (e.g. <c>door_*</c>).</param>
        /// <returns>The matching <see cref="SceneNode"/>, or <see langword="null"/> if not found.</returns>
        public SceneNode? FindNodeByTargetName(string pattern)
        {
            bool IsMatchingEntity(SceneNode node)
            {
                if (node.EntityData == null)
                {
                    return false;
                }

                return node.EntityData.TryGetValue("targetname", out var value)
                    && value.ValueType == ValveKeyValue.KVValueType.String
                    && EntityLump.EntityNameMatches(pattern, (string)value);
            }

            return PreferRootNode(staticNodes.Find(IsMatchingEntity) ?? dynamicNodes.Find(IsMatchingEntity));
        }

        /// <summary>
        /// Parallel work over the dynamic nodes, picked by index, so no filtered list has to be kept in
        /// sync with the scene. Holds the list itself, not a copy, so running it allocates nothing.
        /// </summary>
        private sealed class SimulationWork(Scene scene, List<SceneNode> nodes) : IParallelWork
        {
            public UpdateContext Context;

            public void Execute(int index)
            {
                var node = nodes[index];

                // Parented nodes are placed by their parent, but simulate here like every other one
                if (node.Simulation == NodeSimulation.Parallel && !scene.IsPendingRemoval(node))
                {
                    node.Update(Context);
                }
            }
        }

        /// <summary>Binds each moved dynamic node to the light probe volume and env map at its new position.</summary>
        private sealed class LightingRebindWork(Scene scene) : IParallelWork
        {
            public bool RebindProbes;
            public bool RebindEnvMaps;

            public void Execute(int index) => scene.RebindMovedNodeLighting(scene.dynamicNodes[index], RebindProbes, RebindEnvMaps);
        }

        /// <summary>
        /// Places the root hierarchies whose nodes all update in parallel, and collects the other roots for the
        /// calling thread to place after.
        /// </summary>
        private sealed class PlacementWork(Scene scene) : IParallelWork
        {
            private UpdateContext context;

            // Indices of the roots left to the calling thread, grown to the node count so workers never resize it
            private int[] serialRoots = [];
            private int serialRootCount;

            public void Begin(UpdateContext updateContext, int count)
            {
                context = updateContext;
                serialRootCount = 0;

                if (serialRoots.Length < count)
                {
                    serialRoots = new int[count];
                }
            }

            public void Execute(int index)
            {
                var node = scene.PlacedNodeAt(index);

                if (node.Parent != null)
                {
                    return;
                }

                if (PlacesInParallel(node))
                {
                    node.UpdateHierarchy(context);
                    return;
                }

                serialRoots[Interlocked.Increment(ref serialRootCount) - 1] = index;
            }

            /// <summary>Gets the roots left to the calling thread, in scene order.</summary>
            public ReadOnlySpan<int> TakeSerialRoots()
            {
                var roots = serialRoots.AsSpan(0, serialRootCount);
                roots.Sort();
                return roots;
            }
        }

        /// <summary>Runs the two passes after placement, for the nodes that take part in them.</summary>
        private void SimulateNodes(UpdateContext updateContext)
        {
            var parallelSimulation = RendererContext.ParallelSimulation;

            var simulate = updateContext with { Phase = UpdatePhase.Simulate };

            if (parallelSimulation)
            {
                simulationWork ??= new SimulationWork(this, dynamicNodes);
                simulationWork.Context = simulate;

                // The dispatch publishes the context, and runs counts too small to fan out inline
                simulationDispatch.Run(simulationWork, dynamicNodes.Count);
            }

            var act = updateContext with { Phase = UpdatePhase.Act };

            foreach (var node in dynamicNodes)
            {
                if (node.Simulation == NodeSimulation.None || IsPendingRemoval(node))
                {
                    continue;
                }

                if (!parallelSimulation)
                {
                    node.Update(simulate);
                }

                node.Update(act);
            }
        }

        /// <summary>Gets the position of the scene camera, which every view measures <see cref="SceneNode.FadeEndDistanceSquared"/> from.</summary>
        internal Vector3 FadeOrigin { get; private set; }

        /// <summary>
        /// Updates all scene nodes for the current frame, advancing animations and rebuilding spatial sets and GPU buffers if the scene changed.
        /// </summary>
        /// <param name="updateContext">Per-frame context data including camera and timestep.</param>
        public void Update(Scene.UpdateContext updateContext)
        {
            LightingDebug.Update(updateContext);

            FadeOrigin = updateContext.Camera.Location;

            updating = true;

            try
            {
                UpdateNodes(updateContext);
            }
            finally
            {
                updating = false;
            }

            foreach (var (node, dynamic) in pendingRemovals)
            {
                Remove(node, dynamic);
            }

            pendingRemovals.Clear();

            LightingInfo.StoreChangedLights();

            if (StaticSet.Dirty)
            {
                // A static node was disabled, enabled, added or removed. Indirect draw commands and the spatial
                // sets bake node ids, so they are recreated after the layout.
                CreateInstanceTransformBuffers();
                UpdateSpatialSets();
                CreateIndirectDrawBuffers(true);
            }
            else
            {
                LayOutAddedNodes();

                if (DynamicSet.Dirty)
                {
                    UpdateSpatialSets();
                }
            }

            UpdateActiveLodBits();

            foreach (var (node, dynamic) in pendingAdds)
            {
                Add(node, dynamic);
            }

            pendingAdds.Clear();
        }

        private void UpdateNodes(Scene.UpdateContext updateContext)
        {
            var count = staticNodesToUpdate.Count + dynamicNodes.Count;

            if (RendererContext.ParallelSimulation)
            {
                placementWork ??= new PlacementWork(this);
                placementWork.Begin(updateContext, count);
                placementDispatch.Run(placementWork, count);

                foreach (var index in placementWork.TakeSerialRoots())
                {
                    PlacedNodeAt(index).UpdateHierarchy(updateContext);
                }
            }
            else
            {
                for (var i = 0; i < count; i++)
                {
                    var node = PlacedNodeAt(i);

                    // Child nodes are placed by their parent
                    if (node.Parent == null)
                    {
                        node.UpdateHierarchy(updateContext);
                    }
                }
            }

            foreach (var node in eventSoundNodes)
            {
                node.AnimationController.PlayEventSounds();
            }

            eventSoundNodes.Clear();

            SimulateNodes(updateContext);
        }

        // Static nodes to update first, then the dynamic ones
        private SceneNode PlacedNodeAt(int index)
            => index < staticNodesToUpdate.Count ? staticNodesToUpdate[index] : dynamicNodes[index - staticNodesToUpdate.Count];

        private static bool PlacesInParallel(SceneNode node)
        {
            if (!node.UpdatesInParallel)
            {
                return false;
            }

            var children = node.Children;

            for (var i = 0; i < children.Count; i++)
            {
                if (!PlacesInParallel(children[i]))
                {
                    return false;
                }
            }

            return true;
        }

        /// <summary>Queues a model to play the sound events its animation crossed, once every hierarchy is placed.</summary>
        internal void QueueEventSounds(ModelSceneNode node)
        {
            lock (eventSoundNodes)
            {
                eventSoundNodes.Add(node);
            }
        }

        /// <summary>Allocates GPU uniform and storage buffers for lighting, environment maps, light probes, frustum planes, and indirect draws.</summary>
        public void CreateBuffers()
        {
            lightingBuffer ??= new(ReservedBufferSlots.Lighting);
            envMapBuffer ??= new(ReservedBufferSlots.EnvironmentMap);
            lpvBuffer ??= new(ReservedBufferSlots.LightProbe);
            FrustumBuffer ??= new(ReservedBufferSlots.FrustumPlanes);

            lightingBuffer.Data = LightingInfo.LightingData;

            LightingInfo.CreateBarnLightBuffer();
            CreateIndirectDrawBuffers();
        }

        private static int CapacityFor(int count) => (int)BitOperations.RoundUpToPowerOf2((uint)Math.Max(64, count + (count / 10)));

        /// <summary>
        /// Lays out every node again, static first: gives each one its instance entry, draw entries and transforms,
        /// and uploads the whole buffers.
        /// </summary>
        private void CreateInstanceTransformBuffers()
        {
            instanceRanges.Reset(1);
            transformRanges.Reset(1);
            nodesToLayOut.Clear();
            morphNodes.Clear();
            Array.Clear(nodesById);

            transformDataCpu ??= [];
            transformDataCpu.Clear();

            // Reserve index 0 for identity transform
            transformDataCpu.Add(Matrix4x4.Identity.To3x4());

            // Setups are numbered scene wide so a fragment can name its own with a single index
            lodAggregates.Clear();
            var lodSetupCount = 0;

            foreach (var node in staticNodes)
            {
                if (node is SceneAggregate { LodSetups.Length: > 0 } lodAggregate)
                {
                    lodAggregate.LodSetupBase = lodSetupCount;
                    lodSetupCount += lodAggregate.LodSetups.Length;
                    lodAggregates.Add(lodAggregate);
                }
            }

            foreach (var node in staticNodes)
            {
                LayOut(node);
            }

            foreach (var node in dynamicNodes)
            {
                LayOut(node);
            }

            if (instanceDataCpu == null)
            {
                return;
            }

            ClutterCuller?.Delete();
            ClutterCuller = staticNodes.OfType<SceneClutter>().ToList() is { Count: > 0 } clutterNodes
                ? new ClutterCuller(RendererContext, clutterNodes, instanceDataCpu)
                : null;

            UploadAllEntries();
            UploadAllTransforms();

            var setupCount = Math.Max(1, lodSetupCount);

            if (activeLodBits.Length != setupCount)
            {
                activeLodBits = new uint[setupCount];
            }

            Array.Fill(activeLodBits, 1u);

            ActiveLodBitsGpu = Upload<uint>(ActiveLodBitsGpu, activeLodBits, ReservedBufferSlots.BufferSlot11, "ActiveLodBits");
        }

        /// <summary>Gives the dynamic nodes added since the last layout their entries, leaving every other node where it is.</summary>
        private void LayOutAddedNodes()
        {
            if (nodesToLayOut.Count == 0)
            {
                return;
            }

            // A scene that was empty when it was laid out has no buffers to add to yet
            if (instanceDataCpu == null)
            {
                CreateInstanceTransformBuffers();
                return;
            }

            foreach (var node in nodesToLayOut)
            {
                LayOut(node);
            }

            nodesToLayOut.Clear();
        }

        /// <summary>Takes the entry and transform runs of a node and writes them.</summary>
        private void LayOut(SceneNode node)
        {
            var meshNode = node as MeshCollectionNode;
            var drawEntryCount = meshNode != null ? CountDrawCalls(meshNode) : 0;

            // The node entry comes first, then one per mesh draw call, since tint and skinning differ per draw
            var id = instanceRanges.Allocate(1 + drawEntryCount);
            node.Id = (uint)id;
            EnsureEntryCapacity(instanceRanges.End);

            nodesById[id] = node;

            if (meshNode != null)
            {
                AssignDrawEntryIndices(meshNode, id + 1);
            }

            var transformIndex = LayOutTransforms(node);

            // An aggregate's slot starts its own run of instance transforms, which its transform does not replace
            node.TransformSlot = node is SceneAggregate { InstanceTransforms.Count: > 0 } ? 0 : transformIndex;

            // Everything else keeps a zero mask, which the cull shader reads as always drawn
            lodDataCpu![id] = default;

            if (node is SceneAggregate.Fragment { LodGroupMask: > 0 } lodFragment && lodFragment.LodSetupIndex >= 0)
            {
                if (lodFragment.LodSetupIndex >= lodFragment.Parent.LodSetups.Length)
                {
                    throw new InvalidDataException($"LOD setup index {lodFragment.LodSetupIndex} is out of range of {lodFragment.Parent.LodSetups.Length} setups");
                }

                lodDataCpu[id] = new ObjectLodInfo
                {
                    LodGroupMask = lodFragment.LodGroupMask,
                    LodSetupIndex = (uint)(lodFragment.Parent.LodSetupBase + lodFragment.LodSetupIndex),
                };
            }

            instanceDataCpu![id] = new InstanceDataStandard
            {
                TintAlpha = EntryTint(node),
                TransformIndex = transformIndex,
                Identification = node.Id,
                MorphVertexIdOffset = -1,
                LightingData = LightingEntry(node),
                MeshIndex = NodeMeshIndex(node),
            };

            instanceDirty.MarkRange(id, 1 + drawEntryCount);

            if (meshNode == null)
            {
                return;
            }

            WriteDrawEntries(meshNode);

            if (meshNode.AllRenderableMeshes.Exists(static mesh => mesh.FlexStateManager != null))
            {
                morphNodes.Add(meshNode);
            }
        }

        /// <summary>Takes and writes a node's transform run, and returns its start, or 0 for a node drawn with the identity.</summary>
        private uint LayOutTransforms(SceneNode node)
        {
            if (node is SceneAggregate { InstanceTransforms.Count: > 0 } aggregateWithInstances)
            {
                var instances = aggregateWithInstances.InstanceTransforms;
                var instancesStart = AllocateTransforms(instances.Count);
                CollectionsMarshal.AsSpan(instances).CopyTo(CollectionsMarshal.AsSpan(transformDataCpu)[instancesStart..]);

                return (uint)instancesStart;
            }

            var skinningSlots = node is ModelSceneNode model ? model.SkinningTransformCount : 0;
            var neverChangesTransform = !node.IsDynamic && skinningSlots == 0;

            if ((node.AdditionalFlags & SceneNodeFlags.PreTransformedVertices) != 0 || (neverChangesTransform && node.Transform.IsIdentity))
            {
                return 0;
            }

            var start = AllocateTransforms(1 + skinningSlots);
            var transforms = CollectionsMarshal.AsSpan(transformDataCpu);
            transforms[start] = node.Transform.To3x4();

            if (skinningSlots > 0)
            {
                var bones = transforms.Slice(start + 1, skinningSlots);
                bones.Clear();
                ((ModelSceneNode)node).WriteSkinningTransforms(bones);
            }

            return (uint)start;
        }

        private int AllocateTransforms(int count)
        {
            var start = transformRanges.Allocate(count);
            var end = transformRanges.End;

            if (transformDataCpu!.Count < end)
            {
                CollectionsMarshal.SetCount(transformDataCpu, end);
            }

            transformDirty.EnsureCapacity(transformDataCpu.Count);
            transformDirty.MarkRange(start, count);

            return start;
        }

        /// <summary>Gives back the runs of a node leaving the scene.</summary>
        private void FreeLayout(SceneNode node)
        {
            var id = (int)node.Id;
            var transformIndex = instanceDataCpu![id].TransformIndex;

            if (transformIndex != 0)
            {
                transformRanges.Free((int)transformIndex);
            }

            instanceRanges.Free(id);
            nodesById[id] = null;
            node.TransformSlot = 0;

            if (node is MeshCollectionNode meshNode)
            {
                morphNodes.Remove(meshNode);
            }
        }

        private void EnsureEntryCapacity(int count)
        {
            if (nodesById.Length >= count)
            {
                return;
            }

            var capacity = CapacityFor(count);
            Array.Resize(ref nodesById, capacity);
            Array.Resize(ref instanceDataCpu, capacity);
            Array.Resize(ref lodDataCpu, capacity);
            instanceDirty.EnsureCapacity(capacity);
        }

        private void UploadAllEntries()
        {
            var count = instanceRanges.End;

            InstanceBufferGpu = Upload<InstanceDataStandard>(InstanceBufferGpu, instanceDataCpu.AsSpan(0, count),
                ReservedBufferSlots.Instances, nameof(ReservedBufferSlots.Instances));
            ObjectLodGpu = Upload<ObjectLodInfo>(ObjectLodGpu, lodDataCpu.AsSpan(0, count),
                ReservedBufferSlots.BufferSlot15, "ObjectLod");

            instanceDirty.Clear();
        }

        private void UploadAllTransforms()
        {
            TransformBufferGpu = Upload<OpenTK.Mathematics.Matrix3x4>(TransformBufferGpu, CollectionsMarshal.AsSpan(transformDataCpu),
                ReservedBufferSlots.Transforms, nameof(ReservedBufferSlots.Transforms));

            transformDirty.Clear();
        }

        /// <summary>Writes the lighting entry of every node, once the scene's light probe and env map bindings are known.</summary>
        private void WriteLightingEntries()
        {
            foreach (var node in AllNodes)
            {
                WriteLightingEntry(node);
            }
        }

        internal static StorageBuffer Upload<T>(StorageBuffer? buffer, ReadOnlySpan<T> data, ReservedBufferSlots slot, string name)
            where T : struct
        {
            if (buffer == null || buffer.Size < data.Length * Unsafe.SizeOf<T>())
            {
                buffer?.Delete();
                buffer = StorageBuffer.Allocate<T>(slot, name, CapacityFor(data.Length), BufferUsage.Dynamic);
            }

            buffer.Update(data, 0);

            return buffer;
        }

        private static int CountDrawCalls(MeshCollectionNode node)
        {
            var count = 0;

            foreach (var mesh in node.AllRenderableMeshes)
            {
                count += mesh.DrawCallsOpaque.Count + mesh.DrawCallsOverlay.Count + mesh.DrawCallsBlended.Count;
            }

            return count;
        }

        // Gives each draw call of a mesh node an entry of its own, from nextIndex on
        private static void AssignDrawEntryIndices(MeshCollectionNode node, int nextIndex)
        {
            foreach (var mesh in node.AllRenderableMeshes)
            {
                Assign(mesh.DrawCallsOpaque, ref nextIndex);
                Assign(mesh.DrawCallsOverlay, ref nextIndex);
                Assign(mesh.DrawCallsBlended, ref nextIndex);
            }

            static void Assign(List<DrawCall> calls, ref int nextIndex)
            {
                foreach (var call in calls)
                {
                    call.InstanceBufferIndex = (uint)nextIndex++;
                }
            }
        }

        // Aggregates and their fragments draw from the entry of the node, so it carries the mesh index
        private static uint NodeMeshIndex(SceneNode node) => node switch
        {
            SceneAggregate aggregate => (uint)aggregate.RenderMesh.MeshIndex,
            SceneAggregate.Fragment fragment => (uint)fragment.RenderMesh.MeshIndex,
            _ => 0u,
        };

        // Fills a mesh node's draw entries from its own entry, with the tint, skinning and morph rect of each draw
        private void WriteDrawEntries(MeshCollectionNode node)
        {
            var entries = instanceDataCpu!;

            foreach (var mesh in node.AllRenderableMeshes)
            {

                var entry = entries[node.Id];
                entry.MeshBoneData = InstanceDataStandard.PackMeshBoneData(mesh);
                entry.MeshIndex = (uint)mesh.MeshIndex;

                var composite = mesh.FlexStateManager?.MorphComposite;
                var morphed = composite is { IsPlaced: true };

                if (morphed)
                {
                    entry.MorphAtlasOrigin = (uint)composite!.AtlasX | ((uint)composite.AtlasY << 16);
                    entry.MorphAtlasStride = (uint)composite.Width;
                }

                WriteDrawCallEntries(entries, node.TintAlpha, mesh.DrawCallsOpaque, entry, morphed);
                WriteDrawCallEntries(entries, node.TintAlpha, mesh.DrawCallsOverlay, entry, morphed);
                WriteDrawCallEntries(entries, node.TintAlpha, mesh.DrawCallsBlended, entry, morphed);
            }
        }

        private void WriteDrawCallEntries(InstanceDataStandard[] entries, Vector4 tint, List<DrawCall> calls, InstanceDataStandard entry, bool morphed)
        {
            foreach (var call in calls)
            {
                entry.TintAlpha = PackTint(tint * call.TintColor);
                entry.MorphVertexIdOffset = morphed ? call.VertexIdOffset : -1;

                StoreIfChanged(entries, instanceDirty, (int)call.InstanceBufferIndex, entry);
            }
        }

        /// <summary>Stores <paramref name="value"/> at <paramref name="index"/> and marks it for upload, unless it is already there.</summary>
        private static void StoreIfChanged<T>(Span<T> data, DirtyBlocks dirty, int index, in T value) where T : unmanaged
        {
            ref var slot = ref data[index];

            if (MemoryMarshal.AsBytes(new ReadOnlySpan<T>(in slot)).SequenceEqual(MemoryMarshal.AsBytes(new ReadOnlySpan<T>(in value))))
            {
                return;
            }

            slot = value;
            dirty.Mark(index);
        }

        /// <summary>
        /// Update GPU draw and object data.
        /// </summary>
        public void UpdateInstanceTransformBuffers()
        {
            if (instanceDataCpu == null || transformDataCpu == null || InstanceBufferGpu == null || TransformBufferGpu == null)
            {
                return;
            }

            var readsNodeBindings = LightingInfo.LightmapGameVersionNumber < 2;
            var rebindProbes = readsNodeBindings && boundLightProbes is { Count: > 0 };
            var rebindEnvMaps = readsNodeBindings && LightingInfo.EnvMaps.Count > 0;

            if (rebindProbes || rebindEnvMaps)
            {
                lightingRebindWork ??= new LightingRebindWork(this);
                lightingRebindWork.RebindProbes = rebindProbes;
                lightingRebindWork.RebindEnvMaps = rebindEnvMaps;
                dynamicNodeDispatch.Run(lightingRebindWork, dynamicNodes.Count);
            }

            foreach (var node in morphNodes)
            {
                WriteDrawEntries(node);
            }

            // Nodes laid out since the buffers were sized can outgrow them
            if (InstanceBufferGpu.Size < instanceRanges.End * Unsafe.SizeOf<InstanceDataStandard>())
            {
                UploadAllEntries();
            }
            else
            {
                instanceDirty.Upload<InstanceDataStandard>(InstanceBufferGpu, instanceDataCpu.AsSpan(0, instanceRanges.End));
            }

            if (TransformBufferGpu.Size < transformDataCpu.Count * Unsafe.SizeOf<OpenTK.Mathematics.Matrix3x4>())
            {
                UploadAllTransforms();
            }
            else
            {
                transformDirty.Upload<OpenTK.Mathematics.Matrix3x4>(TransformBufferGpu, CollectionsMarshal.AsSpan(transformDataCpu));
            }
        }

        // Whether the node holds the entry of its id in the last layout
        private bool IsLaidOut(SceneNode node) => node.Id < (uint)nodesById.Length && ReferenceEquals(nodesById[node.Id], node);

        internal SceneNode GetNodeById(uint id) => nodesById[id]!;

        /// <summary>Copies a node's transform into its slot of the transform buffer.</summary>
        internal void WriteTransform(SceneNode node)
        {
            if (node.TransformSlot == 0 || !IsLaidOut(node))
            {
                return;
            }

            StoreIfChanged(CollectionsMarshal.AsSpan(transformDataCpu), transformDirty, (int)node.TransformSlot, node.Transform.To3x4());
        }

        /// <summary>Copies a node's tint and alpha into its instance entry and draw entries.</summary>
        internal void WriteTint(SceneNode node)
        {
            if (!IsLaidOut(node))
            {
                return;
            }

            ref var entry = ref instanceDataCpu![node.Id];
            var tintAlpha = EntryTint(node);

            if (entry.TintAlpha != tintAlpha)
            {
                entry.TintAlpha = tintAlpha;
                instanceDirty.Mark((int)node.Id);
            }

            if (node is MeshCollectionNode meshNode)
            {
                WriteDrawEntries(meshNode);
            }
        }

        /// <summary>Rewrites the draw entries of a mesh node whose meshes changed their skinning.</summary>
        internal void RewriteDrawEntries(MeshCollectionNode node)
        {
            if (IsLaidOut(node))
            {
                WriteDrawEntries(node);
            }
        }

        private void WriteLightingEntry(SceneNode node)
        {
            if (!IsLaidOut(node))
            {
                return;
            }

            ref var entry = ref instanceDataCpu![node.Id];
            var lightingData = LightingEntry(node);

            if (entry.LightingData != lightingData)
            {
                entry.LightingData = lightingData;
                instanceDirty.Mark((int)node.Id);
            }
        }

        private void RebindMovedNodeLighting(SceneNode node, bool rebindProbes, bool rebindEnvMaps)
        {
            var lightingCache = EnableLightingCache(node);
            var lightingPosition = LightingPosition(node);

            if (lightingCache.CachedLightingOrigin == lightingPosition)
            {
                return;
            }

            lightingCache.CachedLightingOrigin = lightingPosition;

            if (rebindProbes && !lightingCache.Handshakes.HasLightProbeVolume && !BindsByHandshake(node))
            {
                lightingCache.LightProbe = ChooseLightProbeVolume(lightingPosition, node.BoundingBox, node.LightGroup);
            }

            if (rebindEnvMaps && !lightingCache.Handshakes.HasCubeMap && !BindsByHandshake(node))
            {
                if (ChooseEnvironmentMap(lightingPosition) is { } envMap)
                {
                    lightingCache.SetEnvMap(envMap);
                }
            }

            WriteLightingEntry(node);
        }

        private static SceneNodeLightingCache EnableLightingCache(SceneNode node)
            => node.LightingCache ??= new SceneNodeLightingCache();

        // Light probe volume index in the low 16 bits, env map index in the high 16. Both arrays cap
        // far below 65535, so they share a word.
        private static uint LightingEntry(SceneNode node)
        {
            var lightingCache = node.LightingCache;

            if (lightingCache == null)
            {
                return SceneLightProbe.NoLightProbeIndex;
            }

            var lightProbeIndex = lightingCache.LightProbe is { } probe ? (uint)probe.ShaderIndex : SceneLightProbe.NoLightProbeIndex;

            return lightProbeIndex | (lightingCache.EnvMapIndex << 16);
        }

        // A fragment is a single draw call, so its node entry carries that draw's tint along with its own
        private static uint EntryTint(SceneNode node)
            => PackTint(node is SceneAggregate.Fragment fragment ? node.TintAlpha * fragment.DrawCall.TintColor : node.TintAlpha);

        // Content can author out-of-range tints; the packed byte color can only represent [0, 1]
        private static uint PackTint(Vector4 tint) => Color32.FromVector4Clamped(tint).PackedValue;

        internal void UpdateSkinningTransforms(ModelSceneNode model)
        {
            var skinningSlots = model.SkinningTransformCount;

            if (transformDataCpu == null || skinningSlots == 0 || model.TransformSlot == 0)
            {
                return; // The table has not been laid out for this model yet
            }

            var boneStart = (int)model.TransformSlot + 1;
            var transforms = CollectionsMarshal.AsSpan(transformDataCpu);

            Debug.Assert(boneStart + skinningSlots <= transforms.Length);

            model.WriteSkinningTransforms(transforms.Slice(boneStart, skinningSlots));
            transformDirty.MarkRange(boneStart, skinningSlots);
        }

        /// <summary>
        /// Uploads the LOD level each setup selected this frame, which the cull shader tests fragments against.
        /// </summary>
        private void UpdateActiveLodBits()
        {
            if (lodAggregates.Count == 0 || ActiveLodBitsGpu == null)
            {
                return;
            }

            foreach (var aggregate in lodAggregates)
            {
                aggregate.WriteActiveLodBits(activeLodBits);
            }

            ActiveLodBitsGpu.Update<uint>(activeLodBits, 0);
        }

        private void CreateIndirectDrawBuffers(bool deletePrevious = false)
        {
            var aggregateSceneNodes = staticNodes.OfType<SceneAggregate>().Where(agg => agg.CanDrawIndirect).ToList();
            var aggregateDrawCallCount = 0;
            var aggregateMeshletCount = 0;
            var aggregateCommandCount = 0;

            foreach (var agg in aggregateSceneNodes)
            {
                aggregateDrawCallCount += agg.RenderMesh.DrawCallsOpaque.Count;
                aggregateMeshletCount += agg.RenderMesh.Meshlets.Count;

                // Instanced fragments reuse one draw call with a transform each, so a fragment issues its own
                // commands but shares the cull data they point at
                foreach (var fragment in agg.Fragments)
                {
                    aggregateCommandCount += fragment.DrawCall.NumMeshlets;
                }
            }

            if (deletePrevious)
            {
                DeleteIndirectDrawBuffers();
            }

            IndirectLayoutVersion++;

            if (aggregateMeshletCount == 0)
            {
                return;
            }

            // draw bounds
            {
                var drawBounds = new DrawBounds[aggregateDrawCallCount];
                var index = 0;
                foreach (var agg in aggregateSceneNodes)
                {
                    foreach (var drawCall in agg.RenderMesh.DrawCallsOpaque)
                    {
                        // the cull shader transforms these, for instanced fragments and the 3d skybox
                        var bounds = drawCall.DrawBounds ?? agg.RenderMesh.BoundingBox;

                        drawBounds[index].Min = bounds.Min;
                        drawBounds[index].Max = bounds.Max;
                        index++;
                    }
                }

                DrawBoundsGpu = new StorageBuffer(ReservedBufferSlots.AggregateDrawBounds, nameof(ReservedBufferSlots.AggregateDrawBounds));
                DrawBoundsGpu.Create(drawBounds, BufferUsage.Static);
            }

            // meshlets
            {
                var meshletDataGpu = new MeshletCullInfo[aggregateMeshletCount];
                var commandMeshlets = new uint[aggregateCommandCount];
                var indirectDrawsGpu = new DrawElementsIndirectCommand[aggregateCommandCount];

                // Commands are laid out fragment by fragment, so each draw call multidraws its
                // [FirstMeshlet, FirstMeshlet + NumMeshlets) range once per fragment drawing it
                var sceneDrawCount = 0;
                var sceneMeshletCount = 0;
                var sceneCommandCount = 0;
                var compactionRequestList = new List<uint>();

                foreach (var agg in aggregateSceneNodes)
                {
                    var aggregateCommandStart = sceneCommandCount;

                    agg.IndirectDrawByteOffset = aggregateCommandStart * Unsafe.SizeOf<DrawElementsIndirectCommand>();
                    agg.CompactionIndex = compactionRequestList.Count / 2;

                    // Cull data is shared by every fragment drawing the draw call, so it stays in aggregate space
                    for (var drawCallIndex = 0; drawCallIndex < agg.RenderMesh.DrawCallsOpaque.Count; drawCallIndex++)
                    {
                        var sharedCall = agg.RenderMesh.DrawCallsOpaque[drawCallIndex];
                        var lastMeshlet = sharedCall.FirstMeshlet + sharedCall.NumMeshlets;

                        for (var meshletIndex = sharedCall.FirstMeshlet; meshletIndex < lastMeshlet; meshletIndex++)
                        {
                            meshletDataGpu[sceneMeshletCount + meshletIndex] = new MeshletCullInfo
                            {
                                Bounds = agg.RenderMesh.Meshlets[meshletIndex].PackedAABB,
                                Cone = agg.RenderMesh.Meshlets[meshletIndex].CullingData,
                                ParentDrawBoundsIndex = (uint)(sceneDrawCount + drawCallIndex),
                            };
                        }
                    }

                    foreach (var fragment in agg.Fragments)
                    {
                        var fragmentInstanceId = fragment.Id;
                        var drawCall = fragment.DrawCall;

                        var start = drawCall.FirstMeshlet;
                        var stop = start + drawCall.NumMeshlets;

                        if (start < 0 || drawCall.NumMeshlets < 0 || stop > agg.RenderMesh.Meshlets.Count)
                        {
                            throw new InvalidDataException($"Draw call meshlet range {start}+{drawCall.NumMeshlets} exceeds the {agg.RenderMesh.Meshlets.Count} meshlets of the mesh");
                        }

                        var drawFirstIndex = drawCall.StartIndex / drawCall.IndexSizeInBytes;
                        var drawEndIndex = drawFirstIndex + drawCall.IndexCount;

                        for (var drawMeshletIndex = start; drawMeshletIndex < stop; drawMeshletIndex++)
                        {
                            var meshlet = agg.RenderMesh.Meshlets[drawMeshletIndex];
                            var commandIndex = sceneCommandCount++;

                            commandMeshlets[commandIndex] = (uint)(sceneMeshletCount + drawMeshletIndex);

                            var count = meshlet.TriangleCount * 3;
                            var firstIndex = (uint)meshlet.TriangleOffset * 3;

                            if (count == 0 && firstIndex == 0)
                            {
                                // older meshlets
                                var tris = drawCall.IndexCount / 3;
                                var clusters = drawCall.NumMeshlets;
                                var trisPerCluster = tris / clusters;

                                count = (uint)trisPerCluster * 3;
                                firstIndex = (uint)(drawMeshletIndex * count);
                            }

                            if ((long)firstIndex + count > drawEndIndex)
                            {
                                throw new InvalidDataException($"Meshlet index range {firstIndex}+{count} exceeds the draw call indices ending at {drawEndIndex}");
                            }

                            if (!fragment.LayerEnabled || !fragment.Visible)
                            {
                                count = 0;
                            }

                            // Indices are relative to drawCall.BaseVertex, so meshlet.VertexOffset is not needed

                            indirectDrawsGpu[commandIndex] = new DrawElementsIndirectCommand
                            {
                                Count = count,
                                InstanceCount = 1,
                                FirstIndex = firstIndex,
                                BaseVertex = drawCall.BaseVertex,
                                BaseInstance = fragmentInstanceId,
                            };
                        }
                    }

                    agg.IndirectDrawCount = sceneCommandCount - aggregateCommandStart;

                    compactionRequestList.Add((uint)agg.IndirectDrawCount);
                    compactionRequestList.Add((uint)aggregateCommandStart);

                    sceneMeshletCount += agg.RenderMesh.Meshlets.Count;
                    sceneDrawCount += agg.RenderMesh.DrawCallsOpaque.Count;
                }

                SceneMeshletCount = sceneCommandCount;

                CommandMeshletsGpu = new StorageBuffer(ReservedBufferSlots.AggregateCommandMeshlets, nameof(ReservedBufferSlots.AggregateCommandMeshlets));
                CommandMeshletsGpu.Create(commandMeshlets, BufferUsage.Static);

                MeshletDataGpu = new StorageBuffer(ReservedBufferSlots.AggregateMeshlets, nameof(ReservedBufferSlots.AggregateMeshlets));
                MeshletDataGpu.Create(meshletDataGpu, BufferUsage.Static);

                var compactedCounts = new uint[compactionRequestList.Count / 2];

                for (var request = 0; request < compactedCounts.Length; request++)
                {
                    compactedCounts[request] = compactionRequestList[request * 2];
                }

                IndirectDrawTemplate = indirectDrawsGpu;
                CompactedCountsTemplate = compactedCounts;

                CompactionRequestsGpu = new StorageBuffer(ReservedBufferSlots.BufferSlot15, "CompactionRequests");
                CompactionRequestsGpu.Create(compactionRequestList, BufferUsage.Static);
            }

            OcclusionDebug = new OcclusionDebugRenderer(this, RendererContext);
        }

        private void DeleteIndirectDrawBuffers()
        {
            DrawBoundsGpu?.Delete();
            MeshletDataGpu?.Delete();
            CommandMeshletsGpu?.Delete();
            CompactionRequestsGpu?.Delete();
            OcclusionDebug?.OccludedBoundsDebugGpu?.Delete();
            OcclusionDebug = null;

            DrawBoundsGpu = null;
            MeshletDataGpu = null;
            CommandMeshletsGpu = null;
            CompactionRequestsGpu = null;
            IndirectDrawTemplate = null;
            CompactedCountsTemplate = null;
            SceneMeshletCount = 0;
        }

        /// <summary>Uploads the latest lighting, environment map, and light probe data to their respective GPU uniform buffers.</summary>
        public void UpdateBuffers()
        {
            Debug.Assert(lightingBuffer is not null && envMapBuffer is not null && lpvBuffer is not null);

            lightingBuffer.Update();
            envMapBuffer.Update();
            lpvBuffer.Update();
        }

        /// <summary>Uploads the lighting constants, which <see cref="SetSceneBuffers"/> binds.</summary>
        internal void UpdateLightingBuffer() => lightingBuffer?.Update();

        /// <summary>Binds the lighting and draw buffers to their reserved slots.</summary>
        public void SetSceneBuffers()
        {
            Debug.Assert(lightingBuffer is not null && envMapBuffer is not null && lpvBuffer is not null);

            lightingBuffer.BindBufferBase();
            envMapBuffer.BindBufferBase();
            lpvBuffer.BindBufferBase();
            BindDrawBuffers();
            LightingInfo.BindBarnLightBuffer();
        }

        // Nodes that draw themselves read these by id without binding them, so rebind on every scene switch
        internal void BindDrawBuffers()
        {
            InstanceBufferGpu?.BindBufferBase();
            TransformBufferGpu?.BindBufferBase();
        }

        /// <summary>
        /// Tests a node against a visibility row, such as a PVS or the sun row. A node that touches no
        /// visibility cluster is never vis culled, and an empty row passes everything.
        /// </summary>
        /// <param name="node">The node to test.</param>
        /// <param name="visibilityRow">A cluster bitfield, one bit per cluster id.</param>
        /// <returns>Whether the node may draw.</returns>
        public bool IsNodeInPvs(SceneNode node, ReadOnlySpan<byte> visibilityRow)
        {
            if (visibilityRow.IsEmpty || VoxelVisibility == null || (node.Flags & ObjectTypeFlags.DisableVisCulling) != 0)
            {
                return true;
            }

            return IsInPvs(node.GetVisClusters(VoxelVisibility, WorldToVisibility), visibilityRow);
        }

        /// <summary>Gets whether any of the vis clusters is visible in the row, or either of them is empty.</summary>
        internal static bool IsInPvs(ReadOnlySpan<ushort> clusters, ReadOnlySpan<byte> visibilityRow)
        {
            if (clusters.IsEmpty || visibilityRow.IsEmpty)
            {
                return true;
            }

            foreach (var cluster in clusters)
            {
                if (cluster < visibilityRow.Length * 8 && MathUtils.GetBit(visibilityRow, cluster))
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>Gets whether a draw of a node is drawn into the views, see <see cref="RenderSettings.DrawFilter"/>.</summary>
        internal bool IsDrawn(RenderMaterial material, SceneNode node)
            => Settings.DrawFilter?.GetVisibility(node, material) is null or DrawVisibility.Drawn;

        // Geometry that blocks light casts shadows whatever its material says
        internal bool CastsShadows(RenderMaterial material, SceneNode node)
            => Settings.DrawFilter?.GetVisibility(node, material) switch
            {
                DrawVisibility.Hidden => false,
                DrawVisibility.ShadowOnly => true,
                _ => material.BlocksLight || !material.DoNotCastShadows,
            };

        internal void UpdateIndirectRenderingState()
        {
            CompactMeshletDraws = false;
            DrawMeshletsIndirect = Settings.EnableIndirectDraws && SceneMeshletCount > 0 && IndirectDrawTemplate != null;

            if (DrawMeshletsIndirect)
            {
                CompactMeshletDraws = GLEnvironment.IndirectCountSupported && Settings.EnableCompaction;
            }
        }

        /// <summary>Enables or disables a layer.</summary>
        /// <param name="layer">The layer.</param>
        /// <param name="enabled">Whether the nodes on it may be shown.</param>
        public void SetLayerEnabled(WorldLayer layer, bool enabled)
        {
            ArgumentNullException.ThrowIfNull(layer);

            SetLayersEnabled([layer], enabled);
        }

        /// <summary>Enables or disables some layers, leaving the others as they are.</summary>
        /// <param name="layers">The layers.</param>
        /// <param name="enabled">Whether the nodes on them may be shown.</param>
        public void SetLayersEnabled(IEnumerable<WorldLayer> layers, bool enabled)
        {
            ArgumentNullException.ThrowIfNull(layers);

            HashSet<WorldLayer> changed = [];

            foreach (var layer in layers)
            {
                if (enabled ? disabledLayers.Remove(layer) : disabledLayers.Add(layer))
                {
                    changed.Add(layer);
                }
            }

            if (changed.Count == 0)
            {
                return;
            }

            foreach (var node in AllNodes)
            {
                if (node.Layers.Any(changed.Contains))
                {
                    node.LayerEnabled = AreLayersEnabled(node.Layers);
                }
            }
        }

        /// <summary>Gets whether a layer is enabled, as every layer is until <see cref="SetLayerEnabled"/> disables it.</summary>
        /// <param name="layer">The layer.</param>
        /// <returns>Whether the nodes on the layer may be shown.</returns>
        public bool IsLayerEnabled(WorldLayer layer)
        {
            ArgumentNullException.ThrowIfNull(layer);

            return !disabledLayers.Contains(layer);
        }

        /// <summary>Gets whether every one of some layers is enabled, as a node on them needs to be shown.</summary>
        /// <param name="layers">The layers, of which none means always shown.</param>
        /// <returns>Whether all of them are enabled.</returns>
        public bool AreLayersEnabled(ImmutableArray<WorldLayer> layers)
        {
            for (var i = 0; i < layers.Length; i++)
            {
                if (disabledLayers.Contains(layers[i]))
                {
                    return false;
                }
            }

            return true;
        }

        /// <summary>
        /// Marks the spatial set that owns the given node as dirty so it will be rebuilt on the next update.
        /// </summary>
        /// <param name="node">The node whose owning set should be dirtied.</param>
        /// <returns><see langword="true"/> if the node was found and its set was dirtied; <see langword="false"/> if the node is not part of this scene.</returns>
        public bool MarkParentSetDirty(SceneNode node)
        {
            if (!IsLaidOut(node) && !nodesToLayOut.Contains(node))
            {
                return false;
            }

            if (node.IsDynamic)
            {
                DynamicSet.Dirty = true;
            }
            else
            {
                StaticSet.Dirty = true;
            }

            return true;
        }

        /// <summary>Rebuilds the static and dynamic node sets from their current node lists, if dirty.</summary>
        public void UpdateSpatialSets()
        {
            SpatialSetVersion++;

            if (StaticSet.Dirty)
            {
                StaticSet.Clear();
                IndirectFragmentSet.Clear();

                foreach (var node in staticNodes)
                {
                    if (!node.LayerEnabled)
                    {
                        continue;
                    }

                    // Static nodes never move, so the set holds their clusters for the PVS test of its queries
                    var visClusters = VoxelVisibility == null || (node.Flags & ObjectTypeFlags.DisableVisCulling) != 0
                        ? []
                        : node.GetVisClusters(VoxelVisibility, WorldToVisibility);

                    var set = node is SceneAggregate.Fragment { Parent.CanDrawIndirect: true }
                        ? IndirectFragmentSet
                        : StaticSet;

                    set.Insert(node, visClusters);
                }

                StaticSet.Dirty = false;
            }

            if (DynamicSet.Dirty)
            {
                DynamicSet.Clear();

                foreach (var node in dynamicNodes)
                {
                    if (node.LayerEnabled)
                    {
                        DynamicSet.Insert(node);
                    }
                }

                DynamicSet.Dirty = false;
            }
        }

        /// <summary>
        /// Wetness coverage, drying amount, rain strength and puddle ripple strength, read from the map's
        /// <c>info_map_parameters</c>. Holds that entity's own defaults when the map has none.
        /// </summary>
        public Vector4 EnvironmentWetness { get; set; } = new(1f, 0f, 1f, 1f);

        /// <summary>Puddle ripple direction, over 0 to 1 for a full turn.</summary>
        public float PuddleWindDirection { get; set; }

        /// <summary>Writes the scene's fog and weather parameters into the provided view constants structure.</summary>
        /// <param name="viewConstants">The view constants to update.</param>
        public void SetFogConstants(ViewConstants viewConstants)
            => SetFogConstants(viewConstants, FogInfo, FogSpace.World);

        /// <summary>
        /// Writes the scene's weather parameters and the fog a view of it draws with into the provided
        /// view constants structure.
        /// </summary>
        /// <param name="viewConstants">The view constants to update.</param>
        /// <param name="fog">The fog the view draws with.</param>
        /// <param name="fogSpace">Converts authored fog distances and heights into the view's space.</param>
        /// <param name="viewForward">The direction the view looks in.</param>
        internal void SetFogConstants(ViewConstants viewConstants, WorldFogInfo fog, FogSpace fogSpace, Vector3 viewForward = default)
        {
            ArgumentNullException.ThrowIfNull(fog);

            fog.SetFogUniforms(viewConstants, Settings.FogEnabled, fogSpace, viewForward);

            viewConstants.EnvWetness = EnvironmentWetness;
            viewConstants.EnvWetnessRipple = new Vector4(PuddleWindDirection, 0f, 0f, 0f);
        }

        /// <summary>
        /// Assigns each scene node its best-matching light probe volume and uploads probe data to the GPU light probe uniform buffer.
        /// </summary>
        public void CalculateLightProbeBindings()
        {
            Debug.Assert(lpvBuffer is not null);

            if (LightingInfo.LightProbes.Count == 0)
            {
                return;
            }

            LightingInfo.LightProbes.Sort((a, b) => a.HandShake.CompareTo(b.HandShake));
            LightingInfo.BuildProbeAtlas();

            var sortedLightProbes = LightingInfo.LightProbes
                .Where(LightingInfo.IsInProbeAtlas)
                .OrderByDescending(static lpv => lpv.IndoorOutdoorLevel)
                .ThenBy(static lpv => lpv.LocalBoundingBox.Size.X * lpv.LocalBoundingBox.Size.Y * lpv.LocalBoundingBox.Size.Z)
                .Take(LightProbeVolumeArray.MAX_PROBES)
                .ToList();

            var i = 0;
            foreach (var probe in sortedLightProbes)
            {
                probe.ShaderIndex = i;
                lpvBuffer.Data.Probes[i] = probe.CalculateGpuProbeData();
                i++;
            }

            boundLightProbes = sortedLightProbes;

            if (sortedLightProbes.Count == 0)
            {
                // remove baked lighting from probe attribute?
                return;
            }

            // A node is only bound to a volume that can be sampled, and is otherwise given the one around it
            var boundSet = sortedLightProbes.ToHashSet();

            foreach (var node in AllNodes)
            {
                var lightingCache = EnableLightingCache(node);

                lightingCache.CachedLightingOrigin = null;

                var precomputedProbe = FindPrecomputedLightProbe(node, lightingCache);

                if (precomputedProbe != null && boundSet.Contains(precomputedProbe))
                {
                    lightingCache.LightProbe = precomputedProbe;
                }
                else if (precomputedProbe == null && BindsByHandshake(node))
                {
                    lightingCache.LightProbe = null;
                }
                else if (lightingCache.LightProbe == null || !boundSet.Contains(lightingCache.LightProbe))
                {
                    lightingCache.LightProbe = ChooseLightProbeVolume(LightingPosition(node), node.BoundingBox, node.LightGroup);
                }
            }
        }

        // VR maps bind lighting only by precomputed handshakes, so a node that names either is never bound by position
        private bool BindsByHandshake(SceneNode node)
            => LightingInfo.LightmapGameVersionNumber == 0 && node.LightingCache is { Handshakes.HasAny: true };

        private SceneLightProbe? FindPrecomputedLightProbe(SceneNode node, SceneNodeLightingCache lightingCache)
        {
            if (node.EntityData is { } entityData
                && LightingInfo.LightProbes.Find(p => ReferenceEquals(p.EntityData, entityData)) is { } selfProbe)
            {
                return selfProbe;
            }

            if (!lightingCache.Handshakes.HasLightProbeVolume)
            {
                return null;
            }

            return LightingInfo.ProbeHandshakes.GetValueOrDefault(lightingCache.Handshakes.LightProbeVolume);
        }

        internal IReadOnlyList<SceneLightProbe> ProbeAtlasVolumes
            => boundLightProbes ?? [];

        /// <summary>
        /// Returns the environment map that best covers a position: one whose volume contains it, the
        /// highest priority among those and then the nearest to its origin, otherwise the one whose
        /// volume is nearest.
        /// </summary>
        /// <param name="position">A position in this scene.</param>
        /// <returns>The environment map, or <see langword="null"/> when the scene has none.</returns>
        public SceneEnvMap? ChooseEnvironmentMap(Vector3 position)
        {
            SceneEnvMap? best = null;
            var bestPriority = int.MinValue;
            var bestScore = float.MaxValue;

            // Only the uploaded ones, which have their inverse transform and a shader index
            var envMaps = CollectionsMarshal.AsSpan(LightingInfo.EnvMaps);
            envMaps = envMaps[..Math.Min(envMaps.Length, EnvMapArray.MAX_ENVMAPS)];

            foreach (var envMap in envMaps)
            {
                // The world bounds enclose the volume, so outside them the position cannot be inside it
                if (!envMap.BoundingBox.Contains(position))
                {
                    continue;
                }

                var score = EnvMapDistanceSquared(envMap, position, out var inside);

                if (!inside
                    || envMap.IndoorOutdoorLevel < bestPriority
                    || (envMap.IndoorOutdoorLevel == bestPriority && score > bestScore))
                {
                    continue;
                }

                best = envMap;
                bestPriority = envMap.IndoorOutdoorLevel;
                bestScore = score;
            }

            if (best != null)
            {
                return best;
            }

            // No volume contains it, so choose the nearest one
            foreach (var envMap in envMaps)
            {
                var score = EnvMapDistanceSquared(envMap, position, out _);

                if (score > bestScore)
                {
                    continue;
                }

                best = envMap;
                bestScore = score;
            }

            return best;
        }

        // Squared distance from the env map's volume, or from its origin when the volume contains the position
        private static float EnvMapDistanceSquared(SceneEnvMap envMap, Vector3 position, out bool inside)
        {
            var local = Vector3.Transform(position, envMap.WorldToLocal);
            var originDistance = local.LengthSquared();

            if (envMap.ProjectionMode == 0)
            {
                // A sphere's bounds are its influence radius on every side
                var radius = envMap.LocalBoundingBox.Max.X;
                inside = originDistance < radius * radius;

                if (inside)
                {
                    return originDistance;
                }

                var outside = MathF.Sqrt(originDistance) - radius;
                return outside * outside;
            }

            var distance = envMap.LocalBoundingBox.DistanceSquared(local);
            inside = distance == 0f;

            return inside ? originDistance : distance;
        }

        /// <summary>
        /// Returns the probe volume that best covers a position: one that contains it, the highest priority among
        /// those and then the nearest to its origin, otherwise the nearest one that reaches the object.
        /// </summary>
        /// <param name="position">A position in this scene.</param>
        /// <param name="objectBounds">
        /// The bounds of the object lit at the position. A volume that does not contain the position is only chosen
        /// when it is within half the diagonal of the bounds from their center, or always when this is <see langword="null"/>.
        /// </param>
        /// <param name="lightGroup">The light group token of the object, which only volumes listing it can be chosen for.</param>
        /// <returns>The probe volume, or <see langword="null"/> when the scene has none.</returns>
        public SceneLightProbe? ChooseLightProbeVolume(Vector3 position, AABB? objectBounds = null, uint lightGroup = 0)
        {
            if (boundLightProbes == null)
            {
                return null;
            }

            SceneLightProbe? best = null;
            var bestInside = false;
            var bestPriority = int.MinValue;
            var bestScore = float.MaxValue;

            var boundsCenter = objectBounds?.Center ?? position;
            var maxReachSquared = objectBounds is { } bounds ? Vector3.DistanceSquared(boundsCenter, bounds.Min) : float.MaxValue;

            foreach (var probe in CollectionsMarshal.AsSpan(boundLightProbes))
            {
                if (!probe.LightGroups.Contains(lightGroup))
                {
                    continue;
                }

                // The world box contains the oriented one, so a probe it neither contains nor reaches is out of reach
                if (!probe.BoundingBox.Contains(position) && probe.BoundingBox.DistanceSquared(boundsCenter) > maxReachSquared)
                {
                    continue;
                }

                var local = Vector3.Transform(position, probe.WorldToLocal);
                var outsideDistance = probe.LocalBoundingBox.DistanceSquared(local);
                var inside = outsideDistance == 0f;

                if (!inside && objectBounds != null)
                {
                    var centerLocal = Vector3.Transform(boundsCenter, probe.WorldToLocal);

                    if (probe.LocalBoundingBox.DistanceSquared(centerLocal) > maxReachSquared)
                    {
                        continue;
                    }
                }

                var score = inside ? local.LengthSquared() : outsideDistance;

                if (inside)
                {
                    if (bestInside)
                    {
                        if (probe.IndoorOutdoorLevel < bestPriority)
                        {
                            continue;
                        }

                        if (probe.IndoorOutdoorLevel == bestPriority && score > bestScore)
                        {
                            continue;
                        }
                    }
                }
                else
                {
                    if (bestInside || score > bestScore)
                    {
                        continue;
                    }
                }

                best = probe;
                bestInside = inside;
                bestPriority = probe.IndoorOutdoorLevel;
                bestScore = score;
            }

            return best;
        }

        /// <summary>Adds the environment map a node reflects, if it has one.</summary>
        /// <param name="node">A node in this scene.</param>
        /// <param name="envMaps">The list the environment map is added to.</param>
        public void GetEnvMapsUsedBy(SceneNode node, List<SceneEnvMap> envMaps)
        {
            ArgumentNullException.ThrowIfNull(node);
            ArgumentNullException.ThrowIfNull(envMaps);

            // Shader indices are assigned in order over the sorted list
            var shaderIndex = node.LightingCache?.EnvMapIndex ?? 0u;

            if (shaderIndex < LightingInfo.EnvMaps.Count)
            {
                envMaps.Add(LightingInfo.EnvMaps[(int)shaderIndex]);
            }
        }

        /// <summary>
        /// Assigns environment maps to scene nodes based on spatial overlap and precomputed handshakes, and uploads env map data to the GPU uniform buffer.
        /// </summary>
        public void CalculateEnvironmentMaps()
        {
            LightingInfo.BuildEnvMapArray();

            if (LightingInfo.EnvMaps.Count == 0)
            {
                // Zero environment maps tells the shaders to use a flat reflection
                LightingInfo.LightingData.EnvMapSizeConstants = Vector4.Zero;

                // A node that names an environment map the world does not contain reflects nothing, unlike a node that names none
                foreach (var node in AllNodes)
                {
                    var lightingCache = EnableLightingCache(node);
                    lightingCache.EnvMapIndex = lightingCache.Handshakes.HasCubeMap ? SceneEnvMap.NoEnvMapIndex : 0u;
                }

                return;
            }

            var firstTexture = LightingInfo.EnvMaps.First().EnvMapTexture;

            var isRgbm = RendererContext.FileLoader.GameInfo.EnvironmentMapsAreRgbm
                || (LightingInfo.LightmapVersionNumber > 0 && LightingInfo.LightmapGameVersionNumber == 0);

            LightingInfo.LightingData.EnvMapSizeConstants = new Vector4(firstTexture.NumMipLevels - 1, firstTexture.Depth, isRgbm ? 1 : 0, 0);

            static int IndoorPriorityCompare(SceneEnvMap a, SceneEnvMap b)
            {
                var indoor = b.IndoorOutdoorLevel.CompareTo(a.IndoorOutdoorLevel);
                if (indoor != 0)
                {
                    return indoor;
                }

                var volume = a.InfluenceVolume.CompareTo(b.InfluenceVolume);
                return volume != 0 ? volume : a.ArrayIndex.CompareTo(b.ArrayIndex);
            }

            static int HandShakeCompare(SceneEnvMap a, SceneEnvMap b) => a.HandShake.CompareTo(b.HandShake);

            // SteamVR Home nodes name their environment map by its index in handshake order
            LightingInfo.EnvMaps.Sort(LightingInfo.LightmapGameVersionNumber == 0 ? HandShakeCompare : IndoorPriorityCompare);

            var nodes = new List<SceneNode>();
            var overlapping = new Dictionary<SceneNode, List<SceneEnvMap>>();
            var i = 0;

            foreach (var envMap in LightingInfo.EnvMaps)
            {
                if (i >= EnvMapArray.MAX_ENVMAPS)
                {
                    RendererContext.Logger.LogError("Envmap array index {Index} is too large, skipping! Max: {MaxEnvMaps}", i, EnvMapArray.MAX_ENVMAPS);
                    continue;
                }

                StaticSet.Query(envMap.BoundingBox, nodes);
                IndirectFragmentSet.Query(envMap.BoundingBox, nodes);
                DynamicSet.Query(envMap.BoundingBox, nodes);

                foreach (var node in nodes)
                {
                    if (!overlapping.TryGetValue(node, out var envMaps))
                    {
                        overlapping[node] = envMaps = [];
                    }

                    envMaps.Add(envMap);
                }

                UpdateGpuEnvmapData(envMap, i);
                envMap.ShaderIndex = i;
                i++;

                nodes.Clear();
            }

            foreach (var node in AllNodes)
            {
                var lightingCache = EnableLightingCache(node);

                AssignEnvironmentMaps(node, lightingCache, overlapping.GetValueOrDefault(node) ?? []);
            }
        }

        /// <summary>
        /// Picks a node's environment maps again, for when its <see cref="SceneNode.LightingOrigin"/> changed after
        /// the scene was lit. A dynamic node's light probe volume follows on its own, in <see cref="UpdateInstanceTransformBuffers"/>.
        /// </summary>
        public void UpdateNodeEnvironmentMaps(SceneNode node)
        {
            ArgumentNullException.ThrowIfNull(node);

            if (LightingInfo.EnvMaps.Count == 0)
            {
                return;
            }

            var overlapping = overlappingEnvMaps;
            overlapping.Clear();

            var envMapCount = Math.Min(LightingInfo.EnvMaps.Count, EnvMapArray.MAX_ENVMAPS);

            for (var i = 0; i < envMapCount; i++)
            {
                var envMap = LightingInfo.EnvMaps[i];

                if (envMap.BoundingBox.Intersects(node.BoundingBox))
                {
                    overlapping.Add(envMap);
                }
            }

            AssignEnvironmentMaps(node, EnableLightingCache(node), overlapping);
            WriteLightingEntry(node);
        }

        private readonly List<SceneEnvMap> overlappingEnvMaps = [];

        private static Vector3 LightingPosition(SceneNode node) => node.LightingOrigin ?? node.BoundingBox.Center;

        // Picks the one environment map a node reflects from the ones it overlaps
        private void AssignEnvironmentMaps(SceneNode node, SceneNodeLightingCache lightingCache, List<SceneEnvMap> envMaps)
        {
            // A moving node picks its lighting from its position again
            lightingCache.CachedLightingOrigin = null;

            var precomputedHandshake = lightingCache.Handshakes.CubeMap;
            SceneEnvMap? preComputed = default;
            var handshakeDecided = false;
            var hasNoEnvMap = false;

            if (node.EntityData is { } entityData
                && LightingInfo.EnvMaps.Find(e => ReferenceEquals(e.EntityData, entityData)) is { } selfEnvMap)
            {
                envMaps.Clear();
                envMaps.Add(selfEnvMap);
            }
            else if (lightingCache.Handshakes.HasCubeMap)
            {
                if (LightingInfo.LightmapGameVersionNumber == 0 && !LightingInfo.EnvMapHandshakes.ContainsKey(precomputedHandshake))
                {
                    // The engine only binds an environment map whose handshake the node names, and has none otherwise
                    envMaps.Clear();
                    hasNoEnvMap = true;
                    handshakeDecided = true;
                }
                else if (LightingInfo.EnvMapHandshakes.TryGetValue(precomputedHandshake, out preComputed))
                {
                    envMaps.Clear();
                    envMaps.Add(preComputed);
                    handshakeDecided = true;
                }
                else
                {
#if DEBUG
                    RendererContext.Logger.LogDebug("An envmap with handshake [{Handshake}] does not exist for node at {Center}", precomputedHandshake, node.BoundingBox.Center);
#endif
                }
            }
            else if (BindsByHandshake(node))
            {
                envMaps.Clear();
                hasNoEnvMap = true;
            }

            if (node.LightingOrigin is { } lightingOrigin)
            {
                if (LightingInfo.LightmapGameVersionNumber <= 1)
                {
                    // A handshake match takes precedence over the lighting origin
                    if (!handshakeDecided)
                    {
                        envMaps.Clear();
                        foreach (var envMap in LightingInfo.EnvMaps)
                        {
                            if (envMap.BoundingBox.Contains(lightingOrigin))
                            {
                                envMaps.Add(envMap);
                            }
                        }
                    }
                }
                else if (LightingInfo.LightmapGameVersionNumber >= 2)
                {
                    // A lighting origin within 0.1 units of an env map origin selects only that env map
                    foreach (var envMap in LightingInfo.EnvMaps)
                    {
                        if (Vector3.DistanceSquared(envMap.Transform.Translation, lightingOrigin) < 0.01f)
                        {
                            envMaps.Clear();
                            envMaps.Add(envMap);
                            break;
                        }
                    }
                }
            }

            envMaps.Sort((a, b) =>
            {
                var result = b.IndoorOutdoorLevel.CompareTo(a.IndoorOutdoorLevel);
                if (result != 0)
                {
                    return result;
                }

                var aDistance = Vector3.Distance(node.BoundingBox.Center, a.BoundingBox.Center);
                var bDistance = Vector3.Distance(node.BoundingBox.Center, b.BoundingBox.Center);

                return aDistance.CompareTo(bDistance);
            });

            // The first entry is the highest priority one, which is the single map the node reflects
            lightingCache.EnvMapIndex = 0u;

            if (hasNoEnvMap)
            {
                lightingCache.EnvMapIndex = SceneEnvMap.NoEnvMapIndex;
            }
            else
            {
                foreach (var envMap in envMaps)
                {
                    if (lightingCache.SetEnvMap(envMap))
                    {
                        break;
                    }
                }
            }

#if DEBUG
            if (preComputed != default)
            {
                var vrfComputed = envMaps.FirstOrDefault();
                if (vrfComputed is null)
                {
                    RendererContext.Logger.LogDebug("Could not find any envmaps for node {DebugName}. Valve precomputed envmap is at {Center} [{Handshake}]", node.DebugName, preComputed.BoundingBox.Center, precomputedHandshake);
                    return;
                }

                if (vrfComputed.HandShake == precomputedHandshake)
                {
                    return;
                }

                var debugOrigin = node.LightingOrigin ?? Vector3.Zero;
                var vrfDistance = Vector3.Distance(debugOrigin, vrfComputed.BoundingBox.Center);
                var preComputedDistance = Vector3.Distance(debugOrigin, LightingInfo.EnvMapHandshakes[precomputedHandshake].BoundingBox.Center);

                var anyIndex = envMaps.FindIndex(x => x.HandShake == precomputedHandshake);

                RendererContext.Logger.LogDebug("Topmost calculated envmap doesn't match with the precomputed one (dists: vrf={VrfDistance} s2={PreComputedDistance}) for node at {Center} [{Handshake}]{IterateInfo}",
                    vrfDistance, preComputedDistance, node.BoundingBox.Center, precomputedHandshake,
                    anyIndex > 0 ? $" (however it's still binned at a higher iterate index {anyIndex})" : string.Empty);
            }
#endif
        }

        private void UpdateGpuEnvmapData(SceneEnvMap envMap, int index)
        {
            Debug.Assert(envMapBuffer is not null);

            if (!Matrix4x4.Invert(envMap.Transform, out var worldToLocal))
            {
                throw new InvalidOperationException("Matrix invert failed");
            }

            envMap.WorldToLocal = worldToLocal;

            var boundsExtend = new Vector3(SceneEnvMap.BoundsExtend);
            var projectionBounds = envMap.ProjectionBounds ?? envMap.LocalBoundingBox;
            var radius = envMap.LocalBoundingBox.Max.X;

            envMapBuffer.Data.EnvMaps[index] = new EnvMapData
            {
                WorldToLocal = worldToLocal,
                BoxMins = envMap.LocalBoundingBox.Min - boundsExtend,
                ArrayIndex = (uint)envMap.ArrayIndex,
                BoxMaxs = envMap.LocalBoundingBox.Max + boundsExtend,
                ProjectionMins = projectionBounds.Min,
                InvRadius = radius > 0f ? 1f / radius : 0f,
                ProjectionMaxs = projectionBounds.Max,
                InvEdgeWidth = new Vector4(SceneEnvMap.GetInverseEdgeFade(envMap.EdgeFadeDists), 0),
                Origin = envMap.Transform.Translation,
                ProjectionType = (uint)envMap.ProjectionMode,
                Color = envMap.Tint,
                AssociatedLPV = GetBoundLightProbeIndex(LightingInfo.ProbeHandshakes.GetValueOrDefault(envMap.HandShake)),
                NormalizationSH = envMap.NormalizationSH
            };
        }

        private int GetBoundLightProbeIndex(SceneLightProbe? probe)
        {
            if (probe == null || boundLightProbes == null)
            {
                return -1;
            }

            var index = probe.ShaderIndex;
            var isBound = index < boundLightProbes.Count && boundLightProbes[index] == probe;

            return isBound ? index : -1;
        }

        /// <summary>
        /// Switches reflections between each environment map's texture and its debug colour.
        /// </summary>
        /// <param name="enabled">Whether reflections show debug colours.</param>
        internal void SetEnvMapDebugColors(bool enabled)
        {
            if (lightingBuffer == null || envMapBuffer == null)
            {
                return;
            }

            lightingBuffer.Data.EnvMapDebugColors = enabled ? 1u : 0u;

            // The first entries of the sorted list are the ones uploaded, in order
            var count = Math.Min(LightingInfo.EnvMaps.Count, EnvMapArray.MAX_ENVMAPS);

            for (var i = 0; i < count; i++)
            {
                var envMap = LightingInfo.EnvMaps[i];

                envMapBuffer.Data.EnvMaps[i].Color = enabled
                    ? LightingDebugColor.FromOrigin(envMap.Transform.Translation).ToLinearColor().AsVector3()
                    : envMap.Tint;
            }

            envMapBuffer.Update();
        }

        /// <summary>
        /// Applies a rotation delta to the first environment map's world-to-local transform to simulate sun angle changes.
        /// </summary>
        /// <param name="delta">The rotation matrix to multiply into the env map transform.</param>
        public void AdjustEnvMapSunAngle(Matrix4x4 delta)
        {
            Debug.Assert(envMapBuffer != null);

            envMapBuffer.Data.EnvMaps[0].WorldToLocal *= delta;
        }

        /// <inheritdoc/>
        public void Dispose()
        {
            Dispose(true);
            GC.SuppressFinalize(this);
        }

        /// <summary>Releases managed GPU resources owned by the scene.</summary>
        /// <param name="disposing"><see langword="true"/> when called from <see cref="Dispose()"/>.</param>
        protected virtual void Dispose(bool disposing)
        {
            if (disposing)
            {
                ProjectedDecals.Delete();
                FrustumBuffer?.Delete();
                Skybox2D?.Delete();
                Skybox2D = null;
                lightingBuffer?.Delete();
                lpvBuffer?.Delete();
                envMapBuffer?.Delete();
                simulationDispatch.Dispose();
                dynamicNodeDispatch.Dispose();
                placementDispatch.Dispose();
                LightingInfo.DisposeBarnLights();
                LightingInfo.DeleteProbeAtlas();
                LightingInfo.DeleteEnvMapArray();

                DeleteIndirectDrawBuffers();
                ClutterCuller?.Delete();
                InstanceBufferGpu?.Delete();
                TransformBufferGpu?.Delete();
                ObjectLodGpu?.Delete();
                ActiveLodBitsGpu?.Delete();

                InstanceBufferGpu = null;
                TransformBufferGpu = null;
                ObjectLodGpu = null;
                ActiveLodBitsGpu = null;
                ClutterCuller = null;
            }
        }
    }
}
