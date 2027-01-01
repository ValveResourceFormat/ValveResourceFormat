using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using OpenTK.Graphics.OpenGL;
using SkiaSharp;
using ValveResourceFormat.App.Files;
using ValveResourceFormat.App.Platform;
using ValveResourceFormat.CompiledShader;
using ValveResourceFormat.IO;
using ValveResourceFormat.Renderer;
using ValveResourceFormat.Renderer.Buffers;
using ValveResourceFormat.Renderer.Shaders;
using ValveResourceFormat.UI.Core;
using ValveResourceFormat.UI.Drawing;
using ValveResourceFormat.UI.Text;

namespace ValveResourceFormat.App.Drawing;

/// <summary>Draws all windows with one OpenGL context. UI thread only.</summary>
internal sealed class UiRenderer : IDisposable
{
    /// <summary>Members of <see cref="DrawRect"/> in order, with the attribute names of the shader.</summary>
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
        new VertexAttribute("flFADE_WIDTH", DXGI_FORMAT.R32_FLOAT),
        new VertexAttribute("vTEXTURE_ORIGIN", DXGI_FORMAT.R32G32_FLOAT),
        new VertexAttribute("vTEXTURE_SIZE", DXGI_FORMAT.R32G32_FLOAT),
        new VertexAttribute("nTEXTURE", DXGI_FORMAT.R32_UINT));

    private readonly IPlatform Platform;
    private readonly GameFileLoader FileLoader;
    private readonly RendererContext RendererContext;
    private readonly GraphicsContext GraphicsContext;

    private readonly Shader RectShader;
    private readonly StreamingVertexBuffer RectBuffer;
    private readonly int RectVertexArray;

    private readonly AtlasTexture Glyphs;
    private readonly AtlasTexture ColorGlyphs;
    private readonly ImageTextures Images = new();

    /// <summary>Framebuffer that each frame is drawn into, stored with the top row first.</summary>
    private readonly Framebuffer Backbuffer;
    private readonly FlippedPresenter Presenter;

    /// <param name="platform">Platform that presents the frames.</param>
    /// <param name="window">Window whose context draws all windows.</param>
    /// <param name="fonts">Fonts that all windows are painted with.</param>
    public UiRenderer(IPlatform platform, PlatformWindow window, Fonts fonts)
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

        Glyphs = new AtlasTexture(fonts.CoverageAtlas, ImageFormat.R8_UNORM, nameof(Glyphs));
        ColorGlyphs = new AtlasTexture(fonts.ColorAtlas, ImageFormat.RGBA8888, nameof(ColorGlyphs));

        var size = window.Size;
        Backbuffer = Framebuffer.Prepare(nameof(UiRenderer), size.Width, size.Height, 0, ImageFormat.RGBA8888, null);
        Backbuffer.ClearMask = ClearBufferMask.ColorBufferBit;
        Backbuffer.Initialize();

        Presenter = new FlippedPresenter(RendererContext);
        RendererContext.ShaderLoader.LinkLoadedShaders();
    }

    /// <summary>Draws and presents a frame, then returns replaced pictures to the viewers.</summary>
    /// <param name="window">Window that shows the frame.</param>
    /// <param name="drawList">Content of the window.</param>
    /// <returns>Whether the frame was presented. False when the window was resized meanwhile.</returns>
    public bool Present(PlatformWindow window, DrawList drawList)
    {
        Draw(drawList);
        Presenter.Present(Backbuffer);

        var isPresented = Platform.SwapBuffers(window, drawList.Size);

        if (isPresented)
        {
            window.OnPresented(drawList.Size, drawList.TitleBar);
        }

        foreach (var shown in drawList.Viewports)
        {
            ((ViewerPictures)shown.Viewport).GiveBack(shown.Place.Size);
        }

        return isPresented;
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
        RectShader.SetTexture("g_tGlyphs", Glyphs.Update());
        RectShader.SetTexture("g_tColorGlyphs", ColorGlyphs.Update());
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
                var picture = batch.Source switch
                {
                    IViewport viewport => (RenderTexture?)viewport.Picture,
                    Image image => Images.Get(image),
                    _ => null,
                };

                // Bind the texture again in each frame, or writes of the viewer context may not be visible
                RectShader.SetTexture("g_tPicture", picture);
                GL.DrawArraysInstancedBaseInstance(PrimitiveType.TriangleStrip, 0, 4, batch.Count, batch.First);
            }
        }

        Images.DeleteUnused();
    }

    /// <summary>Draws a frame and reads the pixels back for automation. Waits for the GPU.</summary>
    public SKBitmap ReadPixels(DrawList drawList)
    {
        Draw(drawList);
        return Backbuffer.ReadBitmap();
    }

    public void Dispose()
    {
        Glyphs.Delete();
        ColorGlyphs.Delete();
        Images.Delete();
        VertexArray.Delete(RectVertexArray);
        RectBuffer.Delete();
        Backbuffer.Delete();
        RendererContext.Dispose();
        FileLoader.Dispose();
        GraphicsContext.End();
        Platform.ReleaseContext();
    }
}
