using System.Collections.Concurrent;
using System.Diagnostics;
using System.Threading;
using Microsoft.Extensions.Logging;
using OpenTK.Graphics.OpenGL;
using OpenTK.Windowing.Desktop;
using SkiaSharp;
using ValveResourceFormat;
using ValveResourceFormat.IO;
using ValveResourceFormat.Renderer;
using ValveResourceFormat.Renderer.Materials;
using ValveResourceFormat.TextureDecoders;
using static ValveResourceFormat.ResourceTypes.Texture;

namespace GUI.Types.GLViewers;

public class GLTextureDecoder : IHardwareTextureDecoder, IDisposable
{
    private readonly RendererContext RendererContext;
    private readonly BlockingCollection<DecodeRequest> decodeQueue = [];
    private readonly Lock threadStartupLock = new();
    private readonly Thread GLThread;
    private bool threadStarted;

    private NativeWindow? GLWindowContext;
    private GraphicsContext? GraphicsContext;
    private Framebuffer? Framebuffer;

    public GLTextureDecoder(ILogger logger)
    {
        using var loader = new GameFileLoader(null, null);
        RendererContext = new RendererContext(loader, logger);

        GLThread = new Thread(Initialize_NoExcept)
        {
            IsBackground = true,
            Name = nameof(GLTextureDecoder),
            Priority = ThreadPriority.AboveNormal,
        };
    }

    private record DecodeRequest(SKBitmap Bitmap, Resource Resource, int Mip, int Depth, CubemapFace Face, ChannelMapping Channels, TextureCodec DecodeFlags) : IDisposable
    {
        public ManualResetEvent DoneEvent { get; } = new(false);
        public bool Success { get; set; }

        public bool Wait(int timeout = Timeout.Infinite) => DoneEvent.WaitOne(timeout);

        public void MarkAsDone(bool successfully)
        {
            Success = successfully;
            if (!disposedValue)
            {
                DoneEvent.Set();
            }
        }

        private bool disposedValue;
        public void Dispose()
        {
            if (disposedValue)
            {
                return;
            }

            disposedValue = true;
            DoneEvent.Dispose();
            GC.SuppressFinalize(this);
        }
    }

    public void StartThread()
    {
        lock (threadStartupLock)
        {
            if (!threadStarted)
            {
                threadStarted = true;
                GLThread.Start();
            }
        }
    }

    public bool Decode(SKBitmap bitmap, Resource resource, uint depth, CubemapFace face, uint mipLevel, TextureCodec decodeFlags)
    {
        StartThread();

        if (!GLThread.IsAlive || decodeQueue.IsAddingCompleted)
        {
            return false;
        }

        using var request = new DecodeRequest(bitmap, resource, (int)mipLevel, (int)depth, face, ChannelMapping.RGBA, decodeFlags);

        try
        {
            decodeQueue.Add(request);
        }
        catch (InvalidOperationException)
        {
            // The thread exited between the liveness check and the add
            return false;
        }

        request.Wait();

        return request.Success;
    }

    private void Initialize_NoExcept()
    {
        try
        {
            Initialize();
        }
        catch (Exception e)
        {
            RendererContext.Logger.LogError(e, "GL context failure");
        }
        finally
        {
            decodeQueue.CompleteAdding();
            CleanupRequests();
            Dispose_ThreadResources();

            if (HardwareAcceleratedTextureDecoder.Decoder == this)
            {
                HardwareAcceleratedTextureDecoder.Decoder = null;
            }

            RendererContext.Logger.LogWarning("Decoder thread has exited, textures will be decoded in software");
        }
    }

