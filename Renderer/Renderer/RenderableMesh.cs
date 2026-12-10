using System.Diagnostics;
using System.IO;
using System.Linq;
using OpenTK.Graphics.OpenGL;
using ValveResourceFormat.Blocks;
using ValveResourceFormat.ResourceTypes;
using ValveResourceFormat.Serialization.KeyValues;

namespace ValveResourceFormat.Renderer
{
    /// <summary>
    /// GPU-ready mesh with draw calls, materials, and optional skeletal animation support.
    /// </summary>
    [DebuggerDisplay("{Name}")]
    public class RenderableMesh
    {
        /// <summary>Gets the axis-aligned bounding box of the mesh in local space.</summary>
        public AABB BoundingBox { get; }

        private readonly RendererContext renderContext;
        private readonly bool isAggregate;

        /// <summary>Gets the list of meshlets for GPU-driven indirect culling.</summary>
        public List<Meshlet> Meshlets { get; } = [];

        /// <summary>Gets the opaque draw calls for this mesh.</summary>
        public List<DrawCall> DrawCallsOpaque { get; } = [];

        /// <summary>Gets the static overlay draw calls for this mesh.</summary>
        public List<DrawCall> DrawCallsOverlay { get; } = [];

        /// <summary>Gets the translucent (blended) draw calls for this mesh.</summary>
        public List<DrawCall> DrawCallsBlended { get; } = [];

        /// <summary>Gets all draw calls across all render buckets.</summary>
        public IEnumerable<DrawCall> DrawCalls => DrawCallsOpaque.Concat(DrawCallsOverlay).Concat(DrawCallsBlended);

        /// <summary>Gets whether this mesh is currently skinned.</summary>
        public bool IsSkinningActive { get; private set; }

        /// <summary>Gets the starting bone index in the model-space bone array for this mesh.</summary>
        public int MeshBoneOffset { get; private set; }

        /// <summary>Gets the number of bones used by this mesh.</summary>
        public int MeshBoneCount { get; private set; }

        /// <summary>Gets the number of bone weights per vertex (up to 8, or 0 when the mesh has no skeleton).</summary>
        public int BoneWeightCount { get; private set; }

        /// <summary>Gets the <c>D_SKINNING</c> variant this mesh's buffers can feed.</summary>
        public MeshSkinning Skinning { get; private set; }

        /// <summary>Gets the variant to draw with now. Bind pose does not need skinning.</summary>
        public MeshSkinning ActiveSkinning => IsSkinningActive ? Skinning : MeshSkinning.None;

        /// <summary>Gets the name of the source mesh resource.</summary>
        public string Name { get; }

        /// <summary>Gets the index of this mesh within its parent model.</summary>
        public int MeshIndex { get; }

        /// <summary>Gets the flex state manager for morph target animation, or <see langword="null"/> if unsupported.</summary>
        public FlexStateManager? FlexStateManager { get; }

        /// <summary>Constructs a renderable mesh from a resource mesh, uploading geometry and configuring draw calls.</summary>
        /// <param name="mesh">Source mesh resource.</param>
        /// <param name="meshIndex">Index of this mesh within the parent model.</param>
        /// <param name="scene">Scene providing render context and lighting info.</param>
        /// <param name="model">Optional owning model, used for bone remapping.</param>
        /// <param name="initialMaterialTable">Optional material name overrides.</param>
        /// <param name="morph">Optional morph data for facial animation.</param>
        /// <param name="isAggregate">When <see langword="true"/>, all draw calls go into the opaque bucket for aggregate rendering.</param>
        /// <param name="shaderArguments">Optional shader combos set on every draw call, overriding the combos from the scene lighting.</param>
        public RenderableMesh(Mesh mesh, int meshIndex, Scene scene, Model? model = null,
            Dictionary<string, string>? initialMaterialTable = null, Morph? morph = null, bool isAggregate = false,
            IReadOnlyDictionary<string, byte>? shaderArguments = null)
        {
            renderContext = scene.RendererContext;
            this.isAggregate = isAggregate;

            Name = mesh.Name;

            if (model != null)
            {
                MeshBoneOffset = model.BoneRemapTable.GetMeshStart(meshIndex);
                MeshBoneCount = model.BoneRemapTable.GetMeshBoneCount(meshIndex);
            }

            BoneWeightCount = mesh.BoneWeightCount;

            var gpuVbib = renderContext.MeshBufferCache.CreateVertexIndexBuffers(mesh);
            var vbib = gpuVbib.Layout;
            Skinning = GetSkinning(vbib, BoneWeightCount);

            mesh.GetBounds();
            BoundingBox = new AABB(mesh.MinBounds, mesh.MaxBounds);
            MeshIndex = meshIndex;

            // Without an atlas of deltas there is nothing for the composite to sample.
            if (morph?.TextureResource != null)
            {
                FlexStateManager = new FlexStateManager(renderContext, morph);
            }

            var meshSceneObjects = mesh.Data.GetArray("m_sceneObjects");
            ConfigureDrawCalls(scene, vbib, gpuVbib, meshSceneObjects, initialMaterialTable, isAggregate, shaderArguments);
        }

