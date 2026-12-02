using System.Diagnostics;
using OpenTK.Graphics.OpenGL;
using ValveResourceFormat.ResourceTypes;

namespace ValveResourceFormat.Renderer
{
    /// <summary>
    /// OpenGL texture object with metadata for dimensions and filtering configuration.
    /// </summary>
    [DebuggerDisplay("{Width}x{Height}x{Depth} mip:{NumMipLevels} ({Target})")]
    public class RenderTexture
    {
        /// <summary>Gets the OpenGL texture target (e.g. Texture2D, TextureCubeMap).</summary>
        public TextureTarget Target { get; }

        /// <summary>Gets the OpenGL texture object handle, or 0 once <see cref="Delete"/> has been called.</summary>
        public int Handle { get; private set; }

        /// <summary>The streaming state of a texture whose mips arrive after load, null for any other.</summary>
        internal Materials.StreamedTexture? Stream { get; set; }

        /// <summary>Gets optional spritesheet layout data when the texture is a sprite atlas.</summary>
        public Texture.SpritesheetData? SpriteSheetData { get; }

        /// <summary>Gets the width of the texture in texels.</summary>
        public int Width { get; }

        /// <summary>Gets the height of the texture in texels.</summary>
        public int Height { get; }

        /// <summary>Gets the depth of the texture (number of slices for 3D or array textures).</summary>
        public int Depth { get; }

        /// <summary>Gets how far, in texels, a motion vector sheet displaces per frame at full deflection.</summary>
        public short MotionVectorsMaxDistance { get; }

        /// <summary>Gets the number of mip levels.</summary>
        public int NumMipLevels { get; private set; }

        /// <summary>Gets the average color reflectivity used for environment lighting calculations.</summary>
        public Vector4 Reflectivity { get; internal set; }

        /// <summary>
        /// Gets the baked radiance of each cube map in this array as an L2 spherical harmonic,
        /// 9 coefficients per channel stored planar, 27 per cube map. Null unless the source
        /// texture carried them.
        /// </summary>
        public float[]? RadianceCoefficients { get; }

        /// <summary>Label visible in graphics debuggers.</summary>
        private string Label { get; } = "ExternalTexture";

        RenderTexture(TextureTarget target, string label)
        {
            Target = target;
            Label = label;
            Handle = GraphicsDevice.CreateTexture(target, label);
        }

        /// <summary>Creates a render texture and populates metadata from the given source texture resource.</summary>
        /// <param name="target">OpenGL texture target.</param>
        /// <param name="data">Source texture resource providing dimensions, mip count, spritesheet data and radiance harmonics.</param>
        /// <param name="label">Label string visible in graphics debuggers.</param>
        public RenderTexture(TextureTarget target, Texture data, string label) : this(target, label)
        {
            Width = data.Width;
            Height = data.Height;
            Depth = data.Depth;
            MotionVectorsMaxDistance = data.MotionVectorsMaxDistance;
            NumMipLevels = data.NumMipLevels;
            SpriteSheetData = data.GetSpriteSheetData();
            Reflectivity = data.Reflectivity;
            RadianceCoefficients = data.RadianceCoefficients;
        }

        /// <summary>Creates a render texture with explicit dimension and mip level metadata.</summary>
        /// <param name="target">OpenGL texture target.</param>
        /// <param name="width">Width in texels.</param>
        /// <param name="height">Height in texels.</param>
        /// <param name="depth">Depth or array layer count.</param>
        /// <param name="mipcount">Number of mip levels.</param>
        /// <param name="label">Label string visible in graphics debuggers.</param>
        public RenderTexture(TextureTarget target, int width, int height, int depth, int mipcount, string label)
            : this(target, label)
        {
            Width = width;
            Height = height;
            Depth = depth;
            NumMipLevels = mipcount;
        }

