using OpenTK.Graphics.OpenGL;
using ValveResourceFormat.Renderer.Buffers;
using ValveResourceFormat.Renderer.Materials;
using ValveResourceFormat.ResourceTypes;

namespace ValveResourceFormat.Renderer.SceneEnvironment
{
    /// <summary>
    /// The seasonal snow of Deadlock, which covers every opaque surface while <c>citadel_seasonal_snow</c> is on, and the
    /// flakes falling around the camera. Their looks come from <c>materials/dev/citadel_snow.vmat</c> and
    /// <c>materials/dev/citadel_snowfall.vmat</c>, and an occlusion map of the scene seen from above keeps both out from
    /// under cover.
    /// </summary>
    public sealed class SeasonalSnow
    {
        /// <summary>The material of the snow.</summary>
        public const string MaterialName = "materials/dev/citadel_snow.vmat";

        private const string SnowfallMaterialName = "materials/dev/citadel_snowfall.vmat";
        private const int OcclusionMapSize = 2048;

        // World units of the occlusion depth bias, of the spacing between occlusion taps and of the normal offset
        private const float OcclusionDepthBias = 8f;
        private const float OcclusionTapSpacing = 24f;
        private const float OcclusionNormalOffset = 16f;

        // Most flakes drawn in a frame
        private const int MaxSnowfallInstances = 0x100000;

        // Material textures by the layer citadel_snow.slang reads them from
        private static readonly string[] DetailLayers = ["g_tNormalRoughness", "g_tOverlayColor", "g_tOverlayNormalRoughness"];
        private static readonly string[] BaseLayers = ["g_tColor", "g_tModulation", "g_tModulationNormal", "g_tSlushColor", "g_tSlushHeight", "g_tSlushNormalRoughness"];

        private SeasonalSnowConstants constants;

        private readonly RenderTexture detailTextures;
        private readonly RenderTexture baseTextures;
        private readonly RenderMaterial? snowfallMaterial;
        private readonly StorageBuffer? snowfallColumns;
        private readonly int[] snowfallColumnData = [];
        private readonly int snowfallColumnRadius;
        private readonly float snowfallCellSize;
        private readonly float snowfallFlakeSpacing;
        private readonly float snowfallFarClip;

        /// <summary>Gets the depth of the scene seen from straight above, for the occlusion map.</summary>
        public Framebuffer OcclusionBuffer { get; }

        /// <summary>Gets the transform from world space into the clip space of the occlusion map.</summary>
        public Matrix4x4 WorldToOcclusionClip { get; private set; }

        /// <summary>Gets the textures of the snow material, at their reserved slots.</summary>
        public List<(ReservedTextureSlots Slot, string Name, RenderTexture Texture)> Textures { get; } = [];

        private SeasonalSnow(Material material, Resource? snowfallResource, Scene scene)
        {
            var materialLoader = scene.RendererContext.MaterialLoader;
            constants = CreateConstants(material);

            detailTextures = PackTextures(material, DetailLayers, "SnowDetail", scene.RendererContext);
            baseTextures = PackTextures(material, BaseLayers, "SnowBase", scene.RendererContext);
            Textures.Add((ReservedTextureSlots.SnowDetail, "g_tSnowDetail", detailTextures));
            Textures.Add((ReservedTextureSlots.SnowBase, "g_tSnowBase", baseTextures));

            OcclusionBuffer = Framebuffer.Prepare(nameof(OcclusionBuffer), OcclusionMapSize, OcclusionMapSize, 0, null, ImageFormat.D16);
            OcclusionBuffer.Initialize();
            OcclusionBuffer.ClearMask = ClearBufferMask.DepthBufferBit;
            OcclusionBuffer.SetShadowDepthSamplerState();

            Textures.Add((ReservedTextureSlots.SnowOcclusionDepth, "g_tSnowOcclusionDepth", OcclusionBuffer.Depth!));

            if (snowfallResource == null)
            {
                return;
            }

            snowfallMaterial = materialLoader.LoadMaterial(snowfallResource, scene.LightingInfo.CreateShaderArguments());
            snowfallCellSize = Math.Clamp(snowfallMaterial.FloatParams.GetValueOrDefault("g_flCellSize", 32f), 4f, 512f);
            snowfallFlakeSpacing = Math.Clamp(snowfallMaterial.FloatParams.GetValueOrDefault("g_flFlakeSpacing", 64f), 4f, 1024f);
            snowfallFarClip = Math.Clamp(snowfallMaterial.FloatParams.GetValueOrDefault("g_flFarClip", 1200f), 64f, 8192f);

            // Columns of cells within the far clip of the camera, plus one on each side
            snowfallColumnRadius = (int)MathF.Floor(snowfallFarClip / snowfallCellSize) + 2;
            var columnsAcross = 2 * snowfallColumnRadius + 1;

            snowfallColumnData = new int[columnsAcross * columnsAcross * 4];
            snowfallColumns = StorageBuffer.Allocate<int>(ReservedBufferSlots.BufferSlot6, "SnowfallColumns", snowfallColumnData.Length, BufferUsage.Dynamic);
        }

