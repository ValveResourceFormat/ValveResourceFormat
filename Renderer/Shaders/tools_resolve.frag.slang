#version 460

#include "common/utils.slang"

uniform int g_iSampleCount;

// Final image with the tools drawn over it, read as linear colors
layout (binding = 0) uniform sampler2DMS g_tSourceMsaa;

out vec4 outputColor;

void main()
{
    ivec2 pixelCoords = ivec2(gl_FragCoord.xy);
    vec3 color = vec3(0.0);

    for (int i = 0; i < g_iSampleCount; i++)
    {
        color += texelFetch(g_tSourceMsaa, pixelCoords, i).rgb;
    }

    color /= float(g_iSampleCount);

    // The target stores gamma colors and is written without sRGB conversion
    outputColor = vec4(SrgbLinearToGamma(color), 1.0);
}
