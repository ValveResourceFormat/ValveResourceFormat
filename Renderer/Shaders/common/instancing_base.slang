#version 460

#ifndef VRF_INSTANCING_BASE_INCLUDE
#define VRF_INSTANCING_BASE_INCLUDE

struct InstanceDataStandard
{
    uint TintAlpha;
    uint TransformIndex;
    uint Identification; // The scene node, which is also the index of this entry in g_instanceBuffer
    uint MeshBoneData; // skinned flag in bit 31, bone count in bits 16-30, the mesh's first bone in 0-15
    int MorphVertexIdOffset;
    uint MorphAtlasOrigin;
    uint MorphAtlasStride;
    uint LightingData; // light probe volume in the low 16 bits, env map in the high 16
    uint MeshIndex; // index of the mesh within its model
};

layout(std430, binding = 0) readonly buffer InstanceBuffer
{
    InstanceDataStandard g_instanceBuffer[];
};

layout(std430, binding = 1) readonly buffer TransformBuffer
{
    mat3x4 g_transformBuffer[];
};

#endif
