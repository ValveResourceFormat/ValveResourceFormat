#version 460

// One camera facing quad per flake. Flakes fall in columns of cells around the camera, each column drawing
// a run of instances that covers its part of the view, and are lit once per flake.
#define VRF_VERTEX_STAGE
#define SEASONAL_SNOWFALL 1

#include "citadel_snowfall_features.slang"
#include "../common/utils.slang"
#include "../common/view_constants.slang"
#include "../common/shared_combos.slang"
#include "../common/citadel_snow.slang"
#include "../common/lighting_particle.slang"

struct SnowfallColumn_t
{
    int FirstInstance;
    int _padding;
    ivec2 CellOffset; // from the cell under the camera
};

layout(std430, binding = 6) readonly buffer g_SnowfallColumns
{
    SnowfallColumn_t g_snowfallColumns[];
};

uniform int g_nSnowfallColumnCount;

uniform float g_flCellSize = 32.0;
uniform float g_flFallSpeed = 40.0;
uniform float g_flFallSpeedVariation = 0.25;
uniform float g_flFlakeSpacing = 64.0;
uniform vec2 g_vWind = vec2(8.0);
uniform float g_flNearClip;
uniform float g_flSway = 6.0;
uniform float g_flFarClip = 1200.0;
uniform float g_flSwayFrequency = 0.3;
uniform float g_flFlakeNormalUp = 0.5;
uniform float g_flFlakeRadius = 0.75;
uniform float g_flFlakeSpin = 0.5;
uniform float g_flFlakeRadiusVariation = 0.5;

out vec2 vDiscCoord;
flat out vec3 vFlakeCenter;
flat out vec3 vFlakeLight;
#if (F_FLAKE_STENCIL == 1)
out vec2 vStencilCoord;
#endif

vec3 SnowfallRandom(ivec3 seed)
{
    return vec3(SnowGlintHash(uvec3(seed)) >> 8u) * 5.9604645e-08;
}

// The range of heights above the camera where the column is inside the far sphere and the side planes of the view
bool GetColumnHeightRange(vec2 toColumn, float halfCell, out vec2 range)
{
    vec2 nearest = max(abs(toColumn) - vec2(halfCell), vec2(0.0));
    float farSquared = g_flFarClip * g_flFarClip - dot(nearest, nearest);

    if (farSquared <= 0.0)
    {
        range = vec2(0.0);
        return false;
    }

    range = vec2(-1.0, 1.0) * sqrt(farSquared);

    mat4 worldToProjectionRows = transpose(g_matWorldToProjection);

    for (int i = 0; i < 4; i++)
    {
        vec3 plane = worldToProjectionRows[3].xyz + worldToProjectionRows[i >> 1].xyz * (((i & 1) != 0) ? -1.0 : 1.0);
        float distance = dot(plane.xy, toColumn) + (abs(plane.x) + abs(plane.y)) * halfCell;

        if (plane.z > 0.0)
        {
            range.x = max(range.x, -distance / plane.z);
        }
        else if (plane.z < 0.0)
        {
            range.y = min(range.y, -distance / plane.z);
        }
        else if (distance < 0.0)
        {
            return false;
        }
    }

    return range.x <= range.y;
}

bool IsOccludedFromSky(vec3 position)
{
    vec3 coords = (g_matWorldToSnowOcclusion * vec4(position, 1.0)).xyz;

    if (any(notEqual(saturate(coords.xy), coords.xy)) || coords.z < 0.0)
    {
        return true;
    }

    if (coords.z > 1.0)
    {
        return false;
    }

    return textureLod(g_tSnowOcclusionDepth, vec3(coords.xy, coords.z + g_vSnowOcclusionParams.x), 0.0) < 0.5;
}

void Cull()
{
    vDiscCoord = vec2(0.0);
    vFlakeCenter = vec3(0.0);
    vFlakeLight = vec3(0.0);
#if (F_FLAKE_STENCIL == 1)
    vStencilCoord = vec2(0.0);
#endif
    gl_Position = vec4(2.0, -2.0, 2.0, 1.0);
}

