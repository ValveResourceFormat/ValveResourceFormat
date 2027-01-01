//#define DEBUG_FILE_LOAD

using System.Collections.Frozen;
using System.Collections.Immutable;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using ValveKeyValue;
using ValvePak;
using ValveResourceFormat.CompiledShader;
using ValveResourceFormat.ResourceTypes;
using ValveResourceFormat.Serialization.KeyValues;
using KVObject = ValveKeyValue.KVObject;

namespace ValveResourceFormat.IO
{
    /// <summary>
    /// Loads compiled game resources from VPK packages and disk with automatic path resolution.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Loads compiled resources (models, textures, materials) as <see cref="Resource"/> objects. Lookup spans
    /// VPK packages and loose files on disk, with game search paths discovered from gameinfo.gi files.
    /// </para>
    /// <para>
    /// To read raw file bytes from a VPK package, use <c>Package.ReadEntry</c> instead.
    /// </para>
    /// </remarks>
    public partial class GameFileLoader : IFileLoader, IDisposable
    {
        private const string AddonsSuffix = "_addons";
        private const string GameinfoGi = "gameinfo.gi";
        private const string AddonInfoTxt = "addoninfo.txt";

        /// <summary>
        /// The suffix added to compiled file names.
        /// </summary>
        public const string CompiledFileSuffix = "_c";

        private static readonly string[] ModIdentifiers =
        [
            GameinfoGi,
            AddonInfoTxt,
            ".sbproj",
        ];

        private readonly Dictionary<string, ShaderCollection> CachedShaders = [];
        private readonly Lock CachedShadersLock = new();
        private ImmutableArray<string> CurrentGameSearchPaths = [];
        private readonly HashSet<string> CurrentGameOfficialAddonsPaths = [];
        private readonly HashSet<string> CurrentGameAddonsPaths = [];
        private ImmutableArray<Package> CurrentGamePackages = [];

        // Newest first, searched before addons and game packages
        private ImmutableArray<MountedMapPackage> CurrentMapPackages = [];
        private readonly Lock MapPackagesLock = new();
        private readonly List<MountedMapPackage> UnmountedMapPackages = [];

        private sealed class MountedMapPackage(string path, Package package)
        {
            public string Path { get; } = path;
            public Package Package { get; } = package;
            public int References { get; set; } = 1;
        }

        // Addons are mounted in front of the game's own files, so they override them
        private ImmutableArray<AddonSearchPath> CurrentAddonSearchPaths = [];

        /// <summary>An addon vpk or a loose addon folder, exactly one of the two is set.</summary>
        private readonly record struct AddonSearchPath(Package? Package, string? Folder);

        private readonly string? CurrentFileName;

        // File name the gameinfo of the current file is searched from. For a source file it is the compiled side.
        private string? GameSearchFileName;
        private readonly ILogger Logger;
        private string? PreferredAddonFolderOnDisk;
        private string? WorkshopContentFolder;
        private bool ShaderPackagesScanned;
        private volatile bool AddonDependenciesPending;
        private readonly Lock AddonDependenciesLock = new();
        private Game ResourceGame;
        private IReadOnlyDictionary<uint, string>? SurfacePropertyNames;

        /// <summary>
        /// Gets or sets the current package being processed.
        /// </summary>
        public Package? CurrentPackage { get; set; }

        /// <summary>
        /// Gets whether a package of the game or of an addon that is damaged or locked is logged and left out.
        /// Otherwise the error stops the search for packages.
        /// </summary>
        protected virtual bool SkipsUnreadablePackages => false;

        /// <summary>
        /// Initializes a new instance of the <see cref="GameFileLoader"/> class.
        /// </summary>
        /// <param name="currentPackage">The current package to search for files in.</param>
        /// <param name="currentFileName">The path on disk to the current file that is being opened.</param>
        /// <param name="logger">Logger for the search paths that get mounted and the files that fail to load.</param>
        /// <param name="mountGame">Whether to call <see cref="MountGame"/>, which reads files and can take a while.</param>
        /// <remarks>
        /// fileName is needed when used by GUI when package has not yet been resolved.
        /// </remarks>
        public GameFileLoader(Package? currentPackage, string? currentFileName, ILogger? logger = null, bool mountGame = true)
        {
            CurrentPackage = currentPackage;
            CurrentFileName = currentFileName;
            Logger = logger ?? NullLogger.Instance;

            if (mountGame)
            {
                MountGame();
            }
        }

