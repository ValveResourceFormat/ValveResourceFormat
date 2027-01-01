using System.Collections.Immutable;
using System.Diagnostics;
using System.Linq;
using System.Threading.Tasks;
using ValveResourceFormat.Blocks;
using ValveResourceFormat.Renderer.Decals;
using ValveResourceFormat.Renderer.SceneNodes;
using ValveResourceFormat.ResourceTypes;
using ValveResourceFormat.Serialization.KeyValues;

namespace ValveResourceFormat.Renderer.World
{
    /// <summary>
    /// Loads scene objects and aggregates from a world node resource.
    /// </summary>
    public class WorldNodeLoader
    {
        private readonly WorldNode node;
        private readonly ResourceExtRefList? externalReferences;
        private readonly RendererContext RendererContext;
        private static readonly ImmutableArray<WorldLayer> NoLayerList = [WorldLayer.NoLayer];
        private readonly ImmutableArray<WorldLayer>[] SingleLayerLists;
        /// <summary>Gets the layers defined in this world node, in the order its objects index them.</summary>
        public ImmutableArray<WorldLayer> Layers { get; }

        private AABB? bounds;

        /// <summary>Gets the bounds of the objects loaded from the world node, or an empty box before any are loaded.</summary>
        public AABB Bounds => bounds ?? default;

        /// <summary>
        /// Initializes a new <see cref="WorldNodeLoader"/> for the given world node.
        /// </summary>
        /// <param name="rendererContext">The renderer context used for loading resources.</param>
        /// <param name="node">The world node data to load objects from.</param>
        /// <param name="externalReferences">Optional external resource reference list for parallel preloading.</param>
        public WorldNodeLoader(RendererContext rendererContext, WorldNode node, ValveResourceFormat.Blocks.ResourceExtRefList? externalReferences = null)
        {
            this.node = node;
            this.externalReferences = externalReferences;
            RendererContext = rendererContext;
            Layers = [.. node.LayerNames.Select(WorldLayer.Get)];
            SingleLayerLists = [.. Layers.Select(static ImmutableArray<WorldLayer> (layer) => [layer])];
        }

