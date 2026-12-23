using ValveKeyValue;
using ValveResourceFormat.Serialization.KeyValues;

namespace ValveResourceFormat.Particles.Upgrade;

/// <summary>
/// Moves C_OP_LightningSnapshotGenerator's m_nCPStartPnt and m_nCPEndPnt into m_PathParams,
/// writing control points 0 and 1 for the absent ones.
/// </summary>
internal sealed class Vpcf66ToVpcf67 : ParticleUpgradeStep
{
    public override string FromFormat => "vpcf66";
    public override string ToFormat => "vpcf67";

    public override void Apply(KVObject root)
    {
        UpgradeKV.WalkObjects(root, static node =>
        {
            if (node.GetStringProperty("_class", "") != "C_OP_LightningSnapshotGenerator")
            {
                return;
            }

            var start = unchecked((int)node.TakeInt("m_nCPStartPnt", 0));
            var end = unchecked((int)node.TakeInt("m_nCPEndPnt", 1));

            var pathParams = node.MergeObject("m_PathParams");
            pathParams.SetInt("m_nStartControlPointNumber", start);
            pathParams.SetInt("m_nEndControlPointNumber", end);
        });
    }
}