        /// <summary>Returns render mode names of all draw call materials, without deduplication.</summary>
        public IEnumerable<string> GetSupportedRenderModes()
            => DrawCalls
                .SelectMany(static drawCall => drawCall.Material.Shader.RenderModes);

#if DEBUG
        /// <summary>Recreates all vertex array objects. Debug-only, used for hot-reloading shaders.</summary>
        public void UpdateVertexArrayObjects()
        {
            foreach (var call in DrawCalls)
            {
                call.Material.Shader.EnsureLoaded();
                call.UpdateVertexArrayObject();
            }
        }
#endif

        /// <summary>Turns skinning on or off for this mesh and resets flex controllers.</summary>
        public void SetSkinningActive(bool active)
        {
            IsSkinningActive = active;

            if (FlexStateManager is { } flexStateManager)
            {
                flexStateManager.ResetControllers();

                var composite = flexStateManager.MorphComposite;

                if (composite.IsPlaced)
                {
                    composite.Clear();
                    renderContext.MorphAtlas.Queue(composite);
                }
            }
        }

        /// <summary>Recompiles all draw call materials with a modified shader static combo value.</summary>
        /// <param name="combo">The combo name and new value to apply.</param>
        public void SetMaterialCombo((string ComboName, byte ComboValue) combo)
        {
            foreach (var drawCall in DrawCalls)
            {
                var material = drawCall.Material;
                var materialData = material.Material;
                var materialName = materialData.Name;

                var currentCombos = material.Shader.Parameters;
                if (currentCombos.GetValueOrDefault(combo.ComboName) == combo.ComboValue)
                {
                    continue;
                }

                var newCombos = currentCombos.ToDictionary();

                newCombos[combo.ComboName] = combo.ComboValue;
                drawCall.SetNewMaterial(renderContext.MaterialLoader.GetMaterial(materialName, newCombos));
            }
        }

        /// <summary>Replaces materials on draw calls according to the provided name-to-name mapping.</summary>
        /// <param name="materialTable">Dictionary mapping original material names to replacement material names.</param>
        public void ReplaceMaterials(Dictionary<string, string> materialTable)
        {
            foreach (var drawCall in DrawCalls)
            {
                var material = drawCall.Material;
                var materialData = material.Material;
                var materialName = materialData.Name;

                if (materialTable.TryGetValue(materialName, out var replacementName))
                {
                    ReplaceMaterial(drawCall, replacementName);
                }
            }
        }

        /// <summary>Replaces the material of a single draw call.</summary>
        /// <param name="drawCall">One of <see cref="DrawCalls"/>.</param>
        /// <param name="replacementName">Name of the replacement material.</param>
        public void ReplaceMaterial(DrawCall drawCall, string replacementName)
        {
            ArgumentNullException.ThrowIfNull(drawCall);

            var dynamicParams = GetDynamicShaderParams(drawCall);

            drawCall.SetNewMaterial(renderContext.MaterialLoader.GetMaterial(replacementName, dynamicParams));
        }

        // Shader parameters of the draw call that the material's shader arguments do not set
        private static Dictionary<string, byte> GetDynamicShaderParams(DrawCall drawCall)
        {
            var material = drawCall.Material;
            var staticParams = material.Material.GetShaderArguments();

            return new Dictionary<string, byte>(material.Shader.Parameters.Except(staticParams));
        }