        /// <summary>
        /// Loads all scene objects and aggregates from the world node into the given scene.
        /// </summary>
        /// <param name="scene">The scene to add loaded objects to.</param>
        /// <param name="rootTransform">Transform applied to the whole node, identity when <see langword="null"/>.</param>
        public void Load(Scene scene, Matrix4x4? rootTransform = null)
        {
            var root = rootTransform ?? Matrix4x4.Identity;

            if (externalReferences is not null)
            {
                Parallel.ForEach(externalReferences.ResourceRefInfoList, new ParallelOptions { CancellationToken = RendererContext.CancellationToken }, resourceReference =>
                {
                    var resource = RendererContext.FileLoader.LoadFileCompiled(resourceReference.Name);
                    if (resource is { DataBlock: Model model })
                    {
                        foreach (var mesh in model.GetEmbeddedMeshes())
                        {
                            var _ = mesh.Mesh.VBIB;
                        }
                    }
                });
            }

            var defaultLightingOrigin = new Vector3(float.MaxValue, float.MaxValue, float.MaxValue);
            var sceneObjectLayerIndices = node.SceneObjectLayerIndices;
            var sceneObjects = node.SceneObjects;
            var extraVertexStreams = new ExtraVertexStreams(RendererContext, node);
            var materialOverrides = node.MaterialOverrides.ToLookup(static materialOverride => materialOverride.SceneObjectIndex);

            // Output is WorldNode_t we need to iterate m_sceneObjects inside it
            for (var sceneObjectIndex = 0; sceneObjectIndex < sceneObjects.Count; sceneObjectIndex++)
            {
                RendererContext.CancellationToken.ThrowIfCancellationRequested();

                var sceneObject = sceneObjects[sceneObjectIndex];
                var layerIndex = (int)(sceneObjectLayerIndices?[sceneObjectIndex] ?? -1);

                // m_vCubeMapOrigin in older files
                var lightingOrigin = sceneObject.ContainsKey("m_vLightingOrigin") ? sceneObject.GetSubCollection("m_vLightingOrigin").ToVector3() : defaultLightingOrigin;
                var overlayRenderOrder = sceneObject.GetInt32Property("m_nOverlayRenderOrder");
                var handshakes = new PrecomputedLightingHandshakes(
                    sceneObject.GetInt32Property("m_nCubeMapPrecomputedHandshake"),
                    sceneObject.GetInt32Property("m_nLightProbeVolumePrecomputedHandshake"));
                var lightGroup = sceneObject.GetUInt32Property("m_nLightGroup");

                // sceneObject is SceneObject_t
                var renderableModel = sceneObject.GetStringProperty("m_renderableModel");
                var matrix = sceneObject.GetArray("m_vTransform").ToMatrix4x4() * root;
                var flags = sceneObject.GetEnumValue<ObjectTypeFlags>("m_nObjectTypeFlags", normalize: true);
                var visClusters = node.GetSceneObjectVisClusters(sceneObject);
                var isStatic = flags.HasFlag(ObjectTypeFlags.BlockLight)
                    || (flags & (ObjectTypeFlags.RenderWithDynamic | ObjectTypeFlags.NeedsDynamicShadows)) == 0;

                // Per-placement forced LoD baked by the compiler (-1 = automatic).
                var lodOverride = sceneObject.GetInt32Property("m_nLODOverride", -1);

                // An end distance of 0 or less never culls
                var fadeEndDistance = sceneObject.GetFloatProperty("m_flFadeEndDistance");
                var fadeEndDistanceSquared = fadeEndDistance > 0f ? fadeEndDistance * fadeEndDistance : float.MaxValue;

                var tintColor = sceneObject.GetSubCollection("m_vTintColor").ToVector4();
                if (tintColor.W == 0)
                {
                    // Ignoring tintColor, it will fuck things up.
                    tintColor = Vector4.One;
                }

                if (renderableModel != null)
                {
                    var newResource = RendererContext.FileLoader.LoadFileCompiled(renderableModel);

                    if (newResource == null)
                    {
                        continue;
                    }

                    var skin = sceneObject.GetStringProperty("m_skin");

                    var model = (Model?)newResource.DataBlock;
                    Debug.Assert(model != null);
                    var modelNode = new ModelSceneNode(scene, model, skin)
                    {
                        Transform = matrix,
                        TintAlpha = tintColor,
                        Layers = layerIndex > -1 ? SingleLayerLists[layerIndex] : NoLayerList,
                        Name = renderableModel,
                        LightingOrigin = lightingOrigin == defaultLightingOrigin ? null : Vector3.Transform(lightingOrigin, root),
                        OverlayRenderOrder = overlayRenderOrder,
                        LightingCache = SceneNodeLightingCache.FromHandshakes(handshakes),
                        LightGroup = lightGroup,
                        Flags = flags,
                        PrecomputedVisClusters = visClusters,
                        FadeEndDistanceSquared = fadeEndDistanceSquared,
                    };

                    if (lodOverride >= 0)
                    {
                        modelNode.SetOverrideLod(lodOverride);
                    }

                    ApplyMaterialOverrides(modelNode, [.. materialOverrides[(uint)sceneObjectIndex]]);
                    extraVertexStreams.Apply(modelNode, (uint)sceneObjectIndex);
                    scene.Add(modelNode, !isStatic);
                    IncludeBounds(modelNode);
                }

                var renderable = sceneObject.GetStringProperty("m_renderable");

                if (!string.IsNullOrEmpty(renderable))
                {
                    var newResource = RendererContext.FileLoader.LoadFileCompiled(renderable);

                    if (newResource == null)
                    {
                        continue;
                    }

                    var mesh = (Mesh?)newResource.DataBlock;
                    Debug.Assert(mesh != null);
                    var meshNode = new MeshSceneNode(scene, mesh, 0)
                    {
                        Transform = matrix,
                        TintAlpha = tintColor,
                        Layers = layerIndex > -1 ? SingleLayerLists[layerIndex] : NoLayerList,
                        Name = renderable,
                        LightingCache = SceneNodeLightingCache.FromHandshakes(handshakes),
                        LightGroup = lightGroup,
                        Flags = flags,
                        PrecomputedVisClusters = visClusters,
                        FadeEndDistanceSquared = fadeEndDistanceSquared,
                    };

                    scene.Add(meshNode, !isStatic);
                    IncludeBounds(meshNode);
                }
            }

            foreach (var sceneObject in node.AggregateSceneObjects)
            {
                RendererContext.CancellationToken.ThrowIfCancellationRequested();

                var renderableModel = sceneObject.GetStringProperty("m_renderableModel");

                if (renderableModel != null)
                {
                    var newResource = RendererContext.FileLoader.LoadFileCompiled(renderableModel);
                    if (newResource == null)
                    {
                        continue;
                    }

                    var model = (Model?)newResource.DataBlock;
                    Debug.Assert(model != null);

                    var layerIndex = sceneObject.GetIntegerProperty("m_nLayer");
                    var aggregate = new SceneAggregate(scene, model)
                    {
                        Layers = SingleLayerLists[(int)layerIndex],
                        Name = renderableModel,
                        AllFlags = sceneObject.GetEnumValue<ObjectTypeFlags>("m_allFlags", normalize: true),
                        AnyFlags = sceneObject.GetEnumValue<ObjectTypeFlags>("m_anyFlags", normalize: true),
                    };

                    scene.Add(aggregate, false);
                    aggregate.LoadFragments(sceneObject, root, node);
                    IncludeBounds(aggregate);
                }
            }

            foreach (var clutterData in node.ClutterSceneObjects)
            {
                RendererContext.CancellationToken.ThrowIfCancellationRequested();

                LoadClutter(scene, new WorldNode.ClutterSceneObject(clutterData), root);
            }

            LoadInfoOverlays(scene, root);
        }

