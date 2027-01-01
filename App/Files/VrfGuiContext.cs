using System.Collections.Concurrent;
using System.Diagnostics.CodeAnalysis;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using ValvePak;
using ValveResourceFormat.App.Configuration;
using ValveResourceFormat.CompiledShader;
using ValveResourceFormat.IO;
using ValveResourceFormat.Renderer;
using ValveResourceFormat.UI.Base;

namespace ValveResourceFormat.App.Files;

/// <summary>
/// Loader for an opened file or package, which keeps all packages around that file open.
/// Each reader of a package has a child of its context, from the request until the read has ended.
/// A package closes with the last child. Created and disposed on the UI thread.
/// </summary>
internal sealed class VrfGuiContext : GameFileLoader
{
    /// <summary>Name of the asset info file of a game.</summary>
    private const string ToolsAssetInfoName = "readonly_tools_asset_info.bin";

    private static readonly GuiLoggerAdapter FileLoaderLogger = new(nameof(GameFileLoader));

    private readonly TaskCompletionSource DisposalCompletion = new(TaskCreationOptions.RunContinuationsAsynchronously);

    /// <summary>Resources by path. Some have been disposed after their last use, and load again.</summary>
    private readonly ConcurrentDictionary<string, Resource> CachedResources = [];

    /// <summary>Number of contexts opened from this one that have not closed yet.</summary>
    private int Children;

    private bool WantsToBeDisposed;

    /// <summary>Whether another context closes the package of this one.</summary>
    private bool KeepsPackageOpen;

    /// <summary>Result of <see cref="LoadToolsAssetInfoAsync"/>, or null before the first call.</summary>
    private Task<ToolsAssetInfo.ToolsAssetInfo?>? ToolsAssetInfoLoad;

    /// <summary>Path on disk, or the path of an entry in the package of <see cref="ParentGuiContext"/>. Stays when an editor renames the entry, until <see cref="UpdateFileName"/>.</summary>
    public string FileName { get; private set; }

    /// <summary>Entry of the file in the package of <see cref="ParentGuiContext"/>, or null for a file on disk.</summary>
    public PackageEntry? Entry { get; }

    /// <summary>Context of the package or file that this file was opened from.</summary>
    public VrfGuiContext? ParentGuiContext { get; }

    /// <summary>Outermost context that the file was opened from, or this one without a parent.</summary>
    public VrfGuiContext RootContext => ParentGuiContext?.RootContext ?? this;

    /// <summary>Package of this context, or of the closest parent that has one.</summary>
    public new Package? CurrentPackage
    {
        get => base.CurrentPackage ?? ParentGuiContext?.CurrentPackage;
        set => base.CurrentPackage = value;
    }

    /// <summary>
    /// Path of the file, as a <c>vpk:</c> link when it is inside of a package.
    /// </summary>
    public string DisplayPath
    {
        get
        {
            var chain = GetPackageChain();

            return chain.Count > 1 ? VpkLink.Create(chain) : chain[0];
        }
    }

    /// <summary>
    /// Builds the <c>vpk:</c> link to the package of this context, and the packages it is nested in.
    /// </summary>
    public string GetVpkLink() => VpkLink.Create(GetPackageChain());

    /// <summary>
    /// Builds the <c>vpk:</c> link to the package of this context for bookmarks.
    /// Starts with the full path on disk in place of a <c>steam:</c> path.
    /// </summary>
    /// <returns>Null when the package isn't on disk.</returns>
    public string? GetLocalVpkLink()
    {
        var chain = GetPackageChain(isPortable: false);
        return Path.IsPathRooted(chain[0]) ? VpkLink.Create(chain) : null;
    }

    /// <summary>
    /// File name followed by the chain of parent files it was opened from,
    /// with paths on disk made relative to their Steam app when they are inside of one.
    /// </summary>
    public string OpenedFromPath
    {
        get
        {
            var path = GetDisplayPath(FileName);

            for (var parentContext = ParentGuiContext; parentContext != null; parentContext = parentContext.ParentGuiContext)
            {
                path = $"{path} ← {GetDisplayPath(parentContext.FileName)}";
            }

            return path;
        }
    }

    /// <summary>Task that ends when the package of the context is closed. Closing waits for all child contexts.</summary>
    public Task DisposalCompleted => DisposalCompletion.Task;

    /// <summary>Whether the context closes or has closed, and can't get a child any more.</summary>
    public bool IsClosed { get; private set; }

    /// <summary>Creates the context of a file on disk, without reading files. <see cref="MountGameAndSearchPaths"/> finds the game later, while the file loads.</summary>
    /// <param name="fileName">Path on disk, or a path or link that <see cref="LinkedFile.FindAsync"/> takes.</param>
    /// <param name="parentGuiContext">Context that the file is opened from, which must not have closed yet, or null.</param>
    public VrfGuiContext(string fileName, VrfGuiContext? parentGuiContext) : base(null, fileName, FileLoaderLogger, mountGame: false)
    {
        FileName = fileName;
        ParentGuiContext = parentGuiContext;

        ParentGuiContext?.AddChild();
    }