void main()
{
    vec2 corner = vec2(float(gl_VertexID & 1), float(gl_VertexID >> 1)) * 2.0 - 1.0;

    int first = 0;
    int last = g_nSnowfallColumnCount - 1;

    while (first < last)
    {
        int middle = (first + last + 1) / 2;

        if (g_snowfallColumns[middle].FirstInstance <= gl_InstanceID)
        {
            first = middle;
        }
        else
        {
            last = middle - 1;
        }
    }

    SnowfallColumn_t column = g_snowfallColumns[first];

    vec3 cameraPosition = g_vCameraPositionWs;
    vec2 windOffset = g_vWind * g_flTime;
    ivec2 cell = ivec2(floor((cameraPosition.xy - windOffset) / g_flCellSize)) + column.CellOffset;
    vec2 cellCenter = vec2(cell) + 0.5;
    vec2 columnCenter = cellCenter * g_flCellSize + windOffset;

    vec2 heightRange;

    if (!GetColumnHeightRange(columnCenter - cameraPosition.xy, 0.5 * g_flCellSize, heightRange))
    {
        Cull();
        return;
    }

    vec3 columnRandom = SnowfallRandom(ivec3(cell, 1374496523));
    float fall = g_flFallSpeed * (1.0 + g_flFallSpeedVariation * (columnRandom.y * 2.0 - 1.0)) * g_flTime;
    int flake = int(floor((cameraPosition.z + heightRange.x + fall) / g_flFlakeSpacing - columnRandom.x)) + (gl_InstanceID - column.FirstInstance);
    float height = g_flFlakeSpacing * (float(flake) + columnRandom.x) - fall;

    vec3 slotPosition = vec3(columnCenter, height);
    float cellRadius = 0.7072 * g_flCellSize;
    float slotDistance = length(slotPosition - cameraPosition);
    vec3 cameraRight = cross(g_vCameraDirWs, g_vCameraUpDirWs);
    mat4 worldToProjectionRows = transpose(g_matWorldToProjection);

    if (height - cameraPosition.z > heightRange.y || slotDistance > g_flFarClip + cellRadius || slotDistance < g_flNearClip - cellRadius)
    {
        Cull();
        return;
    }

    vec4 slotClip = g_matWorldToProjection * vec4(slotPosition, 1.0);
    vec2 clipMargin = vec2(abs(dot(worldToProjectionRows[0].xyz, cameraRight)), abs(dot(worldToProjectionRows[1].xyz, g_vCameraUpDirWs))) * cellRadius;

    if (slotClip.w <= 0.0 || any(greaterThan(abs(slotClip.xy), vec2(slotClip.w) + clipMargin)))
    {
        Cull();
        return;
    }

    float sway = min(g_flSway, 0.25 * g_flCellSize);
    vec3 placementRandom = SnowfallRandom(ivec3(cell.x ^ 739982445, cell.y, flake));
    vec3 shapeRandom = SnowfallRandom(ivec3(cell.x ^ 695872825, cell.y, flake));

    float swayFrequency = TAU * g_flSwayFrequency * (0.75 + 0.5 * placementRandom.z);
    vec2 swayPhase = shapeRandom.xy * TAU;
    vec2 swayOffset = vec2(
        0.6 * sin(swayFrequency * g_flTime + swayPhase.x) + 0.4 * sin(2.3 * swayFrequency * g_flTime + swayPhase.y),
        0.6 * sin(1.3 * swayFrequency * g_flTime + swayPhase.y) + 0.4 * sin(1.9 * swayFrequency * g_flTime + swayPhase.x)) * sway;
    vec2 jitter = (placementRandom.xy * 2.0 - 1.0) * max(0.5 - (sway + g_flFlakeRadius) / g_flCellSize, 0.0);

    vec3 center = vec3((cellCenter + jitter) * g_flCellSize + windOffset + swayOffset, height);
    float radius = g_flFlakeRadius * (1.0 - g_flFlakeRadiusVariation * shapeRandom.z);

    vec3 toFlake = center - cameraPosition;
    float flakeDistance = length(toFlake);

    if (flakeDistance > g_flFarClip || flakeDistance < g_flNearClip || IsOccludedFromSky(center))
    {
        Cull();
        return;
    }

    // Flakes smaller than a pixel grow to one, and are dropped at random to keep their covered area
    float pixelRadius = dot(toFlake, g_vCameraDirWs) / (g_vViewportSize.y * abs(dot(worldToProjectionRows[1].xyz, g_vCameraUpDirWs)));
    bool subPixel = radius < pixelRadius;

    if (subPixel && pow2(radius / pixelRadius) <= shapeRandom.x)
    {
        Cull();
        return;
    }

    vec3 position = center + (cameraRight * corner.x + g_vCameraUpDirWs * corner.y) * (subPixel ? pixelRadius : radius);
    vec3 normal = normalize(mix(normalize(-toFlake), vec3(0.0, 0.0, 1.0), g_flFlakeNormalUp));

    vDiscCoord = subPixel ? vec2(0.0) : corner;
    vFlakeCenter = center;

#if (F_FLAKE_STENCIL == 1)
    vec3 spinRandom = SnowfallRandom(ivec3(cell.x ^ 461845907, cell.y, flake));
    float spin = TAU * fract(spinRandom.x + g_flFlakeSpin * (spinRandom.y * 2.0 - 1.0) * g_flTime);
    vec2 spinDirection = vec2(cos(spin), sin(spin));
    vStencilCoord = vec2(corner.x * spinDirection.x - corner.y * spinDirection.y, corner.x * spinDirection.y + corner.y * spinDirection.x) * vec2(0.5, -0.5) + 0.5;
#endif

#if (D_BAKED_LIGHTING_FROM_PROBE == 1)
    g_nObjectIndex = 0u;
#endif

    ParticleLight_t light = CalculateParticleLighting(center, normal, 1.0, true);
    vFlakeLight = light.Ambient + light.Direct;

    gl_Position = g_matWorldToProjection * vec4(position, 1.0);
}