        /// <summary>Makes a draw call take its indirect lighting from the baked vertex lighting stream bound to it.</summary>
        /// <param name="drawCall">One of <see cref="DrawCalls"/>.</param>
        public void UseBakedLightingFromVertexStream(DrawCall drawCall)
        {
            ArgumentNullException.ThrowIfNull(drawCall);

            var dynamicParams = GetDynamicShaderParams(drawCall);

            dynamicParams.Remove("D_BAKED_LIGHTING_FROM_LIGHTMAP");
            dynamicParams.Remove("D_BAKED_LIGHTING_FROM_PROBE");
            dynamicParams["D_BAKED_LIGHTING_FROM_VERTEX_STREAM"] = 1;

            drawCall.SetNewMaterial(renderContext.MaterialLoader.GetMaterial(drawCall.Material.Material.Name, dynamicParams));
        }

        /// <summary>
        /// Replaces the material of every draw call <paramref name="shouldReplace"/> accepts, and moves each
        /// draw call into the opaque, overlay or blended list its material now belongs in.
        /// </summary>
        /// <param name="replacementName">Name of the replacement material.</param>
        /// <param name="shouldReplace">Decides from a draw call's current material whether to replace it.</param>
        public void ReplaceMaterials(string replacementName, Func<RenderMaterial, bool> shouldReplace)
        {
            ArgumentNullException.ThrowIfNull(shouldReplace);

            var drawCalls = DrawCalls.ToList();

            DrawCallsOpaque.Clear();
            DrawCallsOverlay.Clear();
            DrawCallsBlended.Clear();

            foreach (var drawCall in drawCalls)
            {
                if (shouldReplace(drawCall.Material))
                {
                    ReplaceMaterial(drawCall, replacementName);
                }

                AddDrawCall(drawCall, isAggregate);
            }
        }

        /// <summary>Replaces all draw call materials with a single material resource for use in the material viewer.</summary>
        /// <param name="resourceMaterial">The material resource to apply to all draw calls.</param>
        public void SetMaterialForMaterialViewer(Resource resourceMaterial)
        {
            var oldDrawCalls = DrawCalls.ToList();

            DrawCallsOpaque.Clear();
            DrawCallsOverlay.Clear();
            DrawCallsBlended.Clear();

            foreach (var drawCall in oldDrawCalls)
            {
                var dynamicParams = GetDynamicShaderParams(drawCall);

                drawCall.SetNewMaterial(renderContext.MaterialLoader.LoadMaterial(resourceMaterial, dynamicParams));

                // Ignore overlays in material viewer, since there is nothing to overlay.
                if (drawCall.Material.IsTranslucent)
                {
                    DrawCallsBlended.Add(drawCall);
                }
                else
                {
                    DrawCallsOpaque.Add(drawCall);
                }
            }
        }

        /// <remarks>
        /// Read off the buffers, never off <paramref name="boneWeightCount"/> alone, which is 4 on plenty of
        /// meshes that carry no blend attributes at all.
        /// </remarks>
        private static MeshSkinning GetSkinning(VBIB vbib, int boneWeightCount)
        {
            var hasIndices = false;
            var hasWeights = false;
            var allWeightsAreTwoComponent = true;

            foreach (var buffer in vbib.VertexBuffers)
            {
                foreach (var field in buffer.InputLayoutFields)
                {
                    hasIndices |= field.SemanticName == "BLENDINDICES";

                    if (field.SemanticName is "BLENDWEIGHT" or "BLENDWEIGHTS")
                    {
                        hasWeights = true;
                        allWeightsAreTwoComponent &= field.Format == DXGI_FORMAT.R16G16_UNORM;
                    }
                }
            }

            if (!hasIndices)
            {
                return MeshSkinning.None;
            }

            if (!hasWeights)
            {
                return MeshSkinning.OneBone;
            }

            if (allWeightsAreTwoComponent)
            {
                return MeshSkinning.TwoBones;
            }

            // The second set of four is split out of the first at draw time, see CreateDrawCall
            return boneWeightCount > 4 ? MeshSkinning.EightBones : MeshSkinning.FourBones;
        }

