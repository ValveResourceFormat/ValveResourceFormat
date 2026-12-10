using System.Collections.Immutable;
using System.Globalization;
using System.Linq;
using ValveResourceFormat.Blocks;
using ValveResourceFormat.Renderer.Materials;
using ValveResourceFormat.ResourceTypes;

namespace ValveResourceFormat.Renderer
{
    /// <summary>
    /// Which passes of the frame beyond <see cref="Scene.UpdatePhase.Place"/> a node takes part in.
    /// </summary>
    public enum NodeSimulation
    {
        /// <summary>The node has nothing to advance once the scene has been updated.</summary>
        None,

        /// <summary> The node update can be parallelized. Affects only inner state.</summary>
        Parallel,
    }

    /// <summary>Additional flags for <see cref="SceneNode"/>s.</summary>
    [Flags]
    public enum SceneNodeFlags
    {
        /// <summary>No flags set.</summary>
        None = 0,

        /// <summary>
        /// The node's vertices are already in world space, so it draws with the identity transform while its
        /// <see cref="SceneNode.Transform"/> only places it.
        /// </summary>
        PreTransformedVertices = 1 << 0,
    }

    /// <summary>
    /// Base class for all objects in the scene graph.
    /// </summary>
#if DEBUG
    [System.Diagnostics.DebuggerDisplay("{DebugName,nq}")]
#endif
    public abstract class SceneNode
    {
        /// <summary>Gets or sets the color multiplier this node draws with, in gamma space.</summary>
        public Vector3 Tint
        {
            get => tint;
            set
            {
                tint = value;
                Scene.WriteTint(this);
            }
        }

        /// <summary>Gets or sets the opacity this node draws with.</summary>
        public float Alpha
        {
            get => alpha;
            set
            {
                alpha = value;
                Scene.WriteTint(this);
            }
        }

        private Vector3 tint = Vector3.One;
        private float alpha = 1f;

        /// <summary>Gets or sets <see cref="Tint"/> in XYZ and <see cref="Alpha"/> in W.</summary>
        public Vector4 TintAlpha
        {
            get => new(Tint, Alpha);
            set
            {
                Tint = value.AsVector3();
                Alpha = value.W;
            }
        }

        private RenderAttributes? renderAttributes;
        /// <summary>Gets render attributes for this node only. Created on first use.</summary>
        public RenderAttributes RenderAttributes => renderAttributes ??= new();
        internal RenderAttributes? RenderAttributesOrNull => renderAttributes is { IsEmpty: false } ? renderAttributes : null;

        /// <summary>
        /// Gets or sets the world transform. Setting this also updates <see cref="BoundingBox"/>.
        /// </summary>
        public Matrix4x4 Transform
        {
            get => transform;
            set
            {
                // Hierarchies place their children every frame, mostly where they already are
                if (transform == value)
                {
                    return;
                }

                transform = value;
                BoundingBox = LocalBoundingBox.Transform(transform);
                Scene.WriteTransform(this);
            }
        }

        /// <summary>
        /// Gets or sets the visibility layers of the node, set before it is added to the scene. The node is shown
        /// only while all of its layers are enabled. A node with no layers is never hidden by layers.
        /// </summary>
        public ImmutableArray<WorldLayer> Layers { get; set => field = value.IsDefault ? [] : value; } = [];

        /// <summary>
        /// Gets whether this node's layers are enabled, as kept by the scene. Queues a rebuild on the parent spatial
        /// structure when it changes. To hide a single node, use <see cref="Visible"/>.
        /// </summary>
        public virtual bool LayerEnabled
        {
            get;
            internal set
            {
                var valueChanged = value != field;
                field = value;
                if (valueChanged)
                {
                    Scene.MarkParentSetDirty(this);
                }
            }
        } = true;