        /// <summary>
        /// Finds the game of the current file, and adds the packages and folders of the game to the search paths.
        /// Call once, before any file is searched, when the constructor got <c>mountGame: false</c>.
        /// </summary>
        /// <param name="cancellationToken">Token that stops the search. Packages mounted until then close with the loader.</param>
        public void MountGame(CancellationToken cancellationToken = default)
        {
            if (CurrentFileName == null)
            {
                return;
            }

            GameSearchFileName = GetGamePathForContentFile(CurrentFileName);

            // Find gameinfo.gi by walking up from the current file, preload vpks and add folders to search paths
            FindAndLoadSearchPaths(cancellationToken: cancellationToken);
            FindAndLoadOfficialGameAddonPackage();

#if DEBUG_FILE_LOAD
            Logger.LogDebug("Current VPKs to search in order:");

            foreach (var searchPath in CurrentGamePackages)
            {
                Logger.LogDebug("{Package}.vpk", searchPath.FileName);
            }

            foreach (var searchPath in CurrentGameSearchPaths)
            {
                Logger.LogDebug("{SearchPath}", searchPath);
            }
#endif
        }

        /// <summary>
        /// Releases resources used by this instance.
        /// </summary>
        protected virtual void Dispose(bool disposing)
        {
            if (disposing)
            {
                foreach (var package in EnumerateMountedPackages())
                {
                    package.Dispose();
                }

                foreach (var mapPackage in UnmountedMapPackages)
                {
                    mapPackage.Package.Dispose();
                }

                CurrentMapPackages = [];
                UnmountedMapPackages.Clear();
                CurrentAddonSearchPaths = [];
                CurrentGamePackages = [];

                lock (CachedShadersLock)
                {
                    foreach (var shader in CachedShaders.Values)
                    {
                        shader.Dispose();
                    }

                    CachedShaders.Clear();
                }
            }
        }

        /// <inheritdoc/>
        public void Dispose()
        {
            Dispose(disposing: true);
            GC.SuppressFinalize(this);
        }

        /// <summary>
        /// Finds a file in a package that this loader searches. Any thread can call this.
        /// </summary>
        /// <param name="package">The package to search.</param>
        /// <param name="file">The full path of the file in the package.</param>
        /// <returns>The entry, or <see langword="null"/> when the package has no such file.</returns>
        /// <remarks>Override to take a lock for a package whose entries change while it is read.</remarks>
        protected internal virtual PackageEntry? FindEntry(Package package, string file) => package.FindEntry(file);

        /// <summary>
        /// Lists the files with an extension in a package that this loader searches. Any thread can call this.
        /// </summary>
        /// <param name="package">The package to search.</param>
        /// <param name="extension">The extension without a dot, such as <c>vmdl_c</c>.</param>
        /// <remarks>Override to return a copy for a package whose entries change while it is read.</remarks>
        protected internal virtual IReadOnlyList<PackageEntry> GetEntries(Package package, string extension)
            => package.Entries?.GetValueOrDefault(extension) ?? [];

        /// <summary>
        /// Finds a file in packages or on disk.
        /// </summary>
        /// <param name="file">The file path to find.</param>
        /// <param name="logNotFound">Whether to log if file is not found.</param>
        /// <returns>A tuple containing the path on disk, package, and package entry if found.</returns>
        public virtual (string? PathOnDisk, Package? Package, PackageEntry? PackageEntry) FindFile(string file, bool logNotFound = true)
        {
            // Check current package
            var entry = CurrentPackage == null ? null : FindEntry(CurrentPackage, file);

            if (entry != null)
            {
#if DEBUG_FILE_LOAD
                Logger.LogDebug("Loaded \"{File}\" from current vpk", file);
#endif

                return (null, CurrentPackage, entry);
            }

            foreach (var mapPackage in CurrentMapPackages)
            {
                entry = FindEntry(mapPackage.Package, file);

                if (entry != null)
                {
#if DEBUG_FILE_LOAD
                    Logger.LogDebug("Loaded \"{File}\" from map vpk \"{Package}\"", file, mapPackage.Package.FileName);
#endif

                    return (null, mapPackage.Package, entry);
                }
            }

            LoadPendingAddonDependencies();

            foreach (var (package, folder) in CurrentAddonSearchPaths)
            {
                if (package != null)
                {
                    entry = FindEntry(package, file);

                    if (entry != null)
                    {
#if DEBUG_FILE_LOAD
                        Logger.LogDebug("Loaded \"{File}\" from addon vpk \"{Package}\"", file, package.FileName);
#endif

                        return (null, package, entry);
                    }
                }
                else if (FindFileInFolder(folder!, file) is { } addonPath)
                {
#if DEBUG_FILE_LOAD
                    Logger.LogDebug("Loaded \"{File}\" from addon folder: \"{Path}\"", file, addonPath);
#endif

                    return (addonPath, null, null);
                }
            }

            // Check additional packages
            foreach (var package in CurrentGamePackages)
            {
                entry = FindEntry(package, file);

                if (entry != null)
                {
#if DEBUG_FILE_LOAD
                    Logger.LogDebug("Loaded \"{File}\" from preloaded vpk \"{Package}\"", file, package.FileName);
#endif

                    return (null, package, entry);
                }
            }

            // As a last resort, check on disk
            var path = FindFileOnDisk(file);

            if (path != null)
            {
                return (path, null, null);
            }

            if (logNotFound)
            {
                Logger.LogWarning("Failed to load \"{File}\"", file);
            }

#if DEBUG
            if (string.IsNullOrEmpty(file) || file == CompiledFileSuffix)
            {
                Logger.LogWarning("Empty string passed to file loader here: {StackTrace}", Environment.StackTrace);

#if DEBUG_FILE_LOAD
                System.Diagnostics.Debugger.Break();
#endif
            }

#endif

            return (null, null, null);
        }

