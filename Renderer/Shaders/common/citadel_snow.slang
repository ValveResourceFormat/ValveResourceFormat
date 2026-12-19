#version 460

#ifndef VRF_CITADEL_SNOW_INCLUDE
#define VRF_CITADEL_SNOW_INCLUDE

#include "citadel.slang"
#include "snow_glint.slang"
#include "view_constants.slang"

// Deadlock's seasonal snow, laid over the material of every opaque surface whose shader defines SEASONAL_SNOW, before
// it is lit. SEASONAL_SNOWFALL declares only the constants and the occlusion map, for the falling flakes.
#define SEASONAL_SNOW_OVERLAY 2

#if defined(SEASONAL_SNOW) || defined(SEASONAL_SNOWFALL)
layout(std140, binding = 8) uniform SeasonalSnowConstants
{
    mat4 g_matWorldToSnowOcclusion; // world to occlusion map texture coordinates (xy) and reverse depth (z)
    vec4 g_vSnowOcclusionParams; // x: depth bias, y: tap spacing in texture coordinates, z: normal offset in world units, w: 1 when snow is drawn
    vec4 g_vSnowCoverage; // x: max height, y: slope cosine below which nothing is covered, z: normal detail boost, w: max snow depth
    vec4 g_vSnowSlopeCos; // xy: slope cosine range, zw: wall slope cosine range
    vec4 g_vSnowWallSin; // xy: wall angle sine range, zw: cosine range of the normal cone
    vec4 g_vSnowModulation; // x: 1 / modulation scale, y: modulation normal strength, z: its falloff start, w: edge normal strength
    vec4 g_vSnowTexturing; // xy: modulation brightness and contrast, z: 1 / texture size, w: 1 / slush texture size
    vec4 g_vSnowSlush; // x: slush depth, y: reveal softness, zw: border width below and above
    vec4 g_vSnowSlushBorderSoftness; // xy: border softness below and above
    vec4 g_vSnowOverlay; // x: color strength, y: normal strength, z: roughness strength, w: 1 / texture size, 0 without an overlay
    vec4 g_vSnowOverlayRotation; // xy: cosine and sine of the rotation
    vec4 g_vSnowGlintColor; // rgb: color, a: intensity, 0 without glints
    vec4 g_vSnowGlint; // x: radius in pixels, y: density, z: flake roughness to the fourth power, w: roughness of a glint
    vec4 g_vSnowGlintToLight; // xyz: direction to the light the glints reflect
    vec4 g_vSnowGlintConeCos; // xy: cosine range of the glint cone
};

uniform sampler2DShadow g_tSnowOcclusionDepth; // reserved
#endif

#if defined(SEASONAL_SNOW)
uniform sampler2DArray g_tSnowDetail; // reserved
uniform sampler2DArray g_tSnowBase; // reserved

// Layers of g_tSnowDetail
#define SNOW_NORMAL_ROUGHNESS 0
#define SNOW_OVERLAY_COLOR 1
#define SNOW_OVERLAY_NORMAL_ROUGHNESS 2

// Layers of g_tSnowBase
#define SNOW_COLOR 0
#define SNOW_MODULATION 1
#define SNOW_MODULATION_NORMAL 2
#define SNOW_SLUSH_COLOR 3
#define SNOW_SLUSH_HEIGHT 4
#define SNOW_SLUSH_NORMAL_ROUGHNESS 5

// Maps 32 bits of the hash to 0 to 1
const float SNOW_HASH_SCALE = 2.3283064e-10;

// Snow textures are laid flat over world xy, with v running down y
struct SnowMapping_t
{
    vec2 TexCoord;
    vec2 TexCoordDx;
    vec2 TexCoordDy;
};

vec4 SampleSnowTexture(sampler2DArray tex, int layer, SnowMapping_t mapping, float scale)
{
    return textureGrad(tex, vec3(mapping.TexCoord * scale, layer), mapping.TexCoordDx * scale, mapping.TexCoordDy * scale);
}

// Hemi-octahedral normal, without the flip of the tangent space y the material normal maps have
vec3 DecodeSnowNormal(vec2 encoded)
{
    return HemiOctToFloat32x3(vec2(encoded.x + encoded.y - 1.003922, encoded.x - encoded.y));
}

