#version 460

#include "common/view_constants.slang"
#include "common/utils.slang"
#include "common/lighting_constants.slang"

// The shadows and cookies of the lights are the ones the scene renders for its own shading
#include "common/shadow_pcf.slang"
#include "common/light_cookie.slang"

// Barn, rect and omni2 lights are shaded as the scene shades them, but there is no surface to light
// and no pixel whose culling bins would choose the lights
#define VRF_VERTEX_STAGE
#define BARN_LIGHT_AREA_LIGHTS 2
#include "common/material_properties.slang"
#include "common/lighting_common.slang"
void CalculateShading(inout LightingTerms_t lighting, vec3 lightVector, vec3 lightColor, MaterialProperties_t mat)
{
}
#include "common/lighting_barn.slang"

// Builds the volumetric fog volume of a view in two passes. Pass 0 lights every froxel of the grid as the average
// of fixed points spread inside it. Pass 1 walks the slices of every pixel column from the camera outwards, reads
// the lit froxels with a filter over their neighbours, and accumulates the in-scattered light and the remaining
// transmittance. The volume is read as scatter.rgb + color * transmittance.a. Pass 2, when there is a depth prepass,
// runs first and caps the slices of each column at the furthest surface the scene can sample them from.
#define D_PASS 0

layout(local_size_x = 8, local_size_y = 8) in;

layout(binding = 0, rgba16f) uniform writeonly image3D g_tFogVolumeOut;

// The light of each froxel in rgb and its density in a, written by pass 0 and read by pass 1
layout(binding = 1, rgba16f) uniform writeonly image3D g_tFogLightingOut;
uniform sampler3D g_tFogLighting;

// Baked light of the fog, over the box of the fog controller
uniform sampler3D g_tFogIrradiance;

// Number of slices of each column that are lit and integrated, written by pass 2
#if D_PASS == 2
layout(binding = 2, r32f) uniform writeonly image2D g_tFogSliceCountOut;
#else
layout(binding = 2, r32f) uniform readonly image2D g_tFogSliceCount;
#endif

// Resolved depth of the depth prepass, read by pass 2
uniform sampler2D g_tFogSceneDepth;

// Whether pass 2 wrote the slice counts, otherwise every column has all slices
uniform int g_nFogSliceCountValid;

uniform vec3 g_vFogGridSize;

// Slices sit at near + range * f(s) along the view direction, with s the slice center over the slice count
uniform vec2 g_vFogNearRange;

// Slice depth warp, and one over the log2 of the warp. Without a warp f is s^2, otherwise ((warp + 1)^s - 1) / warp
uniform vec2 g_vFogDepthWarp;

// Scattering scale (xyz unused), fade-in scale and bias
uniform vec4 g_vFogScatteringFadeIn;

// The tint of the fog in rgb, and the strength of the baked light, which is zero without it
uniform vec4 g_vFogTint_IndirectStrength;

// Maps a world position to the box of the baked light
uniform vec3 g_vFogIrradianceScale;
uniform vec3 g_vFogIrradianceBias;

struct FogVolume_t
{
    vec4 vUnitX; // world to 0..1 in the box of the volume, a row per axis
    vec4 vUnitY;
    vec4 vUnitZ;
    vec4 vParams; // shape, strength, falloff exponent, strength of the baked light or -1
    vec4 vHeightParams; // height scale, edge scale, 1 for a tint
    vec4 vTint;
};

layout(std430, binding = 10) readonly buffer FogVolumes
{
    FogVolume_t g_FogVolumes[];
};

// A world grid over the volumes. Words 2c and 2c + 1 are the offset and count of the list of volumes overlapping
// cell c, in volume order
layout(std430, binding = 12) readonly buffer FogVolumeCells
{
    uint g_FogVolumeCells[];
};

// xyz: corner of the grid with the smallest coordinates, w: one over the size of a cell
uniform vec4 g_vFogVolumeGridMins_InverseCellSize;
uniform vec3 g_vFogVolumeGridSize;

// The density of fog that no volume covers
uniform float g_flFogDensityFloor;