        private void ConfigureDrawCalls(Scene scene, VBIB vbib, GPUMeshBuffers gpuVbib, IReadOnlyList<KVObject> sceneObjects, Dictionary<string, string>? materialReplacementTable, bool isAggregate,
            IReadOnlyDictionary<string, byte>? extraShaderArguments)
        {
            if (vbib.VertexBuffers.Count == 0)
            {
                return;
            }

            // Scene objects are flattened into one mesh. Unsure when there can be more than one.

            var vertexOffset = 0;
            var drawCallIndex = 0;

            foreach (var sceneObject in sceneObjects)
            {
                var i = 0;
                var objectDrawCalls = sceneObject.GetArray("m_drawCalls");
                var objectDrawBounds = sceneObject.ContainsKey("m_drawBounds")
                    ? sceneObject.GetArray("m_drawBounds")
                    : [];

                foreach (var objectDrawCall in objectDrawCalls)
                {
                    var index = drawCallIndex++;
                    var materialName = Mesh.GetMaterialName(objectDrawCall);

                    if (materialName == null && Mesh.IsOccluder(objectDrawCall))
                    {
                        continue;
                    }

                    if (materialName != null && materialReplacementTable?.TryGetValue(materialName, out var replacementName) is true)
                    {
                        materialName = replacementName;
                    }

                    var shaderArguments = scene.LightingInfo.CreateShaderArguments(
                        hasLightmapUvs: Mesh.HasBakedLightingFromLightMap(objectDrawCall),
                        hasVertexLighting: Mesh.HasBakedLightingFromVertexStream(objectDrawCall)
                    );

                    if (extraShaderArguments != null)
                    {
                        foreach (var (name, value) in extraShaderArguments)
                        {
                            shaderArguments[name] = value;
                        }
                    }

                    if (Skinning != MeshSkinning.None)
                    {
                        shaderArguments.Add("D_SKINNING", (byte)Skinning);
                    }

                    if (FlexStateManager != null)
                    {
                        shaderArguments.Add(Shader.MorphCombo, 1);
                    }

                    if (Mesh.IsCompressedNormalTangent(objectDrawCall))
                    {
                        var compressedVersion = (byte)1;
                        var vertexBuffers = objectDrawCall.GetArray("m_vertexBuffers");

                        foreach (var vertexBufferObject in vertexBuffers)
                        {
                            var vertexBufferId = vertexBufferObject.GetInt32Property("m_hBuffer");
                            var vertexBuffer = vbib.VertexBuffers[vertexBufferId];

                            var vertexNormal = vertexBuffer.InputLayoutFields.FirstOrDefault(static i => i.SemanticName == "NORMAL");

                            if (vertexNormal.Format != DXGI_FORMAT.UNKNOWN)
                            {
                                compressedVersion = vertexNormal.Format switch
                                {
                                    DXGI_FORMAT.R32_UINT => 2, // Added in CS2 on 2023-08-03
                                    _ => 1,
                                };

                                break;
                            }
                        }

                        shaderArguments.Add("D_COMPRESSED_NORMALS_AND_TANGENTS", compressedVersion);
                    }

                    var material = renderContext.MaterialLoader.GetMaterial(materialName, shaderArguments);

                    var drawCall = CreateDrawCall(objectDrawCall, index, material, vbib, gpuVbib);
                    if (i < objectDrawBounds.Count)
                    {
                        drawCall.DrawBounds = new AABB(
                            objectDrawBounds[i].GetSubCollection("m_vMinBounds").ToVector3(),
                            objectDrawBounds[i].GetSubCollection("m_vMaxBounds").ToVector3()
                        );
                    }

                    AddDrawCall(drawCall, isAggregate);

                    // gl_VertexID includes the base vertex of the draw
                    drawCall.VertexIdOffset = vertexOffset - drawCall.BaseVertex;
                    vertexOffset += objectDrawCall.GetInt32Property("m_nVertexCount");

                    i++;
                }

                var meshlets = sceneObject.GetArray("m_meshlets");
                if (meshlets != null)
                {
                    Meshlets.EnsureCapacity(Meshlets.Count + meshlets.Count);

                    foreach (var meshletData in meshlets)
                    {
                        Meshlets.Add(new Meshlet(meshletData));
                    }
                }
            }
        }

