#version 460

#define S_TYPE_TEXTURE2D 0
#define S_TYPE_TEXTURE3D 0
#define S_TYPE_TEXTURE2DARRAY 0
#define S_TYPE_TEXTURECUBEMAP 0
#define S_TYPE_TEXTURECUBEMAPARRAY 0

#if S_TYPE_TEXTURE2D == 1
    #define TEXTURE_TYPE sampler2D
#elif S_TYPE_TEXTURE3D == 1
    #define TEXTURE_TYPE sampler3D
#elif S_TYPE_TEXTURE2DARRAY == 1
    #define TEXTURE_TYPE sampler2DArray
#elif S_TYPE_TEXTURECUBEMAP == 1
    #define TEXTURE_TYPE samplerCube
#elif S_TYPE_TEXTURECUBEMAPARRAY == 1
    #define TEXTURE_TYPE samplerCubeArray
#else
    #error "Missing TEXTURE_TYPE"
#endif

uniform TEXTURE_TYPE g_tInputTexture;
uniform vec4 g_vInputTextureSize;

#include "common/utils.slang"

#define YCoCg_Conversion (1 << 0)
#define RGBM (1 << 1)
#define HemiOctNormal (1 << 2)
#define NormalizeNormals (1 << 3)
#define Dxt5nm_AlphaGreen (1 << 4)
#define ColorSpace_Linear (1 << 5)
#define ColorSpace_Srgb (1 << 6)
#define BlueToAlpha (1 << 8)

uniform int g_nSelectedMip;
uniform int g_nSelectedDepth;
uniform int g_nSelectedCubeFace;
uniform int g_nDecodeFlags;
uniform uint g_nSelectedChannels = 0x03020100; // RGBA
uniform bool g_bPremultipliedAlpha = false;

uint GetColorIndex(uint nChannelMapping, uint nChannel)
{
    return (nChannelMapping >> (nChannel * 8)) & 0xff;
}

vec3 GetCubemapFaceCoords(vec2 vTexCoord, int nFace)
{
    vec3 vFaceCoord = vec3(0.0);
    vec2 vMapCoord = 2 * vTexCoord - 1;

    if (nFace == 0) // +X
    {
        vFaceCoord = vec3(1.0, -vMapCoord.y, -vMapCoord.x);
    }
    else if (nFace == 1) // -X
    {
        vFaceCoord = vec3(-1.0, -vMapCoord.y, vMapCoord.x);
    }
    else if (nFace == 2) // +Y
    {
        vFaceCoord = vec3(vMapCoord.x, 1.0, vMapCoord.y);
    }
    else if (nFace == 3) // -Y
    {
        vFaceCoord = vec3(vMapCoord.x, -1.0, -vMapCoord.y);
    }
    else if (nFace == 4) // +Z
    {
        vFaceCoord = vec3(vMapCoord.x, -vMapCoord.y, 1.0);
    }
    else if (nFace == 5) // -Z
    {
        vFaceCoord = vec3(-vMapCoord.x, -vMapCoord.y, -1.0);
    }

    return vFaceCoord;
}

// https://wiki.panotools.org/Equirectangular_Projection
vec3 EquirectangularProjection(vec2 vTexCoord)
{
    vec2 vMapCoord = -2 * vTexCoord.xy - 1;
    vec2 thetaphi = vMapCoord * vec2(PI, PI * 0.5) + vec2(0, 0);
    vec3 rayDirection = vec3(cos(thetaphi.y) * cos(thetaphi.x), cos(thetaphi.y) * sin(thetaphi.x), -sin(thetaphi.y));

    return rayDirection;
}

// https://wiki.panotools.org/Cubic_Projection
vec3 CubicProjection(vec2 vTexCoord)
{
    vec4 vTop = vec4(0, 3, 0, 0);
    vec4 vFront = vec4(2, 5, 1, 6);
    vec4 vBottom = vec4(0, 4, 0, 0);
    mat4x3 vRegion = mat4x3(
        vTop.x, vFront.x, vBottom.x,
        vTop.y, vFront.y, vBottom.y,
        vTop.z, vFront.z, vBottom.z,
        vTop.w, vFront.w, vBottom.w
    );

    vec2 scaled = vTexCoord * vec2(4, 3);
    int nFace = int(vRegion[int(scaled.x)][int(scaled.y)]) - 1;

    return GetCubemapFaceCoords(fract(scaled.xy), nFace);
}