// The lights up to the static count are baked into the fog's light clipmaps, the rest are lit per slice
uniform int g_nFogLightCount;
uniform int g_nFogStaticLightCount;
uniform int g_nFogLightStorageIs8Bit;

struct FogLight_t
{
    vec4 vPosition_Spot; // w: 1 for a spot light
    vec4 vDirection_OuterCos;
    vec4 vColor_InnerCos;
    vec4 vFalloff; // xy: distance terms, z: range squared, w: bias
    vec4 vParams; // x: index in the lighting constants or -1, y: 1 when the fog shadows the light, z: first shadow face or -1
};

layout(std430, binding = 11) readonly buffer FogLights
{
    FogLight_t g_FogLights[];
};

// Shadow maps of the fog lights, tiles of one atlas. A spot light has one face, a point light six: +X, -X, +Y, -Y, +Z, -Z
uniform sampler2DShadow g_tFogShadowDepth;

struct FogShadowFace_t
{
    mat4 matWorldToShadow;
    vec4 vOffsetScale; // xy: center of the tile in the atlas, zw: half its size, zero for a face that was not rendered
};

layout(std430, binding = 15) readonly buffer FogShadowFaces
{
    FogShadowFace_t g_FogShadowFaces[];
};

uniform int g_nFogBarnLightCount;
uniform vec4 g_vFogBarnLight[64]; // x: index in the barn light buffer, y: factor for the light's color, z: 1 when the fog shadows the light

// The fog density only exists inside a cube around the camera. With 8 bit storage the baked light also only exists
// inside nested cubes. xyz: center of the cubes, w: half extent of the outermost one, zero or less for no limit
uniform vec4 g_vFogClipmapCenterExtent;

bool IsInsideFogClipmap(vec3 vPositionWs)
{
    float flExtent = g_vFogClipmapCenterExtent.w;

    if (flExtent <= 0.0)
    {
        return true;
    }

    vec3 vOffset = abs(vPositionWs - g_vFogClipmapCenterExtent.xyz);
    return max(vOffset.x, max(vOffset.y, vOffset.z)) <= flExtent;
}

// How far into a volume a position is, from 0 at the edge to 1, by the shape of the volume
float GetVolumeFalloff(FogVolume_t volume, vec3 vUnit)
{
    vec3 vEdge = abs(vUnit * 2.0 - 1.0);
    int nShape = int(volume.vParams.x);

    if (nShape == 0)
    {
        return saturate(1.0 - max(vEdge.x, max(vEdge.y, vEdge.z)));
    }

    if (nShape == 1)
    {
        return saturate(1.0 - length(vEdge));
    }

    if (nShape == 2)
    {
        return min(saturate((1.0 - vUnit.z) * volume.vHeightParams.x), saturate((1.0 - max(vEdge.x, vEdge.y)) * volume.vHeightParams.y));
    }

    return 1.0;
}