        private void AddDrawCall(DrawCall drawCall, bool isAggregate)
        {
            if (isAggregate)
            {
                DrawCallsOpaque.Add(drawCall);
                return;
            }

            if (drawCall.Material.IsOverlay)
            {
                DrawCallsOverlay.Add(drawCall);
            }
            else if (drawCall.Material.IsTranslucent)
            {
                DrawCallsBlended.Add(drawCall);
            }
            else
            {
                DrawCallsOpaque.Add(drawCall);
            }
        }

        private DrawCall CreateDrawCall(KVObject objectDrawCall, int drawCallIndex, RenderMaterial material, VBIB vbib, GPUMeshBuffers gpuVbib)
        {
            var vertexBuffers = objectDrawCall.GetArray("m_vertexBuffers");

            material.MarkTexturesDrawnByMesh();

            var drawCall = new DrawCall
            {
                Material = material,
                MeshBuffers = renderContext.MeshBufferCache,
                MeshName = Name,
                VertexBuffers = new VertexDrawBuffer[vertexBuffers.Count],
                Index = drawCallIndex,
                UvDensity = objectDrawCall.GetFloatProperty("m_flUvDensity"),
            };

            var primitiveType = objectDrawCall.GetEnumValue<RenderPrimitiveType>("m_nPrimitiveType");

            drawCall.PrimitiveType = primitiveType switch
            {
                RenderPrimitiveType.RENDER_PRIM_TRIANGLES => PrimitiveType.Triangles,
                _ => throw new NotImplementedException($"Unknown PrimitiveType in drawCall! {primitiveType}"),
            };

            // Index buffer
            {
                var indexBufferObject = objectDrawCall.GetSubCollection("m_indexBuffer");
                var bufferIndex = indexBufferObject.GetUInt32Property("m_hBuffer");
                var indexBindOffset = indexBufferObject.GetUInt32Property("m_nBindOffsetBytes");
                Debug.Assert(indexBindOffset == 0, "Non-zero index buffer bind offset is not currently applied at draw time");

                var indexBuffer = new IndexDrawBuffer
                {
                    Handle = gpuVbib.IndexBuffers[(int)bufferIndex],
                    Offset = indexBindOffset
                };
                drawCall.IndexBuffer = indexBuffer;

                var indexBufferVbib = vbib.IndexBuffers[(int)bufferIndex];
                var indexElementSize = indexBufferVbib.ElementSizeInBytes;
                var startIndex = objectDrawCall.GetUInt32Property("m_nStartIndex");
                var indexCount = objectDrawCall.GetInt32Property("m_nIndexCount");

                if (indexCount < 0 || startIndex + indexCount > indexBufferVbib.ElementCount)
                {
                    throw new InvalidDataException($"Draw call index range {startIndex}+{indexCount} exceeds the index buffer of {indexBufferVbib.ElementCount} elements");
                }

                drawCall.StartIndex = (nint)((long)startIndex * indexElementSize);
                drawCall.IndexCount = indexCount;

                drawCall.IndexType = indexElementSize switch
                {
                    2 => DrawElementsType.UnsignedShort,
                    4 => DrawElementsType.UnsignedInt,
                    _ => throw new UnexpectedMagicException("Unsupported index type", indexElementSize, nameof(indexElementSize)),
                };
            }

            // Vertex buffer
            {
                var bindingIndex = 0;

                foreach (var vertexBufferObject in vertexBuffers)
                {
                    var bufferIndex = vertexBufferObject.GetUInt32Property("m_hBuffer");
                    var vertexBufferVbib = vbib.VertexBuffers[(int)bufferIndex];
                    var inputLayoutFields = vertexBufferVbib.InputLayoutFields;

                    if (Skinning == MeshSkinning.EightBones)
                    {
                        var newInputLayout = new List<VBIB.RenderInputLayoutField>(inputLayoutFields.Length + 2);
                        foreach (var inputField in inputLayoutFields)
                        {
                            if (inputField.SemanticName is "BLENDINDICES" or "BLENDWEIGHT")
                            {
                                var (newFormat, formatSize) = inputField.Format switch
                                {
                                    // Blendindices
                                    DXGI_FORMAT.R32G32B32A32_SINT => (DXGI_FORMAT.R16G16B16A16_UINT, 8u),
                                    DXGI_FORMAT.R16G16B16A16_UINT => (DXGI_FORMAT.R8G8B8A8_UINT, 4u),

                                    // Blendweight
                                    DXGI_FORMAT.R16G16B16A16_UNORM => (DXGI_FORMAT.R8G8B8A8_UNORM, 4u),

                                    _ => (DXGI_FORMAT.UNKNOWN, 0u),
                                };

                                if (newFormat != DXGI_FORMAT.UNKNOWN)
                                {
                                    newInputLayout.Add(inputField with
                                    {
                                        Format = newFormat,
                                    });

                                    newInputLayout.Add(inputField with
                                    {
                                        SemanticIndex = 2,
                                        Format = newFormat,
                                        Offset = inputField.Offset + formatSize,
                                    });

                                    continue;
                                }
                            }

                            newInputLayout.Add(inputField);
                        }

                        inputLayoutFields = [.. newInputLayout];
                    }

                    var vertexBindOffset = vertexBufferObject.GetUInt32Property("m_nBindOffsetBytes");
                    Debug.Assert(vertexBindOffset == 0, "Non-zero vertex buffer bind offset is not currently applied at draw time");

                    var vertexBuffer = new VertexDrawBuffer
                    {
                        Handle = gpuVbib.VertexBuffers[(int)bufferIndex],
                        BufferIndex = (int)bufferIndex,
                        Offset = vertexBindOffset,
                        ElementSizeInBytes = vertexBufferVbib.ElementSizeInBytes,
                        InputLayoutFields = inputLayoutFields,
                    };

                    drawCall.VertexBuffers[bindingIndex++] = vertexBuffer;
                }

                var baseVertex = objectDrawCall.GetInt32Property("m_nBaseVertex");
                var vertexCount = objectDrawCall.GetUInt32Property("m_nVertexCount");

                foreach (var vertexBuffer in drawCall.VertexBuffers)
                {
                    var elementCount = vbib.VertexBuffers[vertexBuffer.BufferIndex].ElementCount;

                    if (baseVertex < 0 || baseVertex + vertexCount > elementCount)
                    {
                        throw new InvalidDataException($"Draw call vertex range {baseVertex}+{vertexCount} exceeds the vertex buffer of {elementCount} elements");
                    }
                }

                drawCall.BaseVertex = baseVertex;
                drawCall.VertexCount = vertexCount;
            }

            var tintAlpha = Vector4.One;

            if (objectDrawCall.ContainsKey("m_vTintColor"))
            {
                var tintColor = objectDrawCall.GetSubCollection("m_vTintColor").ToVector3();
                tintColor = ColorSpace.SrgbLinearToGamma(tintColor);
                tintAlpha = new Vector4(tintColor, 1.0f);
            }

            if (objectDrawCall.ContainsKey("m_flAlpha"))
            {
                tintAlpha.W = objectDrawCall.GetFloatProperty("m_flAlpha");
            }

            drawCall.TintColor = tintAlpha;

            if (objectDrawCall.ContainsKey("m_nMeshID"))
            {
                drawCall.MeshId = objectDrawCall.GetInt32Property("m_nMeshID");
            }

            if (objectDrawCall.ContainsKey("m_nFirstMeshlet"))
            {
                drawCall.FirstMeshlet = objectDrawCall.GetInt32Property("m_nFirstMeshlet");
                drawCall.NumMeshlets = objectDrawCall.GetInt32Property("m_nNumMeshlets");
            }

            if (drawCall.Material.Shader.IsLoaded)
            {
                drawCall.UpdateVertexArrayObject();
            }

            return drawCall;
        }

