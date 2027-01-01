using ValveKeyValue;
using ValveResourceFormat.App.Main;
using ValveResourceFormat.Blocks;

namespace ValveResourceFormat.App.FileTypes;

/// <summary>Block whose key values are too large to show as a text.</summary>
/// <param name="Block">Block of the file.</param>
/// <param name="Data">Key values of the block.</param>
internal sealed record LargeBlock(Block Block, KVDocument Data) : ViewerContent
{
    public override View CreateView(Tab tab) => new LargeBlockView(tab, Block, Data);
}