// Density of the fog at a position: the strongest volume, and at least the floor. With 8 bit storage the density is
// quantized to 8 bits. The volumes also set the strength of the baked light and the tint.
float GetFogDensity(vec3 vPositionWs, out float flIndirectStrength, out vec3 vTint)
{
    bool bIs8Bit = g_nFogLightStorageIs8Bit != 0;

    flIndirectStrength = g_vFogTint_IndirectStrength.w;
    vTint = g_vFogTint_IndirectStrength.rgb;

    if (!IsInsideFogClipmap(vPositionWs))
    {
        return 0.0;
    }

    float flDensity = g_flFogDensityFloor;
    vec4 vPosition = vec4(vPositionWs, 1.0);

    ivec3 vGridSize = ivec3(g_vFogVolumeGridSize);
    ivec3 vCell = ivec3(floor((vPositionWs - g_vFogVolumeGridMins_InverseCellSize.xyz) * g_vFogVolumeGridMins_InverseCellSize.w));
    uint nListStart = 0u;
    uint nListCount = 0u;

    if (all(greaterThanEqual(vCell, ivec3(0))) && all(lessThan(vCell, vGridSize)))
    {
        int nCell = (vCell.z * vGridSize.y + vCell.y) * vGridSize.x + vCell.x;
        nListStart = g_FogVolumeCells[nCell * 2];
        nListCount = g_FogVolumeCells[nCell * 2 + 1];
    }

    for (uint i = 0u; i < nListCount; i++)
    {
        FogVolume_t volume = g_FogVolumes[g_FogVolumeCells[nListStart + i]];
        vec3 vUnit = vec3(dot(vPosition, volume.vUnitX), dot(vPosition, volume.vUnitY), dot(vPosition, volume.vUnitZ));

        if (any(lessThan(vUnit, vec3(0.0))) || any(greaterThan(vUnit, vec3(1.0))))
        {
            continue;
        }

        float flWeight = pow(GetVolumeFalloff(volume, vUnit), volume.vParams.z);

        if (flWeight <= 0.0)
        {
            continue;
        }

        flDensity = max(flDensity, flWeight * volume.vParams.y);

        if (volume.vParams.w >= 0.0)
        {
            flIndirectStrength = mix(flIndirectStrength, volume.vParams.w, flWeight);
        }

        if (volume.vHeightParams.z != 0.0)
        {
            vTint = mix(vTint, volume.vTint.rgb, flWeight);
        }
    }

    flDensity = saturate(flDensity);

    if (bIs8Bit)
    {
        flDensity = floor(flDensity * 255.0 + 0.5) / 255.0;
    }

    return flDensity;
}

// Distance along the view direction of a slice, by its position in the grid from 0 to 1
float GetSliceDepth(float flSlice)
{
    if (g_vFogDepthWarp.x > 0.0)
    {
        float flWarped = (pow(g_vFogDepthWarp.x + 1.0, flSlice) - 1.0) / g_vFogDepthWarp.x;
        return g_vFogNearRange.x + g_vFogNearRange.y * flWarped;
    }

    return g_vFogNearRange.x + g_vFogNearRange.y * flSlice * flSlice;
}

// The baked light of the fog at a position, which is zero outside of the controller's box
vec3 GetFogIndirectLighting(vec3 vPositionWs)
{
    return textureLod(g_tFogIrradiance, vPositionWs * g_vFogIrradianceScale + g_vFogIrradianceBias, 0.0).rgb;
}

// Unless the fog keeps its intermediate lighting as floats, the light clipmaps and slice lighting are stored as
// sqrt(light * 0.5) in 8 bits per channel, which caps the light they hold at 2.0.
// Lights that are bright close to their source, such as a lamp seen in haze, saturate here.
const float MAX_STORED_FOG_LIGHT = 2.0;

// How much of a light reaches a position through a tile of a shadow map. A position outside the tile is shadowed,
// unless it is clamped to the tile, as at the seams between the faces of a point light.
float GetFogShadowFromTile(sampler2DShadow shadowMap, mat4 matWorldToShadow, vec4 vOffsetScale, vec3 vPositionWs, bool bClampToTile)
{
    vec4 vClipPos = matWorldToShadow * vec4(vPositionWs, 1.0);

    if (vClipPos.w <= 0.0)
    {
        return 0.0;
    }

    vec3 vShadowCoords = vClipPos.xyz / vClipPos.w;
    vec2 vTexelSize = 1.0 / vec2(textureSize(shadowMap, 0));

    // The tile edge is inset by three texels, so the filter stays inside the tile
    vec2 vTileEdge = vOffsetScale.zw - 3.0 * vTexelSize;

    if (vShadowCoords.z < 0.0 || vShadowCoords.z > 1.0)
    {
        return 0.0;
    }

    vec2 vFromCenter = vShadowCoords.xy - vOffsetScale.xy;

    if (bClampToTile)
    {
        vShadowCoords.xy = vOffsetScale.xy + clamp(vFromCenter, -vTileEdge, vTileEdge);
    }
    else if (any(greaterThan(abs(vFromCenter), vTileEdge)))
    {
        return 0.0;
    }

    float flShadowRef = saturate(vShadowCoords.z + SHADOW_RECEIVER_DEPTH_BIAS);

    return ComputeShadow_PCF_3x3_Gaussian(shadowMap, vShadowCoords.xy, flShadowRef, vTexelSize);
}