uniform bool g_bTextureViewer = false;
uniform vec3 g_vCheckerboardTheme = vec3(0.9);
uniform bool g_bCapturingScreenshot = false;
uniform bool g_bVisualizeTiling = false;
uniform vec2 g_vViewportSize;
uniform vec2 g_vViewportPosition;
uniform vec2 g_vTextureUvScale = vec2(1.0);
uniform float g_flScale = 1.0;
uniform int g_nChannelSplitMode;
uniform int g_nCubemapProjectionType;
uniform int g_nSpriteSheetMode = 0;
uniform vec4 g_vSpriteFrameMinMax = vec4(0.0, 0.0, 1.0, 1.0);
uniform vec4 g_vSpriteCroppedMinMax = vec4(0.0, 0.0, 1.0, 1.0);

#define g_bCubeEquiRectangularProjection (g_nCubemapProjectionType == 1)
#define g_bCubeCubicProjection (g_nCubemapProjectionType == 2)

#define g_bSpriteSheetOutlineFrame (g_nSpriteSheetMode == 1)
#define g_bSpriteSheetCropToFrame (g_nSpriteSheetMode == 2)

vec2 AdjustTextureViewerUvs(vec2 vTexCoord)
{
    vTexCoord += g_vViewportPosition / g_vViewportSize;

    vTexCoord.xy *= g_vViewportSize / g_vInputTextureSize.xy;
    vTexCoord.xy /= g_flScale;

    return vTexCoord;
}

vec3 CheckerboardPattern(vec2 vScreenCoords)
{
    const vec3 color1 = g_vCheckerboardTheme;
    const vec3 color2 = vec3(0.7);

    const vec2 vSizeInPixels = vec2(28);

    vec2 vTexCoord = vScreenCoords * g_vViewportSize / vSizeInPixels;
    vec2 vCell = floor(vTexCoord);

    vec3 vColor = mix(color1, color2, mod(vCell.x + vCell.y, 2.0));

    return vColor;
}

layout (location = 0) out vec4 vColorOutput;

