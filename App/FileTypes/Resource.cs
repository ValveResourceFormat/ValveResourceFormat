using System.Diagnostics;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using ValveKeyValue;
using ValveResourceFormat.App.Files;
using ValveResourceFormat.App.Graphs;
using ValveResourceFormat.App.Main;
using ValveResourceFormat.App.Viewers;
using ValveResourceFormat.Blocks;
using ValveResourceFormat.IO;
using ValveResourceFormat.ResourceTypes;
using ValveResourceFormat.ResourceTypes.ModelAnimation2;
using ValveResourceFormat.UI.Base;
using ValveResourceFormat.UI.Syntax;
using ValveResourceFormat.UI.Text;

namespace ValveResourceFormat.App.FileTypes;

/// <summary>Viewer for a compiled file, with an inner tab for each kind of block.</summary>
/// <param name="vrfGuiContext">Context of the file.</param>
/// <param name="file">Content of the file, which stays open, because some blocks are read when they first show.</param>
internal sealed class Resource(VrfGuiContext vrfGuiContext, ValveResourceFormat.Resource file) : IViewer
{
    /// <summary>Largest size in bytes of a block whose key values show as a text.</summary>
    private const long LargestTextBlock = 64 * 1024 * 1024;

    /// <summary>Content of the file, also for scripts of <c>eval</c>.</summary>
    private readonly ValveResourceFormat.Resource File = file;

    /// <summary>Blocks of each type, at the place of the first one. Reads the blocks that are left, before the UI thread needs them.</summary>
    private readonly IGrouping<BlockType, Block>[] BlocksByType = [.. file.Blocks.GroupBy(static block => block.Type)];

    /// <summary>Shader that the file belongs to, or null for any other file and before the load.</summary>
    private CompiledShader? Shader;

    public static bool IsAccepted(ushort magicResourceVersion)
    {
        return magicResourceVersion == ValveResourceFormat.Resource.KnownHeaderVersion;
    }

    /// <summary>Reads the file. Mounts the game of a file on disk before, or that of the resource if no game was found.</summary>
    /// <param name="vrfGuiContext">Context of the file.</param>
    /// <param name="cancellationToken">Token that stops the load.</param>
    public static Resource Load(VrfGuiContext vrfGuiContext, CancellationToken cancellationToken)
    {
        vrfGuiContext.MountGameAndSearchPaths(cancellationToken);

#pragma warning disable CA2000 // The viewer closes the resource, which closes the stream
        var file = new ValveResourceFormat.Resource { FileName = vrfGuiContext.FileName };

        try
        {
            file.Read(vrfGuiContext.OpenFile());
#pragma warning restore CA2000
            vrfGuiContext.FindGameFromResource(file);
            return new Resource(vrfGuiContext, file);
        }
        catch
        {
            file.Dispose();
            throw;
        }
    }

    public View CreateView(Tab tab)
    {
        var view = new InnerTabsView(tab);

        if (!tab.IsWithoutViewer)
        {
            AddViewerTab(tab, view);
        }

        AddBlockTabs(tab, view);
        AddReconstructedTabs(tab, view);
        return view;
    }

