using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using ValveResourceFormat.Particles;

namespace ValveResourceFormat.Renderer.Particles.Renderers
{
    /// <summary>One texture layer of the spritecard shader's ParticleTextureLayers block, in std140 layout.</summary>
    [StructLayout(LayoutKind.Sequential)]
    internal struct ParticleTextureLayerData
    {
        /// <summary>Uv scale in xy, offset in zw.</summary>
        public Vector4 UvScaleOffset;

        /// <summary>First sheet cache row and sequence count, 0 sequences for a layer without a sheet.</summary>
        public Vector2 Sheet;

        /// <summary>Strength the layer composites at.</summary>
        public float Blend;

        /// <summary>How far a distortion layer pushes the layer beneath it.</summary>
        public float Distortion;

        /// <summary>Zoom scale wrapped to 0-10.</summary>
        public float ZoomScale;

        /// <summary>Rotation in radians, or the multiple of the animation rate a layer with a sheet plays at.</summary>
        public float UvRotation;

        /// <summary>The <see cref="SpriteCardTextureChannel"/> mask mode.</summary>
        public int Channels;

        /// <summary>The <see cref="ParticleTextureLayerBlendType"/>.</summary>
        public int BlendMode;

        /// <summary>The <see cref="SpriteCardTextureType"/>.</summary>
        public int EffectMode;

        /// <summary>Per particle modes packed four bits each, with the randomized offsets flag above them.</summary>
        public uint PerParticleModes;

        /// <summary>1 when the layer maps the colour beneath it through a ramp, otherwise 0.</summary>
        public uint Lookup;

        /// <summary>The <see cref="Buffers.BindlessTable"/> row of the layer texture.</summary>
        public uint TextureRow;
    }

    /// <summary>The spritecard shader's ParticleTextureLayers uniform block, the layers in composite order.</summary>
    /// <remarks>Entries past the renderer's layer count are unused.</remarks>
    [InlineArray(ParticleTextureLayer.MaxLayers)]
    internal struct ParticleTextureLayerArray
    {
        private ParticleTextureLayerData element;
    }
}
