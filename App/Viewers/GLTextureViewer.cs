using System.Collections.Immutable;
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

    /// <summary>Color correction of a resource, or null for any other content.</summary>
    public PostProcessing? ColorCorrection => File?.DataBlock as PostProcessing;

    /// <summary>Vector image that the texture is a drawing of, or null for any other content. One of a resource is there once <see cref="GLThread.Loaded"/> has completed.</summary>
    public UntrustedSvg? Svg { get; private set; }

    /// <summary>Uploaded picture, or null before the first drawing of a <see cref="Svg"/>.</summary>
    private RenderTexture? Texture;
    private Shader? Shader;

    /// <summary>Picture that a job has to create, or null while the texture shows <see cref="Chosen"/>.</summary>
    private PictureRequest? Missing;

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
    private TextureCodec DecodeFlags;

    /// <summary>Names of the flags in <see cref="DecodeFlags"/>, published as <see cref="Conversions"/>.</summary>
    private ImmutableHashSet<string> DecodeFlagNames = [];

    /// <summary>Whether the image shows twice in both directions, to compare the edges.</summary>
    private bool IsTiled;

    /// <summary>Last choice of the user, published as <see cref="Choice"/>.</summary>
    private TextureChoice Chosen;

    /// <summary>Content of <see cref="Texture"/>. Differs from <see cref="Chosen"/> while a job decodes.</summary>
    private TextureChoice Shown;

    /// <summary>Animation of the texture, or null for one without sprites. Set by the load.</summary>
    public SpritePlayer? Sprites { get; private set; }

    /// <summary>Number of images for <see cref="ChosenChannels"/>. Always 1 for a tiled or projected texture, which can't be separated.</summary>
    private int ImageCount => IsTiled || Shown.Projection != CubemapProjection.None ? 1 : ChosenChannels.ImageCount;

    /// <summary>Number of images beside each other, also of the same ones.</summary>
    private int ColumnCount => IsTiled ? 2 : ImageCount;

    public override PanZoomInput ViewportInput { get; }

    /// <summary>Picture that a job has to create for <see cref="ShowPicture"/>, or null for none.</summary>
    public ViewerValue<PictureRequest?> MissingPicture { get; }

    /// <summary>Shown part of a texture or color correction. A slice has to be below <see cref="GetSliceCount"/>.</summary>
    public ViewerValue<TextureChoice> Choice { get; }

    /// <summary>Names of the checked <see cref="TextureConversions.Items"/>.</summary>
    public ViewerValue<ImmutableHashSet<string>> Conversions { get; }

    public ViewerValue<bool> ShowsTiling { get; }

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

        ViewportInput = new PanZoomInput(Values, PanZoom, PanZoom.Reset);
        MissingPicture = Value(GetMissingPicture);
        Choice = Value(() => Chosen, Choose);
        Conversions = Value(() => DecodeFlagNames, ChooseConversions);
        ShowsTiling = Value(() => IsTiled, ShowTiling);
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
        UpdateShader();

        UpdateContent();
    }

    [MemberNotNull(nameof(Texture))]
    private void LoadTexture(Texture data)
    {
        ImageSize = new Vector2(data.ActualWidth, data.ActualHeight);
        UploadFile(data);
        SetDecodeFlags(data.RetrieveCodecFromResourceEditInfo());

        // The graphics card can't read a stored PNG, JPG or WebP
        Chosen = new TextureChoice { IsSoftwareDecoded = data.IsRawAnyImage };

        if ((data.Flags & VTexFlags.CUBE_TEXTURE) != 0)
        {
            Chosen = Chosen with { HardwareProjection = CubemapProjection.Equirectangular };
            Filter = TextureFilter.Linear;
        }

        Shown = Chosen;

        if (data.GetSpriteSheetData() is { Sequences.Length: > 0 } sheet)
        {
            Sprites = new SpritePlayer(sheet, Values, CenterContent);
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

    /// <summary>Replaces the texture by all levels and slices of the file.</summary>
    [MemberNotNull(nameof(Texture))]
    private void UploadFile(Texture data)
    {
        Texture?.Delete();
        Texture = RendererContext.MaterialLoader.LoadTexture(File!);

        // The library multiplies the colors of a stored image by alpha
        IsPremultiplied = data.IsRawAnyImage;

        // A stored PNG, JPG or WebP has no padding
        if (Texture.Width == data.Width && Texture.Height == data.Height)
        {
            UvScale = ImageSize / new Vector2(Texture.Width, Texture.Height);
        }
    }

    /// <summary>Replaces the texture by a bitmap, which the caller disposes.</summary>
    [MemberNotNull(nameof(Texture))]
    private void Upload(SKBitmap bitmap)
    {
        Texture?.Delete();
        Texture = MaterialLoader.LoadBitmapTexture(bitmap);
        IsPremultiplied = bitmap.AlphaType == SKAlphaType.Premul;
        UvScale = Vector2.One;
    }

    /// <summary>Shows a picture that a job has created, and disposes the picture after the upload. UI thread only.</summary>
    /// <param name="request">Value of <see cref="MissingPicture"/> that asked for the picture. A decoded texture doesn't show after a newer choice.</param>
    /// <param name="picture">Drawing of the whole vector image, or the decoded part of the texture.</param>
    /// <returns>Task that ends after the upload. Cancelled when the viewer closes, which can still read the picture until the end.</returns>
    public Task ShowPicture(PictureRequest request, SKBitmap picture) => Queue.Run(() =>
    {
        using (picture)
        {
            if (Svg != null)
            {
                UploadDrawing(picture, request.Zoom);
            }
            else if (request == Missing)
            {
                Upload(picture);
                Missing = null;
                ShowChosen();
            }
        }

        return true;
    }, RendererContext.CancellationToken);

    private void UploadDrawing(SKBitmap drawing, float zoom)
    {
        Upload(drawing);
        UpdateFilter();
        DrawnZoom = zoom;
    }

    private PictureRequest? GetMissingPicture()
    {
        if (Svg == null || Texture == null)
        {
            return Missing;
        }

        if (PanZoom.Zoom == DrawnZoom)
        {
            Missing = null;
        }
        else if (Missing?.Zoom != PanZoom.Zoom)
        {
            Missing = RequestDrawing(Svg, PanZoom.Zoom);
        }

        return Missing;
    }

    private static PictureRequest RequestDrawing(UntrustedSvg image, float zoom)
        => new("Draw vector image", () => image.Draw(image.Size * zoom)) { Zoom = zoom };

    private static PictureRequest RequestDecoding(Texture data, TextureChoice choice)
    {
        // The shader does all other conversions
        var flags = choice.ForcesLdr ? TextureCodec.ForceLDR : TextureCodec.None;

        return new("Decode texture", () => data.GenerateBitmap((uint)choice.Slice, choice.Face, (uint)choice.Level, flags, forceSoftwareDecode: true));
    }

    /// <summary>Gets the number of slices in a level. Zero for a level that has halved the depth of a volume below one. Any thread can call it after the load.</summary>
    public int GetSliceCount(int level)
    {
        if (ColorCorrection is { } colorCorrection)
        {
            return colorCorrection.GetColorCorrectionLUTDimension();
        }

        var data = TextureData!;
        var isVolume = (data.Flags & VTexFlags.VOLUME_TEXTURE) != 0;
        return isVolume ? data.Depth >> level : data.Depth;
    }

    /// <summary>Shows another part of the texture, at once or after a job has decoded it.</summary>
    private void Choose(TextureChoice choice)
    {
        choice = choice with { ForcesLdr = DecodeFlags.HasFlag(TextureCodec.ForceLDR) };

        if (choice == Chosen)
        {
            return;
        }

        Chosen = choice;
        Missing = null;

        // Back from a choice that is not decoded yet
        if (choice == Shown)
        {
            return;
        }

        // A stored PNG, JPG or WebP has only one picture
        if (choice.IsSoftwareDecoded && TextureData is { IsRawAnyImage: false } data)
        {
            Missing = RequestDecoding(data, choice);
            return;
        }

        if (Shown.IsSoftwareDecoded && !choice.IsSoftwareDecoded)
        {
            UploadFile(TextureData!);
        }

        ShowChosen();
    }

    /// <summary>Draws <see cref="Chosen"/> from now on, which <see cref="Texture"/> contains. Another projection fits into the view again.</summary>
    private void ShowChosen()
    {
        var isProjectionChanged = Chosen.Projection != Shown.Projection;
        Shown = Chosen;
        UpdateFilter();
        UpdateShader();

        if (isProjectionChanged)
        {
            UpdateContent();
            PanZoom.GlideToFit();
        }
    }

    private void ChooseConversions(ImmutableHashSet<string> names)
    {
        SetDecodeFlags(TextureConversions.GetFlags(names));
        Choose(Chosen);
    }

    private void SetDecodeFlags(TextureCodec flags)
    {
        DecodeFlags = flags;
        DecodeFlagNames = TextureConversions.GetNames(flags);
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

        var wrapMode = IsTiled ? RsTextureAddressMode.Wrap : RsTextureAddressMode.Clamp;
        Texture?.SetWrapMode(wrapMode);
    }

    /// <summary>Loads the shader for the kind of <see cref="Texture"/>, unless that has happened before.</summary>
    private void UpdateShader()
    {
        var target = Texture?.Target ?? TextureTarget.Texture2D;
        Shader = RendererContext.ShaderLoader.LoadShader("texture_decode", (GLTextureDecoder.GetTextureTypeDefine(target), 1));
    }

    private void ChooseChannels(int index)
    {
        var oldCount = ColumnCount;
        ChosenChannels = ChannelChoice.All[index];
        ResizeContent(oldCount);
    }

    private void ShowTiling(bool isTiled)
    {
        var oldCount = ColumnCount;
        IsTiled = isTiled;
        UpdateFilter();
        ResizeContent(oldCount);
    }

    /// <summary>Glides to the new size of the content with the same zoom.</summary>
    /// <param name="oldCount">Value of <see cref="ColumnCount"/> before the change.</param>
    private void ResizeContent(int oldCount)
    {
        var oldSize = PanZoom.ContentSize;
        UpdateContent();

        if (PanZoom.ContentSize == oldSize)
        {
            return;
        }

        // The same distance in both directions, so that turning an option on and off ends at the old place
        PanZoom.Shift((PanZoom.ContentSize - oldSize) / Math.Max(oldCount, ColumnCount));
    }

    private void CenterContent()
    {
        UpdateContent();
        PanZoom.GlideToMiddle();
    }

    /// <summary>Gets the size of all images together, in pixels at a zoom of 1.</summary>
    private Vector2 GetContentSize()
    {
        var size = ImageSize * GetFaceCount(Shown.Projection);

        if (Sprites is { DisplayMode: SpriteDisplay.CroppedFrame, Image: { } sprite })
        {
            var frame = sprite.GetUncroppedRect((int)ImageSize.X, (int)ImageSize.Y);
            size = new Vector2(frame.Width, frame.Height);
        }

        if (IsTiled)
        {
            return size * 2;
        }

        // Wide images are below each other
        return ImageSize.X > ImageSize.Y
            ? size * new Vector2(1, ImageCount)
            : size * new Vector2(ImageCount, 1);
    }

    /// <summary>Gets the width and height of a projection in faces of the cube map.</summary>
    private static Vector2 GetFaceCount(CubemapProjection projection) => projection switch
    {
        CubemapProjection.Equirectangular => new Vector2(4, 2),
        CubemapProjection.Cubic => new Vector2(4, 3),
        _ => Vector2.One,
    };

    /// <summary>Passes the size of the content to <see cref="PanZoom"/>. What the view shows stays.</summary>
    private void UpdateContent()
    {
        var size = GetContentSize();
        var longerSide = Math.Max(size.X, size.Y);
        PanZoom.SetContent(size, SmallestSide / longerSide, LargestSide / longerSide);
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

    protected override TimeSpan? TimeUntilChange => base.TimeUntilChange ?? Sprites?.TimeUntilChange;

    protected override void OnUpdate(float frameTime)
    {
        base.OnUpdate(frameTime);

        if (Sprites == null)
        {
            return;
        }

        Sprites.Update(frameTime);

        // Cropped frames can have different sizes, whose upper left corners stay in place
        UpdateContent();
    }

    protected override void OnPaint(float frameTime, Framebuffer target)
    {
        var (zoom, position) = PanZoom.Shown;
        Draw(target, zoom, position, hasCheckerboard: true);
    }

    /// <summary>
    /// Reads the whole texture in the size of the shown level, with transparency in place of the checkerboard.
    /// Draws a vector image again with all channels, in a size that depends on the zoom.
    /// </summary>
    protected internal override SKBitmap ReadFrame()
    {
        if (Svg != null)
        {
            return Svg.Draw(Svg.GetCopySize(PanZoom.Zoom));
        }

        var zoom = 1f / (1 << Shown.Level);
        var size = GetContentSize() * zoom;

        return ReadTransparent((int)size.X, (int)size.Y, target => Draw(target, zoom, Vector2.Zero, hasCheckerboard: false));
    }

    /// <summary>Sets what the shader needs for the current frame of a sprite sheet. A frame without an image shows the full sheet.</summary>
    /// <param name="shader">Shader of the texture.</param>
    /// <param name="hasOutline">Whether an outline can be drawn, which no copy has.</param>
    private void SetSpriteUniforms(Shader shader, bool hasOutline)
    {
        shader.SetUniform("g_nSpriteSheetMode", (int)SpriteDisplay.FullSheet);

        if (Sprites?.Image is not { } sprite)
        {
            return;
        }

        if (Sprites.DisplayMode == SpriteDisplay.OutlinedFrame && hasOutline)
        {
            shader.SetUniform("g_nSpriteSheetMode", (int)SpriteDisplay.OutlinedFrame);
            shader.SetUniform("g_vSpriteCroppedMinMax", new Vector4(sprite.CroppedMin, sprite.CroppedMax.X, sprite.CroppedMax.Y));
        }
        else if (Sprites.DisplayMode == SpriteDisplay.CroppedFrame)
        {
            var frame = sprite.GetUncroppedRect((int)ImageSize.X, (int)ImageSize.Y);
            var art = sprite.GetCroppedRect((int)ImageSize.X, (int)ImageSize.Y);
            shader.SetUniform("g_nSpriteSheetMode", (int)SpriteDisplay.CroppedFrame);
            shader.SetUniform("g_vSpriteFrameMinMax", GetUvRect(frame));
            shader.SetUniform("g_vSpriteCroppedMinMax", GetUvRect(art));
        }
    }

    /// <summary>Gets the left, top, right and bottom edge of pixels as parts of the image.</summary>
    private Vector4 GetUvRect(SKRectI pixels)
        => new Vector4(pixels.Left, pixels.Top, pixels.Right, pixels.Bottom) / new Vector4(ImageSize, ImageSize.X, ImageSize.Y);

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

        // A bitmap has only the shown part
        var part = Shown.IsSoftwareDecoded ? default : Shown;
        Shader.SetUniform("g_nSelectedMip", part.Level);
        Shader.SetUniform("g_nSelectedDepth", part.Slice);
        Shader.SetUniform("g_nSelectedCubeFace", (int)part.Face);

        Shader.SetUniform("g_nSelectedChannels", ChosenChannels.Channels.PackedValue);
        Shader.SetUniform("g_nChannelSplitMode", BitOperations.Log2((uint)ImageCount));
        Shader.SetUniform("g_bVisualizeTiling", IsTiled);
        Shader.SetUniform("g_nCubemapProjectionType", (int)Shown.Projection);
        Shader.SetUniform("g_nDecodeFlags", (int)DecodeFlags);
        SetSpriteUniforms(Shader, hasOutline: hasCheckerboard);

        GL.BindVertexArray(RendererContext.MeshBufferCache.EmptyVAO);
        GL.DrawArrays(PrimitiveType.Triangles, 0, 3);
    }
}