// How much of a light reaches a position through its shadow map of the scene
float GetFogShadow(int nShadowSlot, vec3 vPositionWs)
{
    return GetFogShadowFromTile(g_tBarnLightShadowDepth, g_matLightWorldToShadow[nShadowSlot], g_vLightShadowOffsetScale[nShadowSlot], vPositionWs, false);
}

// How much of a light reaches a position through its faces in the fog shadow atlas. The face of a point light is the
// one along the largest axis of the offset to the position, and a face that was not rendered leaves the light unshadowed.
float GetFogAtlasShadow(FogLight_t light, int nFirstFace, vec3 vPositionWs)
{
    bool bIsSpot = light.vPosition_Spot.w != 0.0;
    int nFace = nFirstFace;

    if (!bIsSpot)
    {
        vec3 vOffset = vPositionWs - light.vPosition_Spot.xyz;
        vec3 vAbsOffset = abs(vOffset);
        int nAxis = 2;

        if (vAbsOffset.x >= vAbsOffset.y && vAbsOffset.x >= vAbsOffset.z)
        {
            nAxis = 0;
        }
        else if (vAbsOffset.y >= vAbsOffset.z)
        {
            nAxis = 1;
        }

        nFace += nAxis * 2;

        if (vOffset[nAxis] < 0.0)
        {
            nFace += 1;
        }
    }

    FogShadowFace_t face = g_FogShadowFaces[nFace];

    if (face.vOffsetScale.z == 0.0)
    {
        return 1.0;
    }

    return GetFogShadowFromTile(g_tFogShadowDepth, face.matWorldToShadow, face.vOffsetScale, vPositionWs, !bIsSpot);
}

// Light of one fog light at a position
vec3 GetFogLight(int i, vec3 vPositionWs)
{
    FogLight_t light = g_FogLights[i];
    vec3 vColor = light.vColor_InnerCos.rgb;

    vec3 vLightPositionWs = light.vPosition_Spot.xyz;
    vec3 vToLight = vLightPositionWs - vPositionWs;
    float flDistanceSquared = dot(vToLight, vToLight);

    if (flDistanceSquared > light.vFalloff.z)
    {
        return vec3(0.0);
    }

    float flClampedDistanceSquared = max(flDistanceSquared, 36.0);
    float flAttenuation = saturate(1.0 / dot(vec2(sqrt(flClampedDistanceSquared), flClampedDistanceSquared), light.vFalloff.xy) - light.vFalloff.w);

    if (flAttenuation <= 0.0)
    {
        return vec3(0.0);
    }

    int nStoreIndex = int(light.vParams.x);
    vec3 vCone = vec3(1.0);

    if (light.vPosition_Spot.w != 0.0)
    {
        float flCosAngle = dot(normalize(vToLight), -light.vDirection_OuterCos.xyz);
        float flOuterCos = light.vDirection_OuterCos.w;
        float flInnerCos = light.vColor_InnerCos.w;

        if (flCosAngle <= flOuterCos)
        {
            return vec3(0.0);
        }

        vCone = vec3(saturate((flCosAngle - flOuterCos) / max(flInnerCos - flOuterCos, 0.01)));

        // The cookie takes the place of the cone falloff
        if (nStoreIndex >= 0 && g_vLightShadowParams[nStoreIndex].y >= 0.0)
        {
            vCone = CalculateDynamicLightCookie(uint(nStoreIndex), vLightPositionWs, vPositionWs, g_vLightShadowParams[nStoreIndex].y);
        }

        if (vCone == vec3(0.0))
        {
            return vec3(0.0);
        }
    }

    // The shadow scales the light twice, so a partly shadowed light is darker than it is in the scene
    float flShadow = 1.0;
    int nShadowFace = int(light.vParams.z);

    if (nShadowFace >= 0)
    {
        flShadow = GetFogAtlasShadow(light, nShadowFace, vPositionWs);

        if (flShadow <= 0.0)
        {
            return vec3(0.0);
        }
    }
    else if (nStoreIndex >= 0 && light.vParams.y != 0.0 && g_vLightShadowParams[nStoreIndex].x >= 0.0)
    {
        bool bIsStationaryLight = uint(nStoreIndex) < g_nNumLights[0];
        float flShadowStrength = bIsStationaryLight ? g_flMixedShadowStrength : 1.0;

        flShadow = mix(1.0, GetFogShadow(int(g_vLightShadowParams[nStoreIndex].x), vPositionWs), flShadowStrength);

        if (flShadow <= 0.0)
        {
            return vec3(0.0);
        }
    }

    return vColor * flShadow * flAttenuation * vCone * flShadow;
}

