using System.IO;
using System.IO.Hashing;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using SharpGLTF.Memory;
using SharpGLTF.Schema2;
using SkiaSharp;
using ValveResourceFormat.CompiledShader;
using VMaterial = ValveResourceFormat.ResourceTypes.Material;

namespace ValveResourceFormat.IO;

public partial class GltfModelExporter
{
    private record struct RemapInstruction(string ChannelName, ChannelMapping ValveChannel, ChannelMapping GltfChannel)
    {
        public static RemapInstruction Default = new(string.Empty, ChannelMapping.RGBA, ChannelMapping.RGBA);
        public static RemapInstruction NormalWithoutAlpha = new("Normal", ChannelMapping.RGB, ChannelMapping.RGB);
        public static RemapInstruction AnisotropicRoughness = new("MetallicRoughness", ChannelMapping.RG, ChannelMapping.G);
    }

    /// <summary>
    /// Maps glTF texture types to their channel configurations and Valve texture names.
    /// </summary>
    public static readonly Dictionary<string, (ChannelMapping Channel, string Name)[]> GltfTextureMappings = new()
    {
        ["BaseColor"] = [(ChannelMapping.RGB, "TextureColor"), (ChannelMapping.A, "TextureTranslucency")],
        ["Normal"] = [(ChannelMapping.RGB, "TextureNormal")],
        ["MetallicRoughness"] = [
            (ChannelMapping.G, "TextureRoughness"),
            (ChannelMapping.B, "TextureMetalness")
        ],
        ["SpecularFactor"] = [(ChannelMapping.A, "TextureSpecularMask")],
        ["Occlusion"] = [(ChannelMapping.R, "TextureAmbientOcclusion")],
        ["Emissive"] = [(ChannelMapping.RGB, "TextureSelfIllumMask")],
    };

    /// <summary>
    /// Gets all supported glTF texture channels from the mappings.
    /// </summary>
    public static readonly (ChannelMapping Channel, string Name)[] SupportedGltfChannels = [.. GltfTextureMappings.Values.SelectMany(x => x)];
    internal static readonly MaterialExtract.LayeredTextureNameComparer BlendNameComparer = new([.. SupportedGltfChannels.Select(x => x.Name)]);
    internal static readonly MaterialExtract.ChannelMappingComparer BlendInputComparer = new(BlendNameComparer);

    // In SatelliteImages mode, SharpGLTF will still load and validate images.
    // To save memory, we initiate MemoryImage with a dummy image instead.
    private static readonly byte[] DummyPng = [137, 80, 78, 71, 0, 0, 0, 0, 0, 0, 0, 0];

    // Shared by all exporters, and leaves threads of the thread pool free for other work of the process
    private static readonly SemaphoreSlim TextureSlots = new(Math.Max(1, Environment.ProcessorCount / 2));

    private int TexturesExportedSoFar;
    private TextureSampler? TextureSampler;
    private readonly Lock TextureReadLock = new();
    private readonly List<Task> TextureExportingTasks = [];
    private readonly Dictionary<string, Texture> ExportedTextures = [];

    private static void SetChannelColor(Material material, string channelName, Vector4 color)
    {
        var channel = material.FindChannel(channelName)!.Value;
        channel.Color = color;
    }

    private static void SetMetallicRoughness(Material material, Vector4 baseColor, float metallicFactor)
    {
        SetChannelColor(material, "BaseColor", baseColor);

        var channel = material.FindChannel("MetallicRoughness")!.Value;
        channel.SetFactor("MetallicFactor", metallicFactor);
        channel.SetFactor("RoughnessFactor", 1f);
    }

