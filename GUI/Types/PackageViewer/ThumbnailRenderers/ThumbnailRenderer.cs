using System.Diagnostics;
using System.Drawing;
using System.Threading;
using GUI.Utils;
using Microsoft.Extensions.Logging;
using OpenTK.Graphics.OpenGL;
using OpenTK.Windowing.Common;
using OpenTK.Windowing.Desktop;
using ValvePak;
using ValveResourceFormat;
using ValveResourceFormat.Renderer;
using ValveResourceFormat.Renderer.Materials;
using ValveResourceFormat.Renderer.SceneEnvironment;

namespace GUI.Types.PackageViewer.ThumbnailRenderers;

internal enum ThumbnailSizes : int
{
    Tiny = 24,
    Small = 64,
    Medium = 128,
    Big = 192,
    Huge = 256,
}

internal abstract class ThumbnailRenderer : IDisposable
{
    protected Renderer? SceneRenderer;
    private Framebuffer? framebuffer;
    private Framebuffer? outputFramebuffer;
    private TextRenderer? textRenderer;
    private RendererContext? RendererContext;
    private NativeWindow? NativeWindow;
    private GraphicsContext? graphicsContext;
    private bool disposed;

    public bool Loaded { get; private set; }

    public virtual void SetResource(Resource resource)
    {

    }

    public void Load(VrfGuiContext context)
    {
        Loaded = true;

        var nativeWindowSettings = new NativeWindowSettings()
        {
            APIVersion = GLEnvironment.RequiredVersion,
            Vsync = VSyncMode.Adaptive,
            WindowBorder = WindowBorder.Hidden,
            WindowState = WindowState.Normal,
            Title = "Thumbnail Renderer",
            Flags = ContextFlags.ForwardCompatible,
            Profile = ContextProfile.Core,
            StartVisible = false,
            StartFocused = false,
        };

        NativeWindow = GLViewers.NativeWindowFactory.Create(nativeWindowSettings);
        RendererContext = new RendererContext(context, VrfGuiContext.Logger);

        graphicsContext = RendererContext.Device.CreateContext(new GLViewers.GLFWSurface(NativeWindow.Context));
        graphicsContext.Begin();

        try
        {
            LoadRenderer();
        }
        finally
        {
            graphicsContext.End();
        }
    }

    private void LoadRenderer()
    {
        Debug.Assert(RendererContext != null);

        GLEnvironment.Initialize(RendererContext.Logger);
        GLEnvironment.SetDefaultRenderState();

        SceneRenderer = new Renderer(RendererContext);

        // We have few textures here, so prefer streaming them to end
        RendererContext.TextureStreaming.Mode = TextureStreamingMode.Immediate;

        SceneRenderer.Camera.SetFromQAngle(new Vector3(20f, 225f, 0f));

        RendererContext.Logger.LogInformation("Loading scene...");

        // Needed for Scene.Update
        textRenderer = new TextRenderer(RendererContext, SceneRenderer.Camera);
        textRenderer.Load();

        SceneRenderer.Postprocess.Load(4);

        framebuffer = Framebuffer.Prepare("MainFramebuffer", 4, 4, 4,
            ImageFormat.RGBA16161616F,
            ImageFormat.D16);
        framebuffer.Initialize();

        // The framebuffer of a hidden window has undefined contents, so the thumbnail is read from this one
        outputFramebuffer = Framebuffer.Prepare("ThumbnailOutput", 4, 4, 0, ImageFormat.RGBA8888, null);
        outputFramebuffer.Initialize();

        SceneRenderer.Initialize();
        SceneRenderer.MainFramebuffer = framebuffer;

        SceneRenderer.LoadRendererResources();

        using var stream = Program.Assembly.GetManifestResourceStream("GUI.Utils.industrial_sunset_puresky.vtex_c");
        Debug.Assert(stream != null);

        using var resource = new Resource()
        {
            FileName = "vrf_default_cubemap.vtex_c"
        };
        resource.Read(stream);

        Renderer.LoadDefaultLighting(SceneRenderer.Scene, resource);

        var post = new ScenePostProcessVolume(SceneRenderer.Scene)
        {
            HasBloom = true,
            IsMaster = true,
            BloomSettings = new BloomSettings
            {
                BlendMode = BloomBlendType.BLOOM_BLEND_SCREEN,
                BloomStartValue = 1,
                ScreenBloomStrength = 0.584f,
                BloomThreshold = 1.972f,
                BloomThresholdWidth = 2.364f
            }
        };

        SceneRenderer.Scene.PostProcessInfo.AddPostProcessVolume(post);
    }