        private void LoadPendingAddonDependencies()
        {
            if (!AddonDependenciesPending || (CurrentPackage == null && PreferredAddonFolderOnDisk == null))
            {
                return;
            }

            // Files are looked up in parallel, the addon lists must be complete before anyone searches them
            lock (AddonDependenciesLock)
            {
                if (AddonDependenciesPending)
                {
#if DEBUG_FILE_LOAD
                    Logger.LogDebug("Attempting to find addon dependencies");
#endif

                    LoadAddonDependencies();
                    AddonDependenciesPending = false;
                }
            }
        }

        /// <summary>
        /// Finds the files with a given name in any folder of the mounted packages. Loose files on disk are not searched.
        /// </summary>
        /// <param name="fileName">The file name with its extension and without a folder, such as <c>chair.vmdl_c</c>.</param>
        /// <returns>The full path of each match, in search order.</returns>
        public virtual IEnumerable<string> FindFilesByName(string fileName)
        {
            LoadPendingAddonDependencies();

            var extension = Path.GetExtension(fileName).TrimStart('.');
            var entries = EnumerateSearchedPackages().SelectMany(package => GetEntries(package, extension));
            return FindFilesByName(entries, fileName);
        }

        /// <summary>
        /// Finds the entries with a file name, in any folder.
        /// </summary>
        /// <param name="entries">Entries with the extension of the file name.</param>
        /// <param name="fileName">File name with extension, without a folder.</param>
        /// <returns>The full paths of the matching entries, without duplicates.</returns>
        public static IEnumerable<string> FindFilesByName(IEnumerable<PackageEntry> entries, string fileName)
        {
            var name = Path.GetFileNameWithoutExtension(fileName);

            return entries
                .Where(entry => entry.FileName.Equals(name, StringComparison.OrdinalIgnoreCase))
                .Select(static entry => entry.GetFullPath())
                .Distinct();
        }

        /// <summary>
        /// Loads a shader from disk by finding all its program files.
        /// </summary>
        protected virtual ShaderCollection LoadShaderFromDisk(string shaderName)
        {
            // Child contexts call this on their parent while holding only their own lock
            lock (CachedShadersLock)
            {
                if (!ShaderPackagesScanned)
                {
                    FindAndLoadShaderPackages();
                    ShaderPackagesScanned = true;
                }
            }

            var collection = new ShaderCollection();

            bool TryLoadShader(VcsProgramType programType, VcsPlatformType platformType, VcsShaderModelType modelType)
            {
                var shaderFile = new VfxProgramData();

                try
                {
                    var fileName = ShaderUtilHelpers.ComputeVCSFileName(shaderName, programType, platformType, modelType);
                    var path = Path.Join("shaders", "vfx", fileName);
                    var foundFile = FindFile(path, logNotFound: false);

                    if (foundFile.PathOnDisk != null)
                    {
                        shaderFile.Read(foundFile.PathOnDisk);
                    }
                    else if (foundFile.PackageEntry != null)
                    {
                        var stream = foundFile.Package!.GetMemoryMappedStreamIfPossible(foundFile.PackageEntry);
                        shaderFile.Read(fileName, stream);
                    }

                    if (shaderFile.VcsPlatformType == platformType)
                    {
                        collection.Add(shaderFile);
                        shaderFile = null;
                        return true;
                    }
                }
                finally
                {
                    shaderFile?.Dispose();
                }

                return false;
            }

            var selectedPlatformType = VcsPlatformType.Undetermined;
            var selectedModelType = VcsShaderModelType.Undetermined;

            for (var platformType = (VcsPlatformType)0; platformType < VcsPlatformType.Undetermined && selectedPlatformType == VcsPlatformType.Undetermined; platformType++)
            {
                for (var modelType = VcsShaderModelType._60; modelType > VcsShaderModelType._20; modelType--)
                {
                    if (TryLoadShader(VcsProgramType.Features, platformType, modelType))
                    {
                        selectedPlatformType = platformType;
                        selectedModelType = modelType;
                        break;
                    }
                }
            }

            if (selectedPlatformType == VcsPlatformType.Undetermined)
            {
                Logger.LogWarning("Failed to find shader \"{ShaderName}\"", shaderName);

                return collection;
            }

            for (var programType = VcsProgramType.VertexShader; programType < VcsProgramType.Undetermined; programType++)
            {
                TryLoadShader(programType, selectedPlatformType, selectedModelType);
            }

            return collection;
        }