        /// <summary>
        /// Gets or sets whether the node itself wants to be drawn, independently of its layer.
        /// The node remains in the scene graph and is checked each frame.
        /// </summary>
        public bool Visible
        {
            get;
            set
            {
                var valueChanged = value != field;
                field = value;

                // Indirect draw commands bake whether a fragment is drawn, and are rebuilt with the spatial sets
                if (valueChanged && this is SceneAggregate.Fragment)
                {
                    Scene.MarkParentSetDirty(this);
                }
            }
        } = true;

        /// <summary>
        /// Gets the world-space axis-aligned bounding box. Recomputed from <see cref="LocalBoundingBox"/> and
        /// <see cref="Transform"/> when either is set; nodes whose content lives in world space set it directly.
        /// </summary>
        public AABB BoundingBox
        {
            get => boundingBox;
            protected set
            {
                boundingBox = value;
                Scene.DynamicSet.Update(this);
            }
        }

        private AABB boundingBox;

        /// <summary>Sets the transform without refitting the bounds, for a node whose bounds already hold every transform it takes.</summary>
        /// <param name="value">The new transform.</param>
        protected void SetTransformWithinBounds(in Matrix4x4 value)
        {
            if (transform == value)
            {
                return;
            }

            transform = value;
            Scene.WriteTransform(this);
        }

        /// <summary>Gets or sets the slot of this node's transform in the scene transform buffer, 0 for none.</summary>
        internal uint TransformSlot { get; set; }

        /// <summary>Gets or sets whether the scene holds this node in its dynamic partition.</summary>
        internal bool IsDynamic { get; set; }

        /// <summary>
        /// Gets or sets the local-space axis-aligned bounding box. Setting this also updates <see cref="BoundingBox"/>.
        /// </summary>
        public AABB LocalBoundingBox
        {
            get => localBoundingBox;
            set
            {
                localBoundingBox = value;
                BoundingBox = LocalBoundingBox.Transform(transform);
            }
        }

        /// <summary>
        /// Gets the name of this node.
        /// </summary>
        public string? Name { get; init; }

        /// <summary>
        /// Gets or sets the unique identifier for this node.
        /// </summary>
        public uint Id { get; set; }

        /// <summary>
        /// Gets whether this node is a fixed-size marker standing in for a point, so its bounds describe
        /// the marker rather than anything in the world.
        /// </summary>
        public virtual bool IsPointMarker => false;

        /// <summary>
        /// Gets or sets the object type flags.
        /// </summary>
        public ObjectTypeFlags Flags { get; set; }

        /// <summary>
        /// Gets or sets the squared distance from the scene camera to the closest point of <see cref="BoundingBox"/>
        /// at which the node stops being drawn. <see cref="float.MaxValue"/> never culls.
        /// </summary>
        public float FadeEndDistanceSquared { get; set; } = float.MaxValue;

        /// <summary>
        /// Gets or sets additional non-standard flags.
        /// </summary>
        public SceneNodeFlags AdditionalFlags { get; set; }

        /// <summary>
        /// Flags for when should this node be drawn and where.
        /// </summary>
        public CustomRenderPasses RenderPasses { get; set; } = CustomRenderPasses.Default;

        /// <summary>Uploads this node's buffers. Called by every view that draws the node, before any pass draws.</summary>
        /// <param name="camera">The camera the frame is drawn with.</param>
        public virtual void UpdateBuffers(Camera camera)
        {
        }

#if DEBUG
        /// <summary>
        /// Gets a human-readable debug name including type, name, id, and position.
        /// </summary>
        public string DebugName => string.Create(CultureInfo.InvariantCulture, $"{GetType().Name.Replace("SceneNode", "", StringComparison.Ordinal)}{(string.IsNullOrEmpty(Name) ? "" : " ")}{Name} ({Id}) at {BoundingBox.Center.X:F2} {BoundingBox.Center.Y:F2} {BoundingBox.Center.Z:F2}");
#endif

        /// <summary>
        /// Gets the scene this node belongs to.
        /// </summary>
        public Scene Scene { get; }

