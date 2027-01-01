using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.IO;
using System.Threading.Tasks;
using OpenTK.Graphics.OpenGL;
using SkiaSharp;
using ValveResourceFormat.App.Drawing;
using ValveResourceFormat.App.Files;
using ValveResourceFormat.CompiledShader;
using ValveResourceFormat.Renderer;
using ValveResourceFormat.Renderer.Materials;
using ValveResourceFormat.Renderer.Shaders;
using ValveResourceFormat.ResourceTypes;
using ValveResourceFormat.TextureDecoders;

namespace ValveResourceFormat.App.Viewers;

/// <summary>Viewer for a texture, an image, a vector image, or the color correction of a post processing file.</summary>
[SuppressMessage("Design", "CA1001:Types that own disposable fields should be disposable", Justification = "Disposed in DisposeGraphics")]
internal sealed class GLTextureViewer : GLFlatViewer
{
    /// <summary>Limits of the zoom, as the size of the longer side in pixels of the display.</summary>
    private const float SmallestSide = 25.6f;
    private const float LargestSide = 12800f;

    private enum CubemapProjection
    {
        None,
        Equirectangular,
    }

    private enum TextureFilter
    {
        Point,
        Linear,
    }

    /// <summary>Names of <see cref="Sampling"/>.</summary>
    public static readonly string[] SamplingNames = Enum.GetNames<TextureFilter>();

    /// <summary>Resource with the picture, or null for an image file.</summary>
    private readonly Resource? File;

    /// <summary>Decoded image file, or null for any other file. Disposed after the upload.</summary>
    private readonly SKBitmap? Bitmap;

    /// <summary>Texture of a resource, or null for any other content.</summary>
    public Texture? TextureData => File?.DataBlock as Texture;

    /// <summary>Whether the picture is from a resource, and not from an image file.</summary>
    public bool IsResource => File != null;

    /// <summary>Whether the user can choose <see cref="Channels"/> and <see cref="Sampling"/>.</summary>
    public bool HasChannels => File?.DataBlock is not PostProcessing;

    /// <summary>Vector image that the texture is a drawing of, or null for any other content. One of a resource is there once <see cref="GLThread.Loaded"/> has completed.</summary>
    public UntrustedSvg? Svg { get; private set; }

    /// <summary>Uploaded picture, or null before the first drawing of a <see cref="Svg"/>.</summary>
    private RenderTexture? Texture;
    private Shader? Shader;

    /// <summary>Whether the colors of <see cref="Texture"/> are multiplied by alpha.</summary>
    private bool IsPremultiplied;

    /// <summary>Zoom of the last drawing of <see cref="Svg"/>.</summary>
    private float DrawnZoom;

    /// <summary>Size of a single image in pixels, without the padding of the stored texture.</summary>
    private Vector2 ImageSize;

    /// <summary>Part of the stored texture that the image fills, from 0 to 1.</summary>
    private Vector2 UvScale = Vector2.One;

    private ChannelChoice ChosenChannels = ChannelChoice.Opaque;
    private TextureFilter Filter;
    private CubemapProjection Projection;
    private TextureCodec DecodeFlags;

    /// <summary>Number of images beside each other. Always 1 for a panorama, which can't be separated.</summary>
    private int ImageCount => Projection == CubemapProjection.None ? ChosenChannels.ImageCount : 1;

    /// <summary>Zoom at the end of the glide. 1 shows a pixel of the texture on each pixel of the display.</summary>
    public ViewerValue<float> Zoom { get; }

    /// <summary>Zoom at which <see cref="Svg"/> has to be drawn again, or null while the texture has the right size.</summary>
    public ViewerValue<float?> OutdatedZoom { get; }

    /// <summary>Index in <see cref="ChannelChoice.All"/>.</summary>
    public ViewerValue<int> Channels { get; }

    /// <summary>Index in <see cref="SamplingNames"/>.</summary>
    public ViewerValue<int> Sampling { get; }

    /// <param name="setup">Objects of the app that the viewer needs.</param>
    /// <param name="file">Texture, vector image or post processing file, which stays open until the viewer has ended.</param>
    public GLTextureViewer(ViewerSetup setup, Resource file) : this(setup)
    {
        File = file;
    }

    /// <param name="setup">Objects of the app that the viewer needs.</param>
    /// <param name="bitmap">Image, which the viewer disposes after the upload.</param>
    public GLTextureViewer(ViewerSetup setup, SKBitmap bitmap) : this(setup)
    {
        Bitmap = bitmap;
    }

    /// <param name="setup">Objects of the app that the viewer needs.</param>
    /// <param name="svg">Vector image, which stays open until the viewer has ended.</param>
    public GLTextureViewer(ViewerSetup setup, UntrustedSvg svg) : this(setup)
    {
        Svg = svg;
    }