    private void AddViewerTab(Tab tab, InnerTabsView view)
    {
        // TODO: Add the viewers for the other types of files
        if (File.ResourceType == ResourceType.Map || File.DataBlock is World)
        {
            view.AddViewer("MAP", () => CreateMapView(tab, view));
        }
        else if (File.DataBlock is WorldNode)
        {
            view.AddViewer("WORLD NODE", () => new WorldView(tab, CreateWorldViewer(tab)));
        }
        else if (File.DataBlock is Model)
        {
            view.AddViewer("MODEL", () => new ModelView(tab, CreateModelViewer(tab)));
        }
        else if (File.DataBlock is Mesh mesh)
        {
            view.AddViewer("MESH", () => new SingleNodeView<GLMeshViewer>(tab, new GLMeshViewer(tab.CreateViewerSetup(), mesh) { ViewerStart = tab.ViewerStart }));
        }
        else if (File.DataBlock is SmartProp smartProp)
        {
            view.AddViewer("SMART PROP", () => new SingleNodeView<GLSmartPropViewer>(tab, new GLSmartPropViewer(tab.CreateViewerSetup(), smartProp)));
        }
        else if (File.DataBlock is AnimationClip)
        {
            view.AddViewer("ANIMATION CLIP", () => new AnimationView(tab, new GLAnimationViewer(tab.CreateViewerSetup(), File)));
        }
        else if (File.ResourceType == ResourceType.NmSkeleton)
        {
            view.AddViewer("SKELETON", () => new AnimationView(tab, new GLAnimationViewer(tab.CreateViewerSetup(), File)));
        }
        else if (File.DataBlock is PhysAggregateData)
        {
            view.AddViewer("PHYSICS", () => new ModelView(tab, CreateModelViewer(tab)));
        }
        else if (File.DataBlock is Material { ShaderName: "sky.vfx" })
        {
            view.AddViewer("SKYBOX", () => new SkyboxView(tab, new GLSkyboxViewer(tab.CreateViewerSetup(), File)));
        }
        else if (File.DataBlock is Material material)
        {
            // Without the camera of the view before, because a material always starts at the same place
            view.AddViewer("MATERIAL", () => new MaterialView(tab, new GLMaterialViewer(tab.CreateViewerSetup(), File), () => AddShaderTab(tab, view, material)));
        }
        else if (File.ResourceType is ResourceType.Texture or ResourceType.PanoramaVectorGraphic)
        {
            view.AddViewer("TEXTURE", () => new TextureView(tab, new GLTextureViewer(tab.CreateViewerSetup(), File)));
        }
        else if (File.DataBlock is PostProcessing postProcessing && postProcessing.Data.ContainsKey("m_colorCorrectionVolumeData"))
        {
            view.AddViewer("LUT", () => new TextureView(tab, new GLTextureViewer(tab.CreateViewerSetup(), File)));
        }
        else if (File.DataBlock is EntityLump lump)
        {
            view.Add("Entity List", job => OpenEntitiesAsync(tab, lump, job), isMain: true);
            AddEntityGraph(tab, view, job => job.RunLong(() => EntityIOGraphViewer.CollectEntities(vrfGuiContext, lump)));
        }
        else if (File.DataBlock is Sound { StreamingDataSize: > 0 } sound)
        {
            view.Add("SOUND", job => ResourceSound.OpenAsync(tab, sound, job), isMain: true);
        }
        else if (File.DataBlock is ChoreoSceneFileData sceneList)
        {
            view.Add("VCDLIST", _ => Task.FromResult<View>(new ChoreoView(tab, sceneList)), isMain: true);
        }
        else if (File.ResourceType == ResourceType.Shader)
        {
            view.Add("SHADER", async job =>
            {
                Shader = await job.RunLong(() => CompiledShader.Load(vrfGuiContext, job.Token));
                return Shader.CreateView(tab);
            }, isMain: true);
        }
        else if (File.ResourceType == ResourceType.Panorama && File.DataBlock is Panorama { Images.Count: > 0 } panorama)
        {
            view.AddContent("PANORAMA IMAGES", _ => new ViewerContent.Table<Panorama.ImageEntry>([.. panorama.Images], BlockColumns.Images));
        }
    }

    private GLWorldViewer CreateWorldViewer(Tab tab) => new(tab.CreateViewerSetup(), File) { ViewerStart = tab.ViewerStart };

    private WorldView CreateMapView(Tab tab, InnerTabsView view)
    {
        var viewer = CreateWorldViewer(tab);
        return new WorldView(tab, viewer, map => AddMapTabs(tab, view, viewer, map));
    }

    private GLModelViewer CreateModelViewer(Tab tab) => new(tab.CreateViewerSetup(), File) { ViewerStart = tab.ViewerStart };

    /// <summary>Adds and selects another tab with the shader of a material. The context of the file closes the shader files.</summary>
    private void AddShaderTab(Tab tab, InnerTabsView view, Material material)
    {
        var shaderTab = view.Add(material.ShaderName, async job =>
        {
            var shader = await job.RunLong(() => CompiledShader.CreateForMaterial(vrfGuiContext.LoadShader(material.ShaderName), material, job.Token));
            return shader.CreateView(tab);
        });

        view.Select(shaderTab);
    }