        private RenderableMesh(string name, AABB bounds, RendererContext renderContext)
        {
            Name = name;
            BoundingBox = bounds;
            this.renderContext = renderContext;
        }

        /// <summary>Creates a renderable mesh from raw vertex and index buffers with a single material.</summary>
        /// <param name="name">Name for the mesh and GPU buffer labels.</param>
        /// <param name="material">Material to assign to the single draw call.</param>
        /// <param name="vertexIndexBuffers">Vertex and index buffer data to upload.</param>
        /// <param name="bounds">Bounding box of the mesh.</param>
        /// <param name="renderContext">Renderer context for uploading buffers.</param>
        /// <returns>A new <see cref="RenderableMesh"/> with one opaque draw call.</returns>
        public static RenderableMesh CreateMesh(string name, RenderMaterial material, VBIB vertexIndexBuffers, AABB bounds, RendererContext renderContext)
        {
            var mesh = new RenderableMesh(name, bounds, renderContext);
            var gpuVbib = renderContext.MeshBufferCache.CreateVertexIndexBuffers(name, vertexIndexBuffers);

            var vb = vertexIndexBuffers.VertexBuffers[0];
            var ib = vertexIndexBuffers.IndexBuffers[0];

            var drawCall = new DrawCall
            {
                Material = material,
                MeshBuffers = renderContext.MeshBufferCache,
                MeshName = name,
                PrimitiveType = PrimitiveType.Triangles,
                VertexCount = vb.ElementCount,
                StartIndex = 0,
                IndexCount = (int)ib.ElementCount,
                IndexType = DrawElementsType.UnsignedInt,

                VertexBuffers =
                [
                    new VertexDrawBuffer()
                    {
                        Handle = gpuVbib.VertexBuffers[0],
                        ElementSizeInBytes = vb.ElementSizeInBytes,
                        InputLayoutFields = vb.InputLayoutFields,
                    }
                ],

                IndexBuffer = new IndexDrawBuffer()
                {
                    Handle = gpuVbib.IndexBuffers[0],
                }
            };

            mesh.DrawCallsOpaque.Add(drawCall);
            return mesh;
        }

