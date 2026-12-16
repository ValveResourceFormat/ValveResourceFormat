#version 460

#include "common/utils.slang"
#include "common/view_constants.slang"
#include "common/instancing_base.slang"
#include "common/structs.slang"

layout (local_size_x = 64) in;

layout(binding = 4, std140) uniform FrustumPlanes
{
    vec4 planes[6]; // left, right, top, bottom, near, far
};

layout(binding = 12, std430) buffer DrawCommands
{
    DrawCommand drawCommands[];
};

layout(binding = 13, std430) readonly buffer DrawCallBounds
{
    DrawBounds drawBounds[];
};

layout(binding = 6, std430) readonly buffer MeshletInfoBuffer
{
    MeshletCullInfo meshlets[];
};

// Fragments of an instanced aggregate share one draw call, so they share its meshlet cull data too
layout(binding = 14, std430) readonly buffer CommandMeshletBuffer
{
    uint commandMeshlets[];
};

layout(binding = 15, std430) readonly buffer ObjectLodBuffer
{
    uvec2 objectLod[]; // lod group mask, index into activeLodBits
};

layout(binding = 11, std430) readonly buffer ActiveLodBitsBuffer
{
    uint activeLodBits[]; // per setup, the bit of the level it picked this frame
};

layout(binding = 10, std430) readonly buffer CpuVisibleBuffer
{
    uint cpuVisibleBits[]; // one bit per object id, marking the objects the CPU found past PVS and the visibility boxes
};

layout(binding = 7, std430) buffer OccludedBoundsDebugBuffer
{
    uint occludedCount;
    uint padding[3];
    uint indirectVertexCount;
    uint indirectInstanceCount;
    uint indirectFirst;
    uint indirectBaseInstance;
    DrawBounds occludedBounds[];
};

uniform bool g_bOcclusionDebugEnabled;
uniform bool g_bCpuVisibleEnabled;
uniform bool g_bBackfaceCulling; // off for the orthographic sun cascades, which the cone test from g_vCameraPositionWs does not fit

// Depth pyramid (hierarchical depth buffer)
uniform sampler2D g_tDepthPyramid; // bound above the reserved slots by SceneViewState.SetOcclusionUniforms

// Depth pyramid dimensions
uniform int g_nDepthPyramidMaxMip;
uniform int g_nDepthPyramidWidth;
uniform int g_nDepthPyramidHeight;
//uniform float g_flDepthPyramidCameraOffset;
uniform float g_flDepthRangeMin;
uniform float g_flDepthRangeMax;
uniform bool g_bOcclusionCullEnabled;

// Corners indexed by x, y, z bits; projection is linear before the divide, so derive them by adds
void projectAABBCorners(mat4 worldToProjection, vec3 bmin, vec3 ext, out vec4 corners[8])
{
    vec4 dx = worldToProjection[0] * ext.x;
    vec4 dy = worldToProjection[1] * ext.y;
    vec4 dz = worldToProjection[2] * ext.z;

    corners[0] = worldToProjection * vec4(bmin, 1.0);
    corners[1] = corners[0] + dx;
    corners[2] = corners[0] + dy;
    corners[3] = corners[1] + dy;
    corners[4] = corners[0] + dz;
    corners[5] = corners[1] + dz;
    corners[6] = corners[2] + dz;
    corners[7] = corners[3] + dz;
}

// Clip-space distances to the left, right, bottom and top planes, negative outside
vec4 clipSideDistances(vec4 clipPos)
{
    return clipPos.wwww + vec4(clipPos.x, -clipPos.x, clipPos.y, -clipPos.y);
}

// Side distances less one pixel, so a part touching a plane counts as outside
vec4 clipSideMargins(vec4 clipPos)
{
    vec2 pixelNdc = 2.0 / g_vViewportSize;
    return clipSideDistances(clipPos) - pixelNdc.xxyy * abs(clipPos.w);
}

