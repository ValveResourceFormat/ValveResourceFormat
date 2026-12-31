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
    private static readonly GuiLoggerAdapter FileLoaderLogger = new(nameof(GameFileLoader));

    private readonly TaskCompletionSource DisposalCompletion = new(TaskCreationOptions.RunContinuationsAsynchronously);

    /// <summary>Resources by path. Some have been disposed after their last use, and load again.</summary>
    private readonly ConcurrentDictionary<string, Resource> CachedResources = [];

    /// <summary>Number of contexts opened from this one that have not closed yet.</summary>
    private int Children;

    private bool WantsToBeDisposed;
    private bool Disposed;

    /// <summary>Path on disk, or the path of an entry in the package of <see cref="ParentGuiContext"/>.</summary>
    public string FileName { get; }

    /// <summary>Entry of the file in the package of <see cref="ParentGuiContext"/>, or null for a file on disk.</summary>
    public PackageEntry? Entry { get; }

    /// <summary>Context of the package or file that this file was opened from.</summary>
    public VrfGuiContext? ParentGuiContext { get; }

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

    /// <summary>Creates another context of the same file, which starts without the packages and resources of this one.</summary>
    public VrfGuiContext CreateCopy() => Entry == null ? new(FileName, ParentGuiContext) : new(Entry, ParentGuiContext!);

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

    /// <summary>Creates a renderer context with the current settings, for a viewer that closes before this context.</summary>
    public RendererContext CreateRendererContext() => new(this, new GuiLoggerAdapter(nameof(RendererContext)))
    {
        FieldOfView = Settings.Config.FieldOfView,
        ViewmodelFieldOfView = Settings.Config.ViewmodelFieldOfView,
        MaxTextureSize = Settings.Config.MaxTextureSize,
    };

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
    /// The first is relative to the Steam app, so that links work on other computers.
    /// </summary>
    private List<string> GetPackageChain()
    {
        var chain = new List<string>();

        for (var context = this; context != null; context = context.ParentGuiContext)
        {
            // An entry can have a rooted name too
            if (context.Entry == null && Path.IsPathRooted(context.FileName))
            {
                chain.Add(GetDisplayPath(context.FileName));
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
        ObjectDisposedException.ThrowIf(Disposed, this);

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
        if (Disposed)
        {
            return;
        }

        if (Children > 0)
        {
            WantsToBeDisposed = true;
            return;
        }

        Disposed = true;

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

            base.CurrentPackage?.Dispose();
        }
        finally
        {
            // Closes the packages of the game and the search paths
            base.Dispose(disposing: true);
        }
    }
}