    private GLTextureViewer(ViewerSetup setup) : base(setup)
    {
        // The setting is only for the textures of 3D views
        RendererContext.MaxTextureSize = int.MaxValue;

        Zoom = Value(() => PanZoom.Zoom);
        OutdatedZoom = Value(GetOutdatedZoom);
        Channels = Value(() => Array.IndexOf(ChannelChoice.All, ChosenChannels), ChooseChannels);
        Sampling = Value(() => (int)Filter, ChooseFilter);
    }

    protected override void Load()
    {
        base.Load();

        switch (File?.DataBlock)
        {
            case Texture data:
                LoadTexture(data);
                break;

            case PostProcessing data:
                LoadColorCorrection(data);
                break;

            case Panorama data:
                using (var stream = new MemoryStream(data.Data))
                {
                    Svg = new UntrustedSvg(stream);
                }

                break;
        }

        if (Bitmap != null)
        {
            ImageSize = new Vector2(Bitmap.Width, Bitmap.Height);
            Upload(Bitmap);
            Bitmap.Dispose();
        }

        if (Svg != null)
        {
            // OnResize draws the image, because the size depends on the view
            ImageSize = Svg.Size;
            ChosenChannels = ChannelChoice.Transparent;
        }

        UpdateFilter();

        var target = Texture?.Target ?? TextureTarget.Texture2D;
        Shader = RendererContext.ShaderLoader.LoadShader("texture_decode", (GLTextureDecoder.GetTextureTypeDefine(target), 1));

        var size = GetContentSize();
        var (smallestZoom, largestZoom) = GetZoomLimits(size);
        PanZoom.SetContent(size, smallestZoom, largestZoom);
    }

    [MemberNotNull(nameof(Texture))]
    private void LoadTexture(Texture data)
    {
        Texture = RendererContext.MaterialLoader.LoadTexture(File!);

        // The library multiplies the colors of a stored image by alpha
        IsPremultiplied = data.IsRawAnyImage;

        ImageSize = new Vector2(data.ActualWidth, data.ActualHeight);

        // A stored PNG, JPG or WebP has no padding
        if (Texture.Width == data.Width && Texture.Height == data.Height)
        {
            UvScale = ImageSize / new Vector2(Texture.Width, Texture.Height);
        }

        DecodeFlags = data.RetrieveCodecFromResourceEditInfo();

        if ((data.Flags & VTexFlags.CUBE_TEXTURE) != 0)
        {
            Projection = CubemapProjection.Equirectangular;
            Filter = TextureFilter.Linear;
        }

        if (File!.FileName!.Replace('\\', '/').Contains("materials/particle/", StringComparison.OrdinalIgnoreCase))
        {
            ChosenChannels = ChannelChoice.Transparent;
        }
    }

    [MemberNotNull(nameof(Texture))]
    private void LoadColorCorrection(PostProcessing data)
    {
        var resolution = data.GetColorCorrectionLUTDimension();

        ArgumentOutOfRangeException.ThrowIfZero(resolution);

        Texture = MaterialLoader.LoadColorCorrection(data);
        ImageSize = new Vector2(resolution);
    }

    /// <summary>Replaces the texture by a bitmap, which the caller disposes.</summary>
    [MemberNotNull(nameof(Texture))]
    private void Upload(SKBitmap bitmap)
    {
        Texture?.Delete();
        Texture = MaterialLoader.LoadBitmapTexture(bitmap);
        IsPremultiplied = bitmap.AlphaType == SKAlphaType.Premul;
    }

    /// <summary>Shows a new drawing of <see cref="Svg"/>, and disposes the drawing after the upload. UI thread only.</summary>
    /// <param name="drawing">Drawing of the whole image.</param>
    /// <param name="zoom">Zoom of the drawing.</param>
    /// <returns>Task that ends after the upload. Cancelled when the viewer closes, which can still read the drawing until the end.</returns>
    public Task ShowDrawing(SKBitmap drawing, float zoom) => Queue.Run(() =>
    {
        using (drawing)
        {
            UploadDrawing(drawing, zoom);
        }

        return true;
    }, RendererContext.CancellationToken);

    private void UploadDrawing(SKBitmap drawing, float zoom)
    {
        Upload(drawing);
        UpdateFilter();
        DrawnZoom = zoom;
    }

    private float? GetOutdatedZoom()
    {
        var hasDrawing = Svg != null && Texture != null;
        return hasDrawing && DrawnZoom != PanZoom.Zoom ? PanZoom.Zoom : null;
    }

    private void ChooseFilter(int index)
    {
        Filter = (TextureFilter)index;
        UpdateFilter();
    }

    private void UpdateFilter()
    {
        if (Filter == TextureFilter.Linear)
        {
            Texture?.SetFiltering(TextureMinFilter.LinearMipmapNearest, TextureMagFilter.Linear);
        }
        else
        {
            Texture?.SetFiltering(TextureMinFilter.NearestMipmapNearest, TextureMagFilter.Nearest);
        }

        Texture?.SetWrapMode(RsTextureAddressMode.Clamp);
    }