    private Bitmap ReadPixelsToBitmap()
    {
        Debug.Assert(outputFramebuffer is not null, "Output framebuffer is not created.");

        using var bitmap = new SkiaSharp.SKBitmap(outputFramebuffer.Width, outputFramebuffer.Height, SkiaSharp.SKColorType.Bgra8888, SkiaSharp.SKAlphaType.Opaque);

        outputFramebuffer.Bind(FramebufferTarget.ReadFramebuffer);
        GL.ReadPixels(0, 0, outputFramebuffer.Width, outputFramebuffer.Height, PixelFormat.Bgra, PixelType.UnsignedByte, bitmap.GetPixels());

        return bitmap.ToBitmap();
    }

    public static Resource? LoadResourceFromPackageEntry(VrfGuiContext context, PackageEntry entry)
    {
        var stream = context.CurrentPackage!.GetMemoryMappedStreamIfPossible(entry);

        if (stream == null)
        {
            return null;
        }

        var resource = new Resource { FileName = entry.GetFullPath() };
        resource.Read(stream);

        return resource;
    }

    public virtual Bitmap? Render(PackageEntry entry, VrfGuiContext context, ThumbnailSizes thumbnailSize, CancellationToken cancellationToken)
    {
        Debug.Assert(SceneRenderer != null);

        using var resource = LoadResourceFromPackageEntry(context, entry);

        if (resource == null)
        {
            return null;
        }

        Debug.Assert(graphicsContext != null, "GraphicsContext is not created.");

        graphicsContext.Begin();

        try
        {
            return RenderResource(resource, thumbnailSize);
        }
        finally
        {
            graphicsContext.End();
        }
    }

    private Bitmap? RenderResource(Resource resource, ThumbnailSizes thumbnailSize)
    {
        Debug.Assert(NativeWindow != null, "NativeWindow is not created.");
        Debug.Assert(RendererContext != null, "RendererContext is not created.");
        Debug.Assert(SceneRenderer != null, "SceneRenderer is not loaded.");
        Debug.Assert(framebuffer is not null, "Framebuffer is not created.");
        Debug.Assert(outputFramebuffer is not null, "Output framebuffer is not created.");
        Debug.Assert(textRenderer != null, "TextRenderer is not created.");

        SceneRenderer.Clear();

        var size = (int)thumbnailSize;

        // Before the resource is set, because setting it frames the camera on what it loaded, and framing
        // it against the previous thumbnail's aspect ratio picks the wrong distance
        SceneRenderer.Camera.SetViewportSize(size, size);

        SetResource(resource);

        // Creates lighting buffers, spatial sets, etc.
        SceneRenderer.Scene.Initialize();

        RendererContext.MaxTextureSize = size;
        GraphicsContext.RenderState.SetViewport(0, 0, size, size);
        framebuffer.Resize(size, size);
        outputFramebuffer.Resize(size, size);

        NativeWindow.MakeCurrent();

        var updateContext = new Scene.UpdateContext
        {
            Camera = SceneRenderer.Camera,
            TextRenderer = textRenderer,
            Timestep = 0,
        };

        SceneRenderer.Update(updateContext);

        GL.ClearColor(Color.Green);
        GL.Clear(ClearBufferMask.ColorBufferBit | ClearBufferMask.DepthBufferBit);

        SceneRenderer.Render(framebuffer);
        SceneRenderer.PostprocessRender(framebuffer, outputFramebuffer);

        textRenderer.Render(SceneRenderer.Camera);

        return ReadPixelsToBitmap();
    }

    public void Dispose()
    {
        Dispose(true);
        GC.SuppressFinalize(this);
    }

    protected virtual void Dispose(bool disposing)
    {
        if (disposed)
        {
            return;
        }

        if (disposing)
        {
            graphicsContext?.Begin();

            try
            {
                SceneRenderer?.Dispose();
                RendererContext?.Dispose();
            }
            finally
            {
                graphicsContext?.End();
            }

            GLViewers.NativeWindowFactory.Destroy(NativeWindow);
        }

        Loaded = false;
        disposed = true;
    }
}
