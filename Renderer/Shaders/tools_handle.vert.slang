#version 460

in vec3 vPOSITION;
in vec4 vCOLOR;
in vec2 vHandleCorner;
in float vHandleSize;

#include "common/utils.slang"
#include "common/view_constants.slang"
#include "common/instancing.slang"

out vec4 vColorOut;
out vec2 vTexCoord;
flat out vec4 vRectPx;

// A quad around the point, twice the size of the handle in pixels across, whatever the distance
void main(void)
{
    mat4 objectToWorld = UnpackMatrix4(CalculateObjectToWorldMatrix());
    vec4 centerPs = g_matWorldToProjection * (objectToWorld * vec4(vPOSITION, 1.0));

    // Snap the top left edge to whole pixels, so the quad covers the same pixels of its texture every frame
    vec2 centerPx = NdcToScreenUv(centerPs.xy / centerPs.w) * g_vViewportSize;
    vec2 minPx = round(centerPx - vHandleSize);
    vec2 maxPx = minPx + 2.0 * vHandleSize;

    vec2 snappedCenterNdc = ScreenUvToNdc((minPx + vHandleSize) * g_vInvViewportSize);
    vec2 extentNdc = g_vInvViewportSize * (2.0 * vHandleSize);

    vec4 positionPs = centerPs;
    positionPs.xy = (snappedCenterNdc + vHandleCorner * extentNdc) * centerPs.w;

    vColorOut = vec4(SrgbGammaToLinear(vCOLOR.rgb), vCOLOR.a);
    vTexCoord = vec2(vHandleCorner.x * 0.5 + 0.5, 0.5 - vHandleCorner.y * 0.5);
    vRectPx = vec4(minPx, maxPx);

    gl_Position = positionPs;
}
