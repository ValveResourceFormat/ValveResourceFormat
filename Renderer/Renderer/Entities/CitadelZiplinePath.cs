using ValveResourceFormat.Renderer.SceneNodes;
using ValveResourceFormat.ResourceTypes;
using ValveResourceFormat.Serialization.KeyValues;

namespace ValveResourceFormat.Renderer.Entities;

/// <summary>
/// Deadlock's <c>citadel_zipline_path</c>, drawn as a rope with the zipline effect between every two consecutive
/// nodes, with the path's radius and the color of the enemy lane.
/// </summary>
/// <seealso href="https://s2v.app/SchemaExplorer/deadlock/client/C_CitadelZiplinePath">C_CitadelZiplinePath</seealso>
public sealed class CitadelZiplinePath : BaseEntity
{
    private const string EffectName = "particles/environment/zip_line_path_universal.vpcf";

    private const float ParticleSpacing = 200f;

    /// <summary>Initializes a zipline path from its keyvalues.</summary>
    public CitadelZiplinePath(EntitySystem system, EntitySpawnInfo spawnInfo) : base(system, spawnInfo)
    {
    }

    /// <inheritdoc/>
    protected override SceneNode? CreateRootNode() => null;

    /// <inheritdoc/>
    public override void Spawn()
    {
        base.Spawn();

        var nodes = PathParticleRope.ParseNodes(KeyValues.GetStringProperty("pathnodes"));
        var radius = KeyValues.GetFloatProperty("radius");
        var color = GetUnaffiliatedLaneColor();

        for (var i = 0; i + 1 < nodes.Count; i++)
        {
            var geometry = new CableGeometry
            {
                Nodes = [nodes[i], nodes[i + 1]],
                RadiusScales = [],
                Colors = [],
                Pins = [],
                BaseRadius = radius,
                ParticleSpacing = ParticleSpacing,
            };

            if (CableSceneNode.TryCreate(Scene, EffectName, geometry, slack: 0f, color, TargetName, out var rope))
            {
                rope.Layers = [WorldLayer.Particles];
                AddNode(rope);
            }
        }
    }

    private Vector3 GetUnaffiliatedLaneColor()
    {
        using var resource = Scene.RendererContext.FileLoader.LoadFileCompiled("scripts/generic_data.vdata");

        if (resource?.DataBlock is BinaryKV3 kv3)
        {
            foreach (var lane in kv3.Data.Root.GetArray("m_LaneInfo") ?? [])
            {
                if (lane.GetBooleanProperty("m_bIsEnemyLane"))
                {
                    return lane.GetVector3Property("m_Color") / 255f;
                }
            }
        }

        return Vector3.One;
    }
}
