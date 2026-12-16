using System.Diagnostics;
using ValveResourceFormat.Utils;

namespace ValveResourceFormat.Renderer.SceneEnvironment;

/// <summary>
/// Scene node for indirect lighting via light probe volumes.
/// </summary>
/// <seealso href="https://s2v.app/SchemaExplorer/cs2/server/CEnvLightProbeVolume">CEnvLightProbeVolume</seealso>
public class SceneLightProbe : SceneNode
{
    /// <summary>Shader index of a node that has no light probe volume.</summary>
    public const uint NoLightProbeIndex = 0xFFFF;

    /// <summary>Gets or sets the handshake value used to match this probe to scene nodes during precomputation.</summary>
    public int HandShake { get; set; }

    /// <summary>Gets the light group tokens of the nodes this volume can light, where 0 is the default group.</summary>
    public uint[] LightGroups { get; init; } = [0];

    /// <summary>Gets or sets the irradiance probe texture (lighting version 6 and 8.x).</summary>
    public RenderTexture? Irradiance { get; set; }

    /// <summary>Gets or sets the direct light index texture (lighting version 8.1).</summary>
    public RenderTexture? DirectLightIndices { get; set; }

    /// <summary>Gets or sets the direct light scalar texture (lighting version 8.1).</summary>
    public RenderTexture? DirectLightScalars { get; set; }

    /// <summary>Gets or sets the direct light shadow texture (lighting version 8.2).</summary>
    public RenderTexture? DirectLightShadows { get; set; }

    /// <summary>Gets or sets the size of the volume's probe grid in the probe atlas, in probes.</summary>
    public Vector3 AtlasSize { get; set; }

    /// <summary>Gets or sets where the volume's probe grid starts in the probe atlas, in probes.</summary>
    public Vector3 AtlasOffset { get; set; }

    /// <summary>
    /// If multiple volumes contain an object, the highest priority volume takes precedence.
    /// </summary>
    public int IndoorOutdoorLevel { get; init; }

    /// <summary>Gets the distance in from each side of the box over which the volume fades out.</summary>
    public Vector3 EdgeFadeDists { get; init; }

    /// <summary>Gets or sets the world-space size of each voxel cell in the probe grid.</summary>
    public float VoxelSize { get; set; }

    /// <summary>Gets or sets the shader-side index assigned to this probe for UBO packing.</summary>
    public int ShaderIndex { get; set; }

    internal Matrix4x4 WorldToLocal = Matrix4x4.Identity;

    // Split a lightgroup key at semicolons into tokens, with an empty name or "default" as group 0
    internal static uint[] ParseLightGroups(string? lightGroups)
    {
        if (string.IsNullOrEmpty(lightGroups))
        {
            return [0];
        }

        var names = lightGroups.Split(';');
        var tokens = new uint[names.Length];

        for (var i = 0; i < names.Length; i++)
        {
            if (!names[i].Equals("default", StringComparison.OrdinalIgnoreCase))
            {
                tokens[i] = StringToken.Get(names[i]);
            }
        }

        return tokens;
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="SceneLightProbe"/> class with the given local-space bounds.
    /// </summary>
    /// <param name="scene">The scene this node belongs to.</param>
    /// <param name="bounds">The local-space bounds of the light probe volume.</param>
    public SceneLightProbe(Scene scene, AABB bounds) : base(scene)
    {
        LocalBoundingBox = bounds;
    }

    /// <summary>
    /// Computes the <see cref="LightProbeVolume"/> GPU data for this probe, placing it in the probe atlas.
    /// </summary>
    public LightProbeVolume CalculateGpuProbeData()
    {
        if (!Matrix4x4.Invert(Transform, out var worldToLocal))
        {
            throw new InvalidOperationException("Matrix invert failed");
        }

        WorldToLocal = worldToLocal;

        var data = new LightProbeVolume
        {
            WorldToLocalVolumeNormalized = worldToLocal *
                Matrix4x4.CreateTranslation(-LocalBoundingBox.Min) *
                Matrix4x4.CreateScale(Vector3.One / LocalBoundingBox.Size),

            InvEdgeWidth = new Vector4(SceneEnvMap.GetInverseEdgeFade(EdgeFadeDists / LocalBoundingBox.Size), 0),
            BoundsExtend = new Vector4(new Vector3(SceneEnvMap.BoundsExtend) / LocalBoundingBox.Size, 0),
        };

        Debug.Assert(Irradiance != null);

        var half = Vector3.One * 0.5f;
        var depthDivide = Vector3.One with { Z = 1f / 6 };

        var textureDims = new Vector3(Irradiance.Width, Irradiance.Height, Irradiance.Depth) * depthDivide;

        var borderMin = half * depthDivide / AtlasSize;
        var borderMax = (AtlasSize - half) * depthDivide / AtlasSize;
        var scale = AtlasSize / textureDims;
        var offset = AtlasOffset / textureDims;

        data.BorderMin = new Vector4(borderMin, 0);
        data.BorderMax = new Vector4(borderMax, 0);
        data.AtlasScale = new Vector4(scale, 0);
        data.AtlasOffset = new Vector4(offset, 0);

        return data;
    }
}
