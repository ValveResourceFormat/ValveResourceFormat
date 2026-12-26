using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using OpenTK.Graphics.OpenGL;
using SkiaSharp;
using Source2Viewer.Files;
using Source2Viewer.Platform;
using Source2Viewer.UI.Drawing;
using ValveResourceFormat;
using ValveResourceFormat.CompiledShader;
using ValveResourceFormat.IO;
using ValveResourceFormat.Renderer;
using ValveResourceFormat.Renderer.Buffers;
using ValveResourceFormat.Renderer.Shaders;

namespace Source2Viewer.Drawing;

/// <summary>Draws the frames of all windows with one OpenGL context. Belongs to the UI thread.</summary>
internal sealed class UiRenderer : IDisposable
{
    /// <summary>The members of <see cref="DrawRect"/> in their order, with the names that the shader has for them.</summary>
    private static readonly VertexInputLayout RectLayout = new(
        Unsafe.SizeOf<DrawRect>(),
        new VertexAttribute("vPLACE", DXGI_FORMAT.R32G32B32A32_FLOAT),
        new VertexAttribute("vCLIP", DXGI_FORMAT.R32G32B32A32_FLOAT),
        new VertexAttribute("vCOLOR_TOP_LEFT", DXGI_FORMAT.R8G8B8A8_UNORM),
        new VertexAttribute("vCOLOR_TOP_RIGHT", DXGI_FORMAT.R8G8B8A8_UNORM),
        new VertexAttribute("vCOLOR_BOTTOM_LEFT", DXGI_FORMAT.R8G8B8A8_UNORM),
        new VertexAttribute("vCOLOR_BOTTOM_RIGHT", DXGI_FORMAT.R8G8B8A8_UNORM),
        new VertexAttribute("vRADII", DXGI_FORMAT.R32G32B32A32_FLOAT),
        new VertexAttribute("flLINE_WIDTH", DXGI_FORMAT.R32_FLOAT),
        new VertexAttribute("vTEXTURE_ORIGIN", DXGI_FORMAT.R32G32_FLOAT),
        new VertexAttribute("nTEXTURE", DXGI_FORMAT.R32_UINT));

    private readonly IPlatform Platform;
    private readonly GameFileLoader FileLoader;
    private readonly RendererContext RendererContext;
    private readonly GraphicsContext GraphicsContext;

    private readonly Shader RectShader;
    private readonly StreamingVertexBuffer RectBuffer;
    private readonly int RectVertexArray;

    /// <summary>Framebuffer that each frame is drawn into, with the top row first.</summary>
    private readonly Framebuffer Backbuffer;
    private readonly FlippedPresenter Presenter;

    /// <param name="platform">The platform that presents the frames.</param>
    /// <param name="window">The window whose context draws all windows from now on.</param>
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

        RectShader = RendererContext.ShaderLoader.LoadShader("ui");
        RectBuffer = new StreamingVertexBuffer(nameof(DrawRect));
        RectVertexArray = RectLayout.CreateVertexArray(nameof(DrawRect), RectBuffer.Handle, instanceDivisor: 1);
        RectBuffer.AttachTo(RectVertexArray, RectLayout.Stride);

        var size = window.Size;
        Backbuffer = Framebuffer.Prepare(nameof(UiRenderer), size.Width, size.Height, 0, ImageFormat.RGBA8888, null);
        Backbuffer.ClearMask = ClearBufferMask.ColorBufferBit;
        Backbuffer.Initialize();

        Presenter = new FlippedPresenter(RendererContext);
        RendererContext.ShaderLoader.LinkLoadedShaders();
    }

    /// <summary>Draws a whole frame, presents it, and gives the old pictures back to the viewers that show in it.</summary>
    /// <param name="window">The window that shows the frame.</param>
    /// <param name="drawList">Content of the window.</param>
    /// <param name="titleBar">Title bar in that content.</param>
    public void Present(PlatformWindow window, DrawList drawList, TitleBar titleBar)
    {
        Draw(drawList);
        Presenter.Present(Backbuffer);
        Platform.SwapBuffers(window);

        window.OnPresented(drawList.Size, titleBar);

        foreach (var shown in drawList.Viewports)
        {
            ((ViewerPictures)shown.Viewport).GiveBack(shown.Place.Size);
        }
    }

    /// <summary>Draws a frame into <see cref="Backbuffer"/>.</summary>
    private void Draw(DrawList drawList)
    {
        var size = drawList.Size;

        Backbuffer.Resize(size.Width, size.Height);
        Backbuffer.BindAndClear();
        GraphicsContext.RenderState.SetViewport(0, 0, size.Width, size.Height);

        RectBuffer.Upload(MemoryMarshal.AsBytes(drawList.Rects));

        RectShader.Use();
        RectShader.SetUniform("g_vWindowSize", new Vector2(size.Width, size.Height));
        VertexArray.Bind(RectVertexArray, RectShader);

        using (GraphicsContext.RenderState.Scope(
            cullMode: RsCullMode.None,
            depthTest: false,
            depthWrite: false,
            blend: true,
            srcBlend: RsBlendMode.One,
            dstBlend: RsBlendMode.InvSrcAlpha,
            framebufferSrgb: false))
        {
            foreach (var batch in drawList.Batches)
            {
                // What another context has written into a texture is only sure to be there after this one binds it again
                RectShader.SetTexture("g_tPicture", (RenderTexture?)batch.Viewport?.Picture);
                GL.DrawArraysInstancedBaseInstance(PrimitiveType.TriangleStrip, 0, 4, batch.Count, batch.First);
            }
        }
    }

    /// <summary>Draws a frame and reads it back as the window shows it. Waits for the GPU, so only automation calls it.</summary>
    public SKBitmap ReadPixels(DrawList drawList)
    {
        Draw(drawList);

        var bitmap = new SKBitmap(Backbuffer.Width, Backbuffer.Height, SKColorType.Bgra8888, SKAlphaType.Opaque);

        Backbuffer.Bind(FramebufferTarget.ReadFramebuffer);
        GL.ReadPixels(0, 0, Backbuffer.Width, Backbuffer.Height, PixelFormat.Bgra, PixelType.UnsignedByte, bitmap.GetPixels());

        return bitmap;
    }

    public void Dispose()
    {
        VertexArray.Delete(RectVertexArray);
        RectBuffer.Delete();
        Backbuffer.Delete();
        RendererContext.Dispose();
        FileLoader.Dispose();
        GraphicsContext.End();
        Platform.ReleaseContext();
    }
}