        private void LoadInfoOverlays(Scene scene, Matrix4x4 root)
        {
            var decals = scene.ProjectedDecals;
            Dictionary<(string Material, Vector4 Rect), int>? cropped = null;

            // Decals draw in the order they are added
            foreach (var overlay in node.InfoOverlays.OrderBy(static overlay => overlay.GetInt32Property("m_nRenderOrder")))
            {
                var material = overlay.GetStringProperty("m_pMaterial");
                var size = new Vector3(overlay.GetFloatProperty("m_flWidth"), overlay.GetFloatProperty("m_flHeight"), overlay.GetFloatProperty("m_flDepth"));

                if (string.IsNullOrEmpty(material) || size.X <= 0f || size.Y <= 0f || size.Z <= 0f)
                {
                    continue;
                }

                var uvStart = overlay.GetSubCollection("m_vUVStart").ToVector2();
                var uvEnd = overlay.GetSubCollection("m_vUVEnd").ToVector2();
                var uvMin = Vector2.Clamp(Vector2.Min(uvStart, uvEnd), Vector2.Zero, Vector2.One);
                var uvMax = Vector2.Clamp(Vector2.Max(uvStart, uvEnd), Vector2.Zero, Vector2.One);
                var rect = new Vector4(uvMin.X, uvMin.Y, uvMax.X, uvMax.Y);

                int decal;

                if (rect == new Vector4(0f, 0f, 1f, 1f))
                {
                    decal = decals.RegisterMaterial(material);
                }
                else if (cropped?.TryGetValue((material, rect), out decal) != true)
                {
                    var definition = ProjectedDecalDefinition.FromMaterial(RendererContext.FileLoader, material);
                    decal = definition == null ? -1 : decals.Register(definition with { TextureRect = rect });

                    cropped ??= [];
                    cropped[(material, rect)] = decal;
                }

                var tint = overlay.GetSubCollection("m_vTintColor").ToVector4();
                tint = new Vector4(ColorSpace.SrgbGammaToLinear(tint.AsVector3()), tint.W);

                // A unit cube scaled by the width, height and depth, then placed by the transform
                var box = Matrix4x4.CreateScale(size) * overlay.GetSubCollection("m_transform").ToMatrix4x4() * root;

                decals.Add(decal, box, tint, permanent: true);
            }
        }

