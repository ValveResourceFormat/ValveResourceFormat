using System.Collections.Concurrent;
using System.Diagnostics.CodeAnalysis;
using System.Threading;
using Microsoft.Extensions.Logging;
using ValveResourceFormat.IO;
using ValveResourceFormat.Renderer.Materials;
using ValveResourceFormat.ResourceTypes.ModelAnimation;

namespace ValveResourceFormat.Renderer;

/// <summary>
/// Shared context containing loaders and caches used by the renderer.
/// </summary>
public class RendererContext : IDisposable
{
    /// <summary>
    /// Logger for diagnostic messages.
    /// </summary>
    public ILogger Logger { get; }

    /// <summary>
    /// Game file loader for loading resources from packages.
    /// </summary>
    public GameFileLoader FileLoader { get; }

    /// <summary>
    /// Information lookup from compiled shaders (.vcs).
    /// </summary>
    public ShaderDataProvider ShaderDataProvider { get; }

    /// <summary>
    /// Owns the GPU objects created for this renderer. Creation goes through the static methods on
    /// <see cref="GraphicsDevice"/> rather than through this property.
    /// </summary>
    public GraphicsDevice Device { get; }

    /// <summary>
    /// Material and texture loader and cache.
    /// </summary>
    public MaterialLoader MaterialLoader { get; }

    /// <summary>
    /// Background loader for textures.
    /// </summary>
    public TextureStreamingHelper TextureStreaming { get; }

    /// <summary>
    /// Shader compiler and cache.
    /// </summary>
    public ShaderLoader ShaderLoader { get; }

    /// <summary>
    /// GPU mesh buffer and vertex array object cache.
    /// </summary>
    public GPUMeshBufferCache MeshBufferCache { get; }

    /// <summary>
    /// Sound playback for everything loaded through this context.
    /// </summary>
    public Sound Sound { get; } = new();

    private bool disposed;

    /// <summary>
    /// Maximum texture mip size to load in <see cref="MaterialLoader"/>.
    /// </summary>
    public int MaxTextureSize { get; set; } = int.MaxValue;

    /// <summary>
    /// Main camera field of view, in horizontal degrees at a 4:3 aspect ratio.
    /// See <see cref="Camera.FieldOfView"/>.
    /// </summary>
    public float FieldOfView { get; set; } = 90.0f;

    /// <summary>
    /// First-person viewmodel field of view, in horizontal degrees at a 4:3 aspect ratio.
    /// </summary>
    public float ViewmodelFieldOfView { get; set; } = 64.0f;

    /// <summary>
    /// Holds the morph composites of every mesh loaded through this context.
    /// </summary>
    public MorphCompositeAtlas MorphAtlas { get; }

    /// <summary>
    /// Holds the sheet sequences of every texture the particle renderers of this context draw.
    /// </summary>
    internal Particles.ParticleSheetCache ParticleSheets { get; } = new();

    internal ConcurrentDictionary<string, Lazy<List<AnimationBase>>> ModelAnimations { get; } = new();

    /// <summary>
    /// Whether scene nodes simulate across the thread pool, published by the renderer each frame.
    /// </summary>
    public bool ParallelSimulation { get; set; } = true;

    /// <summary>Gets or sets the seconds the renderer has been running.</summary>
    public float Uptime { get; set; }

    /// <summary>Gets the global render attributes.</summary>
    public RenderAttributes GlobalRenderAttributes { get; } = new();

    /// <summary>
    /// Initializes a new renderer context.
    /// </summary>
    /// <param name="fileLoader">Game file loader for resource access.</param>
    /// <param name="logger">Logger for diagnostic output.</param>
    public RendererContext(GameFileLoader fileLoader, ILogger logger)
    {
        FileLoader = fileLoader;
        ShaderDataProvider = new ShaderDataProvider(fileLoader, logger: logger);
        Logger = logger;
        Device = GraphicsDevice.Create();

        TextureStreaming = new TextureStreamingHelper(this);
        MaterialLoader = new MaterialLoader(this);
        ShaderLoader = new ShaderLoader(this);
        MeshBufferCache = new GPUMeshBufferCache(this);
        MorphAtlas = new MorphCompositeAtlas(this);
    }