    private void ChooseChannels(int index)
    {
        var oldCount = ImageCount;
        ChosenChannels = ChannelChoice.All[index];

        if (ImageCount == oldCount)
        {
            return;
        }

        var size = GetContentSize();
        var (smallestZoom, largestZoom) = GetZoomLimits(size);

        // The same distance in both directions, so that the old place shows again after separate channels
        var shift = (size - PanZoom.ContentSize) / Math.Max(oldCount, ImageCount);
        PanZoom.ChangeContent(size, smallestZoom, largestZoom, shift);
    }

    /// <summary>Gets the size of all images together, in pixels at a zoom of 1.</summary>
    private Vector2 GetContentSize()
    {
        if (Projection == CubemapProjection.Equirectangular)
        {
            // A panorama is four faces wide and two high
            return ImageSize * new Vector2(4, 2);
        }

        // Wide images are below each other
        return ImageSize.X > ImageSize.Y
            ? ImageSize * new Vector2(1, ImageCount)
            : ImageSize * new Vector2(ImageCount, 1);
    }

    private static (float Smallest, float Largest) GetZoomLimits(Vector2 contentSize)
    {
        var longerSide = Math.Max(contentSize.X, contentSize.Y);
        return (SmallestSide / longerSide, LargestSide / longerSide);
    }

    protected override void DisposeGraphics()
    {
        Texture?.Delete();
        base.DisposeGraphics();
    }

    protected override void OnResize(int w, int h)
    {
        PanZoom.Resize(new Vector2(w, h));

        if (!DrawnSize.IsEmpty)
        {
            return;
        }

        PanZoom.Fit(fillsView: Svg != null);

        // Tools can read the zoom before the first frame, which takes seconds for a large drawing
        Values.Publish();

        if (Svg != null)
        {
            using var drawing = Svg.Draw(Svg.Size * PanZoom.Zoom);
            UploadDrawing(drawing, PanZoom.Zoom);
        }
    }

    protected override void OnPaint(float frameTime, Framebuffer target)
    {
        var (zoom, position) = PanZoom.Shown;
        Draw(target, zoom, position, hasCheckerboard: true);
    }

    /// <summary>
    /// Reads the whole texture in the original size, with transparency in place of the checkerboard.
    /// Draws a vector image again with all channels, in a size that depends on the zoom.
    /// </summary>
    protected internal override SKBitmap ReadFrame()
    {
        if (Svg != null)
        {
            return Svg.Draw(Svg.GetCopySize(PanZoom.Zoom));
        }

        return ReadTransparent((int)PanZoom.ContentSize.X, (int)PanZoom.ContentSize.Y, target => Draw(target, zoom: 1f, Vector2.Zero, hasCheckerboard: false));
    }

    /// <summary>Draws the texture with the top row first.</summary>
    /// <param name="target">Framebuffer to fill.</param>
    /// <param name="zoom">Pixels of the framebuffer for each pixel of the texture.</param>
    /// <param name="position">Distance in pixels from the upper left corner of the texture to the one of the framebuffer.</param>
    /// <param name="hasCheckerboard">Whether a checkerboard is behind the texture. Otherwise the framebuffer gets the alpha.</param>
    private void Draw(Framebuffer target, float zoom, Vector2 position, bool hasCheckerboard)
    {
        Debug.Assert(Texture != null);
        Debug.Assert(Shader != null);

        GraphicsContext.RenderState.SetViewport(0, 0, target.Width, target.Height);
        target.BindAndClear();

        using var scope = GraphicsContext.RenderState.Scope(depthTest: false, depthWrite: false);

        Shader.Use();
        Shader.SetUniform("g_bTextureViewer", true);
        Shader.SetUniform("g_vViewportSize", new Vector2(target.Width, target.Height));
        Shader.SetUniform("g_vViewportPosition", position);
        Shader.SetUniform("g_flScale", zoom);
        Shader.SetUniform("g_bCapturingScreenshot", !hasCheckerboard);

        var checkerboard = Theme.Checkerboard;
        Shader.SetUniform("g_vCheckerboardTheme", new Vector3(checkerboard.R, checkerboard.G, checkerboard.B) / 255f);

        Shader.SetTexture("g_tInputTexture", Texture);
        Shader.SetUniform("g_vInputTextureSize", new Vector4(ImageSize, Texture.Depth, Texture.NumMipLevels));
        Shader.SetUniform("g_vTextureUvScale", UvScale);
        Shader.SetUniform("g_bPremultipliedAlpha", IsPremultiplied);
        Shader.SetUniform("g_nSelectedChannels", ChosenChannels.Channels.PackedValue);
        Shader.SetUniform("g_nChannelSplitMode", BitOperations.Log2((uint)ImageCount));
        Shader.SetUniform("g_nCubemapProjectionType", (int)Projection);
        Shader.SetUniform("g_nDecodeFlags", (int)DecodeFlags);

        GL.BindVertexArray(RendererContext.MeshBufferCache.EmptyVAO);
        GL.DrawArrays(PrimitiveType.Triangles, 0, 3);
    }
}
