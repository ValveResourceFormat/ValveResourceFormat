namespace ValveResourceFormat.Blocks;

/// <summary>
/// "DNAR" block. Holds a mesh DNA rig as opaque bytes.
/// </summary>
public class DnaRig : RawBinary
{
    /// <inheritdoc/>
    public override BlockType Type => BlockType.DNAR;
}