        /// <summary>Wraps an existing OpenGL texture handle without taking ownership of its storage.</summary>
        /// <param name="handle">Existing OpenGL texture handle.</param>
        /// <param name="target">OpenGL texture target.</param>
        public RenderTexture(int handle, TextureTarget target)
        {
            Handle = handle;
            Target = target;
        }

        /// <summary>Creates a 2D texture with immutable storage, optionally allocating a reduced mip chain sized by <see cref="MaxMipCount"/>.</summary>
        /// <param name="width">Texture width in texels.</param>
        /// <param name="height">Texture height in texels.</param>
        /// <param name="format">Internal pixel format.</param>
        /// <param name="label">Label string visible in graphics debuggers.</param>
        /// <param name="mips">When <see langword="true"/>, allocates a reduced mip chain (see <see cref="MaxMipCount"/>) rather than a single level.</param>
        /// <returns>The newly created render texture.</returns>
        public static RenderTexture Create(int width, int height, ImageFormat format, string label, bool mips = false)
        {
            var mipCount = mips
                ? MaxMipCount(width, height)
                : 1;

            return Create(width, height, format, mipCount, label);
        }

        /// <summary>Creates a 2D texture with immutable storage and an explicit mip count.</summary>
        /// <param name="width">Texture width in texels.</param>
        /// <param name="height">Texture height in texels.</param>
        /// <param name="format">Internal pixel format.</param>
        /// <param name="mipCount">Number of mip levels to allocate.</param>
        /// <param name="label">Label string visible in graphics debuggers.</param>
        /// <returns>The newly created render texture.</returns>
        public static RenderTexture Create(int width, int height, ImageFormat format, int mipCount, string label)
        {
            var texture = new RenderTexture(TextureTarget.Texture2D, width, height, 1, mipCount, label);
            GL.TextureStorage2D(texture.Handle, mipCount, format.ToGLSizedInternalFormat(), width, height);
            return texture;
        }

        /// <summary>Creates a texture with immutable three dimensional storage.</summary>
        /// <returns>The newly created render texture.</returns>
        public static RenderTexture Create3D(TextureTarget target, int width, int height, int depth, ImageFormat format, int mipCount, string label, bool srgb = false)
        {
            Debug.Assert(target is TextureTarget.Texture3D or TextureTarget.Texture2DArray or TextureTarget.TextureCubeMapArray,
                $"{target} does not take three dimensional storage.");

            var texture = new RenderTexture(target, width, height, depth, mipCount, label);
            GL.TextureStorage3D(texture.Handle, mipCount, format.ToGLSizedInternalFormat(srgb), width, height, depth);
            return texture;
        }

        /// <summary>Gets the sampler state reads use when the reader sets none of its own, the texture file's suggestion for a loaded texture.</summary>
        public SamplerState DefaultSampler { get; set; } = new(TextureMinFilter.NearestMipmapLinear, TextureMagFilter.Linear, RsTextureAddressMode.Wrap);

        /// <summary>The sRGB format of the sRGB view, or <see langword="null"/> when reads never decode sRGB.</summary>
        internal SizedInternalFormat? SrgbFormat { get; set; }

        /// <summary>Whether views read alpha as one. Set before the first read.</summary>
        internal bool AlphaOne { get; set; }

        // Views are created on first read and recreated when the visible mip range or the storage changes
        private int view;
        private int srgbView;
        private int viewBaseLevel;

        /// <summary>Rows of a <see cref="BindlessTable"/> that read this texture, or <see langword="null"/> when none do.</summary>
        internal BindlessTable.TextureRows? BindlessRows { get; set; }

