#version 460

#include "../common/utils.slang"
#include "../common/instancing.slang"
#include "../common/animation.slang"
#include "../common/shared_combos.slang"
#include "csgo_environment_features.slang"
#include "../common/surface_height_layers_vs.slang"

out vec2 vRawTexCoord2; // Second UV set before the layer transform

void main()
{
    vec4 baseUvs = WriteHeightLayerVertex();

    vRawTexCoord2 = baseUvs.zw;

    vColorBlendValues.a = clamp(vColorBlendValues.a, 0.001, 1.0);
}
