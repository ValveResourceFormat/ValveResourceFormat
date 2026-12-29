using Microsoft.Extensions.Logging;
using ValveResourceFormat.Blocks;
using ValveResourceFormat.Particles;
using ValveResourceFormat.Particles.Utils;
using ValveResourceFormat.Renderer.Entities;
using ValveResourceFormat.Renderer.Particles;
using ValveResourceFormat.Renderer.Particles.Renderers;
using ValveResourceFormat.ResourceTypes;
using ValveResourceFormat.Serialization.KeyValues;

namespace ValveResourceFormat.Renderer.SceneNodes
{
    /// <summary>
    /// Scene node that renders particle system effects.
    /// </summary>
    public class ParticleSceneNode : SceneNode
    {
        /// <summary>
        /// The smallest box extent at which an effect is too large to be culled by the visibility clusters
        /// it touches.
        /// </summary>
        private const float MaxSizeForVisCulling = 1200f;

        private readonly ParticleRenderer particleRenderer;

        /// <summary>Gets whether this system samples the resolved opaque depth.</summary>
        public bool WantsSceneDepth { get; }

        /// <summary>Gets whether this system samples the resolved opaque colour.</summary>
        public bool WantsSceneColor { get; }

        internal IEnumerable<ParticleFunctionRenderer> Renderers => particleRenderer.EnumerateRenderers();

        /// <summary>
        /// Gets whether the effect is drawn wherever the camera looks, as its root is a screen-space system
        /// or has infinite bounds. Its box covers everything and it is never culled.
        /// </summary>
        public bool HasInfiniteBounds { get; }

        /// <summary>
        /// Gets the alpha every particle of the effect is drawn with this frame: the node's alpha, faded
        /// out by the camera distance between the root system's start fade and draw distances.
        /// </summary>
        public float DrawAlpha { get; private set; } = 1f;

        /// <summary>Gets the simulation this node draws, with its particles, control points and child systems.</summary>
        internal ParticleSystemSimulation ParticleSimulation => particleRenderer.Simulation;

        /// <summary>Gets the renderer classes of this system and its children that are not implemented, and so draw nothing.</summary>
        internal IEnumerable<string> SkippedRendererClasses => particleRenderer.EnumerateSkippedRendererClasses();

        /// <summary>
        /// Gets the preview model scene node loaded from particle preview state, if any.
        /// </summary>
        public ModelSceneNode? PreviewModel { get; private set; }

        private string? PreviewModelAttachmentPoint { get; set; }

        private ParticleModelNodeObject? previewModelObject;

        /// <summary>Gets or sets a time-scale multiplier applied to the particle simulation each frame.</summary>
        public float FrametimeMultiplier { get; set; } = 1.0f;

        /// <summary>
        /// Gets or sets whether the effect holds its state instead of advancing. Unlike <see cref="Stop"/>
        /// it keeps drawing the particles it has, and a <see cref="Restart"/> requested while it is set
        /// still takes effect. Independent of <see cref="ParticleSystemState.Frozen"/>, which belongs to
        /// the simulation.
        /// </summary>
        public bool IsPaused { get; set; }

        /// <summary>
        /// Gets or sets the seconds the effect simulates for once it is first drawn, after which it holds
        /// still and keeps drawing the particles it has, or zero to simulate it for as long as it plays.
        /// </summary>
        public float MaxSimulationTime { get; set; }

        // When the effect was first simulated, which a restart forgets
        private float? simulationStartTime;

        /// <summary>
        /// Whether to load preview control point state, and loop playback when finished.
        /// </summary>
        public bool Preview { get; set; }

        /// <summary>
        /// Whether the system starts over once it has finished. Set for preview playback; off in a
        /// scene, where an effect that has run out stays gone. Changing it takes effect at the next
        /// <see cref="Restart"/>.
        /// </summary>
        public bool Loop { get; set; }

        /// <summary>
        /// Which parts of the effect a playback cycle covers. Changing it takes effect at the next
        /// <see cref="Restart"/>.
        /// </summary>
        public ParticlePlaybackMode PlaybackMode { get; set; } = ParticlePlaybackMode.Normal;

        private bool endCapPlayed;

