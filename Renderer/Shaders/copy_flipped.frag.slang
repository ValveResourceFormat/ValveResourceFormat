#version 460

// Single sample color target, top row first
layout (binding = 0) uniform sampler2D g_tSource;

out vec4 outputColor;

void main()
{
    int row = textureSize(g_tSource, 0).y - 1 - int(gl_FragCoord.y);

    outputColor = texelFetch(g_tSource, ivec2(int(gl_FragCoord.x), row), 0);
}