    private void GenerateGLTFMaterialFromRenderMaterial(Material material, VMaterial renderMaterial, ModelRoot model, Vector4 modelTintColor, bool baseColorOnly = false)
    {
        var blendState = shaderDataProvider.GetBlendState(renderMaterial);
        var isTranslucent = shaderDataProvider.GetIntAttributes(renderMaterial).GetValueOrDefault("translucent") == 1;

        material.Alpha = isTranslucent ? AlphaMode.BLEND
            : blendState.AlphaToCoverageEnable ? AlphaMode.MASK
            : AlphaMode.OPAQUE;

        if (material.Alpha == AlphaMode.MASK && (renderMaterial.FloatParams.TryGetValue("g_flAlphaTestReference", out var alphaTestReference)
            || renderMaterial.FloatParams.TryGetValue("g_flAlphaTestReference1", out alphaTestReference)))
        {
            material.AlphaCutoff = alphaTestReference;
        }

        if (renderMaterial.IntParams.TryGetValue("F_RENDER_BACKFACES", out var doubleSided)
            && doubleSided > 0)
        {
            material.DoubleSided = true;
        }

        var isUnlit = renderMaterial.IntParams.GetValueOrDefault("F_UNLIT") > 0;

        // assume non-metallic unless prompted
        float metalValue = 0;

        if (renderMaterial.FloatParams.TryGetValue("g_flMetalness", out var flMetalness))
        {
            metalValue = float.Clamp(flMetalness, 0, 1);
        }

        var baseColor = new Vector4(ColorSpace.SrgbGammaToLinear(modelTintColor.AsVector3()), modelTintColor.W);

        if (renderMaterial.FloatParams.TryGetValue("g_flModelTintAmount", out var flModelTintAmount))
        {
            baseColor = Vector4.Lerp(Vector4.One, baseColor, flModelTintAmount);
        }

        if (renderMaterial.VectorParams.TryGetValue("g_vColorTint", out var vColorTint))
        {
            baseColor *= new Vector4(ColorSpace.SrgbGammaToLinear(vColorTint.AsVector3()), 1f);
            baseColor.W = 1; //Tint only affects color
        }

        baseColor = Vector4.Clamp(baseColor, Vector4.Zero, Vector4.One);

        var emissiveColor = Vector3.One;

        if (renderMaterial.VectorParams.TryGetValue("g_vSelfIllumTint", out var vSelfIllumTint)
            || renderMaterial.VectorParams.TryGetValue("g_vSelfIllumTint1", out vSelfIllumTint))
        {
            var selfIllumTintLinear = ColorSpace.SrgbGammaToLinear(vSelfIllumTint.AsVector3());
            emissiveColor = Vector3.Clamp(selfIllumTintLinear, Vector3.Zero, Vector3.One);
        }

        var selfIllumScale = renderMaterial.FloatParams.GetValueOrDefault("g_flSelfIllumScale", renderMaterial.FloatParams.GetValueOrDefault("g_flSelfIllumScale1", 1f));

        var gltfChannelsCache = new Dictionary<string, List<RemapInstruction>>();
        var texturesWithoutAlpha = new HashSet<string>();
        var needsSpecularMode = false;
        // Materials without self-illumination can still carry a default white mask
        var selfIllumEnabled = renderMaterial.IntParams.GetValueOrDefault("F_SELF_ILLUM") != 0 && selfIllumScale > 0;
        var hasAnisotropicRoughness = AdaptTextures && renderMaterial.IntParams.GetValueOrDefault("F_ANISOTROPIC_GLOSS") == 1
            && renderMaterial.TextureParams.ContainsKey("g_tAnisoGloss");

        foreach (var (textureKey, _) in renderMaterial.TextureParams)
        {
            List<(ChannelMapping Channel, string Name)> inputImages = [.. shaderDataProvider.GetInputsForTexture(textureKey, renderMaterial)];
            var remapInstructions = RemapValveChannelsToGltf(inputImages);

            if (hasAnisotropicRoughness)
            {
                remapInstructions.RemoveAll(static i => i.ChannelName == "MetallicRoughness" && i.GltfChannel == ChannelMapping.G);

                if (textureKey == "g_tAnisoGloss")
                {
                    remapInstructions.Add(RemapInstruction.AnisotropicRoughness);
                }
            }

            if (!inputImages.Any(static input => input.Channel.ValidChannels.Contains(ChannelMapping.Channel.A)))
            {
                texturesWithoutAlpha.Add(textureKey);
            }

            if (baseColorOnly)
            {
                remapInstructions.RemoveAll(static i => i.ChannelName != "BaseColor");
            }

            if (!isUnlit && remapInstructions.Any(static i => i.ChannelName == "SpecularFactor"))
            {
                needsSpecularMode = true;
            }

            // Without adapting, the whole texture is bound to its first channel, so its color is only
            // an emissive color when it holds nothing but the self-illum mask
            if (!AdaptTextures && remapInstructions.Count > 1)
            {
                remapInstructions.RemoveRange(1, remapInstructions.Count - 1);
            }

            var isSelfIllumMaskOnly = inputImages.Count == 1 && BlendNameComparer.Equals(inputImages[0].Name, "TextureSelfIllumMask");
            var keepsEmissive = selfIllumEnabled && (AdaptTextures || isSelfIllumMaskOnly);

            if (!keepsEmissive)
            {
                remapInstructions.RemoveAll(static i => i.ChannelName == "Emissive");
            }

            gltfChannelsCache[textureKey] = remapInstructions;
        }

        if (isUnlit)
        {
            material.InitializeUnlit();
        }
        else if (needsSpecularMode)
        {
            material.InitializePBRMetallicRoughness("Specular");
        }
        else
        {
            material.InitializePBRMetallicRoughness();
        }

        SetMetallicRoughness(material, baseColor, metalValue);

        var openBitmaps = new Dictionary<string, SKBitmap>();

        if (!AdaptTextures)
        {
            var textures = new Dictionary<string, string>(renderMaterial.TextureParams.Count);

            foreach (var (textureKey, texturePath) in renderMaterial.TextureParams)
            {
                var textureName = Path.GetFileName(texturePath);
                textures[textureKey] = textureName;

                var gltfChannels = gltfChannelsCache[textureKey];
                if (gltfChannels.Count == 0)
                {
                    continue;
                }

                if (!ExportedTextures.TryGetValue(textureName, out var texture))
                {
                    var newImage = CreateNewGLTFImage(model, textureName);
                    texture = model.UseTexture(newImage, TextureSampler);
                    texture.Name = newImage.Name;

                    ExportedTextures[textureName] = texture;

                    var isNormalWithoutAlpha = gltfChannels[0].ChannelName == "Normal" && texturesWithoutAlpha.Contains(textureKey);
                    var instruction = isNormalWithoutAlpha ? RemapInstruction.NormalWithoutAlpha : RemapInstruction.Default;
                    TextureExportingTasks.Add(ExportTextureAsync(() => AddTexture(newImage, texturePath, instruction)));
                }

                TieTextureToMaterial(texture, gltfChannels[0].ChannelName, false);
            }

            WriteMaterialExtras(material, renderMaterial, textures);
            return;
        }

        if (needsSpecularMode && renderMaterial.VectorParams.TryGetValue("g_vSpecularColor", out var vSpecularColor))
        {
            SetChannelColor(material, "SpecularColor", vSpecularColor); // This might need SrgbGammaToLinear
        }

        // Remap vtex texture parameters into instructions that can be exported
        var remapDict = new Dictionary<string, List<RemapInstruction>>();
        foreach (var (textureKey, texturePath) in renderMaterial.TextureParams)
        {
            var remapInstructions = gltfChannelsCache[textureKey];
            if (remapInstructions.Count == 0)
            {
                continue;
            }

            remapDict[texturePath] = remapInstructions;
#if DEBUG
            ProgressReporter?.Report($"Remapping {texturePath} {string.Join(", ", remapInstructions.Select(i => i.ValveChannel + "->" + i.GltfChannel))}");
#endif
        }

        // ORM is a texture that may be compiled from multiple inputs
        var ormTextureInstructions = new Dictionary<string, List<RemapInstruction>>();
        var ormRedChannelForOcclusion = false;

        // Find and split ORM textures into separate instructions
        // TODO: too many loops over instructions here
        // If this texture contains a MetallicRoughness parameter, also pack Occlusion into the ORM texture for optimization
        // MetallicRoughness will use BG channels, and Occlusion only uses R channel
        if (remapDict.Values.SelectMany(static i => i).Any(static i => i.ChannelName == "MetallicRoughness"))
        {
            ormRedChannelForOcclusion = true;
        }

        foreach (var (texturePath, instructions) in remapDict)
        {
            var ormInstructions = instructions
                .Where(static i => i.ChannelName is "Occlusion" or "MetallicRoughness")
                .ToList();

            if (ormInstructions.Count > 0)
            {
                ormTextureInstructions[texturePath] = ormInstructions;

                foreach (var instruction in ormInstructions)
                {
                    instructions.Remove(instruction);
                }
            }
        }

        // Actually go through the remapped textures and write them to disk
        foreach (var (texturePath, instructions) in remapDict)
        {
            // There should be only one
            var mainInstruction = instructions.FirstOrDefault();
            if (mainInstruction == default)
            {
                continue;
            }

            var textureName = Path.GetFileName(texturePath);

#if DEBUG
            if (instructions.Count != 1)
            {
                ProgressReporter?.Report($"Texture {textureName} has {instructions.Count} instructions");
            }
#endif

            if (!ExportedTextures.TryGetValue(textureName, out var texture))
            {
                var newImage = CreateNewGLTFImage(model, textureName);
                texture = model.UseTexture(newImage, TextureSampler);
                texture.Name = newImage.Name;

                ExportedTextures[textureName] = texture;

                TextureExportingTasks.Add(ExportTextureAsync(() => AddTexture(newImage, texturePath, mainInstruction)));
            }

            TieTextureToMaterial(texture, mainInstruction.ChannelName, ormRedChannelForOcclusion);
        }

        // Now create ORM if there is one
        if (ormTextureInstructions.Count > 0)
        {
            // Generate consistent file name for the ORM
            var ormTexturePaths = ormTextureInstructions.Keys.ToArray();
            Array.Sort(ormTexturePaths);
            var ormHash = XxHash32.HashToUInt32(MemoryMarshal.AsBytes(string.Join("|", ormTexturePaths).AsSpan()));
            var ormFileName = Path.GetFileNameWithoutExtension(ormTexturePaths[0]) + $"_orm_{ormHash}.png";

            if (!ExportedTextures.TryGetValue(ormFileName, out var texture))
            {
                var newImage = CreateNewGLTFImage(model, ormFileName);
                texture = model.UseTexture(newImage, TextureSampler);
                texture.Name = newImage.Name;

                ExportedTextures[ormFileName] = texture;

                TextureExportingTasks.Add(ExportTextureAsync(() => AddTextureORM(newImage)));
            }

            TieTextureToMaterial(texture, "MetallicRoughness", ormRedChannelForOcclusion);
        }

        WriteMaterialExtras(material, renderMaterial, renderMaterial.TextureParams);

        SKBitmap GetBitmap(string texturePath)
        {
            SKBitmap? bitmap;

            lock (openBitmaps)
            {
                if (openBitmaps.TryGetValue(texturePath, out bitmap))
                {
                    return bitmap;
                }
            }

            // Not being disposed because ORM may use same texture multiple times and there's issues with concurrency
            Resource? textureResource;

            // Our file loader is not specified to be safe for concurrency, even though it will work fine in most cases
            // because we use memory mapped files or read new files from disk. But some cases may read into memory stream,
            // and the tracking file loader has a hash set that is not concurrent.
            lock (TextureReadLock)
            {
                textureResource = FileLoader.LoadFileCompiled(texturePath);
            }

            if (textureResource == null)
            {
                bitmap = new SKBitmap(1, 1, ResourceTypes.Texture.DefaultBitmapColorType, SKAlphaType.Unpremul);

                lock (openBitmaps)
                {
                    openBitmaps[texturePath] = bitmap;
                }

                return bitmap;
            }

            lock (textureResource)
            {
                var textureBlock = (ResourceTypes.Texture)textureResource.DataBlock!;
                bitmap = textureBlock.GenerateBitmap(decodeFlags: TextureDecoders.TextureCodec.Auto | TextureDecoders.TextureCodec.ForceLDR);
            }

            bitmap.SetImmutable();

            lock (openBitmaps)
            {
                openBitmaps[texturePath] = bitmap;
            }

            return bitmap;
        }

        async Task AddTexture(Image image, string texturePath, RemapInstruction mainInstruction)
        {
            // Maybe GltfChannel should be preferred instead.
            var channel = mainInstruction.ValveChannel;

            if (mainInstruction.ValveChannel == ChannelMapping.RGBA && mainInstruction.GltfChannel == ChannelMapping.RGB
                && (mainInstruction.ChannelName != "BaseColor" || material.Alpha == AlphaMode.OPAQUE))
            {
                // Some apps such as Blender do not like the excess alpha channel.
                channel = ChannelMapping.RGB;
            }

            var bitmap = GetBitmap(texturePath);
            var pngBytes = TextureExtract.ToPngImageChannels(bitmap, channel);

            await LinkAndSaveImage(image, pngBytes).ConfigureAwait(false);
        }

        async Task AddTextureORM(Image image)
        {
            using var occlusionRoughnessMetal = new TextureExtract.TexturePacker { DefaultColor = new SKColor(255, 255, 0, 255) };

            // Collect channels for the ORM texture
            foreach (var (texturePath, instructions) in ormTextureInstructions)
            {
                var bitmap = GetBitmap(texturePath);
                using var pixels = bitmap.PeekPixels();

                foreach (var instruction in instructions)
                {
                    if (instruction == RemapInstruction.AnisotropicRoughness)
                    {
                        using var averageRoughness = AverageRedAndGreen(bitmap);
                        using var averagePixels = averageRoughness.PeekPixels();
                        occlusionRoughnessMetal.Collect(averagePixels, ChannelMapping.R, ChannelMapping.G, texturePath);
                        continue;
                    }

                    occlusionRoughnessMetal.Collect(pixels,
                        instruction.ValveChannel.Count == 1 ? instruction.ValveChannel : ChannelMapping.R,
                        instruction.GltfChannel.Count == 1 ? instruction.GltfChannel : ChannelMapping.R,
                        texturePath // Used for logging
                    );
                }
            }

            if (occlusionRoughnessMetal.Bitmap == null)
            {
                throw new InvalidOperationException("Failed to create ORM texture bitmap");
            }

            var pngBytes = TextureExtract.ToPngImage(occlusionRoughnessMetal.Bitmap);

            await LinkAndSaveImage(image, pngBytes).ConfigureAwait(false);
        }

        static SKBitmap AverageRedAndGreen(SKBitmap bitmap)
        {
            var average = new SKBitmap(bitmap.Info);
            using var pixels = bitmap.PeekPixels();
            using var averagePixels = average.PeekPixels();
            var source = pixels.GetPixelSpan<SKColor>();
            var destination = averagePixels.GetPixelSpan<SKColor>();

            for (var i = 0; i < source.Length; i++)
            {
                destination[i] = source[i].WithRed((byte)((source[i].Red + source[i].Green + 1) / 2));
            }

            return average;
        }

        void TieTextureToMaterial(Texture tex, string gltfPackedName, bool ormRedChannelForOcclusion)
        {
            var materialChannel = material.FindChannel(gltfPackedName);
            materialChannel?.SetTexture(0, tex);

            if (gltfPackedName == "MetallicRoughness")
            {
                materialChannel?.SetFactor("MetallicFactor", 1.0f); // Ignore g_flMetalness

                if (ormRedChannelForOcclusion)
                {
                    material.FindChannel("Occlusion")?.SetTexture(0, tex);
                }
            }
            else if (gltfPackedName == "Emissive")
            {
                // The default emissive factor is black, which would hide the texture
                SetChannelColor(material, "Emissive", new Vector4(emissiveColor, 1f));
            }
        }

        List<RemapInstruction> RemapValveChannelsToGltf(List<(ChannelMapping Channel, string Name)> renderTextureChannels)
        {
            var instructions = new List<RemapInstruction>();

            foreach (var (GltfType, GltfInputs) in GltfTextureMappings)
            {
                // Render texture channels match the glTF channels exactly.
                if (Enumerable.SequenceEqual(renderTextureChannels, GltfInputs, BlendInputComparer))
                {
                    instructions.Add(GltfType == "Normal" ? RemapInstruction.NormalWithoutAlpha : new RemapInstruction(GltfType, ChannelMapping.RGBA, ChannelMapping.RGBA));
                    break;
                }

                foreach (var gltfInput in GltfInputs)
                {
                    foreach (var renderInput in renderTextureChannels)
                    {
                        if (BlendNameComparer.Equals(renderInput.Name, gltfInput.Name))
                        {
                            instructions.Add(new RemapInstruction(GltfType, renderInput.Channel, gltfInput.Channel));
                            continue;
                        }
                    }
                }
            }

            foreach (var renderInput in renderTextureChannels)
            {
                // TextureMetalness alias
                if (BlendNameComparer.Equals(renderInput.Name, "TextureMetalnessMask"))
                {
                    instructions.Add(new RemapInstruction("MetallicRoughness", renderInput.Channel, ChannelMapping.B));
                }
            }

            return instructions;
        }

        static void WriteMaterialExtras(Material material, VMaterial renderMaterial, Dictionary<string, string> textures)
        {
            var intParamsJson = new System.Text.Json.Nodes.JsonObject();
            foreach (var kvp in renderMaterial.IntParams)
            {
                intParamsJson[kvp.Key] = kvp.Value;
            }

            var floatParamsJson = new System.Text.Json.Nodes.JsonObject();
            foreach (var kvp in renderMaterial.FloatParams)
            {
                floatParamsJson[kvp.Key] = kvp.Value;
            }

            var vectorParamsJson = new System.Text.Json.Nodes.JsonObject();
            foreach (var kvp in renderMaterial.VectorParams)
            {
                var vectorArray = new System.Text.Json.Nodes.JsonArray(
                    kvp.Value.X,
                    kvp.Value.Y,
                    kvp.Value.Z,
                    kvp.Value.W
                );
                vectorParamsJson[kvp.Key] = vectorArray;
            }

            var textureParamsJson = new System.Text.Json.Nodes.JsonObject();
            foreach (var kvp in textures)
            {
                textureParamsJson[kvp.Key] = kvp.Value;
            }

            material.Extras = new System.Text.Json.Nodes.JsonObject
            {
                ["vmat"] = new System.Text.Json.Nodes.JsonObject
                {
                    ["Name"] = renderMaterial.Name,
                    ["ShaderName"] = renderMaterial.ShaderName,
                    ["IntParams"] = intParamsJson,
                    ["FloatParams"] = floatParamsJson,
                    ["VectorParams"] = vectorParamsJson,
                    ["TextureParams"] = textureParamsJson,
                }
            };
        }
    }