// Mip of a barn light's projected cookie whose texels cover a footprint at a position, 0 for other cookies.
// matFootprint: the edges of the footprint across the view in world units, a column per axis.
float GetFogCookieLod(BarnLightConstants barnLight, vec3 vPositionWs, mat2x3 matFootprint)
{
    if (barnLight.m_vBarnLightColor_flCookie.w <= 0.0)
    {
        return 0.0;
    }

    vec2 vUvScale = abs(barnLight.m_vBarnLightCookieParameters.zw);
    vec4 vClip = barnLight.m_mBarnFrustum * vec4(vPositionWs, 1.0);
    vec2 vNdc = vClip.xy / vClip.w;
    float flUvExtent = 0.0;

    for (int nAxis = 0; nAxis < 2; nAxis++)
    {
        // Change of ndc along the edge, where ndc spans twice the uv
        vec4 vClipStep = barnLight.m_mBarnFrustum * vec4(matFootprint[nAxis], 0.0);
        vec2 vNdcStep = (vClipStep.xy - vNdc * vClipStep.w) / vClip.w;
        flUvExtent = max(flUvExtent, length(vNdcStep * 0.5 * vUvScale));
    }

    float flCookieSize = float(textureSize(g_tLightCookieTexture, 0).x);
    return log2(max(flUvExtent * flCookieSize, 1.0));
}

// Light of one face of a barn light at a position, with its cookie filtered over a footprint
vec3 GetFogBarnLight(int i, vec3 vPositionWs, mat2x3 matFootprint)
{
    vec4 vParams = g_vFogBarnLight[i];
    BarnLightConstants barnLight = g_BarnLights[int(vParams.x)];

    vec3 vNdc;

    if (!GetBarnLightNdc(barnLight, vPositionWs, vNdc))
    {
        return vec3(0.0);
    }

    float flSkirtFade = GetBarnLightSkirtFade(barnLight, vNdc.z);

    if (flSkirtFade == 0.0)
    {
        return vec3(0.0);
    }

    vec3 vLightDir;
    float flAttenuation = GetBarnLightAttenuation(barnLight, vPositionWs, flSkirtFade, vLightDir);

    vec3 vLight = barnLight.m_vBarnLightColor_flCookie.xyz * (flAttenuation * vParams.y);
    vLight *= GetBarnLightCookie(barnLight, vNdc, vLightDir, GetFogCookieLod(barnLight, vPositionWs, matFootprint));

    if (vLight == vec3(0.0) || vParams.z == 0.0)
    {
        return vLight;
    }

    return vLight * GetBarnLightShadow(barnLight, vNdc);
}