        /// <summary>
        /// Creates a renderable mesh with a single material over vertex and index buffers the caller owns and
        /// may rewrite every frame. The draw call starts empty; the caller sets its <see cref="DrawCall.IndexCount"/>
        /// to the indices it uploads, which are 32 bit.
        /// </summary>
        /// <param name="name">Name for the mesh.</param>
        /// <param name="material">Material to assign to the single draw call.</param>
        /// <param name="vertexBuffer">The vertex buffer and its layout.</param>
        /// <param name="indexBuffer">OpenGL handle of the index buffer.</param>
        /// <param name="renderContext">Renderer context the buffers belong to.</param>
        /// <returns>A new <see cref="RenderableMesh"/> with one draw call, translucent when the material is.</returns>
        public static RenderableMesh CreateMesh(string name, RenderMaterial material, VertexDrawBuffer vertexBuffer, int indexBuffer, RendererContext renderContext)
        {
            var mesh = new RenderableMesh(name, new AABB(), renderContext);

            var drawCall = new DrawCall
            {
                Material = material,
                MeshBuffers = renderContext.MeshBufferCache,
                MeshName = name,
                PrimitiveType = PrimitiveType.Triangles,
                IndexType = DrawElementsType.UnsignedInt,
                VertexBuffers = [vertexBuffer],
                IndexBuffer = new IndexDrawBuffer()
                {
                    Handle = indexBuffer,
                },
            };

            mesh.AddDrawCall(drawCall, isAggregate: false);
            return mesh;
        }
    }

    /// <summary>
    /// Base class for scene nodes that contain a collection of renderable meshes.
    /// </summary>
    public abstract class MeshCollectionNode : SceneNode
    {
        /// <inheritdoc/>
        protected MeshCollectionNode(Scene scene) : base(scene)
        {
        }

        /// <summary>Gets the list of renderable meshes owned by this node.</summary>
        public List<RenderableMesh> RenderableMeshes { get; protected init; } = [];

        internal virtual List<RenderableMesh> AllRenderableMeshes => RenderableMeshes;

        /// <summary>Gets or sets whether a mesh changed its skinning since the scene last wrote the draw entries.</summary>
        internal bool DrawEntriesStale { get; set; } = true;

        /// <summary>Gets or sets the tint and alpha the scene last wrote into the draw entries.</summary>
        internal Vector4 WrittenDrawTint { get; set; }

        /// <summary>Gets or sets whether a mesh has a morph composite, whose atlas rect can move any frame.</summary>
        internal bool HasMorphComposite { get; set; }
    }
}