        /// <summary>
        /// Gets or sets whether this node is a marker drawn at the same size in every scene, rather than
        /// magnified with a scene such as a 3D sky. A line joining two markers is not one, since it has to
        /// span the distance between them.
        /// </summary>
        public bool KeepsMarkerSize { get; set; }

        /// <summary>
        /// Gets or sets whether an entity that places this node moves it with its origin only, leaving it aligned
        /// to the world axes and unscaled.
        /// </summary>
        public bool KeepsWorldAxes { get; set; }

        /// <summary>
        /// Scale of the transform this node is placed at: <see cref="Scene.MarkerScale"/> when <see cref="KeepsMarkerSize"/>
        /// is set, otherwise 1. It differs from 1 only where the scene is magnified.
        /// </summary>
        internal float PlacementScale => KeepsMarkerSize ? Scene.MarkerScale : 1f;

        /// <summary>Shrinks a transform this node is placed at by <see cref="PlacementScale"/>.</summary>
        internal Matrix4x4 ApplyPlacementScale(in Matrix4x4 transform)
            => PlacementScale == 1f ? transform : Matrix4x4.CreateScale(PlacementScale) * transform;

        /// <summary>Puts the node on more layers, besides those it is on already, before it is added to the scene.</summary>
        /// <param name="layers">The layers to add.</param>
        public void AddLayers(ImmutableArray<WorldLayer> layers)
        {
            if (Layers.Length == 0)
            {
                Layers = layers;
            }
            else if (!layers.All(Layers.Contains))
            {
                Layers = [.. Layers.Union(layers)];
            }
        }

        /// <summary>
        /// Gets or sets the node that updates this one, so the scene does not update it on its own. Set by
        /// <see cref="SetParent"/>, or directly by a node that places and updates its parts itself.
        /// </summary>
        public SceneNode? Parent { get; set; }

        /// <summary>Gets the nodes attached with <see cref="SetParent"/>, which follow this one.</summary>
        public IReadOnlyList<SceneNode> Children => children;

        /// <summary>
        /// Gets the attachment point or bone of <see cref="Parent"/> this node follows, or <see langword="null"/>
        /// for the parent itself.
        /// </summary>
        public string? ParentAttachment { get; private set; }

        /// <summary>
        /// Gets or sets this node's transform relative to the frame it follows, which <see cref="Transform"/> is
        /// rebuilt from whenever the parent updates. Only meaningful while attached with <see cref="SetParent"/>.
        /// </summary>
        public Matrix4x4 LocalTransform { get; set; } = Matrix4x4.Identity;

        private readonly List<SceneNode> children = [];

        /// <summary>
        /// Attaches this node to <paramref name="parent"/>, or detaches it when <see langword="null"/>. From
        /// then on the parent places it after every update, at <see cref="LocalTransform"/> in the frame of
        /// <paramref name="attachmentName"/>, and updates it.
        /// </summary>
        /// <param name="parent">The node to follow, or <see langword="null"/> to stand alone again.</param>
        /// <param name="attachmentName">An attachment point or bone of a model parent, or <see langword="null"/> for the parent itself.</param>
        /// <param name="localTransform">The transform in that frame, or <see langword="null"/> to keep the current world transform.</param>
        public void SetParent(SceneNode? parent, string? attachmentName = null, Matrix4x4? localTransform = null)
        {
            Parent?.children.Remove(this);

            Parent = parent;
            ParentAttachment = parent == null ? null : attachmentName;

            if (parent == null)
            {
                LocalTransform = Matrix4x4.Identity;
                return;
            }

            parent.children.Add(this);

            var frame = parent.GetChildFrame(ParentAttachment);

            LocalTransform = localTransform
                ?? (Matrix4x4.Invert(frame, out var worldToFrame) ? Transform * worldToFrame : Matrix4x4.Identity);

            Transform = LocalTransform * frame;
        }