// Light the fog scatters towards the eye at a position, for a sample covering a footprint
vec3 GetFogLighting(vec3 vPositionWs, mat2x3 matFootprint)
{
    vec3 vStaticLighting = vec3(0.0);
    vec3 vDynamicLighting = vec3(0.0);

    // The baked lights only exist inside the clipmaps
    bool bIs8Bit = g_nFogLightStorageIs8Bit != 0;
    bool bInsideClipmap = !bIs8Bit || IsInsideFogClipmap(vPositionWs);
    int nFirstLight = bInsideClipmap ? 0 : g_nFogStaticLightCount;

    for (int i = nFirstLight; i < g_nFogLightCount; i++)
    {
        vec3 vLight = GetFogLight(i, vPositionWs);

        if (i < g_nFogStaticLightCount)
        {
            vStaticLighting += vLight;
        }
        else
        {
            vDynamicLighting += vLight;
        }
    }

    for (int i = 0; i < g_nFogBarnLightCount; i++)
    {
        vDynamicLighting += GetFogBarnLight(i, vPositionWs, matFootprint);
    }

    if (!bIs8Bit)
    {
        return vStaticLighting + vDynamicLighting;
    }

    if (bInsideClipmap)
    {
        vec3 vStored = sqrt(min(vStaticLighting, vec3(MAX_STORED_FOG_LIGHT)) / MAX_STORED_FOG_LIGHT);
        vStored = floor(vStored * 255.0 + 0.5) / 255.0;
        vStaticLighting = vStored * vStored * MAX_STORED_FOG_LIGHT;
    }

    return min(vStaticLighting + vDynamicLighting, vec3(MAX_STORED_FOG_LIGHT));
}

// Ray through a point of the grid's columns, scaled to advance one unit along the view direction per unit of depth
vec3 GetFogRay(vec2 vColumn, vec2 vGridSize)
{
    vec2 vNdc = vColumn / vGridSize * 2.0 - 1.0;
    // The projection inverse gives a point on the near plane in view space, which is also the ray from the camera
    vec4 vViewRay = g_matProjectionToWorld * vec4(vNdc, 1.0, 1.0);
    vec3 vRay = transpose(mat3(g_matWorldToView)) * (vViewRay.xyz / vViewRay.w);
    return vRay / dot(vRay, g_vCameraDirWs);
}

const int FROXEL_SAMPLE_COUNT = 4;

// Points of a froxel as offsets from its center in columns and slices, one in each half of every axis pair
const vec3 g_vFroxelSampleOffsets[FROXEL_SAMPLE_COUNT] = vec3[](
    vec3(-0.25, -0.25, -0.25),
    vec3(0.25, 0.25, -0.25),
    vec3(0.25, -0.25, 0.25),
    vec3(-0.25, 0.25, 0.25)
);

// Lights a froxel at its fixed points. The light is weighted by the density at each point,
// so points outside of the fog do not darken the light of the froxel.
void LightFroxel(ivec3 vFroxel, ivec3 vGridSize)
{
    float flSlice = (float(vFroxel.z) + 0.5) / float(vGridSize.z);
    float flDepth = GetSliceDepth(flSlice);
    float flSliceThickness = flDepth - GetSliceDepth(max(0.0, flSlice - 1.0 / float(vGridSize.z)));

    // The ray is affine in the column, so the steps give the ray of any point in the froxel.
    // Each point covers half of the froxel across the view. Along the view the points alone filter
    // the light, as a slice is often thicker than a narrow beam.
    vec2 vColumn = vec2(vFroxel.xy) + 0.5;
    vec3 vCenterRay = GetFogRay(vColumn, vec2(vGridSize.xy));
    vec3 vColumnStep = GetFogRay(vColumn + vec2(1.0, 0.0), vec2(vGridSize.xy)) - vCenterRay;
    vec3 vRowStep = GetFogRay(vColumn + vec2(0.0, 1.0), vec2(vGridSize.xy)) - vCenterRay;
    mat2x3 matFootprint = 0.5 * flDepth * mat2x3(vColumnStep, vRowStep);

    vec3 vWeightedLighting = vec3(0.0);
    float flDensitySum = 0.0;

    for (int i = 0; i < FROXEL_SAMPLE_COUNT; i++)
    {
        vec3 vOffset = g_vFroxelSampleOffsets[i];
        vec3 vRay = vCenterRay + vOffset.x * vColumnStep + vOffset.y * vRowStep;
        vec3 vPositionWs = g_vCameraPositionWs + vRay * (flDepth + vOffset.z * flSliceThickness);

        float flIndirectStrength;
        vec3 vTint;
        float flDensity = GetFogDensity(vPositionWs, flIndirectStrength, vTint);

        if (flDensity <= 0.0)
        {
            continue;
        }

        vec3 vLighting = GetFogLighting(vPositionWs, matFootprint);

        if (flIndirectStrength > 0.0)
        {
            vLighting += GetFogIndirectLighting(vPositionWs) * flIndirectStrength;
        }

        vWeightedLighting += vLighting * vTint * flDensity;
        flDensitySum += flDensity;
    }

    vec3 vLighting = flDensitySum > 0.0 ? vWeightedLighting / flDensitySum : vec3(0.0);
    imageStore(g_tFogLightingOut, vFroxel, vec4(vLighting, flDensitySum / float(FROXEL_SAMPLE_COUNT)));
}