        /// <inheritdoc/>
        public ShaderCollection LoadShader(string shaderName)
        {
            lock (CachedShadersLock)
            {
                if (CachedShaders.TryGetValue(shaderName, out var shader))
                {
                    return shader;
                }

                shader = LoadShaderFromDisk(shaderName);
                CachedShaders.Add(shaderName, shader);
                return shader;
            }
        }

        /// <inheritdoc/>
        public Stream? GetFileStream(string file)
        {
            var foundFile = FindFile(file);

            if (foundFile.PathOnDisk != null)
            {
                return File.Open(foundFile.PathOnDisk, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            }
            else if (foundFile.PackageEntry != null)
            {
                return foundFile.Package!.GetMemoryMappedStreamIfPossible(foundFile.PackageEntry);
            }
            else
            {
                return null;
            }
        }

        /// <inheritdoc/>
        public virtual Resource? LoadFileCompiled(string file) => LoadFile(string.Concat(file, CompiledFileSuffix));

        /// <inheritdoc/>
        public virtual Resource? LoadFile(string file)
        {
            var resource = new Resource
            {
                FileName = file,
            };
            Resource? resourceToReturn = null;

            try
            {
                var foundFile = FindFile(file);

                if (foundFile.PathOnDisk != null)
                {
                    resource.Read(foundFile.PathOnDisk);
                    resourceToReturn = resource;
                    resource = null;
                }
                else if (foundFile.PackageEntry != null)
                {
                    var stream = foundFile.Package!.GetMemoryMappedStreamIfPossible(foundFile.PackageEntry);
                    resource.Read(stream);
                    resourceToReturn = resource;
                    resource = null;
                }
            }
            finally
            {
                resource?.Dispose();
            }

            return resourceToReturn;
        }

        /// <inheritdoc/>
        /// <remarks>
        /// Read once and cached.
        /// </remarks>
        public IReadOnlyDictionary<uint, string> GetSurfacePropertyNames()
            => LazyInitializer.EnsureInitialized(ref SurfacePropertyNames, () => ReadSurfacePropertyNames(this));

        internal static IReadOnlyDictionary<uint, string> ReadSurfacePropertyNames(IFileLoader fileLoader)
        {
            const string FileName = "surfaceproperties/surfaceproperties.vsurf" + CompiledFileSuffix;

            using var stream = fileLoader.GetFileStream(FileName);

            if (stream == null)
            {
                return FrozenDictionary<uint, string>.Empty;
            }

            using var resource = new Resource();
            resource.Read(stream);

            if (resource.DataBlock is not BinaryKV3 kv3)
            {
                return FrozenDictionary<uint, string>.Empty;
            }

            var names = new Dictionary<uint, string>();

            foreach (var surface in kv3.Data.Root.GetArray("SurfacePropertiesList"))
            {
                var name = surface.GetStringProperty("surfacePropertyName");
                var hash = StringToken.Get(name);
                Debug.Assert(
                    hash == surface.GetUnsignedIntegerProperty("m_nameHash"),
                    "Surface property hash should be the same as the calculated one."
                );

                names.TryAdd(hash, name);
            }

            return names.ToFrozenDictionary();
        }

        /// <summary>
        /// Adds a disk path to the search paths.
        /// </summary>
        public bool AddDiskPathToSearch(string searchPath)
        {
            var success = ImmutableInterlocked.Update(ref CurrentGameSearchPaths, static (searchPaths, searchPath) => searchPaths.Contains(searchPath) ? searchPaths : searchPaths.Add(searchPath), searchPath);

            if (success)
            {
                Logger.LogInformation("Added folder \"{SearchPath}\" to game search paths", searchPath);
            }

            return success;
        }

        /// <summary>
        /// Removes a disk path from the search paths.
        /// </summary>
        public bool RemoveDiskPathFromSearch(string searchPath)
        {
            var success = ImmutableInterlocked.Update(ref CurrentGameSearchPaths, static (searchPaths, searchPath) => searchPaths.Remove(searchPath), searchPath);

            if (success)
            {
                Logger.LogInformation("Removed folder \"{SearchPath}\" from game search paths", searchPath);
            }

            return success;
        }

        /// <summary>
        /// Loads and adds a VPK package to the search paths.
        /// </summary>
        public Package AddPackageToSearch(string searchPath)
        {
            var package = ReadPackage(searchPath);

            AddPackageToSearch(package);

            return package;
        }

        /// <summary>
        /// Adds an already loaded package to the search paths.
        /// </summary>
        public void AddPackageToSearch(Package package)
        {
            // Replaced rather than mutated, because files are looked up in parallel while shader and spawn group packages
            // get mounted. Shader packages are mounted while this lock is already held by the shader load.
            lock (CachedShadersLock)
            {
                CurrentGamePackages = CurrentGamePackages.Add(package);
            }
        }

        /// <summary>
        /// Removes a package from the search paths.
        /// </summary>
        public bool RemovePackageFromSearch(Package package)
        {
            var addonSearchPath = new AddonSearchPath(package, null);

            if (CurrentAddonSearchPaths.Contains(addonSearchPath))
            {
                ImmutableInterlocked.Update(ref CurrentAddonSearchPaths, static (searchPaths, searchPath) => searchPaths.Remove(searchPath), addonSearchPath);
                return true;
            }

            lock (CachedShadersLock)
            {
                var packages = CurrentGamePackages;
                CurrentGamePackages = packages.Remove(package);
                return CurrentGamePackages.Length != packages.Length;
            }
        }

        /// <summary>
        /// Returns whether a package with the given VPK path is mounted, including <see cref="CurrentPackage"/>.
        /// </summary>
        /// <param name="searchPath">Path to the VPK, with or without the <c>_dir.vpk</c> suffix.</param>
        public bool IsPackageMounted(string searchPath)
        {
            ArgumentNullException.ThrowIfNull(searchPath);

            var packageName = GetFullPackageName(searchPath);

            if (IsSamePackageName(CurrentFileName, packageName))
            {
                return true;
            }

            foreach (var package in EnumerateSearchedPackages())
            {
                if (IsSamePackageName(package.FilePath, packageName))
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>
        /// Returns whether a package opened from the entry of the outer package is mounted, including <see cref="CurrentPackage"/>.
        /// </summary>
        private bool IsPackageMounted(Package outerPackage, PackageEntry entry)
        {
            foreach (var package in EnumerateSearchedPackages())
            {
                if (package is NestedPackage nested && IsSameEntry(nested.Parent, nested.ParentEntry, outerPackage, entry))
                {
                    return true;
                }
            }

            return false;
        }

        private static bool IsSamePackageName(string? path, string packageName)
            => path != null && string.Equals(GetFullPackageName(path), packageName, StringComparison.OrdinalIgnoreCase);

        private static string GetFullPackageName(string path) => Path.GetFullPath(PackageFileNames.GetPackageName(path));

        /// <summary>
        /// Returns whether two packages read the same file, or the same entry of the same package.
        /// </summary>
        private static bool IsSamePackage(Package package, Package other)
        {
            if (package == other)
            {
                return true;
            }

            if (package.FilePath is { } filePath)
            {
                return filePath.Equals(other.FilePath, StringComparison.OrdinalIgnoreCase);
            }

            return package is NestedPackage nested
                && other is NestedPackage otherNested
                && IsSameEntry(nested.Parent, nested.ParentEntry, otherNested.Parent, otherNested.ParentEntry);
        }

        private static bool IsSameEntry(Package package, PackageEntry entry, Package otherPackage, PackageEntry otherEntry)
            => entry == otherEntry || (entry.GetFullPath() == otherEntry.GetFullPath() && IsSamePackage(package, otherPackage));

        private IEnumerable<Package> EnumerateSearchedPackages()
        {
            if (CurrentPackage != null)
            {
                yield return CurrentPackage;
            }

            foreach (var package in EnumerateMountedPackages())
            {
                yield return package;
            }
        }

        private IEnumerable<Package> EnumerateMountedPackages()
        {
            foreach (var mapPackage in CurrentMapPackages)
            {
                yield return mapPackage.Package;
            }

            foreach (var searchPath in CurrentAddonSearchPaths)
            {
                if (searchPath.Package != null)
                {
                    yield return searchPath.Package;
                }
            }

            foreach (var package in CurrentGamePackages)
            {
                yield return package;
            }
        }

        /// <summary>
        /// Mounts a map package found through the search paths in front of every search path except
        /// <see cref="CurrentPackage"/>, the way the engine mounts a map: the map mounted last is searched first. Mounting a
        /// map package again moves it to the front. Every mount is released with <see cref="UnmountMapPackage"/>.
        /// </summary>
        /// <param name="mapPackagePath">Path of the map package in the search paths, such as <c>maps/de_dust2.vpk</c>.</param>
        /// <returns>Whether the map package was found.</returns>
        public bool TryMountMapPackage(string mapPackagePath)
        {
            ArgumentNullException.ThrowIfNull(mapPackagePath);

            lock (MapPackagesLock)
            {
                foreach (var mapPackage in CurrentMapPackages)
                {
                    if (mapPackage.Path.Equals(mapPackagePath, StringComparison.OrdinalIgnoreCase))
                    {
                        mapPackage.References++;
                        CurrentMapPackages = CurrentMapPackages.Remove(mapPackage).Insert(0, mapPackage);
                        return true;
                    }
                }

                var unmounted = UnmountedMapPackages.FindIndex(mapPackage => mapPackage.Path.Equals(mapPackagePath, StringComparison.OrdinalIgnoreCase));

                if (unmounted >= 0)
                {
                    var mapPackage = UnmountedMapPackages[unmounted];
                    UnmountedMapPackages.RemoveAt(unmounted);
                    mapPackage.References = 1;
                    CurrentMapPackages = CurrentMapPackages.Insert(0, mapPackage);
                    return true;
                }

                var (pathOnDisk, outerPackage, entry) = FindFile(mapPackagePath);

                if (pathOnDisk == null && entry == null)
                {
                    return false;
                }

                // The opened package, or one the game or an addon mounts, is searched already
                if (pathOnDisk != null ? IsPackageMounted(pathOnDisk) : IsPackageMounted(outerPackage!, entry!))
                {
                    return true;
                }

#pragma warning disable CA2000 // Disposed with the loader
                var package = pathOnDisk != null ? ReadPackage(pathOnDisk) : ReadInnerPackage(outerPackage!, entry!);
#pragma warning restore CA2000
                CurrentMapPackages = CurrentMapPackages.Insert(0, new MountedMapPackage(mapPackagePath, package));

                return true;
            }
        }

        /// <summary>
        /// Releases a mount of <see cref="TryMountMapPackage"/>. The package is removed from the search paths once every
        /// mount of it is released, but stays open until this loader is disposed, because resources loaded from it keep
        /// reading from its entry streams. Mounting it again reuses it.
        /// </summary>
        /// <param name="mapPackagePath">The path the map package was mounted with.</param>
        public void UnmountMapPackage(string mapPackagePath)
        {
            ArgumentNullException.ThrowIfNull(mapPackagePath);

            lock (MapPackagesLock)
            {
                foreach (var mapPackage in CurrentMapPackages)
                {
                    if (!mapPackage.Path.Equals(mapPackagePath, StringComparison.OrdinalIgnoreCase))
                    {
                        continue;
                    }

                    if (--mapPackage.References == 0)
                    {
                        CurrentMapPackages = CurrentMapPackages.Remove(mapPackage);
                        UnmountedMapPackages.Add(mapPackage);
                    }

                    return;
                }
            }
        }

        private NestedPackage ReadInnerPackage(Package outerPackage, PackageEntry entry)
        {
            Logger.LogInformation("Preloading vpk \"{InnerPath}\" from \"{Package}\"", entry.GetFullPath(), outerPackage.FileName);

            return NestedPackage.Open(outerPackage, entry);
        }

        /// <summary>
        /// Mounts a package of the game, unless it is mounted already.
        /// </summary>
        /// <returns>Whether the package is mounted. False for one that <see cref="ReadGamePackage"/> leaves out.</returns>
        private bool AddGamePackageToSearch(string searchPath)
        {
            if (IsPackageMounted(searchPath))
            {
                return true;
            }

            if (ReadGamePackage(searchPath) is not { } package)
            {
                return false;
            }

            AddPackageToSearch(package);
            return true;
        }

        /// <summary>
        /// Reads a package of the game or of an addon. Returns null for one that <see cref="SkipsUnreadablePackages"/> leaves out.
        /// </summary>
        private Package? ReadGamePackage(string searchPath)
        {
            try
            {
                return ReadPackage(searchPath);
            }
            catch (Exception e) when (SkipsUnreadablePackages && IsReadError(e))
            {
                Logger.LogError(e, "Failed to read vpk \"{SearchPath}\", which is left out", searchPath);
                return null;
            }
        }

        /// <summary>
        /// Returns whether <see cref="Package.Open"/> throws the error for a file that is damaged, locked or has an unknown format.
        /// </summary>
        private static bool IsReadError(Exception e)
            => e is IOException or UnauthorizedAccessException or InvalidDataException or FormatException or NotSupportedException;

        private Package ReadPackage(string searchPath)
        {
            Logger.LogInformation("Preloading vpk \"{SearchPath}\"", searchPath);

            return Package.Open(searchPath);
        }

        /// <summary>
        /// Mounts an addon vpk at <paramref name="index"/> of the addon search paths, which are searched before the game's own.
        /// </summary>
        /// <inheritdoc cref="AddGamePackageToSearch" path="/returns"/>
        private bool AddAddonPackageToSearch(string searchPath, int index)
        {
            if (IsPackageMounted(searchPath))
            {
                return true;
            }

            if (ReadGamePackage(searchPath) is not { } package)
            {
                return false;
            }

            var addonSearchPath = new AddonSearchPath(package, null);
            ImmutableInterlocked.Update(ref CurrentAddonSearchPaths, static (searchPaths, item) => searchPaths.Insert(item.Index, item.SearchPath), (Index: index, SearchPath: addonSearchPath));
            return true;
        }

        /// <summary>
        /// Mounts a loose addon folder at <paramref name="index"/> of the addon search paths, which are searched before the
        /// game's own, with the pak vpks inside it in front of the folder, the highest numbered first.
        /// </summary>
        private void AddAddonFolderToSearch(string folder, int index, CancellationToken cancellationToken = default)
        {
            folder = Path.GetFullPath(folder);

            foreach (var searchPath in CurrentAddonSearchPaths)
            {
                if (string.Equals(searchPath.Folder, folder, StringComparison.OrdinalIgnoreCase))
                {
                    return;
                }
            }

            var searchPaths = ImmutableArray.CreateBuilder<AddonSearchPath>();

            try
            {
                foreach (var vpk in PackageFileNames.EnumeratePakDirectoryFiles(folder).Reverse())
                {
                    cancellationToken.ThrowIfCancellationRequested();

                    if (!IsPackageMounted(vpk) && ReadGamePackage(vpk) is { } package)
                    {
                        searchPaths.Add(new AddonSearchPath(package, null));
                    }
                }

                cancellationToken.ThrowIfCancellationRequested();
            }
            catch
            {
                foreach (var searchPath in searchPaths)
                {
                    searchPath.Package!.Dispose();
                }

                throw;
            }

            searchPaths.Add(new AddonSearchPath(null, folder));

            ImmutableInterlocked.Update(ref CurrentAddonSearchPaths, static (current, item) => current.InsertRange(item.Index, item.SearchPaths), (Index: index, SearchPaths: searchPaths.ToImmutable()));
            Logger.LogInformation("Added addon folder \"{Folder}\" to search paths", folder);
        }

        private void FindAndLoadOfficialGameAddonPackage()
        {
            // The engine mounts an addon either from the official addons or from the local ones, never both
            if (CurrentFileName == null || CurrentGameOfficialAddonsPaths.Count == 0 || PreferredAddonFolderOnDisk != null)
            {
                return;
            }

            // Check if vpk with same file name exists in addons folder
            var fileName = CurrentPackage?.FileName is { } packageName ? Path.GetFileName(packageName) : Path.GetFileNameWithoutExtension(CurrentFileName);

            foreach (var officialAddonPath in CurrentGameOfficialAddonsPaths)
            {
                var addonFolder = Path.Combine(officialAddonPath, fileName);

                if (!Directory.Exists(addonFolder))
                {
                    continue;
                }

                if (PackageFileNames.FindAddonPackage(addonFolder, fileName) is { } vpk && AddAddonPackageToSearch(vpk, 0))
                {
                    break;
                }
            }
        }

        private void LoadAddonDependencies()
        {
            KVObject? addonInfo;

            try
            {
                addonInfo = ReadAddonInfo();
            }
            catch (Exception e)
            {
                Logger.LogWarning("Failed to read addoninfo.txt: {Error}", e.Message);
                return;
            }

            if (addonInfo == null || !addonInfo.TryGetValue("Dependencies", out var dependencies))
            {
                return;
            }

            // Each dependency goes in front of the previous one, all behind the addon itself
            var index = CurrentAddonSearchPaths.Length;

            // Dependencies are mounted directly, so their own dependencies are not followed
            foreach (var dependency in dependencies.Values)
            {
                var dependencyName = dependency.ToString();

                if (string.IsNullOrEmpty(dependencyName))
                {
                    continue;
                }

                if (ulong.TryParse(dependencyName, out var dependencyId))
                {
                    if (WorkshopContentFolder == null)
                    {
                        continue;
                    }

                    if (PackageFileNames.FindAddonPackage(Path.Join(WorkshopContentFolder, dependencyName), dependencyName) is { } vpk)
                    {
                        AddAddonPackageToSearch(vpk, index);
                    }
                    else
                    {
                        Logger.LogWarning("Addon dependency {DependencyId} is not installed", dependencyId);
                    }

                    continue;
                }

                // Non-numeric dependencies are local addon folders referenced by name (e.g. "steamvr_home") in the first addon root
                if (Path.GetFileName(dependencyName) != dependencyName || dependencyName is "." or "..")
                {
                    Logger.LogWarning("Ignoring addon dependency \"{Dependency}\", which is not a folder name", dependencyName);
                    continue;
                }

                if (CurrentGameAddonsPaths.FirstOrDefault() is { } addonsPath)
                {
                    var addonFolder = Path.Combine(addonsPath, dependencyName);

                    if (Directory.Exists(addonFolder))
                    {
                        AddAddonFolderToSearch(addonFolder, index);
                    }
                }
            }
        }

        private KVObject? ReadAddonInfo()
        {
            byte[] addonInfo;

            var entry = CurrentPackage == null ? null : FindEntry(CurrentPackage, AddonInfoTxt);

            if (entry != null)
            {
                CurrentPackage!.ReadEntry(entry, out addonInfo);
            }
            else if (PreferredAddonFolderOnDisk != null && FindFileInFolder(PreferredAddonFolderOnDisk, AddonInfoTxt) is { } addonInfoPath)
            {
                using var fileStream = File.Open(addonInfoPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                addonInfo = new byte[fileStream.Length];
                fileStream.ReadExactly(addonInfo);
            }
            else
            {
                return null;
            }

            // Older games write addoninfo.txt as KV1, newer ones as KV3
            var format = addonInfo.AsSpan().StartsWith("<!-- kv3"u8)
                ? KVSerializationFormat.KeyValues3Text
                : KVSerializationFormat.KeyValues1Text;

            using var stream = new MemoryStream(addonInfo);
            return KVSerializer.Create(format).Deserialize(stream);
        }

        private void FindAndLoadVpksInFolders(HashSet<string> folders, CancellationToken cancellationToken)
        {
            foreach (var folder in folders)
            {
                foreach (var vpk in PackageFileNames.EnumeratePakDirectoryFiles(folder))
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    AddGamePackageToSearch(vpk);
                }

                cancellationToken.ThrowIfCancellationRequested();
                AddDiskPathToSearch(folder);
            }
        }

        private string? FindFileOnDisk(string file)
        {
            foreach (var folder in CurrentGameSearchPaths)
            {
                var path = FindFileInFolder(folder, file);

                if (path != null)
                {
#if DEBUG_FILE_LOAD
                    Logger.LogDebug("Loaded \"{File}\" from disk: \"{Path}\"", file, path);
#endif

                    return path;
                }
            }

            return null;
        }

        private static string? FindFileInFolder(string folder, string file)
        {
            var path = Path.Join(folder, file);

            if (!File.Exists(path))
            {
                return null;
            }

            return Path.GetFullPath(path);
        }

        private void FindAndLoadShaderPackages()
        {
            foreach (var folder in CurrentGameSearchPaths)
            {
                for (var platformType = (VcsPlatformType)0; platformType < VcsPlatformType.Undetermined; platformType++)
                {
                    var shaderName = $"shaders_{platformType.ToString().ToLowerInvariant()}_dir.vpk";
                    var vpk = Path.Combine(folder, shaderName);

                    if (File.Exists(vpk) && AddGamePackageToSearch(vpk))
                    {
                        break; // One for each folder
                    }
                }
            }
        }
    }
}