void main()
{
    vec2 vScreenCoords = gl_FragCoord.xy / g_vViewportSize.xy;

    #if S_TYPE_TEXTURE2D == 1 || S_TYPE_TEXTURECUBEMAP == 1
        vec2 vTexCoord = vScreenCoords;
    #elif S_TYPE_TEXTURE3D == 1
        vec3 vTexCoord = vec3(vScreenCoords, (g_nSelectedDepth + 0.5) / float(textureSize(g_tInputTexture, g_nSelectedMip).z));
    #elif S_TYPE_TEXTURE2DARRAY == 1 || S_TYPE_TEXTURECUBEMAPARRAY == 1
        vec3 vTexCoord = vec3(vScreenCoords, g_nSelectedDepth);
    #else
        #error "Missing vTexCoord for S_TYPE_xxxx"
    #endif

    vec3 vBackgroundColor = vec3(0.0);
    bool bOutsideCubeFaces = false;
    int nColorSliceBoundsIndex = 0;
    vec2 vSheetBoundsCoord = vec2(0.0);

    if (g_bTextureViewer)
    {
        if (!g_bCapturingScreenshot)
        {
            vBackgroundColor = CheckerboardPattern(vScreenCoords);
        }

        vTexCoord.xy = AdjustTextureViewerUvs(vScreenCoords);

        bool bIsWideImage = g_vInputTextureSize.x > g_vInputTextureSize.y;
        vec2 vChannelSliceTexCoord = bIsWideImage ? vTexCoord.yx : vTexCoord.xy;

        const float nSliceCount = float(pow(2, g_nChannelSplitMode));
        bool bInColorSliceBounds = vChannelSliceTexCoord.x >= 1.0 && vChannelSliceTexCoord.x < nSliceCount && vChannelSliceTexCoord.y < 1.0;

        if (bInColorSliceBounds)
        {
            nColorSliceBoundsIndex = int(vChannelSliceTexCoord.x);
        }

        if (g_nChannelSplitMode > 0 && bInColorSliceBounds)
        {
            vChannelSliceTexCoord.x = fract(vChannelSliceTexCoord.x);
            vTexCoord.xy = bIsWideImage ? vChannelSliceTexCoord.yx : vChannelSliceTexCoord.xy;
        }

        vSheetBoundsCoord = vTexCoord.xy;

        if (g_bSpriteSheetCropToFrame)
        {
            vec2 vFrameSize = g_vSpriteFrameMinMax.zw - g_vSpriteFrameMinMax.xy;
            vSheetBoundsCoord = vTexCoord.xy / vFrameSize;
            vTexCoord.xy += g_vSpriteFrameMinMax.xy;
        }
    }

    // cubemaps take a direction vector as sample coords
    #if (S_TYPE_TEXTURECUBEMAP == 1) || (S_TYPE_TEXTURECUBEMAPARRAY == 1)
        #if S_TYPE_TEXTURECUBEMAP == 1
            vec3 vSampleCoords;
        #elif S_TYPE_TEXTURECUBEMAPARRAY == 1
            vec4 vSampleCoords = vec4(0, 0, 0, vTexCoord.z);
        #endif

        if (g_bCubeEquiRectangularProjection)
        {
            vTexCoord.xy /= vec2(4, 2);
            vSampleCoords.xyz = EquirectangularProjection(vTexCoord.xy);
        }
        else if (g_bCubeCubicProjection)
        {
            vTexCoord.xy /= vec2(4, 3);
            vSampleCoords.xyz = CubicProjection(vTexCoord.xy);
            bOutsideCubeFaces = dot(vSampleCoords.xyz, vSampleCoords.xyz) == 0.0;
        }
        else
        {
            vSampleCoords.xyz = GetCubemapFaceCoords(vTexCoord.xy, g_nSelectedCubeFace);
        }
    #elif S_TYPE_TEXTURE2D == 1
        // Repeat only the actual rect of a block padded texture when tiling
        vec2 vSampleCoords = fract(vTexCoord) * g_vTextureUvScale;
    #else
        vec3 vSampleCoords = vTexCoord;
        vSampleCoords.xy = fract(vSampleCoords.xy) * g_vTextureUvScale;
    #endif

    vec4 vColor = textureLod(g_tInputTexture, vSampleCoords, float(g_nSelectedMip));

    if (g_bPremultipliedAlpha)
    {
        vColor.rgb = vColor.a > 0.0 ? vColor.rgb / vColor.a : vec3(0.0);
    }

    // similar to a channel mapping value of 0x00020103
    if ((g_nDecodeFlags & Dxt5nm_AlphaGreen) != 0)
    {
        vColor.rgba = vColor.agbr;
    }

    if ((g_nDecodeFlags & BlueToAlpha) != 0)
    {
        vColor.a = vColor.b;
    }

    if ((g_nDecodeFlags & HemiOctNormal) != 0)
    {
        vColor.rgb = PackToColor(HemiOctToFloat32x3(vec2(vColor.x + vColor.y - 1.003922, vColor.x - vColor.y)));
    }

    if ((g_nDecodeFlags & NormalizeNormals) != 0)
    {
        vec2 normalXy = UnpackFromColor(vColor.rg);
        float derivedZ = sqrt(max(0.0, 1.0 - dot(normalXy, normalXy)));
        vColor.rgb = PackToColor(vec3(normalXy.xy, derivedZ));
    }

    if ((g_nDecodeFlags & ColorSpace_Srgb) != 0)
    {
        vColor.rgb = SrgbGammaToLinear(vColor.rgb);
    }

    if ((g_nDecodeFlags & YCoCg_Conversion) != 0)
    {
        vColor.rgb = DecodeYCoCg(vColor);
        vColor.a = 1.0;
    }

    if ((g_nDecodeFlags & RGBM) != 0)
    {
        vColor.rgb = DecodeRGBM(vColor);
    }

    if ((g_nDecodeFlags & ColorSpace_Linear) != 0)
    {
        vColor.rgb = SrgbLinearToGamma(vColor.rgb);
    }

    uvec4 vRemapIndices = uvec4(
        GetColorIndex(g_nSelectedChannels, 0),
        GetColorIndex(g_nSelectedChannels, 1),
        GetColorIndex(g_nSelectedChannels, 2),
        GetColorIndex(g_nSelectedChannels, 3)
    );

    vColorOutput = vec4(0, 0, 0, 1);
    for (uint i = 0u; i < 4u; i++)
    {
        if (vRemapIndices[i] != 0xFF)
        {
            vColorOutput[i] = vColor[vRemapIndices[i]];
        }
    }

    // Single channel texture write to RGB
    if (vRemapIndices.yzw == uvec3(0xFF))
    {
        vColorOutput = vec4(vColorOutput.rrr, 1.0);
    }

    if (g_bTextureViewer)
    {
        float flBackgroundMix = 1.0;

        if (g_bSpriteSheetCropToFrame)
        {
            bool bWithinCroppedArt = all(greaterThanEqual(vTexCoord.xy, g_vSpriteCroppedMinMax.xy)) && all(lessThanEqual(vTexCoord.xy, g_vSpriteCroppedMinMax.zw));

            if (!bWithinCroppedArt)
            {
                vColorOutput.a = 0.0;
            }
        }

        if (bOutsideCubeFaces)
        {
            vColorOutput.a = 0.0;
        }

        const float flMaxUv = g_bVisualizeTiling ? 2.0 : 1.0;
        vec2 vBoundsCoord = g_bSpriteSheetCropToFrame ? vSheetBoundsCoord : vTexCoord.xy;
        bool bWithinImageBounds = vBoundsCoord.x < flMaxUv && vBoundsCoord.y < flMaxUv && vBoundsCoord.x >= 0.0 && vBoundsCoord.y >= 0.0;

        if (g_nChannelSplitMode > 0 && (bWithinImageBounds || nColorSliceBoundsIndex > 0))
        {
            if (g_nChannelSplitMode == 1 && nColorSliceBoundsIndex > 0)
            {
                vColorOutput.rgb = vColorOutput.aaa;
            }
            else if (g_nChannelSplitMode == 2)
            {
                vColorOutput.rgb = vColorOutput[nColorSliceBoundsIndex].xxx;
            }

            vColorOutput.a = 1.0;
        }

        if (bWithinImageBounds)
        {
            flBackgroundMix -= g_bCapturingScreenshot ? 1.0 : vColorOutput.a;
        }

        vColorOutput.rgb = mix(vColorOutput.rgb, vBackgroundColor, flBackgroundMix);

        if (g_bSpriteSheetOutlineFrame)
        {
            vec2 vMin = g_vSpriteCroppedMinMax.xy;
            vec2 vMax = g_vSpriteCroppedMinMax.zw;
            vec2 vThickness = fwidth(vTexCoord.xy) * 1.5;

            bool bInsideX = vTexCoord.x >= vMin.x - vThickness.x && vTexCoord.x <= vMax.x + vThickness.x;
            bool bInsideY = vTexCoord.y >= vMin.y - vThickness.y && vTexCoord.y <= vMax.y + vThickness.y;
            bool bOnVerticalEdge = (abs(vTexCoord.x - vMin.x) < vThickness.x || abs(vTexCoord.x - vMax.x) < vThickness.x) && bInsideY;
            bool bOnHorizontalEdge = (abs(vTexCoord.y - vMin.y) < vThickness.y || abs(vTexCoord.y - vMax.y) < vThickness.y) && bInsideX;

            if (bOnVerticalEdge || bOnHorizontalEdge)
            {
                vColorOutput = vec4(1.0, 0.5, 0.0, 1.0);
            }
        }
    }
}