// Averages taps at the four corners of a froxel. With 8 bit storage the taps lie half a slice before and after
// the froxel along the ray, four on each side.
vec4 GetFilteredFroxel(ivec3 vFroxel, ivec3 vGridSize)
{
    bool bIs8Bit = g_nFogLightStorageIs8Bit != 0;
    int nTapCount = bIs8Bit ? 8 : 4;

    vec3 vTexelSize = 1.0 / vec3(vGridSize);
    vec3 vCenter = (vec3(vFroxel) + 0.5) * vTexelSize;
    vec3 vOffset = vec3(0.5, 0.5, bIs8Bit ? 0.5 : 0.0) * vTexelSize;
    vec4 vSum = vec4(0.0);

    for (int i = 0; i < nTapCount; i++)
    {
        vec3 vSign = vec3(i & 1, (i >> 1) & 1, (i >> 2) & 1) * 2.0 - 1.0;
        vSum += textureLod(g_tFogLighting, vCenter + vSign * vOffset, 0.0);
    }

    return vSum / float(nTapCount);
}

int GetColumnSliceCount(ivec2 vColumn, int nGridDepth)
{
#if D_PASS == 2
    return nGridDepth;
#else
    return g_nFogSliceCountValid != 0 ? int(imageLoad(g_tFogSliceCount, vColumn).r) : nGridDepth;
#endif
}

void IntegrateColumn(ivec2 vColumn, ivec3 vGridSize)
{
    vec3 vRay = GetFogRay(vec2(vColumn) + 0.5, vec2(vGridSize.xy));
    float flScattering = g_vFogScatteringFadeIn.x * length(vRay);

    vec3 vScatter = vec3(0.0);
    float flOpticalDepth = 0.0;
    float flPreviousDepth = 0.0;

    int nSliceCount = GetColumnSliceCount(vColumn, vGridSize.z);

    for (int nSlice = 0; nSlice < nSliceCount; nSlice++)
    {
        float flDepth = GetSliceDepth((float(nSlice) + 0.5) / float(vGridSize.z));
        vec4 vFroxel = GetFilteredFroxel(ivec3(vColumn, nSlice), vGridSize);

        float flFadeIn = saturate(flDepth * g_vFogScatteringFadeIn.z + g_vFogScatteringFadeIn.w);
        float flExtinction = vFroxel.a * (flDepth - flPreviousDepth) * flScattering * flFadeIn;

        vScatter += vFroxel.rgb * flExtinction * saturate(exp(-flOpticalDepth));
        flOpticalDepth += flExtinction;
        flPreviousDepth = flDepth;

        imageStore(g_tFogVolumeOut, ivec3(vColumn, nSlice), vec4(vScatter, saturate(exp(-flOpticalDepth))));
    }
}

#if D_PASS == 2
// Columns a column is widened by on each side: one for the bilinear reads of the volume, one for the filter of pass 1
const int SLICE_COUNT_HALO = 2;
const int HALO_TILE_SIZE = 8 + 2 * SLICE_COUNT_HALO;

// Furthest depth under each column of the group and its halo, reverse Z
shared float s_ColumnDepth[HALO_TILE_SIZE][HALO_TILE_SIZE];

