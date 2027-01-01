#version 460

#include "common/utils.slang"

// Values of nTexture, 0 is none
const uint TEXTURE_PICTURE = 1u;
const uint TEXTURE_GLYPH = 2u;
const uint TEXTURE_COLOR_GLYPH = 3u;
const uint TEXTURE_IMAGE = 4u;

// Added coverage at the edges of white text, which looks too thin when blended in sRGB
const float LIGHT_TEXT_CONTRAST = 0.5;

flat in vec4 vPlace;
flat in vec4 vColorTopLeft;
flat in vec4 vColorTopRight;
flat in vec4 vColorBottomLeft;
flat in vec4 vColorBottomRight;
flat in vec4 vRadii;
flat in float flLineWidth;
flat in float flFadeWidth;
flat in vec2 vTextureOrigin;
flat in vec2 vTextureSize;
flat in uint nTexture;

uniform sampler2D g_tPicture; // top row first
uniform sampler2D g_tGlyphs; // coverage in red
uniform sampler2D g_tColorGlyphs; // sRGB with premultiplied alpha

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

// Reads an atlas at a position from 0 to 1 in the rectangle
vec4 ReadAtlas(sampler2D atlas, vec2 fraction, ivec2 texel)
{
    if (vTextureSize.x == 0.0)
    {
        return texelFetch(atlas, texel, 0);
    }

    // Glyphs touch each other in the atlas, so keep the filter inside of this one
    vec2 position = clamp(fraction * vTextureSize, vec2(0.5), vTextureSize - 0.5);
    return textureLod(atlas, (vTextureOrigin + position) / vec2(textureSize(atlas, 0)), 0.0);
}

float GetGlyphCoverage(float coverage, vec4 color)
{
    float brightness = GetLuma(color.rgb) / max(color.a, 0.001);

    return coverage + coverage * (1.0 - coverage) * brightness * LIGHT_TEXT_CONTRAST;
}

void main()
{
    vec2 fromLeftTop = gl_FragCoord.xy - vPlace.xy;
    ivec2 texel = ivec2(fromLeftTop + vTextureOrigin);

    // Interpolate here, because vertex interpolation would show the diagonal between the two triangles
    vec2 fraction = fromLeftTop / (vPlace.zw - vPlace.xy);
    vec4 top = mix(vColorTopLeft, vColorTopRight, fraction.x);
    vec4 bottom = mix(vColorBottomLeft, vColorBottomRight, fraction.x);
    vec4 color = mix(top, bottom, fraction.y);

    if (nTexture == TEXTURE_PICTURE)
    {
        color *= vec4(texelFetch(g_tPicture, texel, 0).rgb, 1.0);
    }
    else if (nTexture == TEXTURE_GLYPH)
    {
        color *= GetGlyphCoverage(ReadAtlas(g_tGlyphs, fraction, texel).r, color);
    }
    else if (nTexture == TEXTURE_COLOR_GLYPH)
    {
        color *= ReadAtlas(g_tColorGlyphs, fraction, texel);
    }
    else if (nTexture == TEXTURE_IMAGE)
    {
        color *= texelFetch(g_tPicture, texel, 0);
    }

    float distance = GetEdgeDistance(gl_FragCoord.xy);
    float coverage = saturate(0.5 - distance);

    if (flLineWidth > 0.0)
    {
        coverage = min(coverage, saturate(0.5 + distance + flLineWidth));
    }

    if (flFadeWidth > 0.0)
    {
        coverage = smoothstep(0.0, flFadeWidth, -distance);
    }

    outputColor = color * coverage;
}