    /// <summary>Releases the context and deletes all of its GPU objects. Call it, or <see cref="CancelLoading"/>, before the GL context goes away.</summary>
    public void Dispose()
    {
        Dispose(disposing: true);
        GC.SuppressFinalize(this);
    }

    /// <summary>
    /// Releases resources owned by the context.
    /// </summary>
    /// <param name="disposing">True to release managed resources.</param>
    protected virtual void Dispose(bool disposing)
    {
        if (!disposing || disposed)
        {
            return;
        }

        CancelLoading();

        disposed = true;

        TextureStreaming.CancelAllStreaming();

        if (GraphicsContext.CurrentOrNull != null)
        {
            // DeleteRemainingObjects would leave the fences of the staging buffer
            TextureStreaming.DeleteStaging();
        }

        ShaderLoader?.Dispose();
        MorphAtlas.Dispose();
        Device.DeleteSamplers();
        Device.DeleteRemainingObjects(Logger);
    }

    // Outlive Dispose: the loader wait runs off the UI thread after teardown and reads these fields.
    [SuppressMessage("Usage", "CA2213:Disposable fields should be disposed", Justification = "Outlives Dispose so WaitForLoadingToStop still works after it")]
    private readonly CancellationTokenSource loadCancellation = new();

    [SuppressMessage("Usage", "CA2213:Disposable fields should be disposed", Justification = "Outlives Dispose so WaitForLoadingToStop still works after it")]
    private readonly ManualResetEventSlim loadIdle = new(true);
    private readonly Lock loadLock = new();
    private int loadsInFlight;

    private static readonly TimeSpan LoadStopTimeout = TimeSpan.FromSeconds(1);

    /// <summary>Cancels loading on this context.</summary>
    public CancellationToken CancellationToken => loadCancellation.Token;

    /// <summary>Marks loading in progress until the returned scope is disposed.</summary>
    /// <remarks>
    /// Don't hold the scope over an <see langword="await"/> on the thread of a viewer without <c>ConfigureAwait(false)</c>.
    /// The code after it never runs once the viewer closes, and <see cref="WaitForLoadingToStop"/> would wait for it.
    /// </remarks>
    public IDisposable BeginLoading()
    {
        lock (loadLock)
        {
            loadsInFlight++;

            if (loadsInFlight == 1)
            {
                loadIdle.Reset();
            }
        }

        return new LoadScope(this);
    }

    /// <summary>Stops loading for good, waiting only for texture streaming reads already writing to GPU mapped memory.</summary>
    public void CancelLoading()
    {
        if (!disposed)
        {
            loadCancellation.Cancel();
            TextureStreaming.CancelReads();
        }
    }

    /// <summary>Waits for everything reading resources to stop, returning whether it did.</summary>
    /// <param name="timeout">
    /// Longest wait for the loads, and again for the texture streaming reads. One second when <see langword="null"/>,
    /// without a limit for <see cref="Timeout.InfiniteTimeSpan"/>.
    /// </param>
    public bool WaitForLoadingToStop(TimeSpan? timeout = null)
    {
        var longestWait = timeout ?? LoadStopTimeout;
        var stopped = loadIdle.Wait(longestWait);

        if (!stopped)
        {
            Logger.LogWarning("Loading did not stop within {Timeout}, carrying on without it", longestWait);
        }

        TextureStreaming.DrainPendingLoads(longestWait);

        return stopped;
    }

    private sealed class LoadScope(RendererContext context) : IDisposable
    {
        public void Dispose()
        {
            lock (context.loadLock)
            {
                context.loadsInFlight--;

                if (context.loadsInFlight == 0)
                {
                    context.loadIdle.Set();
                }
            }
        }
    }
}