// The pyramid holds no depth past last frame's screen edges, so a box part there that is in view now cannot be occluded
bool isPartPastScreenEdgeInView(vec4 prevCorners[8], bvec4 crossedSides, vec3 bmin, vec3 ext)
{
    // Corners are rebuilt per use rather than stored, to keep register pressure off the common path
    vec4 dx = g_matWorldToProjection[0] * ext.x;
    vec4 dy = g_matWorldToProjection[1] * ext.y;
    vec4 dz = g_matWorldToProjection[2] * ext.z;
    vec4 corner0 = g_matWorldToProjection * vec4(bmin, 1.0);

    for (int side = 0; side < 4; side++)
    {
        if (!crossedSides[side])
        {
            continue;
        }

        // Largest current margins over the vertices of the box part outside this previous side plane
        vec4 maxMargin = vec4(-1e30);

        for (int i = 0; i < 8; i++)
        {
            float a = clipSideDistances(prevCorners[i])[side];
            vec4 cornerI = corner0 + float(i & 1) * dx + float((i >> 1) & 1) * dy + float(i >> 2) * dz;

            if (a < 0.0)
            {
                maxMargin = max(maxMargin, clipSideMargins(cornerI));
            }

            for (int axisBit = 1; axisBit < 8; axisBit <<= 1)
            {
                if ((i & axisBit) != 0)
                {
                    continue;
                }

                float b = clipSideDistances(prevCorners[i | axisBit])[side];

                if ((a < 0.0) != (b < 0.0))
                {
                    vec4 axis = axisBit == 1 ? dx : axisBit == 2 ? dy : dz;
                    vec4 crossing = cornerI + axis * (a / (a - b));
                    maxMargin = max(maxMargin, clipSideMargins(crossing));
                }
            }
        }

        // In view unless all vertices are outside one current side plane
        if (all(greaterThan(maxMargin, vec4(0.0))))
        {
            return true;
        }
    }

    return false;
}

// Project AABB to screen space and test occlusion
bool testAABBOcclusion(vec3 bmin, vec3 bmax)
{
    // Offset camera forward to reduce false occlusions
    //vec3 cameraOffset = g_vCameraDirWs * g_flDepthPyramidCameraOffset;

    vec3 ext = bmax - bmin;
    vec4 corners[8];
    projectAABBCorners(g_matPrevWorldToProjection, bmin, ext, corners);

    float minW = min(min(min(corners[0].w, corners[1].w), min(corners[2].w, corners[3].w)),
                     min(min(corners[4].w, corners[5].w), min(corners[6].w, corners[7].w)));

    // If any corner is behind the camera, the perspective divide produces
    // reflected NDC values making the screen-space bounds unreliable.
    // Conservatively mark as not occluded.
    if (minW <= 0.0)
    {
        return false;
    }

    vec3 ndc[8];
    for (int i = 0; i < 8; i++)
    {
        ndc[i] = corners[i].xyz / corners[i].w;
    }

    vec3 ndcMin = min(min(min(ndc[0], ndc[1]), min(ndc[2], ndc[3])),
                      min(min(ndc[4], ndc[5]), min(ndc[6], ndc[7])));
    vec3 ndcMax = max(max(max(ndc[0], ndc[1]), max(ndc[2], ndc[3])),
                      max(max(ndc[4], ndc[5]), max(ndc[6], ndc[7])));

    // Left, right, bottom and top edges of last frame's screen
    bvec4 crossedSides = bvec4(ndcMin.x < -1.0, ndcMax.x > 1.0, ndcMin.y < -1.0, ndcMax.y > 1.0);

    bool viewChanged = g_matWorldToProjection != g_matPrevWorldToProjection;

    if (viewChanged && any(crossedSides) && isPartPastScreenEdgeInView(corners, crossedSides, bmin, ext))
    {
        return false;
    }

    // Any part past the screen edge is out of view now, so test the part on screen
    ndcMin = max(ndcMin, vec3(-1.0));
    ndcMax = min(ndcMax, vec3(1.0));

    // Convert to UV space [0, 1]
    vec2 uvMin = NdcToScreenUv(vec2(ndcMin.x, ndcMax.y));
    vec2 uvMax = NdcToScreenUv(vec2(ndcMax.x, ndcMin.y));
    vec2 uvSize = uvMax - uvMin;

    // Early out: degenerate rect, or beyond far plane
    if (uvSize.x * uvSize.y <= 0.0 || ndcMax.z >= 1.0)
    {
        return false;
    }

    const bool SizeCull = true;
    const float minPixelSize = 0.2;
    vec2 screenSpaceSize = uvSize * g_vViewportSize;

    // check if this AABB is too small to even draw anything
    if (SizeCull && any(lessThan(screenSpaceSize, vec2(minPixelSize))))
    {
        // oob objects will have zero size, so ignore those
        bool atScreenEdge = any(equal(uvMin.xy, vec2(0.0))) || any(equal(uvMax.xy, vec2(1.0)));
        return atScreenEdge == false;
    }

    vec2 pixelMin = uvMin * vec2(g_nDepthPyramidWidth, g_nDepthPyramidHeight);
    vec2 pixelMax = uvMax * vec2(g_nDepthPyramidWidth, g_nDepthPyramidHeight);
    vec2 pixelSize = ceil(pixelMax) - floor(pixelMin);

    // Calculate mip level based on coverage
    int mipLevel = min(g_nDepthPyramidMaxMip, int(ceil(log2(max(max(pixelSize.x, pixelSize.y), 1.0)))));

    ivec2 texelMin = ivec2(pixelMin) >> mipLevel;
    ivec2 texelMax = ivec2(pixelMax) >> mipLevel;

    // If AABB covers only one texel, drop down one mip level for better accuracy
    if (all(equal(texelMin, texelMax)) && mipLevel > 0)
    {
        mipLevel--;
        texelMin = ivec2(pixelMin) >> mipLevel;
        texelMax = ivec2(pixelMax) >> mipLevel;
    }

    ivec2 mipSize = ivec2(max(1, g_nDepthPyramidWidth >> mipLevel), max(1, g_nDepthPyramidHeight >> mipLevel));
    ivec2 maxTexel = mipSize - ivec2(1);

    // A box ending exactly on the right or top edge maps one texel past the mip
    texelMin = clamp(texelMin, ivec2(0), maxTexel);
    texelMax = clamp(texelMax, ivec2(0), maxTexel);

    float depth0 = texelFetch(g_tDepthPyramid, texelMin, mipLevel).r;
    float depth1 = texelFetch(g_tDepthPyramid, ivec2(texelMax.x, texelMin.y), mipLevel).r;
    float depth2 = texelFetch(g_tDepthPyramid, ivec2(texelMin.x, texelMax.y), mipLevel).r;
    float depth3 = texelFetch(g_tDepthPyramid, texelMax, mipLevel).r;

    // Find minimum depth (furthest in reverse Z)
    float occluderDepth = min(min(depth0, depth1), min(depth2, depth3));

    if (g_bIsSkybox)
    {
        // 3d sky tests the main scene depth
        return occluderDepth >= g_flDepthRangeMin;
    }

    // Less popping in when crossing geometry
    if (occluderDepth > 0.5)
    {
        // No occluder geometry, so not occluded
        return false;
    }

    // Apply depth range transformation to NDC Z to match depth buffer space
    // depthBuffer = ndcZ * (far - near) + near
    float aabbDepth = ndcMax.z * (g_flDepthRangeMax - g_flDepthRangeMin) + g_flDepthRangeMin;

    // Reverse Z: near=1, far=0. AABB occluded if its closest point is behind occluder
    // In reverse Z with depth range [0.05, 1.0]: higher values = closer
    return aabbDepth < (occluderDepth - 1e-5);
}