// Slices up to the one holding a view depth, plus one for the bilinear read along the ray and one for the filter
int GetSliceCountForDepth(float flDepth, int nGridDepth)
{
    // Sky, cleared and viewmodel depths sit outside the scene range, and do not cap the column
    float flSceneNear = max(g_flViewportMinZ, g_flViewportMaxZ);
    float flSceneFar = min(g_flViewportMinZ, g_flViewportMaxZ);

    if (flDepth <= flSceneFar || flDepth >= flSceneNear)
    {
        return nGridDepth;
    }

    float flNormalizedDepth = RemapValClamped(flDepth, g_flViewportMinZ, g_flViewportMaxZ, 0.0, 1.0);
    float flViewDepth = 1.0 / fma(flNormalizedDepth, g_vInvProjRow3.z, g_vInvProjRow3.w);
    float flSliceDepth = (flViewDepth - g_vFogNearRange.x) / g_vFogNearRange.y;

    if (flSliceDepth >= 1.0)
    {
        return nGridDepth;
    }

    flSliceDepth = max(flSliceDepth, 0.0);
    float flSlice = g_vFogDepthWarp.x > 0.0
        ? log2(flSliceDepth * g_vFogDepthWarp.x + 1.0) * g_vFogDepthWarp.y
        : sqrt(flSliceDepth);

    return min(int(ceil(flSlice * float(nGridDepth))) + 2, nGridDepth);
}

void CountColumnSlices(ivec2 vGroupOrigin, ivec2 vLocal, ivec3 vGridSize)
{
    ivec2 vDepthSize = textureSize(g_tFogSceneDepth, 0);

    for (int i = vLocal.y * 8 + vLocal.x; i < HALO_TILE_SIZE * HALO_TILE_SIZE; i += 64)
    {
        ivec2 vHalo = ivec2(i % HALO_TILE_SIZE, i / HALO_TILE_SIZE);
        ivec2 vColumn = clamp(vGroupOrigin + vHalo - SLICE_COUNT_HALO, ivec2(0), vGridSize.xy - 1);
        ivec2 vFirst = vColumn * vDepthSize / vGridSize.xy;
        ivec2 vEnd = min(((vColumn + 1) * vDepthSize + vGridSize.xy - 1) / vGridSize.xy, vDepthSize);

        float flFurthest = 1.0;

        for (int y = vFirst.y; y < vEnd.y; y++)
        {
            for (int x = vFirst.x; x < vEnd.x; x++)
            {
                flFurthest = min(flFurthest, texelFetch(g_tFogSceneDepth, ivec2(x, y), 0).r);
            }
        }

        s_ColumnDepth[vHalo.y][vHalo.x] = flFurthest;
    }

    barrier();

    float flFurthest = 1.0;

    for (int y = 0; y <= 2 * SLICE_COUNT_HALO; y++)
    {
        for (int x = 0; x <= 2 * SLICE_COUNT_HALO; x++)
        {
            flFurthest = min(flFurthest, s_ColumnDepth[vLocal.y + y][vLocal.x + x]);
        }
    }

    ivec2 vColumn = vGroupOrigin + vLocal;

    if (all(lessThan(vColumn, vGridSize.xy)))
    {
        imageStore(g_tFogSliceCountOut, vColumn, vec4(GetSliceCountForDepth(flFurthest, vGridSize.z)));
    }
}
#endif

void main()
{
    ivec3 vGridSize = ivec3(g_vFogGridSize);
    ivec3 vFroxel = ivec3(gl_GlobalInvocationID);

#if D_PASS == 2
    CountColumnSlices(ivec2(gl_WorkGroupID.xy) * 8, ivec2(gl_LocalInvocationID.xy), vGridSize);
    return;
#endif

    if (any(greaterThanEqual(vFroxel.xy, vGridSize.xy)))
    {
        return;
    }

#if D_PASS == 0
    if (vFroxel.z >= GetColumnSliceCount(vFroxel.xy, vGridSize.z))
    {
        return;
    }

    LightFroxel(vFroxel, vGridSize);
#else
    IntegrateColumn(vFroxel.xy, vGridSize);
#endif
}
