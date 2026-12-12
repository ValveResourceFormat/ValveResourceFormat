#version 460

#include "citadel_snowfall_features.slang"
#include "../common/utils.slang"
#include "../common/view_constants.slang"
#include "../common/fog.slang"

in vec2 vDiscCoord;
flat in vec3 vFlakeCenter;
flat in vec3 vFlakeLight;
#if (F_FLAKE_STENCIL == 1)
in vec2 vStencilCoord;
#endif

out vec4 outputColor;

uniform vec3 g_vFlakeColor = vec3(0.98, 0.98, 0.98); // SrgbRead(true)
#if (F_FLAKE_STENCIL == 1)
uniform sampler2D g_tFlakeStencil;
uniform float g_flFlakeStencilAlphaTest = 0.5;
#endif

void main()
{
    if (dot(vDiscCoord, vDiscCoord) >= 1.0)
    {
        discard;
    }

#if (F_FLAKE_STENCIL == 1)
    // Flakes grown to a pixel have no disc coordinates and skip the stencil
    if (any(notEqual(vDiscCoord, vec2(0.0))) && texture(g_tFlakeStencil, vStencilCoord).x < g_flFlakeStencilAlphaTest)
    {
        discard;
    }
#endif

    vec3 color = g_vFlakeColor * vFlakeLight;
    ApplyFog(color, vFlakeCenter);

    outputColor = vec4(color, 1.0);
}