// How much of the 3x3 occlusion map footprint sees the sky, and the gradient of that in world xy
float SampleSnowOcclusion(vec3 position, vec3 faceNormal, out vec2 edgeGradient)
{
    edgeGradient = vec2(0.0);

    vec3 offsetPosition = position + faceNormal * (g_vSnowOcclusionParams.z * saturate(1.0 - faceNormal.z));
    vec3 coords = (g_matWorldToSnowOcclusion * vec4(offsetPosition, 1.0)).xyz;

    if (any(notEqual(saturate(coords.xy), coords.xy)) || coords.z < 0.0)
    {
        return 0.0;
    }

    if (coords.z > 1.0)
    {
        return 1.0;
    }

    vec2 uvPerWorldX = (g_matWorldToSnowOcclusion * vec4(1.0, 0.0, 0.0, 0.0)).xy;
    vec2 uvPerWorldY = (g_matWorldToSnowOcclusion * vec4(0.0, 1.0, 0.0, 0.0)).xy;

    float planeWeight = saturate((faceNormal.z - 0.3) * (1.0 / 0.3));
    vec2 depthSlope = vec2(0.0);

    if (planeWeight > 0.0)
    {
        vec3 alongX = (g_matWorldToSnowOcclusion * vec4(1.0, 0.0, -faceNormal.x / faceNormal.z, 0.0)).xyz;
        vec3 alongY = (g_matWorldToSnowOcclusion * vec4(0.0, 1.0, -faceNormal.y / faceNormal.z, 0.0)).xyz;
        float determinant = alongX.x * alongY.y - alongX.y * alongY.x;
        depthSlope = vec2(alongX.z * alongY.y - alongY.z * alongX.y, alongY.z * alongX.x - alongX.z * alongY.x) * (planeWeight / determinant);
    }

    float reference = coords.z + g_vSnowOcclusionParams.x;
    float weightSum = 0.0;
    float visibleSum = 0.0;
    float spreadSum = 0.0;
    vec2 gradientSum = vec2(0.0);

    for (int y = -1; y <= 1; y++)
    {
        for (int x = -1; x <= 1; x++)
        {
            float weight = float((2 - abs(x)) * (2 - abs(y)));
            vec2 offset = vec2(x, y) * g_vSnowOcclusionParams.y;
            float visible = texture(g_tSnowOcclusionDepth, vec3(coords.xy + offset, reference + dot(depthSlope, offset))) * weight;

            visibleSum += visible;
            weightSum += weight;
            gradientSum += offset * visible;
            spreadSum += weight * offset.x * offset.x;
        }
    }

    vec2 gradient = gradientSum / spreadSum;
    edgeGradient = vec2(dot(gradient, uvPerWorldX), dot(gradient, uvPerWorldY));

    return visibleSum / weightSum;
}

// The glints of one cell size: flakes jittered in their cells, each lit where it reflects the light into the eye
float SumSnowGlintCells(int level, vec2 cellPosition, mat2 cellToPixels, mat3 normalFrame, vec3 toEye)
{
    float cellSize = exp2(float(level));
    ivec2 baseCell = ivec2(floor(cellPosition / cellSize));
    float sum = 0.0;

    for (int y = -1; y <= 1; y++)
    {
        for (int x = -1; x <= 1; x++)
        {
            ivec2 cell = baseCell + ivec2(x, y);
            vec2 jitter = vec2(SnowGlintHash(uvec3(ivec3(cell, level + 1024))).xy) * SNOW_HASH_SCALE;
            float disk = 1.0 - smoothstep(0.0, g_vSnowGlint.x, length(((vec2(cell) + jitter) * cellSize - cellPosition) * cellToPixels));

            if (disk <= 0.0)
            {
                continue;
            }

            vec2 random = vec2(SnowGlintHash(uvec3(ivec3(cell, level))).xy) * SNOW_HASH_SCALE;
            float cosTheta = sqrt((1.0 - random.x) / (1.0 + (g_vSnowGlint.z - 1.0) * random.x));
            float sinTheta = sqrt(saturate(1.0 - cosTheta * cosTheta));
            float phi = TAU * random.y;
            vec3 flakeNormal = normalFrame * vec3(sinTheta * cos(phi), sinTheta * sin(phi), cosTheta);

            sum += disk * smoothstep(g_vSnowGlintConeCos.x, g_vSnowGlintConeCos.y, dot(reflect(-toEye, flakeNormal), g_vSnowGlintToLight.xyz));
        }
    }

    return sum;
}

