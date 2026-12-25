using System.Drawing;
using OpenTK.Graphics.OpenGL;
using OpenTK.Mathematics;
using SkiaSharp;
using Source2Viewer.Files;
using Source2Viewer.Platform;
using ValveResourceFormat.CompiledShader;
using ValveResourceFormat.IO;
using ValveResourceFormat.Renderer;

namespace Source2Viewer.Drawing;

/// <summary>Draws the frames of all windows with one OpenGL context. Belongs to the UI thread.</summary>
internal sealed class UiRenderer : IDisposable
{
    private static readonly Color4 Background = new(218, 218, 218, 255);

    private readonly IPlatform Platform;
    private readonly GameFileLoader FileLoader;
    private readonly RendererContext RendererContext;
    private readonly GraphicsContext GraphicsContext;

    /// <summary>The frame, with the top row first.</summary>
    private readonly Framebuffer Backbuffer;
    private readonly FlippedPresenter Presenter;

    /// <param name="platform">Presents the frames.</param>
    /// <param name="window">Its context draws all windows from now on.</param>
    public UiRenderer(IPlatform platform, PlatformWindow window)
    {
        Platform = platform;
        Platform.MakeCurrent(window);
        GL.LoadBindings(new PlatformBindings(platform));

        FileLoader = new GameFileLoader(null, null);
        RendererContext = new RendererContext(FileLoader, new GuiLoggerAdapter(nameof(RendererContext)));
        GraphicsContext = RendererContext.Device.CreateContext();
        GraphicsContext.Begin();
        GLContextSetup.Initialize(RendererContext.Logger);

        var size = window.Size;
        Backbuffer = Framebuffer.Prepare(nameof(UiRenderer), size.Width, size.Height, 0, ImageFormat.RGBA8888, null);
        Backbuffer.ClearColor = Background;
        Backbuffer.ClearMask = ClearBufferMask.ColorBufferBit;
        Backbuffer.Initialize();

        Presenter = new FlippedPresenter(RendererContext);
        RendererContext.ShaderLoader.LinkLoadedShaders();
    }

    /// <summary>Draws a whole frame and presents it.</summary>
    public void Present(PlatformWindow window)
    {
        var size = window.Size;

        Draw(size);
        Presenter.Present(Backbuffer);
        Platform.SwapBuffers(window);

        window.OnPresented(size);
    }

    /// <summary>Draws a frame into <see cref="Backbuffer"/>.</summary>
    private void Draw(Size size)
    {
        Backbuffer.Resize(size.Width, size.Height);
        Backbuffer.BindAndClear();
    }

    /// <summary>Draws a frame and reads it back as the window shows it. Waits for the GPU, so only automation calls it.</summary>
    public SKBitmap ReadWindowPixels(PlatformWindow window)
    {
        Draw(window.Size);

        var bitmap = new SKBitmap(Backbuffer.Width, Backbuffer.Height, SKColorType.Bgra8888, SKAlphaType.Opaque);

        Backbuffer.Bind(FramebufferTarget.ReadFramebuffer);
        GL.ReadPixels(0, 0, Backbuffer.Width, Backbuffer.Height, PixelFormat.Bgra, PixelType.UnsignedByte, bitmap.GetPixels());

        return bitmap;
    }

    public void Dispose()
    {
        Backbuffer.Delete();
        RendererContext.Dispose();
        FileLoader.Dispose();
        GraphicsContext.End();
        Platform.ReleaseContext();
    }
}