    /// <summary>Adds the tabs with the data of a loaded map behind the one with the picture.</summary>
    private void AddMapTabs(Tab tab, InnerTabsView view, GLWorldViewer viewer, LoadedMap map)
    {
        var last = view.ViewerTab;

        // A world has the same text as "DATA"
        if (File.ResourceType == ResourceType.Map)
        {
            last = view.AddContent("World Data", cancellationToken => GetTextContent(map.World, cancellationToken), after: last);
        }

        if (map.FirstNode is { } node)
        {
            last = view.AddContent("Node Data", cancellationToken => GetTextContent(node, cancellationToken), after: last);
        }

        last = view.Add("Entity List", _ => Task.FromResult<View>(new EntityView(tab, () => viewer.Entities.Value, GoTo)), after: last);

        if (viewer.Entities.Value.Any(static entity => entity.Connections is { Count: > 0 }))
        {
            AddEntityGraph(tab, view, _ => Task.FromResult(viewer.Entities.Value), after: last);
        }

        void GoTo(EntityLump.Entity entity)
        {
            // The settings of the map have no place
            if (EntityText.GetClass(entity) == "worldspawn")
            {
                return;
            }

            var picture = view.ViewerTab!;
            view.Select(picture, movesFocus: false);
            picture.Page.FocusMain();
            viewer.GoTo([entity], isLink: false);
        }
    }

    private static async Task<View> OpenEntitiesAsync(Tab tab, EntityLump lump, Job job)
    {
        var entities = await job.RunLong(lump.GetEntities);
        return new EntityView(tab, () => entities);
    }

    private static void AddEntityGraph(Tab tab, InnerTabsView view, Func<Job, Task<IReadOnlyList<EntityLump.Entity>>> getEntities, TabContent? after = null)
        => view.Add("ENTITY I/O GRAPH", async job =>
        {
            var entities = await getEntities(job);
            return new GraphView(tab, new EntityIOGraphViewer(tab.CreateViewerSetup(), entities));
        }, after);

    private void AddBlockTabs(Tab tab, InnerTabsView view)
    {
        // The viewer shows first, also with an error. Without it, an entity lump starts with the first block.
        var selectsData = view.MainTab == null && File.DataBlock is not EntityLump;

        foreach (var blocks in BlocksByType)
        {
            var block = blocks.First();
            var count = blocks.Count();

            // Models repeat their per mesh blocks, so these get a single tab listing them all
            if (count > 1)
            {
                view.Add($"{block.Type} ({count})", async job =>
                {
                    var items = await job.RunLong(() => BlockItem.FindAll(File, block.Type));
                    return new RepeatedBlocksView(tab, items, GetBlockContent);
                });
                continue;
            }

            if (block is ResourceExtRefList references)
            {
                var paths = references.ResourceRefInfoList.Select(static reference => reference.Name);
                view.Add("References", async job => new ReferencesView(tab, vrfGuiContext, await job.Run(() => new ReferenceTree(paths))));
                continue;
            }

            if (block is ResourceIntrospectionManifest manifest)
            {
                AddManifestTabs(view, manifest);
            }

            var blockTab = view.AddContent(block.Type.ToString(), cancellationToken => GetBlockContent(block, cancellationToken));

            if (block.Type == BlockType.DATA && selectsData)
            {
                view.Select(blockTab, movesFocus: false);
            }
        }
    }

    /// <summary>Adds a tab with a table for each list of a manifest that isn't empty.</summary>
    private static void AddManifestTabs(InnerTabsView view, ResourceIntrospectionManifest manifest)
    {
        if (manifest.ReferencedStructs.Count > 0)
        {
            view.AddContent("Introspection Manifest: Structs", _ => new ViewerContent.Table<ResourceIntrospectionManifest.ResourceDiskStruct>([.. manifest.ReferencedStructs], BlockColumns.Structs));
        }

        if (manifest.ReferencedEnums.Count > 0)
        {
            view.AddContent("Introspection Manifest: Enums", _ => new ViewerContent.Table<ResourceIntrospectionManifest.ResourceDiskEnum>([.. manifest.ReferencedEnums], BlockColumns.Enums));
        }
    }

    /// <summary>Adds a tab for each source file that can be made from the resource.</summary>
    private void AddReconstructedTabs(Tab tab, InnerTabsView view)
    {
        switch (File.ResourceType)
        {
            case ResourceType.Sound when File.DataBlock is Sound { Sentence: { } sentence }:
                AddReconstructedTab(view, "Reconstructed phonemes", sentence.ToValveSentence);
                break;

            case ResourceType.Material:
                view.Add("Reconstructed vmat", job => OpenMaterialAsync(tab, job));
                break;

            case ResourceType.EntityLump when File.DataBlock is EntityLump lump:
                AddReconstructedTab(view, "FGD", lump.ToForgeGameData);
                AddReconstructedTab(view, "Entities-Text", lump.ToEntityDumpString);
                break;

            case ResourceType.PostProcessing when File.DataBlock is PostProcessing postProcessing:
                AddReconstructedTab(view, "Reconstructed vpost", () => postProcessing.ToValvePostProcessing());
                break;

            case ResourceType.Texture:
                AddReconstructedTab(view, "Reconstructed vtex", () => new TextureExtract(File).ToValveTexture());

                if (File.DataBlock is Texture texture && texture.ExtraData.ContainsKey(VTexExtraData.SHEET))
                {
                    AddReconstructedTab(view, "Reconstructed mks", () =>
                    {
                        new TextureExtract(File).TryGetMksData(out _, out var mks);
                        return mks;
                    });
                }

                break;

            case ResourceType.ParticleSnapshot when !FileExtract.IsChildResource(File):
                AddReconstructedTab(view, "Reconstructed vsnap", () => new SnapshotExtract(File).ToValveSnap());
                break;
        }
    }