bool testAABBFrustum(vec3 bmin, vec3 bmax)
{
    for (int i = 0; i < 6; ++i)
    {
        vec4 plane = planes[i];
        vec3 normal = plane.xyz;
        float dist = plane.w;

        // Get the closest vertex to the plane (matching C# Frustum.Intersects logic)
        vec3 closest;
        closest.x = normal.x < 0.0 ? bmin.x : bmax.x;
        closest.y = normal.y < 0.0 ? bmin.y : bmax.y;
        closest.z = normal.z < 0.0 ? bmin.z : bmax.z;

        // If closest vertex is outside, box is completely outside
        if (dot(normal, closest) + dist < 0.0)
        {
            return false;
        }
    }

    return true;
}

vec3 unpackAABB(vec3 min, vec3 max, uint packedVec)
{
    float x = float(packedVec & 0x3FF) / 1023.0;
    float y = float((packedVec >> 10) & 0x3FF) / 1023.0;
    float z = float((packedVec >> 20) & 0x3FF) / 1023.0;

    return min + vec3(x, y, z) * (max - min);
}

vec4 unpackSByteVector(uint packedData)
{
    uint b0 = (packedData >> 0u) & 0xFFu;
    uint b1 = (packedData >> 8u) & 0xFFu;
    uint b2 = (packedData >> 16u) & 0xFFu;
    uint b3 = (packedData >> 24u) & 0xFFu;

    // Convert to signed bytes (range -128 to 127)
    int s0 = int(b0) - (b0 > 127u ? 256 : 0);
    int s1 = int(b1) - (b1 > 127u ? 256 : 0);
    int s2 = int(b2) - (b2 > 127u ? 256 : 0);
    int s3 = int(b3) - (b3 > 127u ? 256 : 0);

    return vec4(s0, s1, s2, s3) / 127.0;
}