        /// <summary>
        /// Initializes a new instance of the <see cref="ParticleSceneNode"/> class.
        /// </summary>
        /// <param name="scene">The scene this node belongs to.</param>
        /// <param name="particleSystem">The particle system resource to simulate and render.</param>
        /// <param name="particleSnapshot">Optional snapshot to provide initial particle data (e.g. from a map entity).</param>
        /// <param name="preview">Whether to load preview control point state, and loop playback when finished.</param>
        /// <param name="playedByEntity">
        /// Whether a map entity plays this effect, in which case its control points come from that entity
        /// rather than from a control point configuration.
        /// </param>
        public ParticleSceneNode(Scene scene, ParticleSystem particleSystem, ParticleSnapshot? particleSnapshot = null, bool preview = false, bool playedByEntity = false)
            : base(scene)
        {
            particleRenderer = new ParticleRenderer(particleSystem, scene, particleSnapshot)
            {
                OwnerNode = this,
            };
            RenderPasses = particleRenderer.Passes;

            // Only the root decides whether the effect is unbounded. A screen-space child adds its box to
            // the root's like any other child, so a world effect carrying one is still culled.
            var simulation = particleRenderer.Simulation;
            HasInfiniteBounds = simulation.IsScreenSpaceEffect || simulation.HasInfiniteBounds;

            if (HasInfiniteBounds)
            {
                Flags |= ObjectTypeFlags.DisableVisCulling;
                LocalBoundingBox = new AABB(new Vector3(float.MinValue), new Vector3(float.MaxValue));
            }
            else
            {
                LocalBoundingBox = new AABB(Vector3.Zero, Vector3.Zero);
            }

            WantsSceneDepth = particleRenderer.WantsSceneDepth;
            WantsSceneColor = particleRenderer.WantsSceneColor;

            Simulation = NodeSimulation.Parallel;

            // Stop standard shaders from transforming the vertices again
            AdditionalFlags |= SceneNodeFlags.PreTransformedVertices;

            if (preview)
            {
                Preview = true;
                Loop = true;
                ApplyControlPointDefaults();
                PreviewModel = CreatePreviewModel(particleSystem);
                if (PreviewModel != null)
                {
                    Scene.Add(PreviewModel, true);
                }
            }
            else if (!playedByEntity)
            {
                ApplyRuntimeControlPointValues(particleSystem);
            }
        }

        /// <summary>
        /// Places the control points the effect reads at the defaults the particle editor previews them at,
        /// such as white for a tint control point. The preview configuration's drivers are applied after
        /// this and win.
        /// </summary>
        private void ApplyControlPointDefaults()
        {
            var defaults = new ControlPointDefaults();
            particleRenderer.Simulation.AddControlPointDefaults(defaults);

            foreach (var renderer in particleRenderer.EnumerateRenderers())
            {
                renderer.AddControlPointDefaults(defaults);
            }

            foreach (var (index, value) in defaults.Values)
            {
                GetControlPoint(index).Position = value;
            }
        }

        // An effect dispatched by code plays under a control point configuration, which carries constants its
        // operators depend on as driver offsets. Control point 0 is skipped, it is the effect's placement.
        private void ApplyRuntimeControlPointValues(ParticleSystem particleSystem)
        {
            var data = particleSystem.GetUpgradedData();
            var configurations = data.GetArray("m_controlPointConfigurations");
            if (configurations == null)
            {
                return;
            }

            // Viewmodel effects carry a first-person configuration; everything else plays under "game".
            var viewModelEffect = data.GetStringProperty("m_nViewModelEffect") == "INHERITABLE_BOOL_TRUE";
            var wantedConfiguration = viewModelEffect ? "fps_view" : "game";

            KVObject? chosen = null;

            foreach (var configuration in configurations)
            {
                var name = configuration.GetStringProperty("m_name");

                if (string.Equals(name, wantedConfiguration, StringComparison.OrdinalIgnoreCase))
                {
                    chosen = configuration;
                    break;
                }

                // Any non-preview configuration beats nothing, but keep looking for the wanted one.
                if (chosen == null && !string.Equals(name, "preview", StringComparison.OrdinalIgnoreCase))
                {
                    chosen = configuration;
                }
            }

            var drivers = chosen?.GetArray("m_drivers");
            if (drivers == null)
            {
                return;
            }

            foreach (var driver in drivers)
            {
                var controlPoint = driver.GetInt32Property("m_iControlPoint");
                if (controlPoint == 0)
                {
                    continue;
                }

                var offset = ReadDriverVector(driver, "m_vecOffset");
                if (offset == Vector3.Zero)
                {
                    continue;
                }

                GetControlPoint(controlPoint).Position = offset;
            }
        }

