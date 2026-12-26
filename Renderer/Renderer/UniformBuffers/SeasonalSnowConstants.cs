using System.Runtime.InteropServices;

namespace ValveResourceFormat.Renderer.Buffers
{
    /// <summary>The seasonal snow of Deadlock, as <c>citadel_snow.slang</c> reads it.</summary>
    [StructLayout(LayoutKind.Sequential, Pack = 16)]
    public struct SeasonalSnowConstants
    {
        /// <summary>Initializes the constants with snow off.</summary>
        public SeasonalSnowConstants()
        {
        }

        /// <summary>World space to occlusion map texture coordinates (XY) and reverse depth (Z).</summary>
        public Matrix4x4 WorldToSnowOcclusion = Matrix4x4.Identity;
        /// <summary>Depth bias (X), tap spacing in texture coordinates (Y), normal offset in world units (Z), and 1 when snow is drawn (W).</summary>
        public Vector4 OcclusionParams;
        /// <summary>Max height (X), slope cosine below which nothing is covered (Y), normal detail boost (Z) and max snow depth (W).</summary>
        public Vector4 Coverage;
        /// <summary>Slope cosine range (XY) and wall slope cosine range (ZW).</summary>
        public Vector4 SlopeCos;
        /// <summary>Wall angle sine range (XY) and normal cone cosine range (ZW).</summary>
        public Vector4 WallSin;
        /// <summary>Reciprocal of the modulation scale (X), modulation normal strength (Y), its falloff start (Z) and edge normal strength (W).</summary>
        public Vector4 Modulation;
        /// <summary>Modulation brightness and contrast (XY), reciprocal of the texture size (Z) and of the slush texture size (W).</summary>
        public Vector4 Texturing;
        /// <summary>Slush depth (X), reveal softness (Y) and border width below and above (ZW).</summary>
        public Vector4 Slush;
        /// <summary>Slush border softness below and above (XY).</summary>
        public Vector4 SlushBorderSoftness;
        /// <summary>Overlay color (X), normal (Y) and roughness (Z) strength, and reciprocal of its texture size (W), 0 without an overlay.</summary>
        public Vector4 Overlay;
        /// <summary>Cosine and sine of the overlay rotation (XY).</summary>
        public Vector4 OverlayRotation;
        /// <summary>Glint color (XYZ) and intensity (W), 0 without glints.</summary>
        public Vector4 GlintColor;
        /// <summary>Glint radius in pixels (X), density (Y), flake roughness to the fourth power (Z) and roughness of a glint (W).</summary>
        public Vector4 Glint;
        /// <summary>Direction to the light the glints reflect (XYZ).</summary>
        public Vector4 GlintToLight;
        /// <summary>Cosine range of the glint cone (XY).</summary>
        public Vector4 GlintConeCos;
    }
}
