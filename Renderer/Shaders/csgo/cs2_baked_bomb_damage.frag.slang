#version 460

#define MIN_ALPHA 0.6
#define FADE_START_DISTANCE 1024
#define FADE_OUT_DISTANCE 4096
#define PULSE_STRENGTH 768.0
#define PULSE_DIM 0.35

#define DITHER_BLOCK_SIZE 4
#define DITHER_THRESHOLD 2

#define UV_SCALE 2.0

uniform sampler2D g_tColor; // SrgbRead(true) RepresentativeTexture

flat in vec4 vtxColor;
in vec2 vtxUv;
in vec4 vtxClipPos;
in vec3 vtxWorldPos;
flat in float vtxPhase;

out vec4 outputColor;

#include "../common/utils.slang"
#include "../common/view_constants.slang"

bool Dither()
{
    vec2 screenPos = NdcToScreenUv(vtxClipPos.xy / vtxClipPos.w) * g_vViewportSize;
    return mod(screenPos.x, DITHER_BLOCK_SIZE) < DITHER_THRESHOLD != mod(screenPos.y, DITHER_BLOCK_SIZE) < DITHER_THRESHOLD;
}

void main(void)
{
    if (Dither())
    {
        discard;
    }
    
    float distanceToCamera = length(vtxWorldPos - g_vCameraPositionWs);

    float unitPhase = mod(g_flTime - vtxPhase / PULSE_STRENGTH, 1.0);

    float fade = 1.0 - smoothstep(FADE_START_DISTANCE, FADE_OUT_DISTANCE, distanceToCamera);
    float alpha = mix(MIN_ALPHA, 1.0, fade);
    alpha *= 1.0 - PULSE_DIM * unitPhase * unitPhase;

    vec2 uv = vtxUv * UV_SCALE + vec2(-unitPhase, 0.0);
    outputColor = texture(g_tColor, uv) * vtxColor;
    if (outputColor.a <= 0.1)
    {
        discard;
    }

    outputColor.a *= alpha;
}