// Flakes of a few pixels across at any distance, from cells that double in size with the footprint of the pixel
float GetSnowGlintMask(vec3 position, vec3 normal, vec3 positionDx, vec3 positionDy)
{
    if (dot(normal, g_vSnowGlintToLight.xyz) <= 0.0)
    {
        return 0.0;
    }

    vec2 footprintX = positionDx.xy * g_vSnowGlint.y;
    vec2 footprintY = positionDy.xy * g_vSnowGlint.y;
    float determinant = footprintX.x * footprintY.y - footprintX.y * footprintY.x;
    float lengthSum = dot(footprintX, footprintX) + dot(footprintY, footprintY);

    if (abs(determinant) <= 1e-6 * lengthSum)
    {
        return 0.0;
    }

    mat2 cellToPixels = mat2(vec2(footprintY.y, -footprintY.x) / determinant, vec2(-footprintX.y, footprintX.x) / determinant);

    float majorAxis = sqrt(0.5 * (lengthSum + sqrt(max(lengthSum * lengthSum - 4.0 * determinant * determinant, 0.0))));
    float level = log2(max(majorAxis * g_vSnowGlint.x, 1e-4));
    int cellLevel = clamp(int(ceil(level)), 0, 8);
    float nextLevelBlend = (cellLevel < 8) ? saturate(1.0 - (float(cellLevel) - level)) : 0.0;
    float fade = 1.0 - saturate(level - 7.0);

    if (fade <= 0.0)
    {
        return 0.0;
    }

    vec3 helper = (abs(normal.x) < 0.9) ? vec3(1.0, 0.0, 0.0) : vec3(0.0, 1.0, 0.0);
    vec3 tangent = normalize(helper - normal * dot(helper, normal));
    mat3 normalFrame = mat3(tangent, cross(normal, tangent), normal);
    vec3 toEye = normalize(g_vCameraPositionWs - position);
    vec2 cellPosition = position.xy * g_vSnowGlint.y;

    float glints = (1.0 - nextLevelBlend) * SumSnowGlintCells(cellLevel, cellPosition, cellToPixels, normalFrame, toEye);

    if (nextLevelBlend > 0.0)
    {
        glints += nextLevelBlend * SumSnowGlintCells(cellLevel + 1, cellPosition, cellToPixels, normalFrame, toEye);
    }

    return saturate(glints) * fade;
}

