using System.Buffers.Binary;
using System.IO;
using System.Text;
using ValveKeyValue;
using ValveResourceFormat.CompiledShader;
using ValveResourceFormat.ResourceTypes;
using ValveResourceFormat.Serialization.KeyValues;

namespace ValveResourceFormat.IO
{
    /// <summary>
    /// Represents a content file extracted from a compiled resource.
    /// </summary>
    public class ContentFile : IDisposable
    {
        /// <summary>
        /// Data can be null if the file is not meant to be written out.
        /// However it can still contain subfiles.
        /// </summary>
        public byte[]? Data { get; set; }

        private string outFileName = string.Empty;

        /// <summary>
        /// Suggested output file name. Based on the resource name.
        /// </summary>
        public string FileName
        {
            get => outFileName;
            set
            {
                outFileName = value.EndsWith(GameFileLoader.CompiledFileSuffix, StringComparison.OrdinalIgnoreCase)
                ? value[..^2]
                : value;
            }
        }

        /// <summary>
        /// Additional files that make up this content file. E.g. for a vtex, this would be the PNG files.
        /// </summary>
        public List<SubFile> SubFiles { get; init; } = [];

        /// <summary>
        /// Additional extracted resources. E.g. for a vmat, this would be the vtex files.
        /// You will want to extract the files if data is non null, and also their respective subfiles.
        /// You might want to ignore further extracts on these files, especially lone extracts,
        /// since this is most likely their most optimal extract context.
        /// </summary>
        public List<ContentFile> AdditionalFiles { get; init; } = [];

        /// <summary>
        /// When true, writers place this file (and its subfiles) at its full <see cref="FileName"/> relative
        /// to the output root instead of next to the parent content file.
        /// </summary>
        public bool KeepFullPath { get; set; }

        /// <summary>
        /// Gets a value indicating whether this instance has been disposed.
        /// </summary>
        protected bool Disposed { get; private set; }

        private readonly List<Resource> OwnedResources = [];

        /// <summary>
        /// Disposes <paramref name="resource"/> along with this content file, for a resource its sub files read from.
        /// </summary>
        internal void TakeOwnership(Resource resource)
        {
            OwnedResources.Add(resource);
        }

        /// <summary>
        /// Adds a sub-file to be extracted alongside the main content file.
        /// </summary>
        public void AddSubFile(string fileName, Func<byte[]> extractMethod)
        {
            var subFile = new SubFile
            {
                FileName = fileName,
                Extract = extractMethod
            };

            SubFiles.Add(subFile);
        }

        /// <summary>
        /// Gets the sub-file name that places <paramref name="contentPath"/> at its content path when written
        /// next to the content file at <paramref name="documentPath"/>. Both paths are content relative.
        /// </summary>
        internal static string GetSubFileName(string documentPath, string contentPath)
        {
            var documentFolder = Path.GetDirectoryName(documentPath);

            return string.IsNullOrEmpty(documentFolder)
                ? contentPath
                : Path.GetRelativePath(documentFolder, contentPath).Replace('\\', '/');
        }

        /// <summary>
        /// Joins a sub-file name to <paramref name="folder"/>, the output relative folder of its content file.
        /// Parent folder segments of <paramref name="name"/> stop at the output folder.
        /// </summary>
        internal static string JoinSubFileName(string folder, string name)
        {
            name = name.Replace('\\', '/');

            while (name.StartsWith("../", StringComparison.Ordinal))
            {
                name = name[3..];
                folder = Path.GetDirectoryName(folder) ?? string.Empty;
            }

            return Path.Join(folder, name).Replace('\\', '/');
        }

        /// <summary>
        /// Gets the full path of <paramref name="name"/> inside <paramref name="root"/>.
        /// </summary>
        /// <exception cref="InvalidDataException">The name resolves to the root itself or outside of it.</exception>
        internal static string GetPathInsideRoot(string root, string name)
        {
            // Colons select alternate data streams and drive relative paths
            if (OperatingSystem.IsWindows() && name.Contains(':', StringComparison.Ordinal))
            {
                throw new InvalidDataException($"The path \"{name}\" is not allowed to contain a colon.");
            }

            var fullRoot = Path.TrimEndingDirectorySeparator(Path.GetFullPath(root));
            var fullPath = Path.GetFullPath(Path.Join(fullRoot, name.Replace('\\', '/')));
            var isRoot = Path.TrimEndingDirectorySeparator(fullPath).Length <= fullRoot.Length;

            if (isRoot || !GameFolderLocator.IsInsideFolder(fullPath, fullRoot))
            {
                throw new InvalidDataException($"The path \"{name}\" is outside of the output folder.");
            }

            return fullPath;
        }

