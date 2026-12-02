#version 460

#ifndef VRF_PARTICLE_TEXTURE_LAYERS_INCLUDE
#define VRF_PARTICLE_TEXTURE_LAYERS_INCLUDE

// One texture layer of a spritecard renderer. Layer 0 is the base texture.
struct ParticleTextureLayerData
{
    // Uv scale in xy, offset in zw
    vec4 UvScaleOffset;

    // First sheet cache row and sequence count, 0 sequences for a layer without a sheet
    vec2 Sheet;

    // m_flTextureBlend, the strength the layer composites at
    float Blend;
    float Distortion; // m_flDistortion
    float ZoomScale; // m_flZoomScale, wrapped to 0-10

    // Rotation in radians. A layer with a sheet plays at this multiple of the animation rate instead,
    // or at the animation rate when it is 0.
    float UvRotation;

    int Channels; // m_nTextureChannels, the mask mode
    int BlendMode; // m_nTextureBlendMode
    int EffectMode; // m_nTextureType

    // Per particle value selectors (SpriteCardPerParticleScale_t), four bits per control in the order
    // of PP_SCALE to PP_BLEND. Bit PP_RANDOMIZE_OFFSETS_BIT moves the offset by a random amount per particle.
    uint PerParticleModes;

    // Nonzero when the layer maps the colour beneath it through a ramp
    uint Lookup;

    // Bindless table row of the layer texture
    uint TextureRow;
};

#define MAX_PARTICLE_TEXTURE_LAYERS 5

layout(std140, binding = 6) uniform ParticleTextureLayers
{
    ParticleTextureLayerData g_TextureLayers[MAX_PARTICLE_TEXTURE_LAYERS];
};

#endif
