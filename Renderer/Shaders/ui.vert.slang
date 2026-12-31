#version 460

#include "common/utils.slang"

// One rectangle per instance, in pixels from the upper left corner of the window
in vec4 vPLACE; // left, top, right, bottom
in vec4 vCLIP; // left, top, right, bottom
in vec4 vCOLOR_TOP_LEFT; // sRGB with premultiplied alpha
in vec4 vCOLOR_TOP_RIGHT;
in vec4 vCOLOR_BOTTOM_LEFT;
in vec4 vCOLOR_BOTTOM_RIGHT;
in vec4 vRADII; // upper left, upper right, lower right, lower left
in float flLINE_WIDTH; // 0 fills the rectangle
in float flFADE_WIDTH; // 0 for sharp edges
in vec2 vTEXTURE_ORIGIN; // texel at the upper left corner
in vec2 vTEXTURE_SIZE; // in texels, 0 for one texel per pixel
in uint nTEXTURE;

flat out vec4 vPlace;
flat out vec4 vColorTopLeft;
flat out vec4 vColorTopRight;
flat out vec4 vColorBottomLeft;
flat out vec4 vColorBottomRight;
flat out vec4 vRadii;
flat out float flLineWidth;
flat out float flFadeWidth;
flat out vec2 vTextureOrigin;
flat out vec2 vTextureSize;
flat out uint nTexture;

uniform vec2 g_vWindowSize;

void main()
{
    // Include the pixels that the edges of a scaled rectangle cover only in part
    vec2 leftTop = floor(max(vPLACE.xy, vCLIP.xy));
    vec2 rightBottom = max(ceil(min(vPLACE.zw, vCLIP.zw)), leftTop);
    vec2 corner = vec2(float(gl_VertexID % 2), float(gl_VertexID / 2));
    vec2 position = mix(leftTop, rightBottom, corner) / g_vWindowSize;

    gl_Position = vec4(ScreenUvToNdc(position), 0.0, 1.0);

    vPlace = vPLACE;
    vColorTopLeft = vCOLOR_TOP_LEFT;
    vColorTopRight = vCOLOR_TOP_RIGHT;
    vColorBottomLeft = vCOLOR_BOTTOM_LEFT;
    vColorBottomRight = vCOLOR_BOTTOM_RIGHT;
    vRadii = vRADII;
    flLineWidth = flLINE_WIDTH;
    flFadeWidth = flFADE_WIDTH;
    vTextureOrigin = vTEXTURE_ORIGIN;
    vTextureSize = vTEXTURE_SIZE;
    nTexture = nTEXTURE;
}