        /// <summary>
        /// Releases resources used by this instance.
        /// </summary>
        protected virtual void Dispose(bool disposing)
        {
            if (!Disposed && disposing)
            {
                foreach (var externalRef in AdditionalFiles)
                {
                    externalRef.Dispose();
                }

                foreach (var resource in OwnedResources)
                {
                    resource.Dispose();
                }
            }

            Disposed = true;
        }

        /// <inheritdoc/>
        public void Dispose()
        {
            Dispose(disposing: true);
            GC.SuppressFinalize(this);
        }
    }

    /// <summary>
    /// Represents a sub-file that is part of a content file extraction.
    /// </summary>
    public class SubFile
    {
        /// <summary>
        /// Gets or sets the file name (relative to the content file).
        /// </summary>
        public string FileName { get; set; } = string.Empty;

        /// <summary>
        /// Gets or sets the extraction function that returns the file data.
        /// </summary>
        public virtual Func<byte[]>? Extract { get; set; }
    }

    /// <summary>
    /// Just a way to track previously loaded (and thus extracted) files.
    /// </summary>
    public class TrackingFileLoader : IFileLoader
    {
        /// <summary>
        /// Gets the set of file paths that have been loaded.
        /// </summary>
        public HashSet<string> LoadedFilePaths { get; } = [];
        private readonly IFileLoader fileLoader;

        /// <inheritdoc/>
        public Resource? LoadFile(string file)
        {
            var resource = fileLoader.LoadFile(file);
            if (resource is not null)
            {
                lock (LoadedFilePaths)
                {
                    LoadedFilePaths.Add(file.Replace('\\', '/'));
                }
            }

            return resource;
        }

        /// <inheritdoc/>
        public Resource? LoadFileCompiled(string file) => LoadFile(string.Concat(file, GameFileLoader.CompiledFileSuffix));

        /// <inheritdoc/>
        public ShaderCollection? LoadShader(string shaderName) => fileLoader.LoadShader(shaderName);

        /// <inheritdoc/>
        public Stream? GetFileStream(string file) => fileLoader.GetFileStream(file);

        /// <inheritdoc/>
        public GameInfo GameInfo => fileLoader.GameInfo;

        /// <inheritdoc/>
        public IEnumerable<string> FindFilesByName(string fileName) => fileLoader.FindFilesByName(fileName);

        /// <inheritdoc/>
        public IReadOnlyDictionary<uint, string> GetSurfacePropertyNames() => fileLoader.GetSurfacePropertyNames();

        /// <summary>
        /// Initializes a new instance of the <see cref="TrackingFileLoader"/> class.
        /// </summary>
        public TrackingFileLoader(IFileLoader fileLoader)
        {
            this.fileLoader = fileLoader;
        }
    }

    /// <summary>
    /// Options for <see cref="FileExtract.Extract(Resource, IFileLoader, IProgress{string}?, FileExtractOptions)"/>.
    /// </summary>
    public sealed record FileExtractOptions
    {
        /// <summary>
        /// Gets whether models, and the models a map extracts, reconstruct their soft-body (cloth) physics. Defaults to true.
        /// </summary>
        public bool ReconstructSoftbody { get; init; } = true;
    }

    /// <summary>
    /// Provides methods for extracting content files from compiled resources.
    /// </summary>
    public static class FileExtract
    {
        /// <summary>
        /// Extract content file from a compiled resource.
        /// </summary>
        /// <param name="resource">The resource to be extracted or decompiled.</param>
        /// <param name="fileLoader">The file loader for resolving dependencies.</param>
        /// <param name="progress">Optional progress reporter.</param>
        public static ContentFile Extract(Resource resource, IFileLoader fileLoader, IProgress<string>? progress = null)
            => Extract(resource, fileLoader, progress, new FileExtractOptions());