        /// <summary>
        /// Creates particle nodes for the systems in a model's <c>particles_list</c> and attaches each
        /// per its <c>attachment_type</c>. Custom and world origin are placed once at spawn; the other
        /// types track the model or its attachment point. Unknown types are skipped. Control point 0
        /// of each system carries the model, for the model inputs that read it.
        /// </summary>
        /// <param name="scene">The scene the nodes belong to.</param>
        /// <param name="model">The model referencing the particle systems.</param>
        /// <param name="modelNode">The model node providing the attachment points.</param>
        /// <returns>The created particle nodes. The caller adds them to the scene.</returns>
        public static List<ParticleSceneNode> CreateModelParticles(Scene scene, Model model, ModelSceneNode modelNode)
        {
            var particlesList = model.KeyValues.GetArray("particles_list");
            if (particlesList == null)
            {
                return [];
            }

            var nodes = new List<ParticleSceneNode>(particlesList.Count);

            foreach (var entry in particlesList)
            {
                var particleName = entry.GetStringProperty("name");
                if (string.IsNullOrEmpty(particleName))
                {
                    continue;
                }

                try
                {
                    if (scene.RendererContext.FileLoader.LoadFileCompiled(particleName)?.DataBlock is not ParticleSystem particleSystem)
                    {
                        continue;
                    }

                    var attachmentPoint = entry.GetStringProperty("attachment_point") ?? string.Empty;
                    var attachmentTypeName = entry.GetStringProperty("attachment_type");
                    // The keyvalue name is the enum member without the PATTACH_ prefix (e.g. point_follow).
                    var attachmentType = Enum.TryParse<ParticleAttachment>("PATTACH_" + attachmentTypeName, ignoreCase: true, out var parsedType)
                        ? parsedType
                        : ParticleAttachment.PATTACH_INVALID;
                    var offset = ReadDriverVector(entry, "attachment_offset");

                    if (attachmentType == ParticleAttachment.PATTACH_INVALID)
                    {
                        scene.RendererContext.Logger.LogWarning("Unknown attachment type '{Type}' for model particle '{Particle}'", attachmentTypeName, particleName);
                        continue;
                    }

                    var particleNode = new ParticleSceneNode(scene, particleSystem)
                    {
                        Name = particleName,
                    };

                    particleNode.GetControlPoint(0).ModelObject = particleNode.CreateModelObject(modelNode);
                    AttachOnModel(modelNode, particleNode, attachmentType, attachmentPoint, offset);
                    nodes.Add(particleNode);
                }
                catch (Exception e)
                {
                    scene.RendererContext.Logger.LogError(e, "Failed to setup model particle '{Particle}'", particleName);
                }
            }

            return nodes;
        }

        // Custom and world origin are placed once, every other kind tracks the model or its named
        // attachment point.
        private static void AttachOnModel(ModelSceneNode modelNode, SceneNode node, ParticleAttachment attachType, string attachmentName, Vector3 offset)
        {
            switch (attachType)
            {
                case ParticleAttachment.PATTACH_POINT:
                case ParticleAttachment.PATTACH_POINT_FOLLOW:
                    modelNode.AttachNode(node, attachmentName, offset);
                    break;

                case ParticleAttachment.PATTACH_WORLDORIGIN:
                    node.Transform = Matrix4x4.CreateTranslation(offset);
                    break;

                case ParticleAttachment.PATTACH_CUSTOMORIGIN:
                    modelNode.PlaceNode(node, string.Empty, offset);
                    break;

                default:
                    modelNode.AttachNode(node, string.Empty, offset);
                    break;
            }
        }

        /// <summary>
        /// Restarts the particle system at the start of its next update.
        /// </summary>
        public void Restart() => pendingRestart = true;

        /// <summary>Whether the system is switched on. A stopped system neither simulates nor draws.</summary>
        public bool IsPlaying { get; private set; } = true;

        /// <summary>Gets whether every emitter is done and every particle has expired.</summary>
        public bool IsFinished => !pendingRestart && particleRenderer.IsFinished();

        /// <summary>Switches the system on and replays it from its current transform.</summary>
        public void Play()
        {
            IsPlaying = true;
            Restart();
        }

        /// <summary>Switches the system off, dropping whatever it had alive.</summary>
        public void Stop() => IsPlaying = false;

        private bool pendingRestart;
        private bool isSeeded;

        /// <summary>
        /// Random seed that differs per placed instance of an effect and is the same on every load,
        /// from the simulation name and the rounded node position.
        /// </summary>
        private int PlacementSeed()
        {
            var position = Transform.Translation;

            return unchecked((int)ValveResourceFormat.Utils.StringToken.Get(particleRenderer.Simulation.Name)
                ^ ((int)MathF.Round(position.X) * 73856093)
                ^ ((int)MathF.Round(position.Y) * 19349663)
                ^ ((int)MathF.Round(position.Z) * 83492791));
        }

        // Until a restart has run, what is alive is left over from the last time the system played
        private bool IsDrawable => IsPlaying && !pendingRestart;

        /// <summary>Stops emission and leaves the particles already alive to finish their lives.</summary>
        public void StopEmission() => particleRenderer.Stop();

        /// <summary>
        /// Stops emission and plays the endcap, as when something tells a running effect to end.
        /// </summary>
        public void PlayEndCap()
        {
            particleRenderer.Stop();
            particleRenderer.PlayEndCap();
        }