    /// <summary>Creates the context of a file in a package, without reading files.</summary>
    /// <param name="entry">Entry of the file in the package.</param>
    /// <param name="packageContext">Context of the package, which must not have closed yet.</param>
    public VrfGuiContext(PackageEntry entry, VrfGuiContext packageContext) : this(entry.GetFullPath(), packageContext)
    {
        Entry = entry;
    }

    /// <summary>Changes <see cref="FileName"/> to the path that <see cref="Entry"/> has now.</summary>
    public void UpdateFileName() => FileName = Entry!.GetFullPath();

    /// <summary>Creates another context of the same file, which starts without the packages and resources of this one.</summary>
    public VrfGuiContext CreateCopy() => Entry == null ? new(FileName, ParentGuiContext) : new(Entry, ParentGuiContext!);

    /// <summary>Creates a child of the same file, which shares the package and has resources of its own.</summary>
    public VrfGuiContext CreateChild() => new(FileName, this) { CurrentPackage = CurrentPackage, KeepsPackageOpen = true };

    /// <summary>Opens the package that the file is. The context closes the package.</summary>
    public Package OpenPackage()
    {
        var package = Entry != null
            ? NestedPackage.Open(ParentGuiContext!.CurrentPackage!, Entry)
            : Package.Open(FileName);

        CurrentPackage = package;
        return package;
    }