    private void Initialize()
    {
        RendererContext.Logger.LogInformation("Initializing GPU texture decoder...");

        GLWindowContext = NativeWindowFactory.Create(new()
        {
            APIVersion = GLEnvironment.RequiredVersion,
            Flags = GLBaseControl.Flags | OpenTK.Windowing.Common.ContextFlags.Offscreen,
            StartVisible = false,
            StartFocused = false,
            ClientSize = new(4, 4),
            DepthBits = null,
            StencilBits = null,
            Title = "Source 2 Viewer Texture Decoder",
        });

        GraphicsContext = RendererContext.Device.CreateContext(new GLFWSurface(GLWindowContext.Context));
        GraphicsContext.Begin();

        GLEnvironment.Initialize(RendererContext.Logger);
        Framebuffer = Framebuffer.Prepare(nameof(GLTextureDecoder), 4, 4, 0, LDRFormat, null);
        Framebuffer.Initialize();
        Framebuffer.ClearMask = ClearBufferMask.ColorBufferBit;
        Framebuffer.ClearColor = new OpenTK.Mathematics.Color4(0, 0, 255, 255);

        foreach (var decodeRequest in decodeQueue.GetConsumingEnumerable())
        {
            try
            {
                var isDecoded = DecodeTexture(decodeRequest);
                decodeRequest.MarkAsDone(isDecoded);
            }
            catch (Exception e)
            {
                RendererContext.Logger.LogError(e, "Failed to decode texture \"{FileName}\" on the GPU", decodeRequest.Resource.FileName);
                decodeRequest.MarkAsDone(false);
            }
        }
    }

    private bool DecodeTexture(DecodeRequest request)
    {
        var inputTexture = RendererContext.MaterialLoader.LoadTexture(request.Resource);

        try
        {
            return DrawAndReadBack(request, inputTexture);
        }
        finally
        {
            inputTexture.Delete();
        }
    }

    private bool DrawAndReadBack(DecodeRequest request, RenderTexture inputTexture)
    {
        inputTexture.DefaultSampler = inputTexture.DefaultSampler.WithFilter(TextureMinFilter.NearestMipmapNearest, TextureMagFilter.Nearest);

        var framebufferFormat = request.Bitmap.ColorType switch
        {
            HalfHdrBitmapColorType => (ImageFormat?)ImageFormat.RGBA16161616F,
            HdrBitmapColorType => HDRFormat,
            DefaultBitmapColorType => LDRFormat,
            _ => null,
        };

        if (framebufferFormat == null)
        {
            RendererContext.Logger.LogWarning("Unsupported bitmap output type: {ColorType}", request.Bitmap.ColorType);
            return false;
        }

        Debug.Assert(Framebuffer != null);

        if (Framebuffer.ColorFormat != framebufferFormat)
        {
            Framebuffer.ChangeFormat(framebufferFormat, null);
        }

        Debug.Assert(Framebuffer.ColorFormat != null);

        // Render the texture at requested mip level size,
        // reading pixels back to the bitmap below will crop it
        var blockWidth = MathUtils.MipLevelSize(inputTexture.Width, request.Mip);
        var blockHeight = MathUtils.MipLevelSize(inputTexture.Height, request.Mip);

        if (Framebuffer.Width < blockWidth || Framebuffer.Height < blockHeight)
        {
            Framebuffer.Resize(blockWidth, blockHeight);
        }

        GraphicsContext.RenderState.SetViewport(0, 0, blockWidth, blockHeight);
        Framebuffer.BindAndClear(FramebufferTarget.DrawFramebuffer);
        GL.DepthMask(false);
        GL.Disable(EnableCap.DepthTest);

        var textureType = GetTextureTypeDefine(inputTexture.Target);
        var shader = RendererContext.ShaderLoader.LoadShader("texture_decode", (textureType, 1));

        shader.Use();

        shader.SetTexture(GetInputTextureSampler(inputTexture.Target), inputTexture);
        shader.SetUniform("g_vViewportSize", new Vector2(blockWidth, blockHeight));
        shader.SetUniform("g_vInputTextureSize", new Vector4(
            blockWidth, blockHeight, inputTexture.Depth, inputTexture.NumMipLevels
        ));
        shader.SetUniform("g_nSelectedMip", request.Mip);
        shader.SetUniform("g_nSelectedDepth", request.Depth);
        shader.SetUniform("g_nSelectedCubeFace", (int)request.Face);
        shader.SetUniform("g_nSelectedChannels", request.Channels.PackedValue);
        shader.SetUniform("g_nDecodeFlags", (int)request.DecodeFlags);

        // full screen triangle
        GL.BindVertexArray(RendererContext.MeshBufferCache.EmptyVAO);
        GL.DrawArrays(PrimitiveType.Triangles, 0, 3);

        var pixels = request.Bitmap.GetPixels();
        var isHdr = Framebuffer.ColorFormat != LDRFormat;
        var readFormat = isHdr ? Framebuffer.ColorFormat.Value : MaterialLoader.GetImageExportFormat(hdr: false);

        Framebuffer.Bind(FramebufferTarget.ReadFramebuffer);
        GL.ReadBuffer(ReadBufferMode.ColorAttachment0);

        GL.ReadPixels(
            0, 0,
            request.Bitmap.Width, request.Bitmap.Height,
            readFormat.ToGLPixelFormat(), readFormat.ToGLPixelType(),
            pixels
        );

        return true;
    }