        // Packs textures of the material into the layers of one array, stretched to the size of the largest
        private static RenderTexture PackTextures(Material material, string[] layers, string label, RendererContext rendererContext)
        {
            var sources = new RenderTexture?[layers.Length];
            var (width, height, mipCount) = (1, 1, 1);

            for (var layer = 0; layer < layers.Length; layer++)
            {
                if (material.TextureParams.TryGetValue(layers[layer], out var path)
                    && rendererContext.FileLoader.LoadFileCompiled(path) is { } resource)
                {
                    var source = rendererContext.MaterialLoader.LoadTexture(resource);
                    sources[layer] = source;
                    width = Math.Max(width, source.Width);
                    height = Math.Max(height, source.Height);
                    mipCount = Math.Max(mipCount, source.NumMipLevels);
                }
            }

            var array = RenderTexture.Create3D(TextureTarget.Texture2DArray, width, height, layers.Length, ImageFormat.RGBA8888, mipCount, label);
            array.SetWrapMode(RsTextureAddressMode.Wrap);
            array.SetFiltering(TextureMinFilter.LinearMipmapLinear, TextureMagFilter.Linear);

            if (MaterialLoader.MaxTextureMaxAnisotropy >= 4)
            {
                array.SetMaxAnisotropy(MaterialLoader.MaxTextureMaxAnisotropy);
            }

            var shader = rendererContext.ShaderLoader.LoadShader("pack_texture_layer");
            shader.Use();

            for (var layer = 0; layer < layers.Length; layer++)
            {
                if (sources[layer] is not { } source)
                {
                    continue;
                }

                shader.SetTexture("g_tSource", source);

                for (var level = 0; level < mipCount; level++)
                {
                    shader.SetUniform("g_flSourceLevel", level - MathF.Log2((float)width / source.Width));
                    GL.BindImageTexture(0, array.Handle, level, false, layer, TextureAccess.WriteOnly, SizedInternalFormat.Rgba8);
                    GL.DispatchCompute(MathUtils.DivideRoundUp(MathUtils.MipLevelSize(width, level), 8), MathUtils.DivideRoundUp(MathUtils.MipLevelSize(height, level), 8), 1);
                }

                source.Delete();
            }

            GL.MemoryBarrier(MemoryBarrierFlags.TextureFetchBarrierBit);

            return array;
        }

        /// <summary>Loads the snow of the game, or returns <see langword="null"/> when the game has none.</summary>
        /// <param name="scene">The scene the snow falls in, whose lighting lights the flakes.</param>
        public static SeasonalSnow? Load(Scene scene)
        {
            var fileLoader = scene.RendererContext.FileLoader;

            if (fileLoader.LoadFileCompiled(MaterialName)?.DataBlock is not Material material)
            {
                return null;
            }

            using var snowfallResource = fileLoader.LoadFileCompiled(SnowfallMaterialName);

            return new SeasonalSnow(material, snowfallResource, scene);
        }

        /// <summary>Fits the occlusion map over the scene, seen from straight above.</summary>
        /// <param name="bounds">The bounds of the geometry that covers the snow.</param>
        public void FitOcclusion(in AABB bounds)
        {
            var extent = MathF.Max(bounds.Size.X, bounds.Size.Y);
            var center = bounds.Center;
            var eye = new Vector3(center.X, center.Y, bounds.Max.Z + 1f);
            var depthRange = bounds.Size.Z + 1f;

            var view = Matrix4x4.CreateLookAt(eye, eye - Vector3.UnitZ, Vector3.UnitY);
            var projection = Matrix4x4.CreateOrthographicOffCenter(-extent / 2f, extent / 2f, -extent / 2f, extent / 2f, depthRange, 0f);

            WorldToOcclusionClip = view * projection;

            constants.WorldToSnowOcclusion = ShadowMapper.CreateShadowLookupMatrix(WorldToOcclusionClip, new Vector4(0.5f));
            constants.OcclusionParams = new Vector4(OcclusionDepthBias / bounds.Size.Z, OcclusionTapSpacing / extent, OcclusionNormalOffset, 0f);
        }