        /// <summary>
        /// Extract content file from a compiled resource.
        /// </summary>
        /// <param name="resource">The resource to be extracted or decompiled.</param>
        /// <param name="fileLoader">The file loader for resolving dependencies.</param>
        /// <param name="progress">Optional progress reporter.</param>
        /// <param name="options">Options that control how resources are extracted.</param>
        public static ContentFile Extract(Resource resource, IFileLoader fileLoader, IProgress<string>? progress, FileExtractOptions options)
        {
            ArgumentNullException.ThrowIfNull(options);

            switch (resource.ResourceType)
            {
                case ResourceType.Map:
                case ResourceType.World:
                    return new MapExtract(resource, fileLoader) { ProgressReporter = progress, ReconstructSoftbody = options.ReconstructSoftbody }.ToContentFile();

                case ResourceType.Model:
                    return new ModelExtract(resource, fileLoader) { ProgressReporter = progress, ReconstructSoftbody = options.ReconstructSoftbody }.ToContentFile();

                case ResourceType.AnimationGraph:
                {
                    using var animGraphExtract = new AnimationGraphExtract(resource, fileLoader);
                    return animGraphExtract.ToContentFile();
                }

                case ResourceType.Panorama:
                case ResourceType.PanoramaScript:
                case ResourceType.PanoramaTypescript:
                case ResourceType.PanoramaVectorGraphic:
                    return ExtractPanorama(resource);

                case ResourceType.VMix:
                    return new VMixGraphExtract(resource, fileLoader).ToContentFile();

                case ResourceType.Sound when VMixGraphExtract.GetGraphSound(resource) != null:
                    return new VMixGraphExtract(resource, fileLoader).ToContentFile();

                case ResourceType.Sound:
                    return ExtractSound(resource);

                case ResourceType.Texture:
                    return new TextureExtract(resource).ToContentFile();

                case ResourceType.Particle:
                    return CreateTextFile(resource.DataBlock!);

                case ResourceType.ParticleSnapshot:
                    return new SnapshotExtract(resource).ToContentFile();

                case ResourceType.Material:
                    return new MaterialExtract(resource, fileLoader).ToContentFile();

                case ResourceType.EntityLump:
                    return CreateTextFile(((EntityLump)resource.DataBlock!).ToEntityDumpString());

                case ResourceType.PostProcessing:
                    return ExtractPostProcessing(resource);

                case ResourceType.NmSkeleton:
                    return new NmSkeletonExtract(resource).ToContentFile();

                case ResourceType.NmClip:
                    return new NmClipExtract(resource, fileLoader).ToContentFile();

                // A graph variation holds no nodes, only the graph it binds and the skeleton and
                // clips bound to it; the base graph's document already carries every variation.
                case ResourceType.NmGraph:
                {
                    using var nmGraphExtract = new NmGraphExtract(resource, fileLoader);
                    return nmGraphExtract.ToContentFile();
                }

                // These all just use ToString() and WriteText() to do the job
                case ResourceType.PanoramaStyle:
                case ResourceType.PanoramaLayout:
                case ResourceType.SoundEventScript:
                case ResourceType.SoundStackScript:
                    return CreateTextFile(resource.DataBlock!);

                case ResourceType.ChoreoSceneFileData:
                    return new ChoreoExtract(resource).ToContentFile();

                case ResourceType.PulseGraphDef:
                    return new PulseGraphExtract(resource) { ProgressReporter = progress }.ToContentFile();

                default:
                    if (resource.DataBlock is { } dataBlock)
                    {
                        return CreateTextFile(dataBlock);
                    }

                    return new ContentFile();
            }
        }

        private static ContentFile CreateTextFile(string text)
        {
            return new ContentFile
            {
                Data = Encoding.UTF8.GetBytes(text),
            };
        }

        private static ContentFile CreateTextFile(Block block)
        {
            return new ContentFile
            {
                Data = block.ToUtf8Text(),
            };
        }

        private static ContentFile ExtractPanorama(Resource resource)
        {
            var data = resource.DataBlock == null ? [] : ((Panorama)resource.DataBlock).Data;

            return new ContentFile
            {
                Data = data,
            };
        }