    private void Dispose_ThreadResources()
    {
        if (GraphicsContext != null)
        {
            // Releases the bindless handles while the GL context is still current
            RendererContext.Dispose();
            GraphicsContext.End();
        }

        NativeWindowFactory.Destroy(GLWindowContext);
    }

    private void Exit()
    {
        GLWindowContext?.Close();  // signal the thread that it should exit
        decodeQueue.CompleteAdding();
        GLThread.Join(); // wait for the thread to exit
    }

    private void CleanupRequests()
    {
        foreach (var queuedRequest in decodeQueue)
        {
            queuedRequest.MarkAsDone(successfully: false);
            queuedRequest.Dispose();
        }
    }

    public void Dispose()
    {
        Dispose(true);
        GC.SuppressFinalize(this);
    }

    protected virtual void Dispose(bool disposing)
    {
        if (disposing)
        {
            Exit();
            decodeQueue.Dispose();
            RendererContext.Dispose();
            RendererContext.Logger.LogInformation("Decoder has been disposed");
        }
    }

    public static ImageFormat LDRFormat => GetPreferredFramebufferFormat(hdr: false);
    public static ImageFormat HDRFormat => GetPreferredFramebufferFormat(hdr: true);

    public static ImageFormat GetPreferredFramebufferFormat(bool hdr)
        => hdr ? ImageFormat.RGBA32323232F : ImageFormat.RGBA8888;

    public static string GetTextureTypeDefine(TextureTarget target) => target switch
    {
        TextureTarget.Texture2D => "S_TYPE_TEXTURE2D",
        TextureTarget.Texture3D => "S_TYPE_TEXTURE3D",
        TextureTarget.Texture2DArray => "S_TYPE_TEXTURE2DARRAY",
        TextureTarget.TextureCubeMap => "S_TYPE_TEXTURECUBEMAP",
        TextureTarget.TextureCubeMapArray => "S_TYPE_TEXTURECUBEMAPARRAY",
        _ => throw new UnexpectedMagicException("Unsupported texture type", (int)target, target.ToString())
    };

    /// <summary>Gets the <c>texture_decode</c> sampler of the type that reads <paramref name="target"/>.</summary>
    public static string GetInputTextureSampler(TextureTarget target) => target switch
    {
        TextureTarget.Texture2D => "g_tInputTexture2D",
        TextureTarget.Texture3D => "g_tInputTexture3D",
        TextureTarget.Texture2DArray => "g_tInputTexture2DArray",
        TextureTarget.TextureCubeMap => "g_tInputTextureCube",
        TextureTarget.TextureCubeMapArray => "g_tInputTextureCubeArray",
        _ => throw new UnexpectedMagicException("Unsupported texture type", (int)target, target.ToString())
    };
}