        private void LoadClutter(Scene scene, WorldNode.ClutterSceneObject clutter, Matrix4x4 root)
        {
            if (RendererContext.FileLoader.LoadFileCompiled(clutter.RenderableModel)?.DataBlock is not Model model)
            {
                return;
            }

            // One node per tint, in the order the tints first appear
            var instancesByTint = new Dictionary<Vector3, List<SceneClutter.Instance>>();

            foreach (var tile in clutter.Tiles)
            {
                var tileInstanceCount = tile.EndInstance - tile.FirstInstance;

                for (var i = tile.FirstInstance; i < tile.EndInstance; i++)
                {
                    var tint = clutter.InstanceTints[i];

                    if (!instancesByTint.TryGetValue(tint, out var instances))
                    {
                        instances = [];
                        instancesByTint.Add(tint, instances);
                    }

                    instances.Add(new SceneClutter.Instance(
                        clutter.GetInstanceTransform(i) * root,
                        clutter.InstanceScales[i],
                        i - tile.FirstInstance,
                        tileInstanceCount));
                }
            }

            foreach (var (tint, instances) in instancesByTint)
            {
                var clutterNode = new SceneClutter(scene, model, clutter.MaterialGroup, clutter.BeginCullSize, clutter.EndCullSize, [.. instances])
                {
                    Layers = SingleLayerLists[clutter.Layer],
                    Name = clutter.RenderableModel,
                    Flags = clutter.Flags,
                    AllFlags = clutter.Flags,
                    AnyFlags = clutter.Flags,
                    Tint = tint / 255f,
                };

                scene.Add(clutterNode, false);
                IncludeBounds(clutterNode);
            }
        }

        private void IncludeBounds(SceneNode sceneNode)
        {
            bounds = bounds?.Union(sceneNode.BoundingBox) ?? sceneNode.BoundingBox;
        }

        private static void ApplyMaterialOverrides(ModelSceneNode modelNode, WorldNode.MaterialOverride[] materialOverrides)
        {
            if (materialOverrides.Length == 0)
            {
                return;
            }

            foreach (var mesh in modelNode.AllRenderableMeshes)
            {
                foreach (var drawCall in mesh.DrawCalls)
                {
                    if (WorldNode.MaterialOverride.Find(materialOverrides, mesh.MeshIndex, drawCall.Index) is { } material)
                    {
                        mesh.ReplaceMaterial(drawCall, material);
                    }
                }
            }
        }

        private static (RenderableMesh? Mesh, DrawCall? DrawCall) FindDrawCall(ModelSceneNode modelNode, uint subSceneObject, uint drawCallIndex)
        {
            foreach (var mesh in modelNode.AllRenderableMeshes)
            {
                if (mesh.MeshIndex != subSceneObject)
                {
                    continue;
                }

                var drawCall = mesh.DrawCalls.FirstOrDefault(call => call.Index == drawCallIndex);

                if (drawCall != null)
                {
                    return (mesh, drawCall);
                }
            }

            return (null, null);
        }

        private sealed class ExtraVertexStreams
        {
            private readonly ILookup<uint, WorldNode.ExtraVertexStreamOverride> OverridesBySceneObject;
            private readonly VBIB Streams;
            private readonly GPUMeshBuffers Buffers;

            public ExtraVertexStreams(RendererContext rendererContext, WorldNode node)
            {
                OverridesBySceneObject = node.ExtraVertexStreamOverrides.ToLookup(static streamOverride => streamOverride.SceneObjectIndex);
                Streams = node.GetExtraVertexStreams();
                Buffers = rendererContext.MeshBufferCache.CreateVertexIndexBuffers($"{node.Resource.FileName} extra vertex streams", Streams);
            }

            public void Apply(ModelSceneNode modelNode, uint sceneObjectIndex)
            {
                foreach (var streamOverride in OverridesBySceneObject[sceneObjectIndex])
                {
                    var stream = Streams.VertexBuffers[streamOverride.BufferIndex];
                    var (mesh, drawCall) = FindDrawCall(modelNode, streamOverride.SubSceneObject, streamOverride.DrawCallIndex);

                    // Streams painted on an older version of the model no longer match its vertex count
                    if (mesh is null || drawCall?.VertexCount != stream.ElementCount)
                    {
                        continue;
                    }

                    drawCall.AddVertexBuffer(new VertexDrawBuffer
                    {
                        Handle = Buffers.VertexBuffers[streamOverride.BufferIndex],
                        BufferIndex = streamOverride.BufferIndex,
                        ElementSizeInBytes = stream.ElementSizeInBytes,
                        InputLayoutFields = stream.InputLayoutFields,
                    });

                    if (streamOverride.IsVertexLighting)
                    {
                        mesh.UseBakedLightingFromVertexStream(drawCall);
                    }
                }
            }
        }
    }
}