        private static ContentFile ExtractSound(Resource resource)
        {
            var contentFile = new ContentFile();

            if (resource.DataBlock is Sound { StreamingDataSize: > 0 } soundData)
            {
                contentFile.Data = soundData.GetSound();

                // Lip-sync phoneme data; the compiler bakes this back in when the txt sits next to the source sound.
                if (soundData.Sentence != null)
                {
                    contentFile.AdditionalFiles.Add(new ContentFile
                    {
                        FileName = Path.ChangeExtension(resource.FileName, "txt") ?? "exported.txt",
                        Data = Encoding.UTF8.GetBytes(soundData.Sentence.ToValveSentence())
                    });
                }

                // TODO: Refactor this into a SoundExtract?
                if (resource.GetBlockByType(BlockType.CTRL) is BinaryKV3 ctrlData)
                {
                    var wrappedData = KVObject.Collection();
                    wrappedData.Add("VrfExportedSound", ctrlData.Data);
                    contentFile.AdditionalFiles.Add(new ContentFile
                    {
                        FileName = Path.ChangeExtension(resource.FileName, "vsnd") ?? "exported.vsnd",
                        Data = wrappedData.ToKV3Bytes()
                    });
                }
            }
            else if (resource.GetBlockByType(BlockType.CTRL) is BinaryKV3 ctrlData)
            {
                // TODO: We may want to cleanup m_vSound (recursively) since it contains random garbage if not actually used
                var wrappedData = KVObject.Collection();
                wrappedData.Add("VrfExportedSound", ctrlData.Data);
                contentFile.Data = wrappedData.ToKV3Bytes();
            }

            return contentFile;
        }

        private static ContentFile ExtractPostProcessing(Resource resource)
        {
            var postProcessing = (PostProcessing)resource.DataBlock!;
            var lutFileName = Path.ChangeExtension(resource.FileName, "raw")!;
            var contentFile = new ContentFile
            {
                Data = postProcessing.ToValvePostProcessingBytes(preloadLookupTable: true, lutFileName: lutFileName.Replace(Path.DirectorySeparatorChar, '/')),
            };

            if (postProcessing.HasColorCorrection())
            {
                contentFile.AddSubFile(
                    fileName: Path.GetFileName(lutFileName)!,
                    extractMethod: postProcessing.GetRAWData
                );
            }

            return contentFile;
        }

        /// <summary>
        /// Extract content file from a non-resource stream.
        /// </summary>
        /// <param name="stream">Stream to be extracted or decompiled.</param>
        /// <param name="fileName">The file name for context.</param>
        public static ContentFile? ExtractNonResource(Stream stream, string fileName)
        {
            // Fonts have no magic at the start of the file
            var extension = Path.GetExtension(fileName);

            if (extension.Equals(".vfont", StringComparison.OrdinalIgnoreCase))
            {
                return new ContentFile
                {
                    Data = new ValveFont.ValveFont().Read(stream),
                    FileName = Path.ChangeExtension(fileName, ".ttf"),
                };
            }

            if (extension.Equals(".uifont", StringComparison.OrdinalIgnoreCase))
            {
                return ExtractUIFont(stream, fileName);
            }

            Span<byte> buffer = stackalloc byte[4];
            var read = stream.ReadAtLeast(buffer, buffer.Length, throwOnEndOfStream: false);
            stream.Seek(-read, SeekOrigin.Current);
            if (read != 4)
            {
                return null;
            }

            var magic = BinaryPrimitives.ReadUInt32LittleEndian(buffer);

            return magic switch
            {
                FlexSceneFile.FlexSceneFile.MAGIC => new FlexSceneExtract(stream).ToContentFile(),
                ClosedCaptions.ClosedCaptions.MAGIC => new ClosedCaptionsExtract(stream, fileName).ToContentFile(),
                NavMesh.NavMeshFile.MAGIC => ExtractNavMesh(stream, fileName),
                MapFormats.GridNavFile.MAGIC => ExtractGridNav(stream, fileName),
                _ => null,
            };
        }

