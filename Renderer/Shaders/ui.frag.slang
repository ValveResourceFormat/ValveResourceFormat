#version 460

// Value of nTexture for the picture of a viewport, 0 is none
const uint TEXTURE_PICTURE = 1u;

flat in vec4 vPlace;
flat in vec4 vColorTopLeft;
flat in vec4 vColorTopRight;
flat in vec4 vColorBottomLeft;
flat in vec4 vColorBottomRight;
flat in vec4 vRadii;
flat in float flLineWidth;
flat in vec2 vTextureOrigin;
flat in uint nTexture;

uniform sampler2D g_tPicture; // top row first

out vec4 outputColor; // sRGB with premultiplied alpha

// Distance in pixels to the edge of the rounded rectangle, negative inside
float GetEdgeDistance(vec2 position)
{
    vec2 fromCenter = position - (vPlace.xy + vPlace.zw) * 0.5;
    vec2 radii = fromCenter.y < 0.0 ? vRadii.xy : vRadii.wz;
    float radius = fromCenter.x < 0.0 ? radii.x : radii.y;
    vec2 fromCorner = abs(fromCenter) - (vPlace.zw - vPlace.xy) * 0.5 + radius;

    return min(max(fromCorner.x, fromCorner.y), 0.0) + length(max(fromCorner, 0.0)) - radius;
}

void main()
{
    vec2 fromLeftTop = gl_FragCoord.xy - vPlace.xy;

    // Interpolate here, because vertex interpolation would show the diagonal between the two triangles
    vec2 fraction = fromLeftTop / (vPlace.zw - vPlace.xy);
    vec4 top = mix(vColorTopLeft, vColorTopRight, fraction.x);
    vec4 bottom = mix(vColorBottomLeft, vColorBottomRight, fraction.x);
    vec4 color = mix(top, bottom, fraction.y);

    if (nTexture == TEXTURE_PICTURE)
    {
        color *= vec4(texelFetch(g_tPicture, ivec2(fromLeftTop + vTextureOrigin), 0).rgb, 1.0);
    }

    float distance = GetEdgeDistance(gl_FragCoord.xy);
    float coverage = clamp(0.5 - distance, 0.0, 1.0);

    if (flLineWidth > 0.0)
    {
        coverage = min(coverage, clamp(0.5 + distance + flLineWidth, 0.0, 1.0));
    }

    outputColor = color * coverage;
}
