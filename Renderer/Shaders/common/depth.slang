#version 460

#ifndef VRF_DEPTH_INCLUDE
#define VRF_DEPTH_INCLUDE

#include "utils.slang"
#include "view_constants.slang"

uniform sampler2D g_tSceneDepth; // reserved

/// The factor that scales a ray from the camera to reach the given depth.
/// flNormalizedDepth: the depth between the minimum and maximum of the viewport, from 0 to 1.
/// vCameraRay: any vector from the camera toward the fragment; only its direction matters.
float GetRayScaleFromNormalizedDepth(float flNormalizedDepth, vec3 vCameraRay)
{
    float invProjTerm = fma(flNormalizedDepth, g_vInvProjRow3.z, g_vInvProjRow3.w);

    // The ray is not the view direction, so its length along the view axis has to be divided out.
    float flPerspectiveCorrection = dot(g_vCameraDirWs, vCameraRay);

    return 1.0 / (invProjTerm * flPerspectiveCorrection);
}

/// Reconstructs the world position a depth stands for, see GetRayScaleFromNormalizedDepth().
vec3 GetWorldPositionFromNormalizedDepth(float flNormalizedDepth, vec3 vCameraRay)
{
    return (g_vCameraPositionWs.xyz + (vCameraRay * GetRayScaleFromNormalizedDepth(flNormalizedDepth, vCameraRay)));
}

/// Reconstructs the world position a window space depth stands for.
/// flSceneDepth: the depth, as a depth buffer under the fragment holds it.
vec3 GetWorldPositionFromDepthValue(float flSceneDepth, vec3 vCameraRay)
{
    float flSceneDepthNormalized = RemapValClamped(flSceneDepth, g_flViewportMinZ, g_flViewportMaxZ, 0.0, 1.0);

    return GetWorldPositionFromNormalizedDepth(flSceneDepthNormalized, vCameraRay);
}

/// A vector from the camera toward a pixel, for a pass that has no world position to derive it from.
/// vFragCoord: the pixel, in gl_FragCoord units.
vec3 GetCameraRay(vec2 vFragCoord)
{
    vec2 vNdc = ScreenUvToNdc(vFragCoord * g_vInvViewportSize);
    vec4 vViewRay = g_matProjectionToWorld * vec4(vNdc, 1.0, 1.0);

    return transpose(mat3(g_matWorldToView)) * (vViewRay.xyz / vViewRay.w);
}

/// The furthest scene depth of the texels in a block, clamped to the texture.
/// vOrigin: the first texel of the block.
/// vScale: the size of the block in texels.
float GetFurthestSceneDepth(ivec2 vOrigin, ivec2 vScale)
{
    ivec2 vMaxTexel = textureSize(g_tSceneDepth, 0) - 1;

    float flFurthestDepth = 1.0;

    for (int y = 0; y < vScale.y; y++)
    {
        for (int x = 0; x < vScale.x; x++)
        {
            flFurthestDepth = min(flFurthestDepth, texelFetch(g_tSceneDepth, min(vOrigin + ivec2(x, y), vMaxTexel), 0).x);
        }
    }

    return flFurthestDepth;
}

/// Reconstructs the world position the scene depth holds under a pixel.
/// vScreenPosition: the pixel of the target being drawn, in gl_FragCoord units.
/// A reduced resolution layer reads the furthest of the scene depth texels under the pixel. The layer
/// is seeded with and occluded by that same depth.
vec3 GetWorldPositionFromDepth(ivec2 vScreenPosition, vec3 vCameraRay)
{
    ivec2 vScale = ivec2(g_vSceneDepthFetchScale);
    float flFurthestDepth = GetFurthestSceneDepth(vScreenPosition * vScale, vScale);

    return GetWorldPositionFromDepthValue(flFurthestDepth, vCameraRay);
}

#endif