        /// <summary>
        /// Forces this system's renderers to draw once with temporary particles.
        /// </summary>
        public void Prewarm(Camera camera) => particleRenderer.Prewarm(camera);

        /// <summary>Sets the particle detail tier used by detail-tiered inputs and by child systems.</summary>
        public void SetDetailLevel(ParticleDetailLevel level) => particleRenderer.SetDetailLevel(level);

        /// <summary>
        /// Replaces the texture drawn by every renderer in this system and its children.
        /// </summary>
        public void SetTextureOverride(string textureName) => particleRenderer.SetTextureOverride(textureName);

        /// <inheritdoc cref="SetTextureOverride(string)"/>
        public void SetTextureOverride(RenderTexture texture) => particleRenderer.SetTextureOverride(texture);

        /// <summary>
        /// Replaces the material drawn by every renderer in this system and its children that draws with
        /// one. Call before adding the node to the scene, as the material can change the passes it draws in.
        /// </summary>
        public void SetMaterialOverride(RenderMaterial material)
        {
            particleRenderer.SetMaterialOverride(material);
            RenderPasses = particleRenderer.Passes;
        }

        /// <summary>Gets the control point at the given index from the particle renderer.</summary>
        /// <param name="index">The index of the control point to retrieve.</param>
        /// <returns>The control point at the specified index.</returns>
        public ControlPoint GetControlPoint(int index) => particleRenderer.GetControlPoint(index);

        /// <summary>
        /// Gives a control point of the effect and its children the points of a snapshot, for the functions that
        /// create particles from them. It stays through a restart.
        /// </summary>
        /// <param name="index">The index of the control point.</param>
        /// <param name="snapshot">The points, which may be rewritten later, see <see cref="ParticleSnapshot.SetParticleCount"/>.</param>
        public void SetControlPointSnapshot(int index, ParticleSnapshot snapshot)
        {
            ArgumentNullException.ThrowIfNull(snapshot);

            ParticleSimulation.SetControlPointSnapshot(index, snapshot);
        }

        /// <summary>
        /// Places a control point at a transform, taking its position, forward direction and rotation.
        /// Control point 0 is seeded from this node's transform with the same computation.
        /// </summary>
        /// <param name="index">The index of the control point to place.</param>
        /// <param name="transform">The world transform the control point takes.</param>
        public void SetControlPoint(int index, Matrix4x4 transform)
        {
            var controlPoint = particleRenderer.GetControlPoint(index);
            controlPoint.Position = transform.Translation;

            var forward = Vector3.TransformNormal(Vector3.UnitX, transform);

            if (forward.LengthSquared() > ParticleMath.MinimumLengthSquared && Matrix4x4.Decompose(transform, out _, out var rotation, out _))
            {
                controlPoint.Orientation = Vector3.Normalize(forward);
                controlPoint.Rotation = rotation;
            }
        }

        /// <summary>
        /// Binds a control point to an entity, replacing what it was bound to. The control point follows the entity and
        /// has its model, for the functions that place particles on its bones, hitboxes or surface. Control point 0
        /// moves this node along. Once the entity is removed, the control point stays where it was last.
        /// </summary>
        /// <param name="index">The index of the control point.</param>
        /// <param name="target">The entity to follow.</param>
        public void BindControlPoint(int index, BaseEntity target)
        {
            ArgumentNullException.ThrowIfNull(target);

            Bind(new ControlPointBinding(index, target, null, null), target switch
            {
                BaseModelEntity { ModelNode: { } modelNode } => CreateModelObject(modelNode),
                BaseModelEntity { LoadedModel: { } model } => new BindPoseModelObject(model) { Transform = target.Transform },
                _ => null,
            });
        }

        /// <summary>
        /// Binds a control point to a model, as <see cref="BindControlPoint(int, BaseEntity)"/> does to an entity.
        /// </summary>
        /// <param name="index">The index of the control point.</param>
        /// <param name="target">The model to follow.</param>
        /// <param name="attachmentName">An attachment point or bone to follow, or <see langword="null"/> for the model itself.</param>
        public void BindControlPoint(int index, ModelSceneNode target, string? attachmentName = null)
        {
            ArgumentNullException.ThrowIfNull(target);

            Bind(new ControlPointBinding(index, null, target, attachmentName), CreateModelObject(target));
        }

        private readonly List<ControlPointBinding> controlPointBindings = [];

        private readonly record struct ControlPointBinding(int Index, BaseEntity? Entity, ModelSceneNode? ModelNode, string? AttachmentName)
        {
            public Matrix4x4 Transform => Entity?.Transform ?? ModelNode!.GetChildFrame(AttachmentName);
        }