        /// <summary>
        /// Gets the world frame a child attached at <paramref name="attachmentName"/> follows: this node's
        /// transform without its scale. A model resolves attachment points and bones.
        /// </summary>
        /// <param name="attachmentName">The attachment point or bone, or <see langword="null"/> for the node itself.</param>
        public virtual Matrix4x4 GetChildFrame(string? attachmentName) => GetRigidTransform(Transform);

        // A node leaving the scene stops following, while a parent that only sets Parent keeps managing it
        internal void DetachFromParent()
        {
            if (Parent != null && Parent.children.Remove(this))
            {
                Parent = null;
                ParentAttachment = null;
            }
        }

        /// <summary>Updates this node, then places and updates everything attached to it, depth first.</summary>
        /// <param name="context">The current update context.</param>
        public void UpdateHierarchy(Scene.UpdateContext context)
        {
            if (Scene.IsPendingRemoval(this))
            {
                return;
            }

            Update(context);

            foreach (var child in children)
            {
                child.Transform = child.LocalTransform * GetChildFrame(child.ParentAttachment);
                child.UpdateHierarchy(context);
            }
        }

        /// <summary>Removes the scale from a transform, keeping its rotation and translation.</summary>
        protected static Matrix4x4 GetRigidTransform(Matrix4x4 transform)
        {
            Matrix4x4.Decompose(transform, out _, out var rotation, out var translation);
            return Matrix4x4.CreateFromQuaternion(rotation) * Matrix4x4.CreateTranslation(translation);
        }

        /// <summary>
        /// Gets or sets a custom lighting origin override for environment map and light probe sampling.
        /// </summary>
        public Vector3? LightingOrigin { get; set; }

        /// <summary>
        /// Gets or sets the token of the light group that picks which light probe volumes can light this node, 0 for the default group.
        /// </summary>
        public uint LightGroup { get; set; }

        /// <summary>
        /// Gets or sets the render order for overlay nodes.
        /// </summary>
        public int OverlayRenderOrder { get; set; }

        /// <summary>
        /// Gets the environment map and light probe volume this node is lit with, or <see langword="null"/>
        /// for a node without cached lighting.
        /// </summary>
        public SceneNodeLightingCache? LightingCache { get; internal set; }

        /// <summary>
        /// Gets or sets the associated entity data from the map.
        /// </summary>
        public EntityLump.Entity? EntityData { get; set; }

        /// <summary>
        /// Gets the entity that owns this node and drives its transform, or <see langword="null"/> when
        /// nothing simulates it. Where <see cref="EntityData"/> is what the map authored, this is the live
        /// entity built from it.
        /// </summary>
        public Entities.BaseEntity? EntityInstance { get; internal set; }

        private AABB localBoundingBox;
        private Matrix4x4 transform = Matrix4x4.Identity;

        private ushort[]? visClusters;
        private int visClusterCount;
        private AABB visClusterBounds;

        /// <summary>
        /// This node's slot in the scene's <see cref="Scene.StaticSet"/> or <see cref="Scene.DynamicSet"/>, or -1 when it is not in one.
        /// </summary>
        internal int SpatialSetIndex { get; set; } = -1;

        /// <summary>
        /// Gets or sets the visibility clusters the map compiler assigned to this node, which replace the
        /// clusters its bounding box overlaps. <see langword="null"/> when it has none.
        /// </summary>
        internal ushort[]? PrecomputedVisClusters { get; set; }