        private static ContentFile ExtractGridNav(Stream stream, string fileName)
        {
            var gridNav = new MapFormats.GridNavFile();
            gridNav.Read(stream);

            return new ContentFile
            {
                Data = Encoding.UTF8.GetBytes(gridNav.ToString()),
                FileName = Path.ChangeExtension(fileName, ".txt"),
            };
        }

        private static ContentFile ExtractUIFont(Stream stream, string fileName)
        {
            var data = new byte[stream.Length - stream.Position];
            stream.ReadExactly(data);

            var fontPackage = new ValveFont.UIFontFilePackage();
            fontPackage.Read(data);

            if (fontPackage.FontFiles.Count == 1)
            {
                var fontFile = fontPackage.FontFiles[0];

                return new ContentFile
                {
                    Data = fontFile.OpenTypeFontData,
                    FileName = Path.ChangeExtension(fileName, Path.GetExtension(fontFile.FileName)),
                };
            }

            var contentFile = new ContentFile
            {
                FileName = fileName,
            };

            foreach (var fontFile in fontPackage.FontFiles)
            {
                contentFile.AddSubFile(fontFile.FileName, () => fontFile.OpenTypeFontData);
            }

            return contentFile;
        }

        private static ContentFile ExtractNavMesh(Stream stream, string fileName)
        {
            var navMesh = new NavMesh.NavMeshFile();
            navMesh.Read(stream);

            var exporter = new GltfModelExporter(new NullFileLoader());
            using var glbStream = new MemoryStream();
            var resourceName = Path.GetFileNameWithoutExtension(fileName);
            exporter.Export(navMesh, resourceName, glbStream);

            return new ContentFile
            {
                Data = glbStream.ToArray(),
                FileName = Path.ChangeExtension(fileName, ".glb"),
            };
        }

        /// <summary>
        /// Attempts to extract content from a non-resource stream.
        /// </summary>
        public static bool TryExtractNonResource(Stream stream, string fileName, [System.Diagnostics.CodeAnalysis.NotNullWhen(true)] out ContentFile? contentFile)
        {
            contentFile = ExtractNonResource(stream, fileName);
            return contentFile != null;
        }

        /// <summary>
        /// Determines whether the resource is a child resource.
        /// </summary>
        public static bool IsChildResource(Resource resource)
            => resource.EditInfo?.SearchableUserData?.GetIntegerProperty("IsChildResource") == 1;

        /// <summary>
        /// Gets the appropriate file extension for the extracted resource.
        /// </summary>
        public static string GetExtension(Resource resource)
        {
            switch (resource.ResourceType)
            {
                case ResourceType.Texture:
                {
                    var texture = (Texture)resource.DataBlock!;

                    if (texture.IsRawAnyImage || !TextureExtract.VtexWritingEnabled)
                    {
                        return TextureExtract.GetImageOutputExtension(texture);
                    }

                    return "vtex";
                }

                // Extracted as the map that contains the world
                case ResourceType.World:
                    return "vmap";

                case ResourceType.Sound:
                    if (VMixGraphExtract.GetGraphSound(resource) != null)
                    {
                        return "vmix";
                    }

                    if (resource.DataBlock is Sound { StreamingDataSize: > 0 } soundData)
                    {
                        switch (soundData.SoundType)
                        {
                            case Sound.AudioFileType.MP3: return "mp3";
                            case Sound.AudioFileType.WAV: return "wav";
                            case Sound.AudioFileType.AAC: return "aac";
                        }
                    }
                    else
                    {
                        return "vsnd";
                    }

                    break;
            }

            return GetExtension(resource.ResourceType);
        }

        /// <summary>
        /// Gets the file extension an extracted resource of the given type has, without inspecting its data.
        /// Textures, sounds and worlds report their source extension, use <see cref="GetExtension(Resource)"/> for the decoded one.
        /// </summary>
        public static string GetExtension(ResourceType resourceType)
        {
            return resourceType switch
            {
                ResourceType.PanoramaLayout => "xml",
                ResourceType.PanoramaScript => "js",
                ResourceType.PanoramaTypescript => "js",
                ResourceType.PanoramaStyle => "css",
                ResourceType.PanoramaVectorGraphic => "svg",
                _ => resourceType.GetExtension() ?? "dat",
            };
        }
    }
}
