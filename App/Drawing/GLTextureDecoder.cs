using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using OpenTK.Graphics.OpenGL;
using SkiaSharp;
using ValveResourceFormat.App.Files;
using ValveResourceFormat.App.Platform;
using ValveResourceFormat.CompiledShader;
using ValveResourceFormat.IO;
using ValveResourceFormat.Renderer;
using ValveResourceFormat.Renderer.Materials;
using ValveResourceFormat.ResourceTypes;
using ValveResourceFormat.TextureDecoders;
using ValveResourceFormat.Utils;

namespace ValveResourceFormat.App.Drawing;

/// <summary>Decodes textures on the graphics card for all other threads, one after another. Once the thread has ended, the library decodes in software.</summary>
[SuppressMessage("Design", "CA1001:Types that own disposable fields should be disposable", Justification = "Disposed in DisposeGraphics")]
internal sealed class GLTextureDecoder : GLThread, IHardwareTextureDecoder
{
    private Framebuffer? Framebuffer;

    /// <param name="platform">Platform that creates the hidden window of the OpenGL context.</param>
    public GLTextureDecoder(IPlatform platform)
#pragma warning disable CA2000 // Disposed in DisposeGraphics
        : base(platform, new RendererContext(new GameFileLoader(null, null), new GuiLoggerAdapter(nameof(RendererContext))))
#pragma warning restore CA2000
    {
    }

    protected override void LogStart() => RendererContext.Logger.LogInformation("Initializing GPU texture decoder...");

    protected override void LogFailure()
    {
        RendererContext.Logger.LogError(Error, "GL context failure");
        RendererContext.Logger.LogWarning("Decoder thread has exited, textures will be decoded in software");
    }

    protected override void Load()
    {
        Framebuffer = Framebuffer.Prepare(nameof(GLTextureDecoder), 4, 4, 0, ImageFormat.BGRA8888, null);
        Framebuffer.Initialize();
    }

    protected override void Draw(bool hasRunWork)
    {
    }

    protected override void DisposeGraphics()
    {
        Framebuffer?.Delete();
        RendererContext.FileLoader.Dispose();
    }

    /// <inheritdoc/>
    /// <remarks>Blocks until the texture is decoded. Never call on the main thread, which creates the window of the decoder.</remarks>
    public bool Decode(SKBitmap bitmap, Resource resource, uint depth, Texture.CubemapFace face, uint mipLevel, TextureCodec decodeFlags)
    {
        var request = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        Queue.Post(() => request.SetResult(TryDecode(bitmap, resource, (int)depth, (int)face, (int)mipLevel, decodeFlags)));

        // A closed queue drops the request. Until the end, the thread can still write into the bitmap.
        Task.WaitAny(request.Task, Ended);
        return request.Task.IsCompleted && request.Task.Result;
    }

    private bool TryDecode(SKBitmap bitmap, Resource resource, int depth, int face, int mipLevel, TextureCodec decodeFlags)
    {
        ImageFormat? format = bitmap.ColorType switch
        {
            Texture.HalfHdrBitmapColorType => ImageFormat.RGBA16161616F,
            Texture.HdrBitmapColorType => ImageFormat.RGBA32323232F,
            Texture.DefaultBitmapColorType => ImageFormat.BGRA8888,
            _ => null,
        };

        if (format == null)
        {
            RendererContext.Logger.LogWarning("Unsupported bitmap output type: {ColorType}", bitmap.ColorType);
            return false;
        }

        try
        {
            var texture = RendererContext.MaterialLoader.LoadTexture(resource);

            try
            {
                Draw(texture, format.Value, depth, face, mipLevel, decodeFlags);
            }
            finally
            {
                texture.Delete();
            }

            Read(bitmap, format.Value);
            return true;
        }
        catch (Exception e)
        {
            RendererContext.Logger.LogError(e, "Failed to decode texture \"{FileName}\" on the GPU", resource.FileName);
            return false;
        }
    }

    /// <summary>Draws a mip level in the original size into <see cref="Framebuffer"/>, with the padding of the stored blocks.</summary>
    private void Draw(RenderTexture texture, ImageFormat format, int depth, int face, int mipLevel, TextureCodec decodeFlags)
    {
        Debug.Assert(Framebuffer != null);

        texture.SetFiltering(TextureMinFilter.NearestMipmapNearest, TextureMagFilter.Nearest);

        if (Framebuffer.ColorFormat != format)
        {
            Framebuffer.ChangeFormat(format, null);
        }

        var width = MathUtils.MipLevelSize(texture.Width, mipLevel);
        var height = MathUtils.MipLevelSize(texture.Height, mipLevel);

        if (Framebuffer.Width < width || Framebuffer.Height < height)
        {
            Framebuffer.Resize(width, height);
        }

        GraphicsContext.RenderState.SetViewport(0, 0, width, height);
        Framebuffer.BindAndClear(FramebufferTarget.DrawFramebuffer);

        using var scope = GraphicsContext.RenderState.Scope(depthTest: false, depthWrite: false);

        var shader = RendererContext.ShaderLoader.LoadShader("texture_decode", (GetTextureTypeDefine(texture.Target), 1));
        shader.Use();
        shader.SetTexture("g_tInputTexture", texture);
        shader.SetUniform("g_vViewportSize", new Vector2(width, height));
        shader.SetUniform("g_vInputTextureSize", new Vector4(width, height, texture.Depth, texture.NumMipLevels));
        shader.SetUniform("g_nSelectedMip", mipLevel);
        shader.SetUniform("g_nSelectedDepth", depth);
        shader.SetUniform("g_nSelectedCubeFace", face);
        shader.SetUniform("g_nSelectedChannels", ChannelMapping.RGBA.PackedValue);
        shader.SetUniform("g_nDecodeFlags", (int)decodeFlags);

        GL.BindVertexArray(RendererContext.MeshBufferCache.EmptyVAO);
        GL.DrawArrays(PrimitiveType.Triangles, 0, 3);
    }

    /// <summary>Reads the upper left part of <see cref="Framebuffer"/> in the size of a bitmap, which cuts off the padding.</summary>
    private void Read(SKBitmap bitmap, ImageFormat format)
    {
        Debug.Assert(Framebuffer != null);

        Framebuffer.Bind(FramebufferTarget.ReadFramebuffer);
        GL.ReadPixels(0, 0, bitmap.Width, bitmap.Height, format.ToGLPixelFormat(), format.ToGLPixelType(), bitmap.GetPixels());
    }

    /// <summary>Gets the static combo of the shader <c>texture_decode</c> for a kind of texture.</summary>
    public static string GetTextureTypeDefine(TextureTarget target) => target switch
    {
        TextureTarget.Texture2D => "S_TYPE_TEXTURE2D",
        TextureTarget.Texture3D => "S_TYPE_TEXTURE3D",
        TextureTarget.Texture2DArray => "S_TYPE_TEXTURE2DARRAY",
        TextureTarget.TextureCubeMap => "S_TYPE_TEXTURECUBEMAP",
        TextureTarget.TextureCubeMapArray => "S_TYPE_TEXTURECUBEMAPARRAY",
        _ => throw new UnexpectedMagicException("Unsupported texture type", (int)target, target.ToString()),
    };
}