        /// <summary>Gets the texture object reads go through: a view for an sRGB, alpha one or streamed read, otherwise the texture itself.</summary>
        /// <param name="srgb">Whether reads decode sRGB, ignored for a format without an sRGB variant.</param>
        internal int GetReadHandle(bool srgb)
        {
            if (srgb && SrgbFormat is { } srgbFormat)
            {
                return srgbView != 0 ? srgbView : srgbView = CreateView(srgbFormat);
            }

            if (!AlphaOne && viewBaseLevel == 0)
            {
                return Handle;
            }

            if (view == 0)
            {
                // Storage format, which no field holds
                GL.GetTextureLevelParameter(Handle, 0, GetTextureParameter.TextureInternalFormat, out int internalFormat);
                view = CreateView((SizedInternalFormat)internalFormat);
            }

            return view;
        }

        private int CreateView(SizedInternalFormat format)
        {
            var layers = Target switch
            {
                TextureTarget.TextureCubeMap => 6,
                TextureTarget.TextureCubeMapArray => Depth * 6,
                TextureTarget.Texture2DArray => Depth,
                TextureTarget.Texture1DArray => Height,
                _ => 1,
            };

            // GL clamps the level count to the storage, which can hold fewer than NumMipLevels
            var handle = GraphicsDevice.CreateTextureView(Handle, Target, format, viewBaseLevel, NumMipLevels - viewBaseLevel, 0, layers, Label);

            if (AlphaOne)
            {
                GL.TextureParameter(handle, TextureParameterName.TextureSwizzleA, (int)All.One);
            }

            return handle;
        }

        /// <summary>
        /// Moves reads onto the mip levels from <paramref name="baseLevel"/> on of <paramref name="handle"/>,
        /// then deletes the texture objects reads went through before.
        /// </summary>
        /// <param name="handle">New storage, or <see cref="Handle"/> to keep the storage.</param>
        /// <param name="numMipLevels">Number of mip levels of the storage.</param>
        /// <param name="baseLevel">First mip level reads see.</param>
        internal void SetStorage(int handle, int numMipLevels, int baseLevel)
        {
            if (handle == Handle && baseLevel == viewBaseLevel)
            {
                return;
            }

            var oldHandle = Handle;
            var oldView = view;
            var oldSrgbView = srgbView;

            Handle = handle;
            NumMipLevels = numMipLevels;
            viewBaseLevel = baseLevel;
            view = 0;
            srgbView = 0;

            // Rows read the new texture objects before the old ones are deleted
            BindlessRows?.Table.Repoint(this);

            GL.DeleteTexture(oldView);
            GL.DeleteTexture(oldSrgbView);

            if (oldHandle != handle)
            {
                GL.DeleteTexture(oldHandle);
            }
        }

        /// <summary>Deletes the underlying OpenGL texture object and its views.</summary>
        public void Delete()
        {
            BindlessRows?.Table.Forget(this);

            GL.DeleteTexture(view);
            GL.DeleteTexture(srgbView);
            GL.DeleteTexture(Handle);
            view = 0;
            srgbView = 0;
            Handle = 0;
        }

        /// <summary>Calculates a reasonable mip count for a texture of the given dimensions.</summary>
        /// <param name="width">Texture width in texels.</param>
        /// <param name="height">Texture height in texels.</param>
        /// <returns>Number of mip levels to use.</returns>
        public static int MaxMipCount(int width, int height)
        {
            return Math.Max(int.Log2(Math.Max(width, height)) - 2, 1);
        }

        /// <summary>Attaches the specified mip level of this texture to a framebuffer attachment point.</summary>
        /// <param name="framebuffer">Target framebuffer.</param>
        /// <param name="attachment">Attachment point (e.g. color attachment 0, depth).</param>
        /// <param name="mipLevel">Mip level to attach.</param>
        public void AttachToFramebuffer(Framebuffer framebuffer, FramebufferAttachment attachment, int mipLevel)
        {
            if (mipLevel < 0 || mipLevel >= NumMipLevels)
            {
                throw new ArgumentOutOfRangeException(nameof(mipLevel), $"Mip level {mipLevel} is out of range for attachment with {NumMipLevels} mips.");
            }

            GL.NamedFramebufferTexture(framebuffer.FboHandle, attachment, Handle, mipLevel);
        }
    }
}