        private void Bind(ControlPointBinding binding, IParticleModelObject? modelObject)
        {
            controlPointBindings.RemoveAll(other => other.Index == binding.Index);
            controlPointBindings.Add(binding);

            GetControlPoint(binding.Index).ModelObject = modelObject;
            PlaceBoundControlPoint(binding);
        }

        private void PlaceBoundControlPoint(ControlPointBinding binding)
        {
            // The node places control point 0
            if (binding.Index == 0)
            {
                Transform = binding.Transform;
            }
            else
            {
                SetControlPoint(binding.Index, binding.Transform);
            }
        }

        private ParticleModelNodeObject CreateModelObject(ModelSceneNode modelNode)
            => new(modelNode.Model, modelNode, Scene.RendererContext.FileLoader);

        private ModelSceneNode? CreatePreviewModel(ParticleSystem particleSystem)
        {
            var configurations = particleSystem.GetUpgradedData().GetArray("m_controlPointConfigurations");
            if (configurations == null)
            {
                return null;
            }

            KVObject previewConfiguration = null!;
            var previewConfigurationFound = false;

            for (var i = 0; i < configurations.Count; i++)
            {
                var config = configurations[i];
                if (string.Equals(config.GetStringProperty("m_name"), "preview", StringComparison.OrdinalIgnoreCase))
                {
                    previewConfiguration = config;
                    previewConfigurationFound = true;
                    break;
                }
            }

            if (!previewConfigurationFound && configurations.Count > 0)
            {
                previewConfiguration = configurations[0];
                previewConfigurationFound = true;
            }

            if (!previewConfigurationFound)
            {
                return null;
            }

            var previewModelNode = BuildPreviewModelNode(previewConfiguration);

            // Apply the control-point drivers after the model exists so PATTACH_POINT drivers resolve against
            // its named attachment instead of degrading to the origin.
            ApplyPreviewControlPoints(previewConfiguration, previewModelNode);

            return previewModelNode;
        }

        private ModelSceneNode? BuildPreviewModelNode(KVObject previewConfiguration)
        {
            var previewState = previewConfiguration.GetSubCollection("m_previewState");
            if (previewState == null)
            {
                return null;
            }

            var previewModelPath = previewState.GetStringProperty("m_previewModel");
            if (string.IsNullOrEmpty(previewModelPath))
            {
                return null;
            }

            var previewModelResource = Scene.RendererContext.FileLoader.LoadFileCompiled(previewModelPath);
            if (previewModelResource?.DataBlock is not Model previewModelData)
            {
                return null;
            }

            var previewModelNode = new ModelSceneNode(Scene, previewModelData, null, isWorldPreview: true)
            {
                Name = previewModelData.Name,
            };

            previewModelObject = new ParticleModelNodeObject(previewModelData, previewModelNode, Scene.RendererContext.FileLoader);
            GetControlPoint(0).ModelObject = previewModelObject;

            var sequenceName = previewState.GetStringProperty("m_sequenceName");
            if (!string.IsNullOrEmpty(sequenceName))
            {
                previewModelNode.SetAnimationByName(sequenceName);
            }

            var drivers = previewConfiguration.GetArray("m_drivers");
            if (drivers is { Count: > 0 })
            {
                var driver = drivers[0];
                // Some drivers omit m_iAttachType entirely.
                var attachType = driver.ContainsKey("m_iAttachType")
                    ? driver.GetEnumValue<ParticleAttachment>("m_iAttachType")
                    : ParticleAttachment.PATTACH_INVALID;
                if (attachType is ParticleAttachment.PATTACH_POINT or ParticleAttachment.PATTACH_POINT_FOLLOW)
                {
                    var attachName = driver.GetStringProperty("m_attachmentName");
                    PreviewModelAttachmentPoint = attachName;
                }
            }

            return previewModelNode;
        }

