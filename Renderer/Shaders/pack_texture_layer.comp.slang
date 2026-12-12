#version 460

// Copies one mip of a texture into a layer of an array texture, stretched over it when their sizes differ
layout(local_size_x = 8, local_size_y = 8) in;

uniform sampler2D g_tSource;
uniform float g_flSourceLevel;

layout(binding = 0, rgba8) uniform writeonly image2D g_tLayer;

void main()
{
    ivec2 coord = ivec2(gl_GlobalInvocationID.xy);
    ivec2 size = imageSize(g_tLayer);

    if (any(greaterThanEqual(coord, size)))
    {
        return;
    }

    imageStore(g_tLayer, coord, textureLod(g_tSource, (vec2(coord) + 0.5) / vec2(size), g_flSourceLevel));
}