    private Image CreateNewGLTFImage(ModelRoot model, string textureName)
    {
        var newImage = model.CreateImage(Path.GetFileName(textureName));
        newImage.Content = new MemoryImage(DummyPng);

        if (SatelliteImages)
        {
            newImage.AlternateWriteFileName = Path.ChangeExtension(newImage.Name, "png");
        }

        return newImage;
    }

    /// <summary>
    /// In embedded mode links the PNG bytes into the glTF <see cref="Image"/>; in satellite mode
    /// (<see cref="SatelliteImages"/> true) instead writes the PNG to a separate file on disk and leaves the <see cref="Image"/> object untouched.
    /// </summary>
    private async Task LinkAndSaveImage(Image image, byte[] pngBytes)
    {
        CancellationToken.ThrowIfCancellationRequested();

        if (!SatelliteImages)
        {
            image.Content = pngBytes;
            return;
        }

        // Do not modify Image object here because the gltf will have been saved by now

        var fileName = Path.ChangeExtension(image.Name, "png");

        var exportedTexturePath = Path.Join(DstDir, fileName);
        using var fs = File.Open(exportedTexturePath, FileMode.Create);
        await fs.WriteAsync(pngBytes, CancellationToken).ConfigureAwait(false);

        var count = Interlocked.Increment(ref TexturesExportedSoFar);
        ProgressReporter?.Report($"[{count}/{ExportedTextures.Count}] Exported texture: {image.Name}");
    }