        // Applies the preview configuration's control-point drivers so an effect previews with the control
        // points its authoring driver would set (e.g. the path_particle_rope radius/slack on control point 1,
        // which is otherwise (0,0,0) and collapses the rope). Each driver resolves an attach transform, then
        // places the control point at that transform's local-frame offset. With no live entity the driving
        // entity is "self" at the origin: origin-type attaches resolve to identity, point attaches resolve
        // against the preview model's named attachment; anything else degrades to the origin.
        private void ApplyPreviewControlPoints(KVObject previewConfiguration, ModelSceneNode? previewModel)
        {
            var drivers = previewConfiguration.GetArray("m_drivers");
            if (drivers == null)
            {
                return;
            }

            foreach (var driver in drivers)
            {
                var controlPoint = driver.GetInt32Property("m_iControlPoint");
                // Deadlock drivers commonly omit m_iAttachType entirely.
                var attachType = driver.ContainsKey("m_iAttachType")
                    ? driver.GetEnumValue<ParticleAttachment>("m_iAttachType")
                    : ParticleAttachment.PATTACH_INVALID;
                var offset = ReadDriverVector(driver, "m_vecOffset");
                var angleOffset = ReadDriverVector(driver, "m_angOffset");

                var attachTransform = Matrix4x4.Identity;
                if (previewModel != null && attachType is ParticleAttachment.PATTACH_POINT or ParticleAttachment.PATTACH_POINT_FOLLOW)
                {
                    var attachmentName = driver.GetStringProperty("m_attachmentName");
                    if (!string.IsNullOrEmpty(attachmentName))
                    {
                        attachTransform = previewModel.GetAttachmentTransform(attachmentName);
                    }
                }

                // Offset is applied in the attach point's local frame (rotated by its orientation, then added
                // to its origin); Vector3.Transform composes both for an identity or full attach transform.
                var point = GetControlPoint(controlPoint);
                point.Position = Vector3.Transform(offset, attachTransform);
                if (angleOffset == Vector3.Zero)
                {
                    point.Orientation = Vector3.Zero;
                    point.Rotation = null;
                }
                else
                {
                    point.Orientation = EntityTransformHelper.EulerAnglesToForwardDirection(angleOffset);
                    point.Rotation = EntityTransformHelper.EulerAnglesToQuaternion(angleOffset);
                }
                point.AttachType = attachType;
                point.ModelObject = previewModelObject;

                if (controlPoint == 0)
                {
                    previewOrigin = point.Position;
                }
            }
        }

        // Driver vectors can have null components (e.g. m_angOffset = [null, null, null]),
        // which the plain ToVector3 conversion throws on; GetFloatArray maps null elements to 0.
        // An array shorter than three numbers is zero, where the shared vector getter fills in the missing components
        private static Vector3 ReadDriverVector(KVObject driver, string key)
        {
            var components = driver.GetFloatArray(key);
            return components is { Length: >= 3 }
                ? new Vector3(components)
                : Vector3.Zero;
        }

        private Matrix4x4? seededTransform;

        /// <summary>Offset of control point 0 from the node, set by the preview configuration.</summary>
        private Vector3 previewOrigin;

        /// <inheritdoc/>
        public override void Update(Scene.UpdateContext context)
        {
            // Visible too: a layer toggle re-enabling a sleeping effect must not have it simulate unseen
            if (!IsPlaying || !LayerEnabled || !Visible)
            {
                if (context.Phase == Scene.UpdatePhase.Act)
                {
                    particleRenderer.Hide();
                }

                return;
            }

            switch (context.Phase)
            {
                case Scene.UpdatePhase.Place:
                    Place();
                    break;

                case Scene.UpdatePhase.Simulate:
                    Simulate(context);
                    break;

                case Scene.UpdatePhase.Act:
                    Act(context.Camera);
                    break;
            }
        }

        /// <summary>Place phase. Reads other nodes for the bound control points and the preview model attachment.</summary>
        private void Place()
        {
            foreach (var binding in controlPointBindings)
            {
                PlaceBoundControlPoint(binding);
            }

            SeedControlPointFromTransform();

            if (PreviewModel != null && !string.IsNullOrEmpty(PreviewModelAttachmentPoint))
            {
                particleRenderer.MainControlPoint.Position = PreviewModel.GetAttachmentTransform(PreviewModelAttachmentPoint).Translation;
            }
        }

        /// <summary>Seeds control point 0 from the node transform when that has changed from outside,
        /// keeping any offset the preview configuration gives it. Between seeds the control point belongs
        /// to the simulation.</summary>
        private void SeedControlPointFromTransform()
        {
            if (seededTransform == Transform)
            {
                return;
            }

            var controlPoint = particleRenderer.MainControlPoint;

            // A screen-space effect is laid out around the origin of the screen-space view, wherever it
            // was placed, so control point 0 stays at the world origin
            if (particleRenderer.Simulation.IsScreenSpaceEffect)
            {
                controlPoint.Position = Vector3.Zero;
                controlPoint.Rotation = Quaternion.Identity;
                seededTransform = Transform;
                return;
            }

            controlPoint.Position = Vector3.Transform(previewOrigin, Transform);

            if (!Preview)
            {
                var controlPointForward = Vector3.TransformNormal(Vector3.UnitX, Transform);
                if (controlPointForward.LengthSquared() > ParticleMath.MinimumLengthSquared && Matrix4x4.Decompose(Transform, out _, out var rotation, out _))
                {
                    controlPoint.Orientation = Vector3.Normalize(controlPointForward);
                    controlPoint.Rotation = rotation;
                }
            }

            seededTransform = Transform;
        }