        /// <summary>
        /// Gets the precomputed visibility clusters of this node when it has them, otherwise the clusters its
        /// bounding box overlaps, recomputing them when it has moved or grown since the last query. A node
        /// with no clusters at all is not vis culled.
        /// </summary>
        /// <param name="voxelVisibility">The scene's visibility data.</param>
        /// <param name="worldToVisibility">The transform from scene space into visibility space.</param>
        internal ReadOnlySpan<ushort> GetVisClusters(IWorldVisibility voxelVisibility, in Matrix4x4 worldToVisibility)
        {
            if (PrecomputedVisClusters != null)
            {
                return PrecomputedVisClusters;
            }

            if (visClusters != null && visClusterBounds.Equals(BoundingBox))
            {
                return visClusters.AsSpan(0, visClusterCount);
            }

            var wordCount = voxelVisibility.ClusterBitfieldWordCount;
            Span<uint> scratch = stackalloc uint[VoxelVisibility.ClusterBitfieldWords];

            var clusterBits = wordCount <= scratch.Length ? scratch[..wordCount] : new uint[wordCount];

            var bounds = worldToVisibility.IsIdentity ? BoundingBox : BoundingBox.Transform(worldToVisibility);
            voxelVisibility.GetVisClustersForBox(bounds.Min, bounds.Max, clusterBits);

            var count = 0;

            foreach (var word in clusterBits)
            {
                count += BitOperations.PopCount(word);
            }

            // Anything that moves requeries every frame, so grow the list rather than replacing it
            if (visClusters == null || visClusters.Length < count)
            {
                visClusters = new ushort[count];
            }

            visClusterCount = count;
            count = 0;

            for (var i = 0; i < clusterBits.Length; i++)
            {
                var word = clusterBits[i];

                while (word != 0)
                {
                    visClusters[count++] = (ushort)(i * 32 + BitOperations.TrailingZeroCount(word));
                    word &= word - 1;
                }
            }

            visClusterBounds = BoundingBox;

            return visClusters.AsSpan(0, visClusterCount);
        }

        /// <summary>
        /// Initializes a new instance of the <see cref="SceneNode"/> class.
        /// </summary>
        /// <param name="scene">The scene this node belongs to.</param>
        protected SceneNode(Scene scene)
        {
            Scene = scene;
        }

        /// <summary>
        /// Called each frame to update this node's state.
        /// </summary>
        /// <param name="context">The current update context.</param>
        public virtual void Update(Scene.UpdateContext context)
        {
        }

        /// <summary>
        /// Gets or sets which passes after <see cref="Scene.UpdatePhase.Place"/> this node takes part
        /// in. Simulating nodes get <see cref="Scene.UpdatePhase.Act"/> too, and belong in the dynamic
        /// partition even if they never move.
        /// </summary>
        public NodeSimulation Simulation { get; protected set; }

        /// <summary>
        /// Gets whether <see cref="Update"/> touches only this node and its children, so the scene can place
        /// its hierarchy on a worker thread alongside others.
        /// </summary>
        protected internal virtual bool UpdatesInParallel => true;

        /// <summary>
        /// Called each frame to render this node.
        /// </summary>
        /// <param name="context">The current render context.</param>
        public virtual void Render(Scene.RenderContext context)
        {
        }

        /// <summary>
        /// Returns the render modes supported by this node.
        /// </summary>
        public virtual IEnumerable<string> GetSupportedRenderModes() => [];

        /// <summary>
        /// Sets the active render mode for this node.
        /// </summary>
        /// <param name="mode">The render mode name to activate.</param>
        public virtual void SetRenderMode(string mode)
        {
        }

#if DEBUG
        /// <summary>
        /// Recreates vertex array objects. Debug-only, used for hot-reloading shaders.
        /// </summary>
        public virtual void UpdateVertexArrayObjects()
        {
        }
#endif

        /// <summary>
        /// Releases resources held by this node.
        /// </summary>
        public virtual void Delete()
        {
            renderAttributes?.Delete();
        }

        /// <summary>
        /// Gets the distance from the camera to the closest point of this node's bounding box, zero when the camera is inside it.
        /// </summary>
        /// <param name="camera">The camera to measure distance from.</param>
        /// <returns>The distance to the camera.</returns>
        public virtual float GetCameraDistance(Camera camera)
        {
            return MathF.Sqrt(BoundingBox.DistanceSquared(camera.Location));
        }
    }
}