void main()
{
    uint drawId = gl_GlobalInvocationID.x;

    if (drawId >= drawCommands.length())
    {
        return;
    }

    uint objectId = drawCommands[drawId].baseInstance;
    uvec2 lod = objectLod[objectId];

    if (lod.x != 0u && (lod.x & activeLodBits[lod.y]) == 0u)
    {
        drawCommands[drawId].instanceCount = 0u;
        return;
    }

    if (g_bCpuVisibleEnabled && (cpuVisibleBits[objectId >> 5u] & (1u << (objectId & 31u))) == 0u)
    {
        drawCommands[drawId].instanceCount = 0u;
        return;
    }

    MeshletCullInfo meshlet = meshlets[commandMeshlets[drawId]];

    uint boundIndex = meshlet.m_nParentDrawBoundsIndex;

    vec3 objectMin = drawBounds[boundIndex].min;
    vec3 objectMax = drawBounds[boundIndex].max;

    vec3 meshletMin = unpackAABB(objectMin, objectMax, meshlet.m_PackedAABB.m_nMin);
    vec3 meshletMax = unpackAABB(objectMin, objectMax, meshlet.m_PackedAABB.m_nMax);

    vec4 coneCullInfo = unpackSByteVector(meshlet.m_PackedCone);

    // Shared cull data is stored in the aggregate's own space, so each instance moves it into
    // world space with its own transform. Index zero is reserved for the identity transform.
    uint transformIndex = g_instanceBuffer[objectId].TransformIndex;

    if (transformIndex != 0)
    {
        mat3x4 objectToWorld = g_transformBuffer[transformIndex];

        vec3 center = (meshletMin + meshletMax) * 0.5;
        vec3 extents = (meshletMax - meshletMin) * 0.5;

        // The three columns of a mat3x4 are the rows of the affine transform
        vec3 worldCenter = vec3(
            dot(objectToWorld[0].xyz, center) + objectToWorld[0].w,
            dot(objectToWorld[1].xyz, center) + objectToWorld[1].w,
            dot(objectToWorld[2].xyz, center) + objectToWorld[2].w
        );

        vec3 worldExtents = vec3(
            dot(abs(objectToWorld[0].xyz), extents),
            dot(abs(objectToWorld[1].xyz), extents),
            dot(abs(objectToWorld[2].xyz), extents)
        );

        meshletMin = worldCenter - worldExtents;
        meshletMax = worldCenter + worldExtents;

        // Uniform scale falls out of the renormalize; a zero axis would normalize to NaN
        vec3 coneAxis = vec3(
            dot(objectToWorld[0].xyz, coneCullInfo.xyz),
            dot(objectToWorld[1].xyz, coneCullInfo.xyz),
            dot(objectToWorld[2].xyz, coneCullInfo.xyz)
        );

        float coneAxisLength = length(coneAxis);

        coneCullInfo.xyz = coneAxisLength > 0.0
            ? coneAxis * (length(coneCullInfo.xyz) / coneAxisLength)
            : vec3(0.0);
    }

    const bool FrustumCull = true;

    bool visible = true;

    if (FrustumCull)
    {
        visible = testAABBFrustum(meshletMin, meshletMax);
    }

    if (visible && g_bBackfaceCulling)
    {
        vec3 meshletCenter = (meshletMin + meshletMax) * 0.5;
        vec3 meshletSize = meshletMax - meshletMin;

        vec3 camToMeshlet = meshletCenter - g_vCameraPositionWs;
        float boundingSphereRadius = length(meshletSize) * 0.5;

        visible = dot(camToMeshlet, coneCullInfo.xyz) < (coneCullInfo.w * length(camToMeshlet) + boundingSphereRadius);
    }

    if (visible && g_bOcclusionCullEnabled)
    {
        bool isOccluded = testAABBOcclusion(meshletMin, meshletMax);
        visible = isOccluded == false;

        // Store occluded bounds for debug visualization
        if (isOccluded && g_bOcclusionDebugEnabled)
        {
            uint index = atomicAdd(occludedCount, 1u);
            occludedBounds[index].min = meshletMin;
            occludedBounds[index].max = meshletMax;
        }
    }

    drawCommands[drawId].instanceCount = visible ? 1u : 0u;
}
