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
    private static readonly Color4 Background = new(236, 236, 236, 255);
    private static readonly Color4 TitleBarBackground = new(218, 218, 218, 255);
    private static readonly Color4 MinimizeBackground = new(170, 170, 170, 255);
    private static readonly Color4 MaximizeBackground = new(99, 161, 255, 255);
    private static readonly Color4 CloseBackground = new(240, 20, 20, 255);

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
        var titleBar = TitleBar.Create(size.Width, window.Scale);

        Draw(size, titleBar);
        Presenter.Present(Backbuffer);
        Platform.SwapBuffers(window);

        window.OnPresented(size, titleBar);
    }

    /// <summary>Draws a frame into <see cref="Backbuffer"/>.</summary>
    private void Draw(Size size, TitleBar titleBar)
    {
        Backbuffer.Resize(size.Width, size.Height);
        Backbuffer.BindAndClear();

        using (GraphicsContext.RenderState.ScopeDynamic(scissorTest: true))
        {
            Fill(new Rectangle(0, 0, size.Width, titleBar.Height), TitleBarBackground);
            Fill(titleBar.Minimize, MinimizeBackground);
            Fill(titleBar.Maximize, MaximizeBackground);
            Fill(titleBar.Close, CloseBackground);
        }
    }

    /// <summary>Fills a rectangle of the bound framebuffer. Needs the scissor test.</summary>
    private static void Fill(Rectangle rectangle, Color4 color)
    {
        GraphicsContext.RenderState.SetScissor(rectangle.X, rectangle.Y, rectangle.Width, rectangle.Height);
        GL.ClearColor(color);
        GL.Clear(ClearBufferMask.ColorBufferBit);
    }

    /// <summary>Draws a frame and reads it back as the window shows it. Waits for the GPU, so only automation calls it.</summary>
    public SKBitmap ReadWindowPixels(PlatformWindow window)
    {
        var size = window.Size;
        Draw(size, TitleBar.Create(size.Width, window.Scale));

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