        /// <summary>Draws the flakes falling around the camera, with the view of the camera bound.</summary>
        /// <param name="camera">The camera the flakes fall around.</param>
        /// <param name="emptyVertexArray">A vertex array without attributes, as the quads are built from the vertex index.</param>
        public void RenderSnowfall(Camera camera, int emptyVertexArray)
        {
            if (snowfallMaterial == null || snowfallColumns == null)
            {
                return;
            }

            var (columnCount, instanceCount) = CollectSnowfallColumns(camera);

            if (instanceCount == 0)
            {
                return;
            }

            using var _ = new GLDebugGroup("Snowfall");

            snowfallColumns.Update<int>(snowfallColumnData.AsSpan(0, columnCount * 4), 0);
            snowfallColumns.BindBufferBase();

            snowfallMaterial.Shader.Use();
            snowfallMaterial.Render();
            snowfallMaterial.SetUniform("g_nSnowfallColumnCount", columnCount);

            using var cull = GraphicsContext.RenderState.Scope(cullMode: RsCullMode.None);

            GL.BindVertexArray(emptyVertexArray);
            GL.DrawArraysInstanced(PrimitiveType.TriangleStrip, 0, 4, instanceCount);

            snowfallMaterial.PostRender();
        }

        /// <summary>Deletes the GPU resources of the snow.</summary>
        public void Delete()
        {
            OcclusionBuffer.Delete();
            detailTextures.Delete();
            baseTextures.Delete();
            snowfallColumns?.Delete();
        }

        // The cells around the camera whose column of flakes the view sees, each with the instances that cover its visible heights
        private (int ColumnCount, int InstanceCount) CollectSnowfallColumns(Camera camera)
        {
            // Side planes of the view through the camera, inside where positive
            var viewProjection = camera.ViewProjectionMatrix;
            var clipX = new Vector3(viewProjection.M11, viewProjection.M21, viewProjection.M31);
            var clipY = new Vector3(viewProjection.M12, viewProjection.M22, viewProjection.M32);
            var clipW = new Vector3(viewProjection.M14, viewProjection.M24, viewProjection.M34);
            ReadOnlySpan<Vector3> planes = [clipW + clipX, clipW - clipX, clipW + clipY, clipW - clipY];

            var cellMargin = 1.5f * snowfallCellSize;
            var columnCount = 0;
            var instanceCount = 0;

            for (var y = -snowfallColumnRadius; y <= snowfallColumnRadius; y++)
            {
                for (var x = -snowfallColumnRadius; x <= snowfallColumnRadius; x++)
                {
                    var center = new Vector2(x + 0.5f, y + 0.5f) * snowfallCellSize;
                    var nearest = Vector2.Max(Vector2.Abs(center) - new Vector2(cellMargin), Vector2.Zero);
                    var farSquared = snowfallFarClip * snowfallFarClip - nearest.LengthSquared();

                    if (farSquared <= 0f)
                    {
                        continue;
                    }

                    var heightMax = MathF.Sqrt(farSquared);
                    var heightMin = -heightMax;
                    var visible = true;

                    foreach (var plane in planes)
                    {
                        var distance = plane.X * center.X + plane.Y * center.Y + (MathF.Abs(plane.X) + MathF.Abs(plane.Y)) * cellMargin;

                        if (plane.Z > 0f)
                        {
                            heightMin = MathF.Max(heightMin, -distance / plane.Z);
                        }
                        else if (plane.Z < 0f)
                        {
                            heightMax = MathF.Min(heightMax, -distance / plane.Z);
                        }
                        else if (distance < 0f)
                        {
                            visible = false;
                        }
                    }

                    if (!visible || heightMax < heightMin)
                    {
                        continue;
                    }

                    var flakes = (int)MathF.Ceiling((heightMax - heightMin) / snowfallFlakeSpacing) + 1;

                    if (instanceCount + flakes > MaxSnowfallInstances)
                    {
                        return (columnCount, instanceCount);
                    }

                    var column = snowfallColumnData.AsSpan(columnCount * 4, 4);
                    column[0] = instanceCount;
                    column[2] = x;
                    column[3] = y;

                    columnCount++;
                    instanceCount += flakes;
                }
            }

            return (columnCount, instanceCount);
        }

        /// <summary>Returns the constants the shaders read, with the snow drawn or not.</summary>
        /// <param name="enabled">Whether the snow is drawn.</param>
        public SeasonalSnowConstants GetConstants(bool enabled)
        {
            constants.OcclusionParams.W = enabled ? 1f : 0f;
            return constants;
        }

