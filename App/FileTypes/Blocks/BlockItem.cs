using ValveResourceFormat.App.Files;
using ValveResourceFormat.Blocks;
using ValveResourceFormat.UI.Controls;

namespace ValveResourceFormat.App.FileTypes;

/// <summary>Row in the table of a <see cref="RepeatedBlocksView"/>.</summary>
/// <param name="name">Name of the mesh that uses the block, or empty.</param>
/// <param name="index">Index among all blocks of the file.</param>
/// <param name="block">Block of the row.</param>
internal sealed class BlockItem(string name, int index, Block block)
{
    public static readonly TableColumn<BlockItem>[] Columns =
    [
        new("Name", static (item, ref text) => text.AppendLiteral(item.Name)),
        TableColumn.CreateNumber<BlockItem>("Block", static item => item.Index, 3),
        new("Size", static (item, ref text) => HumanReadableByteSizeFormatter.Append(item.Block.Size, ref text))
        {
            UsualText = "1023.99 MiB",
            Comparison = static (first, second) => first.Block.Size.CompareTo(second.Block.Size),
            StartsDescending = true,
        },
    ];

    private string Name { get; } = name;

    public int Index { get; } = index;

    public Block Block { get; } = block;

    /// <summary>Finds all blocks of a type, in the order of the file.</summary>
    public static BlockItem[] FindAll(ValveResourceFormat.Resource file, BlockType type)
    {
        var names = MeshBlockNames.Read(file);
        var items = new List<BlockItem>();

        for (var i = 0; i < file.Blocks.Count; i++)
        {
            if (file.Blocks[i].Type == type)
            {
                items.Add(new BlockItem(names.GetValueOrDefault(i, string.Empty), i, file.Blocks[i]));
            }
        }

        return [.. items];
    }
}