    /// <summary>Runs an export of a texture on the thread pool, once one of the <see cref="TextureSlots"/> is free.</summary>
    private async Task ExportTextureAsync(Func<Task> export)
    {
        // A free slot must not keep the work on the thread that creates the materials
        await TextureSlots.WaitAsync(CancellationToken).ConfigureAwait(ConfigureAwaitOptions.ForceYielding);

        try
        {
            await export().ConfigureAwait(false);
        }
        finally
        {
            TextureSlots.Release();
        }
    }

    private void WaitForTexturesToExport()
    {
        if (TextureExportingTasks.Any(static t => !t.IsCompleted))
        {
            ProgressReporter?.Report("Waiting for textures to finish exporting...");
        }

        // Also throws the errors of tasks that have ended already
        Task.WaitAll(TextureExportingTasks, CancellationToken);

        TexturesExportedSoFar = 0;
        TextureExportingTasks.Clear();
    }

    // :MaterialIsOverlay
    private bool IsMaterialOverlay(VMaterial material)
    {
        // Renderer only assumes depth bias is overlay for transparent materials of specific shader - but for gltf it should be fine for all
        return shaderDataProvider.GetIntAttributes(material).GetValueOrDefault("overlay") == 1
            || material.IntParams.GetValueOrDefault("F_DEPTHBIAS") == 1
            || material.IntParams.GetValueOrDefault("F_DEPTH_BIAS") == 1;
    }
}