        /// <summary>
        /// Runs the effect. Touches only its own control points, particles and lights.
        /// </summary>
        private void Simulate(Scene.UpdateContext context)
        {
            var frameTime = context.Timestep * FrametimeMultiplier;

            if (!isSeeded)
            {
                isSeeded = true;
                particleRenderer.Simulation.SeedRandom(PlacementSeed());
                lastDrawnUptime = context.Uptime;
            }

            if (drawnSinceSimulate)
            {
                drawnSinceSimulate = false;
                lastDrawnUptime = context.Uptime;
            }

            if (pendingRestart)
            {
                pendingRestart = false;
                simulationStartTime = null;

                // The node may have moved after Place ran, or while it was disabled and skipped it.
                SeedControlPointFromTransform();

                endCapPlayed = PlaybackMode == ParticlePlaybackMode.EndCapOnly;

                if (endCapPlayed)
                {
                    particleRenderer.PlayEndCapOnly();
                }
                else
                {
                    particleRenderer.Replay();
                }
            }

            if (IsPaused || IsAsleep(context.Uptime) || HasStoppedSimulating(context.Uptime))
            {
                return;
            }

            if (frameTime > 0f)
            {
                particleRenderer.SetCameraPosition(context.Camera.Location);
                particleRenderer.Update(frameTime, context.Uptime);
                stepped = true;

                if (!Preview && !particleRenderer.Simulation.IsScreenSpaceEffect)
                {
                    ReflectControlPointTransform();
                }

                if (!HasInfiniteBounds)
                {
                    UpdateBounds();
                }
            }

            // The endcap starts where emission ends, so the particles it decays and freezes are still alive.
            if (PlaybackMode == ParticlePlaybackMode.NormalWithEndCap
                && !endCapPlayed
                && particleRenderer.HasFinishedEmitting())
            {
                PlayEndCap();
                endCapPlayed = true;
            }

            // Restart if all emitters are done and all particles expired
            if (Loop && particleRenderer.IsFinished())
            {
                pendingRestart = true;
            }
        }

        private bool HasStoppedSimulating(float uptime)
        {
            if (MaxSimulationTime <= 0f)
            {
                return false;
            }

            simulationStartTime ??= uptime;

            return uptime > simulationStartTime + MaxSimulationTime;
        }

        /// <summary>Whether <see cref="Simulate"/> stepped, so there is something to finish.</summary>
        private bool stepped;

        /// <summary>Set when the effect is drawn, and taken by the next <see cref="Simulate"/>.</summary>
        private bool drawnSinceSimulate;

        private float lastDrawnUptime;

        /// <summary>
        /// Whether the effect has gone undrawn for long enough to stop simulating. It holds where it is
        /// until it is drawn again, without catching up. An effect with no particles stays awake, so it
        /// can start emitting, and so does one playing its end cap.
        /// </summary>
        private bool IsAsleep(float uptime)
        {
            var simulation = particleRenderer.Simulation;

            if (Preview || endCapPlayed || simulation.Particles.Count == 0)
            {
                return false;
            }

            return uptime - lastDrawnUptime > simulation.NoDrawTimeToGoToSleep;
        }

        /// <summary>
        /// Act phase, where touching the scene outside the effect is safe. Renderers that draw this frame
        /// act on the particles of the step, and the others are hidden.
        /// </summary>
        private void Act(Camera camera)
        {
            particleRenderer.Act(IsWithinDrawDistance(camera), stepped);
            stepped = false;
        }

        /// <summary>
        /// Whether the camera is near enough for the effect to draw, by the draw distance of its root
        /// system. Measured to the nearest point of its bounds, so an effect wide enough to reach the
        /// camera is kept wherever its centre happens to sit. A preview always draws.
        /// </summary>
        public bool IsWithinDrawDistance(Camera camera)
        {
            var maxDrawDistanceSquared = particleRenderer.Simulation.MaxDrawDistanceSquared;

            if (Preview || HasInfiniteBounds || maxDrawDistanceSquared == float.MaxValue)
            {
                return true;
            }

            return BoundingBox.DistanceSquared(camera.Location) < maxDrawDistanceSquared;
        }

        /// <summary>Whether the effect has anything to draw for the camera.</summary>
        public bool WillDraw(Camera camera)
            => IsDrawable && particleRenderer.Simulation.HasParticlesInTree() && IsWithinDrawDistance(camera);

        /// <summary>
        /// How faded in the effect is at the camera distance, linear in the squared distance from the root
        /// system's start fade distance to its draw distance.
        /// </summary>
        private float GetDistanceFade(Camera camera)
        {
            var simulation = particleRenderer.Simulation;

            if (Preview || HasInfiniteBounds || simulation.StartFadeDistanceSquared == float.MaxValue)
            {
                return 1f;
            }

            var distanceSquared = BoundingBox.DistanceSquared(camera.Location);

            // A start fade past the draw distance never fades before the effect is culled
            if (distanceSquared <= simulation.StartFadeDistanceSquared)
            {
                return 1f;
            }

            return MathUtils.RemapValClamped(distanceSquared, simulation.StartFadeDistanceSquared, simulation.MaxDrawDistanceSquared, 1f, 0f);
        }