    /// <summary>Opens the file, in a way that lets other programs change or delete one on disk.</summary>
    public Stream OpenFile()
    {
        if (Entry == null)
        {
            return new FileStream(FileName, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        }

        return ParentGuiContext!.CurrentPackage!.GetMemoryMappedStreamIfPossible(Entry);
    }

    /// <summary>
    /// Mounts the game of a file on disk, and then <see cref="AppConfig.GameSearchPaths"/>.
    /// Can take seconds, so call while the file loads, before searching for other files.
    /// Does nothing for a file in a package, which uses the game of the package.
    /// </summary>
    /// <param name="cancellationToken">Token that stops the search. Packages mounted until then close with the context.</param>
    public void MountGameAndSearchPaths(CancellationToken cancellationToken)
    {
        if (Entry != null)
        {
            return;
        }

        try
        {
            MountGame(cancellationToken);
        }
        catch (Exception e) when (!cancellationToken.IsCancellationRequested)
        {
            // The file still opens without the packages of the game
            Log.Error(nameof(VrfGuiContext), $"Failed to mount the game of \"{FileName}\": {e}");
        }

        foreach (var path in Settings.Config.GameSearchPaths.OrderByDescending(IsGameInfo).ThenByDescending(static path => PackagePath.IsPackage(path)))
        {
            cancellationToken.ThrowIfCancellationRequested();

            try
            {
                if (IsGameInfo(path))
                {
                    FindAndLoadSearchPaths(path, cancellationToken);
                }
                else if (PackagePath.IsPackage(path))
                {
                    AddPackageToSearch(path);
                }
                else
                {
                    AddDiskPathToSearch(path);
                }
            }
            catch (Exception e) when (!cancellationToken.IsCancellationRequested)
            {
                // The other paths still count
                Log.Error(nameof(VrfGuiContext), $"Failed to add search path: {e}");
            }
        }

        cancellationToken.ThrowIfCancellationRequested();

        static bool IsGameInfo(string path) => path.EndsWith("gameinfo.gi", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// Reads the asset info of the game in the folder of this package, or in the one above. The first call starts the read, and all get the same task.
    /// The read goes on when a caller stops waiting, and doesn't keep the package open.
    /// </summary>
    /// <param name="jobs">Owner of the job, which must not belong to a tab.</param>
    /// <returns>Task that ends with null without such a file, and with the error of a file that can't be read.</returns>
    public Task<ToolsAssetInfo.ToolsAssetInfo?> LoadToolsAssetInfoAsync(JobOwner jobs)
    {
        if (ToolsAssetInfoLoad != null)
        {
            return ToolsAssetInfoLoad;
        }

        var completion = new TaskCompletionSource<ToolsAssetInfo.ToolsAssetInfo?>(TaskCreationOptions.RunContinuationsAsynchronously);
        ToolsAssetInfoLoad = completion.Task;

        // The asset info of a game doesn't list the files of a map package inside of another one. A new package is in no folder.
        if (CurrentPackage is NestedPackage || !Path.IsPathRooted(FileName))
        {
            completion.SetResult(null);
            return completion.Task;
        }

        jobs.Start("Load asset info", async job =>
        {
            try
            {
                completion.SetResult(await job.RunLong(ReadToolsAssetInfo));
            }
            catch (Exception e) when (!job.IsCancelled)
            {
                completion.SetException(e);
            }
        });

        return completion.Task;
    }

    private ToolsAssetInfo.ToolsAssetInfo? ReadToolsAssetInfo()
    {
        var folder = Path.GetDirectoryName(FileName);
        var path = Path.Join(folder, ToolsAssetInfoName);

        if (!File.Exists(path))
        {
            path = Path.Join(Path.GetDirectoryName(folder), ToolsAssetInfoName);
        }

        if (!File.Exists(path))
        {
            return null;
        }

        var assetInfo = new ToolsAssetInfo.ToolsAssetInfo();
        assetInfo.Read(path);
        return assetInfo;
    }

    /// <summary>Creates a renderer context with the current settings, for a viewer that closes before this context.</summary>
    public RendererContext CreateRendererContext() => new(this, new GuiLoggerAdapter(nameof(RendererContext)))
    {
        FieldOfView = Settings.Config.FieldOfView,
        ViewmodelFieldOfView = Settings.Config.ViewmodelFieldOfView,
        MaxTextureSize = Settings.Config.MaxTextureSize,
    };

    /// <inheritdoc/>
    protected internal override PackageEntry? FindEntry(Package package, string file)
        => package is EditedPackage edited ? edited.Find(file) : base.FindEntry(package, file);

    /// <inheritdoc/>
    protected internal override IReadOnlyList<PackageEntry> GetEntries(Package package, string extension)
        => package is EditedPackage edited ? edited.ListFiles(extension) : base.GetEntries(package, extension);

    /// <summary>Gets the path and the <see cref="PackageEntry.TypeName"/> of a file in <see cref="CurrentPackage"/>. Any thread can call this, also while an editor renames the file.</summary>
    public (string Path, string TypeName) GetPathAndType(PackageEntry file)
        => CurrentPackage is EditedPackage edited ? edited.GetPathAndType(file) : (file.GetFullPath(), file.TypeName);

    /// <inheritdoc/>
    /// <remarks>Searches in this context and then in the parents. Only the last one logs a missing file.</remarks>
    public override (string? PathOnDisk, Package? Package, PackageEntry? PackageEntry) FindFile(string file, bool logNotFound = true)
    {
        var found = base.FindFile(file, logNotFound && ParentGuiContext == null);

        if (ParentGuiContext == null || found.PathOnDisk != null || found.PackageEntry != null)
        {
            return found;
        }

        return ParentGuiContext.FindFile(file, logNotFound);
    }

    /// <summary>
    /// Finds a file that the content of another file names, here and then in the parents.
    /// A full path is only looked for on disk. Any thread can call this.
    /// </summary>
    /// <param name="file">Path of the file, tried with <c>_c</c> at the end first, and then as it is.</param>
    /// <returns>Null for a missing file, and for a path on the network.</returns>
    public FoundFile? FindFileWithContext(string file)
    {
        if (LinkedFile.IsNetworkOrDevicePath(file))
        {
            Log.Warn(nameof(VrfGuiContext), $"Refusing to open the network or device path \"{file}\".");
            return null;
        }

        return FindExactFile(file + CompiledFileSuffix) ?? FindExactFile(file);
    }

    /// <summary>Finds a file under only one name, here and then in the parents.</summary>
    private FoundFile? FindExactFile(string file)
    {
        if (Path.IsPathRooted(file))
        {
            return File.Exists(file) ? new FoundFile(this, file, null, null) : null;
        }

        var (pathOnDisk, package, entry) = base.FindFile(file);

        if (pathOnDisk != null || entry != null)
        {
            return new FoundFile(this, pathOnDisk, package, entry);
        }

        return ParentGuiContext?.FindExactFile(file);
    }

    /// <summary>Creates the context of a found file. A file in a package gets a parent for that package, and one on disk stands alone.</summary>
    /// <param name="found">Result of <see cref="FindFileWithContext"/>, whose context must not have closed yet.</param>
    public static VrfGuiContext Create(FoundFile found)
    {
        if (found.PathOnDisk != null)
        {
            return new VrfGuiContext(found.PathOnDisk, null);
        }

#pragma warning disable CA2000 // The context of the package closes with its last child
        return new VrfGuiContext(found.Entry!, GetPackageContext(found.Package!, found.Context));
#pragma warning restore CA2000
    }

    /// <summary>
    /// Gets the context of a package that another context has opened or mounted.
    /// Creates a child for a mounted package, and for each nested one, which closes with the last file inside.
    /// </summary>
    private static VrfGuiContext GetPackageContext(Package package, VrfGuiContext context)
    {
        if (context.CurrentPackage == package)
        {
            return context;
        }

#pragma warning disable CA2000 // The context of the package closes with its last child
        var packageContext = package is NestedPackage nested
            ? new VrfGuiContext(nested.ParentEntry, GetPackageContext(nested.Parent, context))
            : new VrfGuiContext(package.FilePath ?? package.FileName!, context);
#pragma warning restore CA2000

        packageContext.CurrentPackage = package;
        packageContext.KeepsPackageOpen = true;
        packageContext.WantsToBeDisposed = true;
        return packageContext;
    }

    /// <inheritdoc/>
    public override IEnumerable<string> FindFilesByName(string fileName)
    {
        var paths = base.FindFilesByName(fileName);

        return ParentGuiContext == null ? paths : paths.Concat(ParentGuiContext.FindFilesByName(fileName)).Distinct();
    }

    /// <inheritdoc/>
    /// <remarks>A resource stays open for the next call, until the context closes or the caller disposes it.</remarks>
    public override Resource? LoadFile(string file)
    {
        file = file.Replace('\\', '/');

        if (CachedResources.TryGetValue(file, out var resource) && resource.Reader != null)
        {
            return resource;
        }

        var loaded = base.LoadFile(file);

        if (loaded == null)
        {
            return null;
        }

        resource = CachedResources.AddOrUpdate(file, loaded, (_, cached) => cached.Reader != null ? cached : loaded);

        // Another thread has loaded the same file meanwhile
        if (resource != loaded)
        {
            loaded.Dispose();
        }

        return resource;
    }

    /// <inheritdoc/>
    protected override GameFileLoader? GameInfoFallback => ParentGuiContext;

    /// <inheritdoc/>
    protected override bool SkipsUnreadablePackages => true;

    /// <inheritdoc/>
    /// <remarks>Only the top context mounts the packages with the shaders of the game.</remarks>
    protected override ShaderCollection LoadShaderFromDisk(string shaderName)
    {
        if (ParentGuiContext != null)
        {
            return ParentGuiContext.LoadShaderFromDisk(shaderName);
        }

        return base.LoadShaderFromDisk(shaderName);
    }

    /// <summary>
    /// File names from the file on disk down to this file, each inside of the package before.
    /// Contexts above the file on disk only opened that file, and are left out.
    /// </summary>
    /// <param name="isPortable">Whether the first is relative to the Steam app, so that links work on other computers.</param>
    private List<string> GetPackageChain(bool isPortable = true)
    {
        var chain = new List<string>();

        for (var context = this; context != null; context = context.ParentGuiContext)
        {
            // An entry can have a rooted name too
            if (context.Entry == null && Path.IsPathRooted(context.FileName))
            {
                var path = isPortable ? GetDisplayPath(context.FileName) : context.FileName;
                chain.Add(path);
                break;
            }

            chain.Add(context.FileName);
        }

        chain.Reverse();

        return chain;
    }

    /// <summary>
    /// Converts a path on disk to a portable <c>steam:&lt;appid&gt;/&lt;path&gt;</c> path when it is inside of an installed Steam app.
    /// </summary>
    public static string GetDisplayPath(string path)
        => Path.IsPathRooted(path) ? GameFolderLocator.GetSteamAppPath(path, InstalledSteamGames.Games) ?? path : path;

    private void AddChild()
    {
        ObjectDisposedException.ThrowIf(IsClosed, this);

        Children++;
    }

    private void RemoveChild()
    {
        Children--;

        if (Children == 0 && WantsToBeDisposed)
        {
            Dispose();
        }
    }

    [SuppressMessage("Usage", "CA2215:Dispose methods should call base class dispose", Justification = "Deferred to CloseAsync, which runs in the background")]
    protected override void Dispose(bool disposing)
    {
        if (IsClosed)
        {
            return;
        }

        if (Children > 0)
        {
            WantsToBeDisposed = true;
            return;
        }

        IsClosed = true;
        ToolsAssetInfoLoad = null;

        // Without an owner that can cancel the job, because the files have to close
        new JobOwner().Start($"Close {FileName}", CloseAsync);
    }

    private async Task CloseAsync(Job job)
    {
        try
        {
            await job.Run(CloseFiles);
        }
        finally
        {
            ParentGuiContext?.RemoveChild();
            DisposalCompletion.SetResult();
        }
    }

    private void CloseFiles()
    {
        try
        {
            foreach (var resource in CachedResources.Values)
            {
                resource.Dispose();
            }

            if (!KeepsPackageOpen)
            {
                base.CurrentPackage?.Dispose();
            }
        }
        finally
        {
            // Closes the packages of the game and the search paths
            base.Dispose(disposing: true);

            // A closed context still searches loose files, and must not find entries of the package
            base.CurrentPackage = null;
        }
    }
}