    private static void AddReconstructedTab(InnerTabsView view, string title, Func<string> getText)
        => view.AddContent(title, cancellationToken => KeyValuesText.Create(getText().AsMemory(), cancellationToken));

    private async Task<View> OpenMaterialAsync(Tab tab, Job job)
    {
        // ToValveMaterial disposes the textures, which other views can share through vrfGuiContext
        using var textureContext = vrfGuiContext.CreateChild();
        return await ViewerContent.OpenAsync(tab, job, token => KeyValuesText.Create(new MaterialExtract(File, textureContext).ToValveMaterial().AsMemory(), token));
    }

    private ViewerContent GetBlockContent(Block block, CancellationToken cancellationToken)
    {
        // Mesh buffers are compressed binary blobs whose layout is described in CTRL
        if (block.Type is BlockType.MVTX or BlockType.MIDX or BlockType.MADJ or BlockType.MSLT)
        {
            return GetBytesContent(block, cancellationToken);
        }

        try
        {
            return GetTextContent(block, cancellationToken);
        }
        catch (Exception e) when (!cancellationToken.IsCancellationRequested)
        {
            Log.Error(nameof(Resource), $"Failed to show the {block.Type} block of \"{vrfGuiContext.DisplayPath}\" as text, showing bytes instead: {e}");
            return GetBytesContent(block, cancellationToken);
        }
    }

    /// <summary>Reads the bytes of a block, and decodes bytes that count as text.</summary>
    private ViewerContent GetBytesContent(Block block, CancellationToken cancellationToken)
    {
        Debug.Assert(File.Reader != null);

        byte[] input;

        lock (File.ReaderLock)
        {
            File.Reader.BaseStream.Position = block.Offset;
            input = File.Reader.ReadBytes((int)block.Size);
        }

        if (TextDecoder.CreateDocument(input, cancellationToken) is { } document)
        {
            return new ViewerContent.Text(document);
        }

        return new ViewerContent.HexDump(input);
    }

    private ViewerContent GetTextContent(Block block, CancellationToken cancellationToken)
    {
        if (GetKeyValues(block) is not { } data)
        {
            return new ViewerContent.Text(new TextDocument(new TextBlock(block.ToString().AsMemory(), GetLanguage(block), cancellationToken)));
        }

        if (block.Size > LargestTextBlock)
        {
            return new LargeBlock(block, data);
        }

        try
        {
            return KeyValuesText.Create(data, KVSerializationFormat.KeyValues3Text, cancellationToken);
        }
        catch (OutOfMemoryException)
        {
            return new LargeBlock(block, data);
        }
    }

    /// <summary>Gets the language of a block without key values.</summary>
    private SyntaxLanguage GetLanguage(Block block)
    {
        if (block.Type != BlockType.DATA)
        {
            return SyntaxLanguage.KeyValues;
        }

        return File.ResourceType switch
        {
            ResourceType.PanoramaLayout or ResourceType.PanoramaVectorGraphic => SyntaxLanguage.Xml,
            ResourceType.PanoramaStyle => SyntaxLanguage.Css,
            ResourceType.PanoramaScript or ResourceType.PanoramaTypescript => SyntaxLanguage.Script,
            _ => SyntaxLanguage.KeyValues,
        };
    }

    private static KVDocument? GetKeyValues(Block block) => block switch
    {
        BinaryKV3 kv3 => kv3.Data,
        KeyValuesOrNTRO keyValues => new KVDocument(null, null, keyValues.Data),
        NTRO ntro => new KVDocument(null, null, ntro.Output),
        ResourceEditInfo2 editInfo => editInfo.Data,
        _ => null,
    };

    public async ValueTask DisposeAsync()
    {
        if (Shader != null)
        {
            await Shader.DisposeAsync();
        }

        File.Dispose();
    }
}