        // The node transform mirrors control point 0 after simulation, so movement applied by particle
        // functions carries the node along. The reflected matrix is also recorded as the seeded transform:
        // only an external transform write differs from it and triggers a re-seed.
        private void ReflectControlPointTransform()
        {
            var controlPoint = particleRenderer.MainControlPoint;
            var reflected = controlPoint.Rotation is { } rotation
                ? Matrix4x4.CreateFromQuaternion(rotation) * Matrix4x4.CreateTranslation(controlPoint.Position)
                : Matrix4x4.CreateTranslation(controlPoint.Position);

            Transform = reflected;
            seededTransform = reflected;
        }

        // The simulation runs in world space, so the world box is exact. The local box is derived so consumers
        // composing it with Transform still get a box containing the particles. An effect with nothing to
        // bound keeps the box it last had.
        private void UpdateBounds()
        {
            if (particleRenderer.Simulation.WorldBoundingBox is not { } worldBounds)
            {
                return;
            }

            LocalBoundingBox = Matrix4x4.Invert(Transform, out var inverseTransform)
                ? worldBounds.Transform(inverseTransform)
                : worldBounds.Translate(-Transform.Translation);
            BoundingBox = worldBounds;

            // The viewmodel is drawn at the eye, not where it is placed
            var drawnAtEye = (RenderPasses & CustomRenderPasses.Viewmodel) != 0;

            if (drawnAtEye || worldBounds.Size.MinComponent() >= MaxSizeForVisCulling)
            {
                Flags |= ObjectTypeFlags.DisableVisCulling;
            }
            else
            {
                Flags &= ~ObjectTypeFlags.DisableVisCulling;
            }
        }

        /// <inheritdoc/>
        public override void UpdateBuffers(Camera camera)
        {
            // Upload once per frame, for the first view that draws the effect
            if (!drawnSinceSimulate && IsDrawable && LayerEnabled && Visible)
            {
                drawnSinceSimulate = true;
                DrawAlpha = Alpha * GetDistanceFade(camera);
                particleRenderer.UpdateBuffers(camera);
            }
        }

        /// <inheritdoc/>
        public override void Render(Scene.RenderContext context)
        {
            if (!IsDrawable)
            {
                return;
            }

            if (context.ReplacementShader is { } replacement)
            {
                RenderReplacement(context, replacement);
                return;
            }

            if (context.RenderPass is not (RenderPass.Opaque or RenderPass.Translucent or RenderPass.DepthOnly))
            {
                return;
            }

            particleRenderer.Render(context.Camera, context.RenderPass, context.Layer);
        }

        /// <summary>Draws with a pass replacement shader, for picking and the selection outline.</summary>
        private void RenderReplacement(Scene.RenderContext context, Shader replacement)
        {
            if (!particleRenderer.CanRenderReplacement
                || context.Layer != RenderLayer.Scene
                || context.RenderPass is not (RenderPass.Opaque or RenderPass.Translucent or RenderPass.All))
            {
                return;
            }

            replacement.Use();

            // A tube or a card can turn either face toward the camera.
            using var _ = GraphicsContext.RenderState.Scope(cullMode: RsCullMode.None);

            particleRenderer.RenderReplacement(replacement, Id, context.RenderPass, context.Camera);
        }

        /// <inheritdoc/>
        /// <remarks>The system's depth sort bias is added to the distance, which stops at zero.</remarks>
        public override float GetCameraDistance(Camera camera)
        {
            // Translucent particles are blended in sorted order. A moment based order independent blend would
            // spread out and dim the cores where many glowing sprites overlap. Sorted blending gives brighter
            // and narrower cores.

            var simulation = particleRenderer.Simulation;
            var sortControlPoint = simulation.SortOverridePositionControlPoint;

            // Unlike other objects, systems are measured to a single point rather than the closest point of their bounds
            var sortPosition = sortControlPoint >= 0
                ? particleRenderer.GetControlPoint(sortControlPoint).Position
                : BoundingBox.Center;

            var distance = Vector3.Distance(sortPosition, camera.Location);

            return MathF.Max(0f, distance + simulation.DepthSortBias);
        }

        /// <inheritdoc/>
        public override IEnumerable<string> GetSupportedRenderModes() => particleRenderer.GetSupportedRenderModes();

        /// <inheritdoc/>
        public override void SetRenderMode(string mode) => particleRenderer.SetRenderMode(mode);

        /// <inheritdoc/>
        public override void Delete()
        {
            particleRenderer.Delete();
        }
    }
}