// Covers upward facing surfaces that see the sky from above, and walls whose normal map turns up. Deep snow
// shows its own textures, shallow snow turns to slush.
void ApplySeasonalSnow(inout MaterialProperties_t mat)
{
    if (g_vSnowOcclusionParams.w == 0.0)
    {
        return;
    }

    vec3 position = mat.PositionWS;
    vec3 positionDx = dFdx(position);
    vec3 positionDy = dFdy(position);

    if (position.z > g_vSnowCoverage.x)
    {
        return;
    }

    vec3 faceNormal = normalize(cross(positionDy, positionDx));
    faceNormal = (dot(faceNormal, mat.ViewDir) < 0.0) ? -faceNormal : faceNormal;
    vec3 surfaceNormal = mat.Normal;

    vec3 coverNormal = faceNormal;

    if (faceNormal.z < 0.99619 && SEASONAL_SNOW != SEASONAL_SNOW_OVERLAY)
    {
        float follow = smoothstep(g_vSnowWallSin.z, g_vSnowWallSin.w, dot(surfaceNormal, faceNormal)) * (1.0 - smoothstep(0.99452, 0.99619, faceNormal.z));
        coverNormal = normalize(mix(faceNormal, surfaceNormal, follow));
    }

    float wall = 1.0 - smoothstep(g_vSnowWallSin.x, g_vSnowWallSin.y, abs(faceNormal.z));

    if (wall > 0.0)
    {
        vec3 boostedNormal = normalize(surfaceNormal + (surfaceNormal - faceNormal * dot(surfaceNormal, faceNormal)) * (g_vSnowCoverage.z - 1.0));
        wall *= smoothstep(g_vSnowSlopeCos.z, g_vSnowSlopeCos.w, boostedNormal.z);
    }

    if (wall <= 0.0 && max(faceNormal.z, surfaceNormal.z) <= g_vSnowCoverage.y)
    {
        return;
    }

    float slope = max(smoothstep(g_vSnowSlopeCos.x, g_vSnowSlopeCos.y, coverNormal.z), wall);

    if (slope <= 0.0)
    {
        return;
    }

    vec2 edgeGradient;
    float occlusion = SampleSnowOcclusion(position, coverNormal, edgeGradient);
    edgeGradient = (occlusion > 0.0 && occlusion < 1.0) ? edgeGradient * slope : vec2(0.0);

    float coverage = slope * occlusion;

    if (coverage <= 0.0)
    {
        return;
    }

    float invFaceZ = 1.0 / max(coverNormal.z, 1e-6);
    SnowMapping_t mapping = SnowMapping_t(position.xy * vec2(1.0, -1.0), positionDx.xy * vec2(1.0, -1.0) * invFaceZ, positionDy.xy * vec2(1.0, -1.0) * invFaceZ);

    float modulationScale = g_vSnowModulation.x;
    float modulation = saturate((SampleSnowTexture(g_tSnowBase, SNOW_MODULATION, mapping, modulationScale).x - 0.5) * g_vSnowTexturing.y + 0.5 + g_vSnowTexturing.x);
    float depth = g_vSnowCoverage.w * coverage * modulation;

    if (depth <= 0.0)
    {
        return;
    }

    float slushScale = g_vSnowTexturing.w;
    float slushAmount = saturate(depth / max(g_vSnowSlush.x, 1e-4));
    float softness = g_vSnowSlush.y;
    float threshold = clamp(1.0 - SampleSnowTexture(g_tSnowBase, SNOW_SLUSH_HEIGHT, mapping, slushScale).x, 1e-4, 0.9999) * (1.0 - 2.0 * softness) + softness;
    float reveal = (slushAmount == 1.0) ? 1.0 : smoothstep(-softness, softness, slushAmount - threshold);

    bool below = slushAmount < threshold;
    float borderSoftness = below ? g_vSnowSlushBorderSoftness.x : g_vSnowSlushBorderSoftness.y;
    float borderOuter = below ? max(1e-4, threshold - g_vSnowSlush.z) : min(0.9999, threshold + g_vSnowSlush.w);
    float borderMiddle = below ? max(1e-4, threshold - 0.5 * g_vSnowSlush.z) : min(0.9999, threshold + 0.5 * g_vSnowSlush.w);
    float border = smoothstep(mix(borderMiddle, borderOuter, borderSoftness), mix(borderMiddle, threshold, borderSoftness), slushAmount);

    float opacity = saturate(reveal + border * (1.0 - reveal));
    float snowWeight = (reveal * (1.0 - border)) / max(opacity, 1e-4);

    if (opacity <= 0.0)
    {
        return;
    }

#if (SEASONAL_SNOW == SEASONAL_SNOW_OVERLAY)
    // Overlays fade out under the snow
    mat.Opacity *= 1.0 - opacity;
    return;
#endif

    vec2 edgeSlope = edgeGradient * (g_vSnowModulation.w * g_vSnowCoverage.w * modulation);
    vec3 reliefNormal = normalize(cross(positionDy + vec3(0.0, 0.0, dot(edgeSlope, positionDy.xy)), positionDx + vec3(0.0, 0.0, dot(edgeSlope, positionDx.xy))));
    reliefNormal = (dot(reliefNormal, faceNormal) < 0.0) ? -reliefNormal : reliefNormal;

    vec3 baseNormal = normalize(reliefNormal + coverNormal - faceNormal);
    float modulationNormalStrength = g_vSnowModulation.y * coverage * (1.0 - smoothstep(g_vSnowModulation.z, 1.0, modulation));

    if (modulationNormalStrength > 0.0)
    {
        vec3 modulationNormal = DecodeSnowNormal(SampleSnowTexture(g_tSnowBase, SNOW_MODULATION_NORMAL, mapping, modulationScale).xy);
        baseNormal = normalize(reliefNormal + vec3(modulationNormal.xy, 0.0) * modulationNormalStrength);
    }

    float textureScale = g_vSnowTexturing.z;
    vec4 snowNormalRoughness = SampleSnowTexture(g_tSnowDetail, SNOW_NORMAL_ROUGHNESS, mapping, textureScale);
    vec3 snowDetailNormal = DecodeSnowNormal(snowNormalRoughness.xy);

    vec3 albedo = SrgbGammaToLinear(SampleSnowTexture(g_tSnowBase, SNOW_COLOR, mapping, textureScale).rgb);
    vec3 normal = normalize(vec3(baseNormal.xy + snowDetailNormal.xy, abs(snowDetailNormal.z) * baseNormal.z));
    float roughness = snowNormalRoughness.z;

    float overlayWeight = smoothstep(0.866, 0.906, coverNormal.z);

    if (g_vSnowOverlay.w > 0.0 && snowWeight > 0.0 && overlayWeight > 0.0)
    {
        mat2 rotation = mat2(vec2(g_vSnowOverlayRotation.x, -g_vSnowOverlayRotation.y), g_vSnowOverlayRotation.yx);
        SnowMapping_t overlayMapping = SnowMapping_t(mapping.TexCoord * rotation, mapping.TexCoordDx * rotation, mapping.TexCoordDy * rotation);

        vec4 overlayNormalRoughness = SampleSnowTexture(g_tSnowDetail, SNOW_OVERLAY_NORMAL_ROUGHNESS, overlayMapping, g_vSnowOverlay.w);
        vec3 overlayColor = SrgbGammaToLinear(SampleSnowTexture(g_tSnowDetail, SNOW_OVERLAY_COLOR, overlayMapping, g_vSnowOverlay.w).rgb);

        albedo = mix(albedo, albedo * 2.0 * overlayColor, g_vSnowOverlay.x * overlayWeight);
        normal = normalize(normal + vec3(DecodeSnowNormal(overlayNormalRoughness.xy).xy * rotation, 0.0) * (g_vSnowOverlay.y * overlayWeight));
        roughness = saturate(roughness + (2.0 * overlayNormalRoughness.z - 1.0) * (g_vSnowOverlay.z * overlayWeight));
    }

    if (snowWeight < 1.0)
    {
        vec4 slushNormalRoughness = SampleSnowTexture(g_tSnowBase, SNOW_SLUSH_NORMAL_ROUGHNESS, mapping, slushScale);
        vec3 slushDetailNormal = DecodeSnowNormal(slushNormalRoughness.xy);
        vec3 slushNormal = normalize(vec3(baseNormal.xy + slushDetailNormal.xy, abs(slushDetailNormal.z) * baseNormal.z));

        albedo = mix(SrgbGammaToLinear(SampleSnowTexture(g_tSnowBase, SNOW_SLUSH_COLOR, mapping, slushScale).rgb), albedo, snowWeight);
        normal = normalize(mix(slushNormal, normal, snowWeight));
        roughness = mix(slushNormalRoughness.z, roughness, snowWeight);
    }

    // Glints are self illumination, stored in the albedo the way the G-buffer stores it
    float illumination = 0.0;

    if (g_vSnowGlintColor.a > 0.0 && snowWeight > 0.0)
    {
        float glint = snowWeight * GetSnowGlintMask(position, normal, positionDx, positionDy);
        illumination = g_vSnowGlintColor.a * glint;

        roughness = mix(roughness, g_vSnowGlint.w, glint);
        albedo = (albedo * 0.1 + g_vSnowGlintColor.rgb * illumination) / (0.1 + illumination);
    }

    mat.Albedo = mix(mat.Albedo, albedo, opacity);
    mat.IllumColor = mix(mat.IllumColor, albedo * illumination, opacity);
    mat.Metalness = mix(mat.Metalness, 0.0, opacity);
    mat.RoughnessTex = mix(mat.RoughnessTex, vec2(roughness), opacity);
    mat.Normal = normalize(mix(mat.Normal, normal, opacity));

    AdjustRoughnessByGeometricNormal(mat);

    mat.AmbientNormal = mat.Normal;

    ResolveDiffuseSpecularCitadel(mat);
}

#endif

#endif