        private static SeasonalSnowConstants CreateConstants(Material material)
        {
            float Float(string name, float defaultValue) => material.FloatParams.GetValueOrDefault(name, defaultValue);
            Vector4 Vector(string name, Vector4 defaultValue) => material.VectorParams.GetValueOrDefault(name, defaultValue);
            bool Feature(string name) => material.IntParams.GetValueOrDefault(name) != 0;
            static float Cos(float degrees) => MathF.Cos(float.DegreesToRadians(degrees));
            static float Sin(float degrees) => MathF.Sin(float.DegreesToRadians(degrees));

            var slope = Float("g_flSlope", 50f);
            var wallAngle = Float("g_flWallAngle", 2f);
            var wallSlope = Float("g_flWallSlope", 85f);
            var modulationBrightnessContrast = Vector("g_vModulationBrightnessContrast", new Vector4(0f, 1f, 0f, 0f));
            var slushBorderWidth = Vector("g_vSlushBorderWidth", new Vector4(0.25f, 0.1f, 0f, 0f));
            var slushBorderSoftness = Vector("g_vSlushBorderSoftness", new Vector4(0.5f, 0.5f, 0f, 0f));
            var overlayRotation = Float("g_flOverlayRotation", 0f);
            var glintColor = Vector("g_vGlintColor", Vector4.One);
            var glintLightAngles = Vector("g_vGlintLightAngles", new Vector4(45f, 45f, 0f, 0f));
            var glintConeAngle = Float("g_flGlintConeAngle", 2f);
            var glintFlakeRoughness = Float("g_flGlintFlakeRoughness", 0.6f);
            var normalConeAngle = Float("g_flNormalConeAngle", 30f);

            return new SeasonalSnowConstants
            {
                Coverage = new Vector4(Float("g_flMaxHeight", 1000f), Cos(MathF.Min(slope + 10f, 90f)), Float("g_flNormalDetailBoost", 4f), Float("g_flMaxSnowDepth", 4f)),
                SlopeCos = new Vector4(
                    Cos(slope), MathF.Max(Cos(0.6f * slope), Cos(slope) + 0.0001f),
                    Cos(wallSlope), MathF.Max(Cos(wallSlope * 2f / 3f), Cos(wallSlope) + 0.0001f)),
                WallSin = new Vector4(Sin(0.5f * wallAngle), MathF.Max(Sin(wallAngle), Sin(0.5f * wallAngle) + 0.0001f),
                    MathF.Min(Cos(normalConeAngle), Cos(0.75f * normalConeAngle) - 0.0001f), Cos(0.75f * normalConeAngle)),
                Modulation = new Vector4(1f / Float("g_flModulationScale", 512f), Float("g_flModulationNormalStrength", 1f),
                    Float("g_flModulationNormalFalloffStart", 0.75f), Float("g_flEdgeNormalStrength", 2f)),
                Texturing = new Vector4(modulationBrightnessContrast.X, modulationBrightnessContrast.Y,
                    1f / Float("g_flTextureSize", 256f), 1f / Float("g_flSlushTextureSize", 128f)),
                Slush = new Vector4(Float("g_flSlushDepth", 4f), Float("g_flSlushRevealSoftness", 0.125f), slushBorderWidth.X, slushBorderWidth.Y),
                SlushBorderSoftness = new Vector4(slushBorderSoftness.X, slushBorderSoftness.Y, 0f, 0f),
                Overlay = Feature("F_OVERLAY")
                    ? new Vector4(Float("g_flOverlayColorStrength", 1f), Float("g_flOverlayNormalStrength", 1f),
                        Float("g_flOverlayRoughnessStrength", 0f), 1f / Float("g_flOverlayTextureSize", 512f))
                    : Vector4.Zero,
                OverlayRotation = new Vector4(Cos(overlayRotation), Sin(overlayRotation), 0f, 0f),
                GlintColor = new Vector4(glintColor.X, glintColor.Y, glintColor.Z, Feature("F_GLINTS") ? Float("g_flGlintIntensity", 4f) : 0f),
                Glint = new Vector4(Float("g_flGlintRadiusPixels", 3f), Float("g_flGlintDensity", 1f),
                    MathF.Pow(glintFlakeRoughness, 4f), MathF.Sqrt(MathF.Tan(float.DegreesToRadians(0.5f * glintConeAngle)))),
                GlintToLight = new Vector4(
                    Cos(glintLightAngles.X) * Cos(glintLightAngles.Y),
                    Cos(glintLightAngles.X) * Sin(glintLightAngles.Y),
                    Sin(glintLightAngles.X), 0f),
                GlintConeCos = new Vector4(Cos(1.5f * glintConeAngle), Cos(0.5f * glintConeAngle), 0f, 0f),
            };
        }
    }
}
